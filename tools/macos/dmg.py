"""Creation and reading of compressed disk images (UDIF, *.dmg) without Apple tools.

The volume inside the image is ISO 9660 with Rock Ridge extensions: it keeps long names, executable permissions and symbolic links.
Images are not signed on purpose: macOS opens an unsigned image, but refuses a signed one which has not been notarized.
"""
import base64
import io
import plistlib
import struct
import uuid
import zlib

SECTOR = 512
CHUNK_SECTORS = 512
WHOLE_DEVICE = 0xFFFFFFFE

BLOCK_ZERO = 0x00000000
BLOCK_RAW = 0x00000001
BLOCK_IGNORED = 0x00000002
BLOCK_ZLIB = 0x80000005
BLOCK_END = 0xFFFFFFFF

CHECKSUM_CRC32 = 2


class DmgError(Exception):
    """The image is damaged."""


def _checksum(value):
    return struct.pack('>III', CHECKSUM_CRC32, 32, value) + bytes(124)


def write(volume, path):
    """Compresses a volume image to a file."""
    if len(volume) % SECTOR:
        volume += bytes(SECTOR - len(volume) % SECTOR)

    data = io.BytesIO()
    runs = []

    for start in range(0, len(volume), CHUNK_SECTORS * SECTOR):
        chunk = volume[start:start + CHUNK_SECTORS * SECTOR]
        packed = zlib.compress(chunk, 9)
        kind = BLOCK_ZLIB if len(packed) < len(chunk) else BLOCK_RAW
        content = packed if kind == BLOCK_ZLIB else chunk
        runs.append((kind, start // SECTOR, len(chunk) // SECTOR, data.tell(), len(content)))
        data.write(content)

    sector_count = len(volume) // SECTOR
    runs.append((BLOCK_END, sector_count, 0, data.tell(), 0))

    volume_crc = zlib.crc32(volume)
    table = (
        struct.pack('>4sIQQQII', b'mish', 1, 0, sector_count, 0, CHUNK_SECTORS + 8, WHOLE_DEVICE) + bytes(24)
        + _checksum(volume_crc)
        + struct.pack('>I', len(runs))
        + b''.join(struct.pack('>IIQQQQ', kind, 0, first, count, offset, size) for kind, first, count, offset, size in runs))

    name = 'whole disk (unknown partition : 0)'
    description = plistlib.dumps({
        'resource-fork': {'blkx': [{'Attributes': '0x0050', 'CFName': name, 'Data': table, 'ID': '0', 'Name': name}]}
    })

    content = data.getvalue()
    trailer = (
        struct.pack('>4sIII', b'koly', 4, 512, 1)
        + struct.pack('>QQQQQ', 0, 0, len(content), 0, 0)
        + struct.pack('>II', 1, 1) + uuid.uuid5(uuid.NAMESPACE_OID, f'{volume_crc:08x}').bytes
        + _checksum(zlib.crc32(content))
        + struct.pack('>QQ', len(content), len(description)) + bytes(120)
        + _checksum(zlib.crc32(struct.pack('>I', volume_crc)))
        + struct.pack('>IQ', 1, sector_count) + bytes(12))
    assert len(trailer) == 512

    with open(path, 'wb') as file:
        file.write(content + description + trailer)


def read(path):
    """Restores the volume from an image checking all checksums."""
    with open(path, 'rb') as file:
        image = file.read()

    trailer = image[-512:]
    signature, version, size, _ = struct.unpack('>4sIII', trailer[:16])
    if signature != b'koly' or version != 4 or size != 512:
        raise DmgError('not a disk image')

    data_offset, data_length = struct.unpack('>QQ', trailer[24:40])
    content = image[data_offset:data_offset + data_length]
    if struct.unpack('>I', trailer[88:92])[0] != zlib.crc32(content):
        raise DmgError('wrong checksum of the data')

    xml_offset, xml_length = struct.unpack('>QQ', trailer[216:232])
    tables = plistlib.loads(image[xml_offset:xml_offset + xml_length])['resource-fork']['blkx']
    volume = bytearray(struct.unpack('>Q', trailer[492:500])[0] * SECTOR)
    checksums = b''

    for item in tables:
        table = item['Data'] if isinstance(item['Data'], bytes) else base64.b64decode(item['Data'])
        first_sector, sector_count, data_start = struct.unpack('>QQQ', table[8:32])
        run_count = struct.unpack('>I', table[200:204])[0]

        for index in range(run_count):
            kind, _, first, count, offset, length = struct.unpack('>IIQQQQ', table[204 + 40 * index:244 + 40 * index])
            start = (first_sector + first) * SECTOR
            source = content[data_start + offset:data_start + offset + length]

            if kind == BLOCK_ZLIB:
                source = zlib.decompress(source)
            elif kind in (BLOCK_ZERO, BLOCK_IGNORED):
                source = bytes(count * SECTOR)
            elif kind == BLOCK_END:
                continue
            elif kind != BLOCK_RAW:
                raise DmgError(f'unknown block type {kind:#x}')

            if len(source) != count * SECTOR:
                raise DmgError('wrong block size')
            volume[start:start + len(source)] = source

        part = volume[first_sector * SECTOR:(first_sector + sector_count) * SECTOR]
        if struct.unpack('>I', table[72:76])[0] != zlib.crc32(part):
            raise DmgError('wrong checksum of the volume')
        checksums += table[72:76]

    if struct.unpack('>I', trailer[360:364])[0] != zlib.crc32(checksums):
        raise DmgError('wrong master checksum')

    return bytes(volume)
