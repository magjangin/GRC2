"""Import one character FBX, wire its materials the way the game's materials.json
says (main color = _Tex1/_tex1, normal = _Normal_Map, alpha for alpha/wing/eyelight
shaders, outline shells hidden), render front/back previews and save a .blend
next to the FBX with relative texture paths."""
import bpy, sys, os, json, math, re, mathutils

argv = sys.argv[sys.argv.index('--') + 1:]
fbx, preview_base, stats_json = argv
folder = os.path.dirname(fbx)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx, use_image_search=True)

with open(os.path.join(folder, 'materials.json'), encoding='utf-8') as f:
    game_mats = json.load(f)

ALPHA_SHADERS = {'SG_chara_alpha', 'SG_chara_wing', 'SG_chara_eyelight'}
OUTLINE_SHADERS = {'SG_chara_outline', 'SG_chara_00'}
# Light from above, a little to the front-left (characters face -Y after import).
_l = mathutils.Vector((-0.35, -0.55, 0.75)).normalized()
LIGHT_DIR = (_l.x, _l.y, _l.z)
SHADOW_TINT = (0.80, 0.78, 0.86, 1.0)


def load_image(name, non_color=False):
    path = os.path.join(folder, name + '.png')
    if not os.path.exists(path):
        return None
    img = bpy.data.images.load(path, check_existing=True)
    if non_color:
        img.colorspace_settings.name = 'Non-Color'
    return img


def set_render_method(mat, transparent):
    if hasattr(mat, 'surface_render_method'):
        mat.surface_render_method = 'DITHERED'
    if hasattr(mat, 'blend_method') and transparent:
        try:
            mat.blend_method = 'HASHED'
        except Exception:
            pass


report = {'wired': 0, 'outline_hidden': 0, 'unmatched': [], 'missing_png': []}
for mat in bpy.data.materials:
    base_name = re.sub(r'\.\d{3}$', '', mat.name)
    info = game_mats.get(base_name)
    if info is None:
        report['unmatched'].append(mat.name)
        continue
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    link = nt.links.new
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    out.location = (900, 0)
    shader = info['shader']
    tex = {k.lower(): v for k, v in info['textures'].items()}
    tiling = {k.lower(): v for k, v in (info.get('tiling') or {}).items()}

    def apply_tiling(node, key):
        st = tiling.get(key)
        if not st:
            return
        uvn = nt.nodes.new('ShaderNodeTexCoord')
        uvn.location = (node.location.x - 450, node.location.y)
        mp = nt.nodes.new('ShaderNodeMapping')
        mp.location = (node.location.x - 250, node.location.y)
        mp.inputs['Scale'].default_value = (st[0], st[1], 1)
        mp.inputs['Location'].default_value = (st[2], st[3], 0)
        link(uvn.outputs['UV'], mp.inputs['Vector'])
        link(mp.outputs['Vector'], node.inputs['Vector'])

    def finish(surface):
        # The game culls back faces (_Cull 2). Blender draws them by default, which
        # showed the dark back side of the eyeballs. Cull them here too: the material
        # flag for EEVEE/viewport, and a Backfacing -> Transparent mix for Cycles.
        if info.get('cull') == 2:
            mat.use_backface_culling = True
            geo = nt.nodes.new('ShaderNodeNewGeometry')
            geo.location = (700, 300)
            tr2 = nt.nodes.new('ShaderNodeBsdfTransparent')
            tr2.location = (700, -300)
            mix2 = nt.nodes.new('ShaderNodeMixShader')
            mix2.location = (850, 100)
            link(geo.outputs['Backfacing'], mix2.inputs[0])
            link(surface, mix2.inputs[1])
            link(tr2.outputs[0], mix2.inputs[2])
            surface = mix2.outputs['Shader']
        out.location = (1050, 0)
        link(surface, out.inputs['Surface'])

    if shader in OUTLINE_SHADERS:
        # Inverted-hull outline shells: the game pushes them out in its shader.
        # Without that shader they sit on top of the body, so make them invisible.
        tr = nt.nodes.new('ShaderNodeBsdfTransparent')
        link(tr.outputs[0], out.inputs['Surface'])
        set_render_method(mat, True)
        report['outline_hidden'] += 1
        continue

    if info.get('src_blend') == 5 and info.get('dst_blend') == 1:
        # Additive layer (eye highlights): adds texture * alpha * _EmissiveColor * _em_boost
        # on top of what is behind it. Luxia's has boost 0, so it adds nothing in game.
        boost = info.get('em_boost') or 0.0
        ecol = (info.get('emissive_color') or [1, 1, 1, 1])[:3]
        tr = nt.nodes.new('ShaderNodeBsdfTransparent')
        tr.location = (500, -150)
        add = nt.nodes.new('ShaderNodeAddShader')
        add.location = (700, 0)
        emis = nt.nodes.new('ShaderNodeEmission')
        emis.location = (500, 50)
        base = tex.get('_tex1')
        img = load_image(base) if base else None
        if img is not None and boost > 0:
            node = nt.nodes.new('ShaderNodeTexImage')
            node.image = img
            node.location = (-200, 150)
            apply_tiling(node, '_tex1')
            tint = nt.nodes.new('ShaderNodeVectorMath')
            tint.operation = 'MULTIPLY'
            tint.location = (100, 150)
            tint.inputs[1].default_value = ecol
            link(node.outputs['Color'], tint.inputs[0])
            amount = nt.nodes.new('ShaderNodeMath')
            amount.operation = 'MULTIPLY'
            amount.location = (100, -50)
            amount.inputs[1].default_value = boost
            link(node.outputs['Alpha'], amount.inputs[0])
            scale = nt.nodes.new('ShaderNodeVectorMath')
            scale.operation = 'SCALE'
            scale.location = (300, 100)
            link(tint.outputs['Vector'], scale.inputs[0])
            link(amount.outputs['Value'], scale.inputs['Scale'])
            link(scale.outputs['Vector'], emis.inputs['Color'])
            nt.nodes.active = node
        else:
            emis.inputs['Strength'].default_value = 0.0
        link(tr.outputs[0], add.inputs[0])
        link(emis.outputs[0], add.inputs[1])
        finish(add.outputs[0])
        if hasattr(mat, 'surface_render_method'):
            mat.surface_render_method = 'BLENDED'
        report['wired'] += 1
        report.setdefault('additive', []).append(f'{mat.name} boost={boost}')
        continue

    # Eyes are not shaded in the game's look; keep them at their texture colour.
    unlit = base_name.endswith('_eye')

    # Toon look like the game's shader: the texture colour as it is where lit,
    # one soft tinted step where the surface faces away from a fixed light.
    # Built from Emission + a fixed light direction, so EEVEE and Cycles match
    # and the scene lights do not grey the colours out.
    normal_out = nt.nodes.new('ShaderNodeNewGeometry').outputs['Normal']
    nrm = tex.get('_normal_map')
    if nrm and nrm != 'normal':
        # The game's normal maps are Unity DXT5nm (X in alpha, Y in green).
        # Use the converted RGB copy (<name>_rgb.png) so Blender reads them right.
        img = load_image(nrm + '_rgb', non_color=True) or load_image(nrm, non_color=True)
        if img is not None:
            n_tex = nt.nodes.new('ShaderNodeTexImage')
            n_tex.image = img
            n_tex.location = (-700, -300)
            n_map = nt.nodes.new('ShaderNodeNormalMap')
            n_map.location = (-420, -300)
            link(n_tex.outputs['Color'], n_map.inputs['Color'])
            normal_out = n_map.outputs['Normal']
    dot = nt.nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    dot.location = (-200, -200)
    dot.inputs[1].default_value = LIGHT_DIR
    link(normal_out, dot.inputs[0])
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.location = (0, -200)
    ramp.label = '그림자 단계'
    cr = ramp.color_ramp
    cr.interpolation = 'CONSTANT'
    cr.elements[0].position = 0.0
    cr.elements[0].color = (1, 1, 1, 1) if unlit else SHADOW_TINT
    cr.elements[1].position = 0.08
    cr.elements[1].color = (1, 1, 1, 1)
    link(dot.outputs['Value'], ramp.inputs['Fac'])

    mul = nt.nodes.new('ShaderNodeVectorMath')
    mul.operation = 'MULTIPLY'
    mul.location = (300, 0)
    link(ramp.outputs['Color'], mul.inputs[1])
    emis = nt.nodes.new('ShaderNodeEmission')
    emis.location = (500, 0)
    emis.inputs['Strength'].default_value = 1.0
    link(mul.outputs['Vector'], emis.inputs['Color'])
    surface = emis.outputs['Emission']

    base = tex.get('_tex1')
    node = None
    if base:
        img = load_image(base)
        if img is None:
            report['missing_png'].append(base)
        else:
            node = nt.nodes.new('ShaderNodeTexImage')
            node.image = img
            node.location = (-200, 150)
            apply_tiling(node, '_tex1')
            link(node.outputs['Color'], mul.inputs[0])
            nt.nodes.active = node
    if node is None:
        mul.inputs[0].default_value = (1, 1, 1)
    if node is not None and shader in ALPHA_SHADERS:
        mix = nt.nodes.new('ShaderNodeMixShader')
        mix.location = (700, 0)
        tr = nt.nodes.new('ShaderNodeBsdfTransparent')
        tr.location = (500, -150)
        link(node.outputs['Alpha'], mix.inputs[0])
        link(tr.outputs[0], mix.inputs[1])
        link(surface, mix.inputs[2])
        surface = mix.outputs['Shader']
        set_render_method(mat, True)
    finish(surface)
    report['wired'] += 1

# Move objects that only carry outline materials into their own hidden collection,
# so the shells neither cover the body nor cast shadows on it.
outline_names = {n for n, i in game_mats.items() if i['shader'] in OUTLINE_SHADERS}
shell_coll = bpy.data.collections.new('윤곽선 껍데기 (숨김)')
bpy.context.scene.collection.children.link(shell_coll)
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    names = {re.sub(r'\.\d{3}$', '', s.material.name) for s in o.material_slots if s.material}
    if names and names <= outline_names:
        for c in list(o.users_collection):
            c.objects.unlink(o)
        shell_coll.objects.link(o)
        o.hide_render = True
        o.hide_set(True)
report['outline_objects_hidden'] = len(shell_coll.objects)
shell_coll.hide_render = True
for vl in bpy.context.scene.view_layers:
    lc = vl.layer_collection.children.get(shell_coll.name)
    if lc:
        lc.exclude = False
        lc.hide_viewport = True

# drop images the FBX importer guessed that are no longer used
for img in list(bpy.data.images):
    if img.users == 0:
        bpy.data.images.remove(img)

meshes = [o for o in bpy.data.objects if o.type == 'MESH']
arms = [o for o in bpy.data.objects if o.type == 'ARMATURE']
scene = bpy.context.scene
report['actions'] = len(bpy.data.actions)
report['bones'] = sum(len(a.data.bones) for a in arms)
report['meshes'] = len(meshes)
report['shape_keys'] = sum(len(o.data.shape_keys.key_blocks) - 1 for o in meshes if o.data.shape_keys)

# Pick an idle-looking motion to show, if there is one.
if arms:
    ad = arms[0].animation_data or arms[0].animation_data_create()
    acts = sorted(bpy.data.actions, key=lambda a: a.name)
    pick = next((a for a in acts if re.search(r'Stay|Idle|Wait', a.name) and a.name.find('_LP') >= 0), None) \
        or (ad.action if ad.action else (acts[0] if acts else None))
    if pick:
        ad.action = pick
        if hasattr(ad, 'action_slot') and pick.slots:
            ad.action_slot = pick.slots[0]
        report['shown_action'] = pick.name
        scene.frame_start, scene.frame_end = int(pick.frame_range[0]), int(pick.frame_range[1])
        scene.frame_set(int(pick.frame_range[0]))

# Save the .blend before adding the preview camera and light.
blend_path = os.path.splitext(fbx)[0] + '.blend'
bpy.ops.wm.save_as_mainfile(filepath=blend_path)
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_mainfile()
report['blend'] = blend_path

dg = bpy.context.evaluated_depsgraph_get()
pts = []
for o in meshes:
    ev = o.evaluated_get(dg)
    pts += [ev.matrix_world @ mathutils.Vector(c) for c in ev.bound_box]
mn = mathutils.Vector([min(p[i] for p in pts) for i in range(3)])
mx = mathutils.Vector([max(p[i] for p in pts) for i in range(3)])
size, center = mx - mn, (mn + mx) / 2
report['bbox_m'] = [round(v, 2) for v in size]

scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items} else 'BLENDER_EEVEE_NEXT'
if scene.world is None:
    scene.world = bpy.data.worlds.new('W')
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes.get('Background')
bg.inputs['Color'].default_value = (0.32, 0.34, 0.38, 1)
bg.inputs['Strength'].default_value = 1.2
scene.render.resolution_x, scene.render.resolution_y = 520, 820
scene.view_settings.view_transform = 'Standard'
sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
sun.data.energy = 2.5
sun.rotation_euler = (math.radians(50), 0, math.radians(20))
scene.collection.objects.link(sun)
cam_data = bpy.data.cameras.new('C')
cam_data.type = 'ORTHO'
cam_data.ortho_scale = max(size.z, size.x * 820 / 520) * 1.08
cam = bpy.data.objects.new('C', cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
dist = max(size) * 3 + 1
cam_data.clip_end = dist * 3
for tag, sign, rotz in (('front', -1, 0), ('back', 1, math.pi)):
    cam.location = (center.x, center.y + sign * dist, center.z)
    cam.rotation_euler = (math.pi / 2, 0, rotz)
    sun.rotation_euler = (math.radians(50), 0, rotz + math.radians(20))
    scene.render.filepath = f'{preview_base}_{tag}.png'
    bpy.ops.render.render(write_still=True)

with open(stats_json, 'w', encoding='utf-8') as f:
    json.dump(report, f, ensure_ascii=False, indent=1)
