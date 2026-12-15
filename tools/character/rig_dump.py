# Dump the structure a custom character must match, from one prefab bundle.
# usage: python -I rig_dump.py <bundle> <globalgamemanagers> <out.json>
import json
import sys

import UnityPy

bundle, ggm, out_path = sys.argv[1], sys.argv[2], sys.argv[3]

# custom tags: GameObject.m_Tag = 20000 + index in TagManager.tags
tags = {0: 'Untagged', 1: 'Respawn', 2: 'Finish', 3: 'EditorOnly', 5: 'MainCamera', 6: 'Player', 7: 'GameController'}
for o in UnityPy.load(ggm).objects:
    if o.type.name == 'TagManager':
        for i, t in enumerate(o.read_typetree()['tags']):
            tags[20000 + i] = t

env = UnityPy.load(bundle)
objs = {o.path_id: o for o in env.objects}
tt = {}


def T(pid):
    if pid not in tt:
        tt[pid] = objs[pid].read_typetree()
    return tt[pid]


go_of_tr = {}
tr_of_go = {}
for pid, o in objs.items():
    if o.type.name == 'Transform':
        d = T(pid)
        go_of_tr[pid] = d['m_GameObject']['m_PathID']
        tr_of_go[d['m_GameObject']['m_PathID']] = pid


def go_name(gpid):
    return T(gpid)['m_Name']


def tr_path(tpid):
    names = []
    while tpid:
        names.append(go_name(go_of_tr[tpid]))
        tpid = T(tpid)['m_Father']['m_PathID']
    return '/'.join(reversed(names))


def go_path(gpid):
    return tr_path(tr_of_go[gpid])


def script_name(mb):
    s = mb['m_Script']
    if s['m_FileID'] == 0 and s['m_PathID'] in objs:
        d = T(s['m_PathID'])
        return (d['m_Namespace'] + '.' if d['m_Namespace'] else '') + d['m_ClassName']
    return '?'


def resolve(v):
    """Replace PPtrs inside MonoBehaviour data by readable names."""
    if isinstance(v, dict):
        if set(v) == {'m_FileID', 'm_PathID'}:
            pid = v['m_PathID']
            if not pid:
                return None
            if v['m_FileID'] or pid not in objs:
                return f'<extern {v["m_FileID"]}:{pid}>'
            o = objs[pid]
            if o.type.name == 'Transform':
                return 'T:' + tr_path(pid)
            if o.type.name == 'GameObject':
                return 'GO:' + go_path(pid)
            d = T(pid)
            if 'm_GameObject' in d:
                return f'{o.type.name}@' + go_path(d['m_GameObject']['m_PathID'])
            return f'{o.type.name}:{d.get("m_Name", pid)}'
        return {k: resolve(x) for k, x in v.items()}
    if isinstance(v, list):
        return [resolve(x) for x in v]
    return v


roots = [pid for pid in go_of_tr if T(pid)['m_Father']['m_PathID'] == 0]
nodes = []


def walk(tpid, depth):
    gpid = go_of_tr[tpid]
    g = T(gpid)
    comps = []
    for c in g['m_Component']:
        cp = c['component']['m_PathID']
        o = objs[cp]
        if o.type.name == 'MonoBehaviour':
            comps.append(script_name(T(cp)))
        elif o.type.name != 'Transform':
            comps.append(o.type.name)
    nodes.append({'path': tr_path(tpid), 'depth': depth, 'tag': tags.get(g['m_Tag'], g['m_Tag']),
                  'layer': g['m_Layer'], 'active': g['m_IsActive'], 'components': comps})
    for ch in T(tpid)['m_Children']:
        walk(ch['m_PathID'], depth + 1)


for r in roots:
    walk(r, 0)

smrs = []
bones_used = set()
for pid, o in objs.items():
    if o.type.name != 'SkinnedMeshRenderer':
        continue
    d = T(pid)
    mesh = T(d['m_Mesh']['m_PathID']) if d['m_Mesh']['m_PathID'] in objs else None
    bones = [tr_path(b['m_PathID']) for b in d['m_Bones'] if b['m_PathID'] in objs]
    bones_used.update(bones)
    shapes = [c['name'] for c in mesh['m_Shapes']['channels']] if mesh else []
    mats = [T(m['m_PathID'])['m_Name'] if m['m_PathID'] in objs else '?' for m in d['m_Materials']]
    smrs.append({'go': go_path(d['m_GameObject']['m_PathID']), 'mesh': mesh['m_Name'] if mesh else None,
                 'vertices': mesh['m_VertexData']['m_VertexCount'] if mesh else None,
                 'bones': len(bones), 'root_bone': tr_path(d['m_RootBone']['m_PathID']) if d['m_RootBone']['m_PathID'] else None,
                 'blendshapes': shapes, 'materials': mats})

monos = []
for pid, o in objs.items():
    if o.type.name != 'MonoBehaviour':
        continue
    d = T(pid)
    if not d['m_GameObject']['m_PathID']:
        continue
    data = {k: v for k, v in d.items() if k not in ('m_GameObject', 'm_Enabled', 'm_Script', 'm_Name', 'm_EditorHideFlags', 'm_EditorClassIdentifier', 'm_ObjectHideFlags', 'm_CorrespondingSourceObject', 'm_PrefabInstance', 'm_PrefabAsset')}
    monos.append({'script': script_name(d), 'go': go_path(d['m_GameObject']['m_PathID']),
                  'enabled': d['m_Enabled'], 'data': resolve(data)})

animators = []
for pid, o in objs.items():
    if o.type.name == 'Animator':
        d = T(pid)
        animators.append({'go': go_path(d['m_GameObject']['m_PathID']), 'avatar': d['m_Avatar']['m_PathID'],
                          'controller': d['m_Controller'], 'apply_root_motion': d['m_ApplyRootMotion'],
                          'culling': d['m_CullingMode'], 'update_mode': d['m_UpdateMode']})

json.dump({'nodes': nodes, 'skinned': smrs, 'bones_used': sorted(bones_used), 'monobehaviours': monos,
           'animators': animators, 'scripts': sorted({T(p)['m_ClassName'] for p, o in objs.items() if o.type.name == 'MonoScript'})},
          open(out_path, 'w', encoding='utf-8'), ensure_ascii=False, indent=1, default=str)
print('ok', out_path, len(nodes), 'nodes', len(smrs), 'smr', len(bones_used), 'bones', len(monos), 'mono')
