"""Generate the Shortpad SVG marks and multi-resolution Windows icon (stdlib only)."""
from pathlib import Path
import struct
import zlib

ROOT = Path(__file__).resolve().parents[1]
BLUE = (50, 108, 243)
WHITE = (245, 247, 255)
LIGHT = (185, 209, 255)
PAUSED = {BLUE: (77, 77, 77), WHITE: (195, 195, 195), LIGHT: (139, 139, 139)}
KEYS = [(24, 24, WHITE), (70, 24, LIGHT), (24, 70, WHITE), (70, 70, WHITE)]


def rounded_rect(x, y, left, top, width, height, radius):
    if not (left <= x < left + width and top <= y < top + height):
        return False
    cx = min(max(x, left + radius), left + width - radius)
    cy = min(max(y, top + radius), top + height - radius)
    return (x - cx) ** 2 + (y - cy) ** 2 <= radius ** 2


def pixel(x, y):
    if not rounded_rect(x, y, 0, 0, 128, 128, 28):
        return None
    for left, top, color in KEYS:
        if rounded_rect(x, y, left, top, 34, 34, 8):
            return color
    return BLUE


def chunk(kind, data):
    return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data) & 0xffffffff)


def png(size, palette=None):
    rows = bytearray()
    for y in range(size):
        rows.append(0)
        for x in range(size):
            samples = [pixel((x + dx) * 128 / size, (y + dy) * 128 / size)
                       for dy in (0.25, 0.75) for dx in (0.25, 0.75)]
            visible = [palette.get(c, c) if palette else c for c in samples if c is not None]
            if visible:
                rows.extend(round(sum(c[i] for c in visible) / len(visible)) for i in range(3))
                rows.append(round(255 * len(visible) / 4))
            else:
                rows.extend((0, 0, 0, 0))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', size, size, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(bytes(rows), 9)) + chunk(b'IEND', b''))


def main():
    svg = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128" width="128" height="128">\n'
           '  <rect width="128" height="128" rx="28" fill="#326CF3"/>\n')
    for x, y, color in KEYS:
        fill = '#%02X%02X%02X' % color
        svg += f'  <rect x="{x}" y="{y}" width="34" height="34" rx="8" fill="{fill}"/>\n'
    svg += '</svg>\n'
    for path in (ROOT / 'Shortpad/icon-source.svg', ROOT / 'website/assets/mark.svg'):
        path.write_bytes(svg.encode('utf-8'))
    sizes = (16, 24, 32, 48, 64, 128, 256)
    images = [png(size) for size in sizes]
    offset = 6 + 16 * len(sizes)
    entries = bytearray()
    for size, image in zip(sizes, images):
        entries.extend(struct.pack('<BBBBHHII', size % 256, size % 256, 0, 0, 1, 32, len(image), offset))
        offset += len(image)
    (ROOT / 'Shortpad/icon.ico').write_bytes(struct.pack('<HHH', 0, 1, len(sizes)) + entries + b''.join(images))
    states = ROOT / 'Shortpad/Resources/Images/States'
    (states / 'app_enabled.png').write_bytes(images[-2])
    (states / 'app_disabled.png').write_bytes(png(128, PAUSED))
    (ROOT / 'logo-preview.png').write_bytes(images[-1])


if __name__ == '__main__':
    main()
