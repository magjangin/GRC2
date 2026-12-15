"""Convert the game's DXT5nm normal maps (X in alpha, Y in green, red = 255) that
AssetStudio exported as PNG into ordinary RGB normal maps (<name>_rgb.png).
Blender and most tools read the RGB form; blender_wire.py prefers it.

usage: python -I nrm_to_rgb.py <character model folder>
Every *nrm.png two levels down (e.g. Luxia/메뉴/lux_nrm.png) is converted.
"""
import glob
import os
import sys

import numpy as np
from PIL import Image

root = sys.argv[1]
for path in sorted(glob.glob(os.path.join(root, '*', '*', '*nrm.png'))):
    a = np.asarray(Image.open(path).convert('RGBA')).astype(np.float32) / 255
    x = a[..., 3] * 2 - 1
    y = a[..., 1] * 2 - 1
    z = np.sqrt(np.clip(1 - x * x - y * y, 0, 1))
    rgb = np.stack([(x + 1) / 2, (y + 1) / 2, (z + 1) / 2], -1)
    out = path[:-4] + '_rgb.png'
    Image.fromarray((rgb * 255 + 0.5).astype(np.uint8), 'RGB').save(out)
    print(out, 'mean z', round(float(z.mean()), 3))
