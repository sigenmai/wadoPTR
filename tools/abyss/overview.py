"""高さの場（height.npy）から 1000×1000 の見下ろし図（陰影つき）を作る。python3 overview.py <height.npy> <out.png> [水位]"""
import sys
import numpy as np
from PIL import Image
H = np.load(sys.argv[1]); wl = float(sys.argv[3]) if len(sys.argv) > 3 else 26
gx, gz = np.gradient(H)
shade = np.clip(0.75 + (-gx * 0.6 - gz * 0.4) * 0.08, 0.25, 1.3)
t = np.clip((H - wl) / 180, 0, 1)
low = np.array([70, 90, 60]); mid = np.array([95, 125, 70]); high = np.array([150, 140, 120])
c = np.where(t[..., None] < 0.5, low + (mid - low) * (t[..., None] * 2), mid + (high - mid) * ((t[..., None] - 0.5) * 2))
c = c * shade[..., None]
c[H <= wl + 0.5] = [40, 85, 95]
Image.fromarray(np.clip(c, 0, 255).astype(np.uint8).transpose(1, 0, 2)).save(sys.argv[2])
