# -*- coding: utf-8 -*-
"""纯 stdlib：PNG → NSIS MUI2 所需 BMP（24-bit，指定尺寸，双线性缩放）。"""
import struct, zlib, os

BASE = os.path.dirname(os.path.abspath(__file__))

def read_png(path):
    f = open(path, 'rb').read()
    assert f[:8] == b'\x89PNG\r\n\x1a\n'
    pos, idat, info = 8, b'', {}
    while pos < len(f):
        n = struct.unpack('>I', f[pos:pos+4])[0]
        tag = f[pos+4:pos+8]
        data = f[pos+8:pos+8+n]
        if tag == b'IHDR':
            w, h, depth, color = struct.unpack('>IIBB', data[:10])
            info = dict(w=w, h=h, depth=depth, color=color)
        elif tag == b'IDAT':
            idat += data
        pos += 12 + n
    assert info['depth'] == 8 and info['color'] in (2, 6), f"unsupported {info}"
    bpp = 3 if info['color'] == 2 else 4
    raw = zlib.decompress(idat)
    stride = info['w'] * bpp
    rows, prev, p = [], bytearray(stride), 0
    for _ in range(info['h']):
        ft = raw[p]; p += 1
        line = bytearray(raw[p:p+stride]); p += stride
        for i in range(stride):
            a = line[i-bpp] if i >= bpp else 0
            b = prev[i]
            c = prev[i-bpp] if i >= bpp else 0
            if ft == 1: line[i] = (line[i] + a) & 255
            elif ft == 2: line[i] = (line[i] + b) & 255
            elif ft == 3: line[i] = (line[i] + ((a+b)//2)) & 255
            elif ft == 4:
                pp = a + b - c
                pa, pb, pc = abs(pp-a), abs(pp-b), abs(pp-c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 255
        rows.append(line); prev = line
    return info['w'], info['h'], bpp, rows

def resize(w, h, bpp, rows, tw, th):
    out = []
    for y in range(th):
        sy = (y + 0.5) * h / th - 0.5
        y0 = max(0, min(h-1, int(sy))); y1 = min(h-1, y0+1); fy = sy - y0
        line = bytearray()
        for x in range(tw):
            sx = (x + 0.5) * w / tw - 0.5
            x0 = max(0, min(w-1, int(sx))); x1 = min(w-1, x0+1); fx = sx - x0
            px = []
            for c in range(3):  # RGB only
                v = (rows[y0][x0*bpp+c]*(1-fx) + rows[y0][x1*bpp+c]*fx)*(1-fy) + \
                    (rows[y1][x0*bpp+c]*(1-fx) + rows[y1][x1*bpp+c]*fx)*fy
                px.append(max(0, min(255, int(v+0.5))))
            line.extend(px)  # RGB
        out.append(line)
    return out

def write_bmp(path, w, h, rows):
    stride = ((w * 3 + 3) // 4) * 4
    header = b'BM' + struct.pack('<IHHI', 54 + stride*h, 0, 0, 54)
    dib = struct.pack('<IiiHHIIiiII', 40, w, h, 1, 24, 0, stride*h, 2835, 2835, 0, 0)
    with open(path, 'wb') as f:
        f.write(header + dib)
        for row in reversed(rows):  # BMP 自底向上
            f.write(bytes(row) + b'\x00' * (stride - len(row)))

for src, dst, tw, th in [
    ('A_slim_horizontal_banner_for_a_2026-11-29T14-56-49.png', 'header.bmp', 150, 57),
    ('A_vertical_illustration_for_a__2026-11-29T14-57-15.png', 'welcome.bmp', 164, 314),
]:
    w, h, bpp, rows = read_png(os.path.join(BASE, src))
    out = resize(w, h, bpp, rows, tw, th)
    write_bmp(os.path.join(BASE, dst), tw, th, out)
    print(f'{dst}: {w}x{h} -> {tw}x{th}')
