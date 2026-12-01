# -*- coding: utf-8 -*-
"""用户提供的 Ctrl 键帽图 → 9 尺寸 ICO（正方形画布，保留 alpha）。"""
import struct, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_bmp import read_png

BASE = os.path.dirname(os.path.abspath(__file__))
SRC = r"C:\Users\thoma\AppData\Local\PixPin\Temp\PixPin_2026-11-29_23-10-27.png"
DST = r"..\..\src\KeyDisplay.App\app.ico"
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

w, h, bpp, rows = read_png(SRC)

def sample(x, y):
    """双线性采样 RGBA，越界返回透明。"""
    if x < 0 or y < 0 or x >= w or y >= h:
        return (0, 0, 0, 0)
    x0, y0 = int(x), int(y)
    x1, y1 = min(w - 1, x0 + 1), min(h - 1, y0 + 1)
    fx, fy = x - x0, y - y0
    out = []
    for c in range(4):
        v = (rows[y0][x0*bpp+c]*(1-fx) + rows[y0][x1*bpp+c]*fx)*(1-fy) + \
            (rows[y1][x0*bpp+c]*(1-fx) + rows[y1][x1*bpp+c]*fx)*fy
        out.append(max(0, min(255, int(v + 0.5))))
    return tuple(out)

def render_square(s):
    """等比缩放源图，居中放入 s×s 正方形画布（透明）。"""
    scale = min(s / w, s / h) * 0.92  # 留 4% 边距
    dw, dh = max(1, int(w * scale)), max(1, int(h * scale))
    ox, oy = (s - dw) // 2, (s - dh) // 2
    canvas = [[(0, 0, 0, 0) for _ in range(s)] for _ in range(s)]
    for y in range(dh):
        sy = (y + 0.5) / dh * h - 0.5
        for x in range(dw):
            sx = (x + 0.5) / dw * w - 0.5
            canvas[oy + y][ox + x] = sample(sx, sy)
    return canvas

images = []
for s in SIZES:
    px = render_square(s)
    dib = bytearray(struct.pack('<IiiHHIIiiII', 40, s, s*2, 1, 32, 0, 0, 0, 0, 0, 0))
    mask_stride = ((s + 31) // 32) * 4
    mask = bytearray(mask_stride * s)
    for y in range(s - 1, -1, -1):  # DIB 自底向上
        for x in range(s):
            r, g, b, a = px[y][x]
            dib.extend((b, g, r, a))
            if a < 128:  # AND mask：1 = 透明
                mask[(s - 1 - y) * mask_stride + (x // 8)] |= 0x80 >> (x % 8)
    dib.extend(mask)
    images.append(bytes(dib))

header = bytearray(struct.pack('<HHH', 0, 1, len(images)))
offset = 6 + 16 * len(images)
for s, data in zip(SIZES, images):
    header.extend(struct.pack('<BBBBHHII', s % 256, s % 256, 0, 0, 1, 32, len(data), offset))
    offset += len(data)
out = os.path.join(BASE, DST)
with open(out, 'wb') as f:
    f.write(header)
    for data in images:
        f.write(data)
print(f'{out}: {len(images)} entries, {os.path.getsize(out)} bytes')
