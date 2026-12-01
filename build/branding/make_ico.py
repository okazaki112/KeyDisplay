# -*- coding: utf-8 -*-
"""纯 stdlib：PNG → 多尺寸 ICO（BMP DIB 格式，与现有 app.ico 同结构）。"""
import struct, os
from make_bmp import read_png, resize

BASE = os.path.dirname(os.path.abspath(__file__))
SRC = "A_bold_Windows_app_icon__a_sin_2026-11-29T15-03-04.png"
DST = r"..\..\src\KeyDisplay.App\app.ico"
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

w, h, bpp, rows = read_png(os.path.join(BASE, SRC))
images = []
for s in SIZES:
    rgb = resize(w, h, bpp, rows, s, s)  # 每行 s*3 字节 RGB
    # BMP DIB（BITMAPINFOHEADER，高度翻倍含 AND mask），自底向上，BGRA
    dib = bytearray(struct.pack('<IiiHHIIiiII', 40, s, s*2, 1, 32, 0, 0, 0, 0, 0, 0))
    for row in reversed(rgb):
        for x in range(s):
            r, g, b = row[x*3], row[x*3+1], row[x*3+2]
            dib.extend((b, g, r, 255))
    mask_stride = ((s + 31) // 32) * 4
    dib.extend(b'\x00' * (mask_stride * s))  # 全 0 AND mask = 全不透明
    images.append(bytes(dib))

# ICO 头：6 字节 + 每入口 16 字节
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
