"""Creates AppIcon.icns and Document.icns from 1024x1024 pictures. Requires Pillow."""
import io
import pathlib
import struct

from PIL import Image

# Icon type -> size in pixels. Finder uses "retina" variants for small sizes
TYPES = {b'ic11': 32, b'ic12': 64, b'ic07': 128, b'ic13': 256, b'ic08': 256, b'ic14': 512, b'ic09': 512, b'ic10': 1024}

folder = pathlib.Path(__file__).parent

for name in ('AppIcon', 'Document'):
    source = Image.open(folder / f'{name}.png').convert('RGBA')
    pictures = {}

    for size in set(TYPES.values()):
        buffer = io.BytesIO()
        source.resize((size, size), Image.LANCZOS).save(buffer, 'PNG', optimize=True)
        pictures[size] = buffer.getvalue()

    parts = b''.join(kind + struct.pack('>I', len(pictures[size]) + 8) + pictures[size] for kind, size in TYPES.items())
    (folder / f'{name}.icns').write_bytes(b'icns' + struct.pack('>I', len(parts) + 8) + parts)
    print(f'{name}.icns: {len(parts) // 1024} KB')
