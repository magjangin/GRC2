# What do the game's animation clips drive? Resolve binding hashes against a model dump.
# usage: python -I anim_dump.py <controller bundle> <rig json> <animator go relative path or ""> <out.json>
import json
import sys
import zlib
from collections import Counter, defaultdict

import UnityPy

bundle, rig_path, anim_rel, out_path = sys.argv[1:5]
rig = json.load(open(rig_path, encoding='utf-8'))
root = rig['nodes'][0]['path']
base = root + ('/' + anim_rel if anim_rel else '')

paths = {}
shape_names = set()
for n in rig['nodes']:
    p = n['path']
    if p == base:
        paths[0] = ''
    elif p.startswith(base + '/'):
        rel = p[len(base) + 1:]
        paths[zlib.crc32(rel.encode())] = rel
for s in rig['skinned']:
    shape_names.update(s['blendshapes'])
attr_names = {zlib.crc32(('blendShape.' + b).encode()): 'blendShape.' + b for b in shape_names}
TR = {1: 'position', 2: 'rotation', 3: 'scale', 4: 'euler'}

env = UnityPy.load(bundle)
clips = {}
states = []
for o in env.objects:
    if o.type.name == 'AnimatorController':
        d = o.read_typetree()
        tos = dict(d['m_TOS'])
        states = sorted({v for v in tos.values() if '/' not in v and v})
    if o.type.name != 'AnimationClip':
        continue
    d = o.read_typetree()
    used = Counter()
    missing = set()
    shapes = set()
    bone_paths = set()
    for b in d['m_ClipBindingConstant']['genericBindings']:
        p = paths.get(b['path'])
        if p is None:
            missing.add(b['path'])
            continue
        if b['typeID'] == 4:
            used[TR.get(b['attribute'], b['attribute'])] += 1
            bone_paths.add(p)
        elif b['typeID'] == 137:
            shapes.add((p, attr_names.get(b['attribute'], f'#{b["attribute"]}')))
        else:
            used[f'type{b["typeID"]}'] += 1
    clips[d['m_Name']] = {'length': round(d['m_MuscleClip']['m_StopTime'] - d['m_MuscleClip']['m_StartTime'], 3),
                          'loop': d['m_MuscleClip']['m_LoopTime'],
                          'transform_curves': dict(used), 'bones': sorted(bone_paths),
                          'blendshapes': sorted(f'{p}:{a}' for p, a in shapes),
                          'unresolved_paths': len(missing)}

bones_all = sorted({b for c in clips.values() for b in c['bones']})
json.dump({'states': states, 'clips': clips, 'bones_animated': bones_all},
          open(out_path, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('clips', len(clips), 'bones animated', len(bones_all), 'unresolved', sum(c['unresolved_paths'] for c in clips.values()))
