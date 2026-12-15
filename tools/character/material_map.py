"""Read the game's materials from each character bundle and write materials.json
(material name -> shader + texture slots) into the matching model folder.
Textures the FBX export did not write are saved there as PNG."""
import os, sys, json
import UnityPy

aa, stage = sys.argv[1], sys.argv[2]
targets = {
    'Luxia/메뉴': '836832a2da31ec7ee9dfe8809889dc6d',
    'Luxia/컷인': '61f24cb6e2e73c65a1ae50158291cf28',
    'Morpho/메뉴': '85934863cd68bd5698843f871e077bcd',
    'Morpho/컷인': '98b82ff2c8871f54e7abc00d5055395f',
    'Roro/메뉴': 'b33f75a291dda6c708bfcbf09dc26e91',
    'Roro/컷인': '6745374317e6520caeda51d4842ab4e5',
}
for folder, h in targets.items():
    out = os.path.join(stage, folder)
    env = UnityPy.load(os.path.join(aa, h + '.bundle'))
    textures = {o.path_id: o for o in env.objects if o.type.name == 'Texture2D'}
    mats = {}
    saved = []
    for o in env.objects:
        if o.type.name != 'Material':
            continue
        m = o.read()
        shader = m.m_Shader.read().m_ParsedForm.m_Name if m.m_Shader.path_id else ''
        slots = {}
        tiling = {}
        for key, env_ in m.m_SavedProperties.m_TexEnvs:
            pid = env_.m_Texture.path_id
            if not pid or pid not in textures:
                continue
            t = textures[pid].read()
            slots[key] = t.m_Name
            st = [env_.m_Scale.x, env_.m_Scale.y, env_.m_Offset.x, env_.m_Offset.y]
            if st != [1, 1, 0, 0]:
                tiling[key] = st
            png = os.path.join(out, t.m_Name + '.png')
            if not os.path.exists(png):
                t.image.save(png)
                saved.append(t.m_Name)
        props = m.m_SavedProperties
        floats = dict(props.m_Floats)
        colors = {k: [v.r, v.g, v.b, v.a] for k, v in props.m_Colors}
        mats[m.m_Name] = {
            'shader': shader.replace('Shader Graphs/', ''),
            'textures': slots,
            # blend factors: SrcBlend 5 + DstBlend 1 = additive (eye highlights)
            'src_blend': floats.get('_SrcBlend'),
            'dst_blend': floats.get('_DstBlend'),
            'em_boost': floats.get('_em_boost'),
            'emissive_color': colors.get('_EmissiveColor'),
            # _Cull: 0 off, 1 front, 2 back (the game hides the back side of eyes etc.)
            'cull': floats.get('_Cull'),
            # texture tiling/offset [scale x, scale y, offset x, offset y] where not default
            'tiling': tiling,
        }
    with open(os.path.join(out, 'materials.json'), 'w', encoding='utf-8') as f:
        json.dump(mats, f, ensure_ascii=False, indent=1)
    print(folder, 'materials', len(mats), 'added textures', sorted(set(saved)))
