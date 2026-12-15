"""Give a model bundle's root Animator the motion controller the game only attaches
at run time, so AssetStudio's animator export finds the clips.

Roro's menu prefab ships with Animator.m_Controller = null; cMainMenuLoadModel sets
it after loading. AssetStudio then exports roro_Menu.fbx with 0 motions, and
`--fbx-animation all` / `--load-all` did not help. Patching a copy of the bundle did.

usage: python -I attach_controller.py <model bundle> <controller bundle> <root GameObject name> <out folder>
Writes an uncompressed copy of the model bundle plus a copy of the controller bundle
into <out folder>; point AssetStudioModCLI `-m animator` at that folder.
Never write into the game folder.
"""
import copy
import os
import shutil
import sys

import UnityPy

model, controller, root_name, out_dir = sys.argv[1:5]
os.makedirs(out_dir, exist_ok=True)

cenv = UnityPy.load(controller)
cfile = [f for f in cenv.file.files.values() if hasattr(f, 'objects')][0]
cab = [name for name, f in cenv.file.files.items() if f is cfile][0]
ctrl = [o for o in cenv.objects if o.type.name == 'AnimatorController']
if len(ctrl) != 1:
    sys.exit(f'expected one AnimatorController in {controller}, found {len(ctrl)}')
ctrl_id = ctrl[0].path_id

env = UnityPy.load(model)
sf = [f for f in env.file.files.values() if hasattr(f, 'externals')][0]
ext = copy.copy(sf.externals[0])
ext.path = f'archive:/{cab}/{cab}'
sf.externals.append(ext)
file_id = len(sf.externals)

patched = 0
for o in env.objects:
    if o.type.name != 'Animator':
        continue
    tt = o.read_typetree()
    go = o.assets_file.objects[tt['m_GameObject']['m_PathID']].read()
    if go.m_Name == root_name:
        tt['m_Controller'] = {'m_FileID': file_id, 'm_PathID': ctrl_id}
        o.save_typetree(tt)
        patched += 1
if patched != 1:
    sys.exit(f'expected one Animator on {root_name}, patched {patched}')

out_model = os.path.join(out_dir, os.path.basename(model))
with open(out_model, 'wb') as f:
    f.write(env.file.save(packer='none'))
shutil.copy(controller, os.path.join(out_dir, os.path.basename(controller)))

check = UnityPy.load(out_model)
for o in check.objects:
    if o.type.name == 'Animator':
        tt = o.read_typetree()
        if tt['m_Controller']['m_PathID'] == ctrl_id:
            print('ok', out_model, '->', cab, ctrl_id)
