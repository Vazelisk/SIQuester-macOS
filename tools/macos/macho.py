"""Ad-hoc code signing of Mach-O executables and application bundles without Apple tools.

macOS starts an application downloaded from the internet only when its signature is consistent: the executable must be bound to
Info.plist and to the list of hashes of all other files (Contents/_CodeSignature/CodeResources). Otherwise, the system reports that
the application "is damaged". On a Mac the same result is given by "codesign --force --deep --sign - SIQuester.app".

Only thin 64-bit files are signed. Structures are described in Apple open source: Security/OSX/libsecurity_codesigning/lib/codedirectory.h.
"""
import hashlib
import plistlib
import re
import struct

MH_MAGIC_64 = 0xFEEDFACF
FAT_MAGIC = 0xCAFEBABE
MH_EXECUTE = 2

LC_SEGMENT_64 = 0x19
LC_CODE_SIGNATURE = 0x1D

CSMAGIC_REQUIREMENTS = 0xFADE0C01
CSMAGIC_CODE_DIRECTORY = 0xFADE0C02
CSMAGIC_SUPER_BLOB = 0xFADE0CC0
CSMAGIC_BLOB_WRAPPER = 0xFADE0B01

SLOT_CODE_DIRECTORY = 0
SLOT_REQUIREMENTS = 2
SLOT_CMS = 0x10000

CS_ADHOC = 0x2
CS_EXECSEG_MAIN_BINARY = 0x1
HASH_SHA256 = 2
HASH_SIZE = 32

# Hash types of code directories, the best one is the first: SHA-384, SHA-256, truncated SHA-256, SHA-1
HASHES = {4: hashlib.sha384, HASH_SHA256: hashlib.sha256, 3: hashlib.sha256, 1: hashlib.sha1}
ALTERNATE_CODE_DIRECTORIES = range(0x1000, 0x1005)
PAGE_SHIFT = 12
CODE_DIRECTORY_VERSION = 0x20400
CODE_DIRECTORY_SIZE = 88

CPU_TYPES = {'arm64': 0x0100000C, 'x86_64': 0x01000007}


class MachOError(Exception):
    """The file has an unexpected structure."""


def is_macho(data):
    return len(data) >= 4 and (struct.unpack('<I', data[:4])[0] == MH_MAGIC_64 or struct.unpack('>I', data[:4])[0] == FAT_MAGIC)


def thin(data, architecture):
    """Extracts one architecture from a universal file. The signature of each architecture is stored inside its own part."""
    if struct.unpack('>I', data[:4])[0] != FAT_MAGIC:
        if struct.unpack('<I', data[4:8])[0] != CPU_TYPES[architecture]:
            raise MachOError(f'the file is not built for {architecture}')
        return data

    for index in range(struct.unpack('>I', data[4:8])[0]):
        cpu, _, offset, size, _ = struct.unpack('>5I', data[8 + 20 * index:28 + 20 * index])
        if cpu == CPU_TYPES[architecture]:
            return data[offset:offset + size]

    raise MachOError(f'the file does not contain {architecture}')


def _commands(data):
    magic, _, _, _, count, _, _, _ = struct.unpack('<8I', data[:32])
    if magic != MH_MAGIC_64:
        raise MachOError('not a thin 64-bit Mach-O file')

    position = 32
    for _ in range(count):
        command, size = struct.unpack('<II', data[position:position + 8])
        yield command, position, size
        position += size


def _layout(data):
    """Returns positions of the __LINKEDIT and signature commands and the file range of the __TEXT segment."""
    linkedit = signature = text = None

    for command, position, _ in _commands(data):
        if command == LC_SEGMENT_64:
            name = data[position + 8:position + 24].rstrip(b'\0')
            if name == b'__LINKEDIT':
                linkedit = position
            elif name == b'__TEXT':
                text = struct.unpack('<QQ', data[position + 40:position + 56])
        elif command == LC_CODE_SIGNATURE:
            signature = position

    if linkedit is None or signature is None or text is None:
        raise MachOError('the file has no place for a signature')

    return linkedit, signature, text


def _align(value, alignment):
    return (value + alignment - 1) // alignment * alignment


def _hash(data):
    return hashlib.sha256(data).digest()


def sign(data, identifier, info_plist=None, code_resources=None):
    """Replaces the signature of a file. Info.plist and CodeResources are given for the main executable of a bundle."""
    linkedit, signature, text = _layout(data)
    code_limit = struct.unpack('<I', data[signature + 8:signature + 12])[0]

    if code_limit % 16 != 0 or code_limit > len(data):
        raise MachOError('unexpected signature position')

    result = bytearray(data[:code_limit])
    requirements = struct.pack('>III', CSMAGIC_REQUIREMENTS, 12, 0)
    cms = struct.pack('>II', CSMAGIC_BLOB_WRAPPER, 8)

    # Special slots are written in the reverse order: CodeResources (3), requirements (2), Info.plist (1)
    special = [_hash(requirements), _hash(info_plist) if info_plist else bytes(HASH_SIZE)]
    if code_resources:
        special.insert(0, _hash(code_resources))

    name = identifier.encode() + b'\0'
    page_size = 1 << PAGE_SHIFT
    page_count = (code_limit + page_size - 1) // page_size
    hash_offset = CODE_DIRECTORY_SIZE + len(name) + len(special) * HASH_SIZE
    directory_size = hash_offset + page_count * HASH_SIZE

    blobs = 12 + 3 * 8
    super_blob_size = blobs + directory_size + len(requirements) + len(cms)
    signature_size = _align(super_blob_size, 16)

    # The header is covered by the signature, so it must be updated before hashes are calculated
    struct.pack_into('<II', result, signature + 8, code_limit, signature_size)
    linkedit_offset = struct.unpack('<Q', result[linkedit + 40:linkedit + 48])[0]
    linkedit_size = code_limit + signature_size - linkedit_offset
    struct.pack_into('<Q', result, linkedit + 32, _align(linkedit_size, 0x4000))
    struct.pack_into('<Q', result, linkedit + 48, linkedit_size)

    is_main = struct.unpack('<I', result[12:16])[0] == MH_EXECUTE

    directory = struct.pack(
        '>9I4BIIIIQQQQ',
        CSMAGIC_CODE_DIRECTORY, directory_size, CODE_DIRECTORY_VERSION, CS_ADHOC, hash_offset, CODE_DIRECTORY_SIZE,
        len(special), page_count, code_limit,
        HASH_SIZE, HASH_SHA256, 0, PAGE_SHIFT,
        0, 0, 0, 0, 0,
        text[0], text[1], CS_EXECSEG_MAIN_BINARY if is_main else 0)

    view = memoryview(bytes(result))
    pages = b''.join(_hash(view[start:min(start + page_size, code_limit)]) for start in range(0, code_limit, page_size))
    directory += name + b''.join(special) + pages
    assert len(directory) == directory_size

    offsets = (blobs, blobs + directory_size, blobs + directory_size + len(requirements))
    super_blob = struct.pack(
        '>9I',
        CSMAGIC_SUPER_BLOB, super_blob_size, 3,
        SLOT_CODE_DIRECTORY, offsets[0], SLOT_REQUIREMENTS, offsets[1], SLOT_CMS, offsets[2])

    result += (super_blob + directory + requirements + cms).ljust(signature_size, b'\0')
    return bytes(result)


def get_code_directory(data):
    """Returns the code directory of a thin file. If there are several ones, macOS uses the directory with the best hash."""
    _, signature, _ = _layout(data)
    offset, size = struct.unpack('<II', data[signature + 8:signature + 16])
    blob = data[offset:offset + size]
    magic, _, count = struct.unpack('>III', blob[:12])

    if magic != CSMAGIC_SUPER_BLOB:
        raise MachOError('the signature is damaged')

    directories = []

    for index in range(count):
        slot, position = struct.unpack('>II', blob[12 + 8 * index:20 + 8 * index])
        if slot == SLOT_CODE_DIRECTORY or slot in ALTERNATE_CODE_DIRECTORIES:
            directories.append(blob[position:position + struct.unpack('>I', blob[position + 4:position + 8])[0]])

    if not directories:
        raise MachOError('the signature has no code directory')

    return min(directories, key=lambda directory: list(HASHES).index(directory[37]))


def get_cdhash(data):
    """Returns the identifier of signed code: a shortened hash of its code directory."""
    directory = get_code_directory(data)
    return HASHES[directory[37]](directory).digest()[:20]


def verify(data, info_plist=None, code_resources=None):
    """Checks page hashes and, for the main executable, hashes of Info.plist and CodeResources. Returns the list of problems."""
    directory = get_code_directory(data)
    hash_offset = struct.unpack('>I', directory[16:20])[0]
    special_count, page_count, code_limit = struct.unpack('>III', directory[24:36])
    hash_size, page_size = directory[36], 1 << directory[39]
    algorithm = HASHES[directory[37]]
    problems = []

    def stored(slot):
        return directory[hash_offset + slot * hash_size:hash_offset + (slot + 1) * hash_size]

    for page in range(page_count):
        if algorithm(data[page * page_size:min((page + 1) * page_size, code_limit)]).digest()[:hash_size] != stored(page):
            problems.append(f'page {page} has been changed')

    for slot, name, content in ((1, 'Info.plist', info_plist), (3, 'CodeResources', code_resources)):
        if content is not None and (slot > special_count or stored(-slot) != algorithm(content).digest()[:hash_size]):
            problems.append(f'{name} does not correspond to the signature')

    linkedit, signature, _ = _layout(data)
    offset, size = struct.unpack('<II', data[signature + 8:signature + 16])
    file_offset, file_size = struct.unpack('<QQ', data[linkedit + 40:linkedit + 56])

    if offset + size != len(data) or file_offset + file_size != len(data) or code_limit != offset:
        problems.append('the signature is not located at the end of the file')

    return problems


# Default rules of codesign: they say which files of a bundle are sealed
RULES = {
    '^Resources/': True,
    r'^Resources/.*\.lproj/': {'optional': True, 'weight': 1000.0},
    r'^Resources/.*\.lproj/locversion.plist$': {'omit': True, 'weight': 1100.0},
    r'^Resources/Base\.lproj/': {'weight': 1010.0},
    '^version.plist$': True,
}

RULES2 = {
    r'.*\.dSYM($|/)': {'weight': 11.0},
    r'^(.*/)?\.DS_Store$': {'omit': True, 'weight': 2000.0},
    '^(Frameworks|SharedFrameworks|PlugIns|Plug-ins|XPCServices|Helpers|MacOS|Library/(Automator|Spotlight|LoginItems))/':
        {'nested': True, 'weight': 10.0},
    '^.*': True,
    r'^Info\.plist$': {'omit': True, 'weight': 20.0},
    '^PkgInfo$': {'omit': True, 'weight': 20.0},
    '^Resources/': {'weight': 20.0},
    r'^Resources/.*\.lproj/': {'optional': True, 'weight': 1000.0},
    r'^Resources/.*\.lproj/locversion.plist$': {'omit': True, 'weight': 1100.0},
    r'^Resources/Base\.lproj/': {'weight': 1010.0},
    '^[^/]+$': {'nested': True, 'weight': 10.0},
    r'^embedded\.provisionprofile$': {'weight': 20.0},
    r'^version\.plist$': {'weight': 20.0},
}


def _find_rule(rules, path):
    """Returns the matching rule with the greatest weight."""
    best, best_weight = None, -1.0

    for pattern, rule in rules.items():
        rule = {} if rule is True else rule
        weight = rule.get('weight', 1.0)
        if weight > best_weight and re.search(pattern, path):
            best, best_weight = rule, weight

    return best


def create_code_resources(files, executable):
    """Creates CodeResources for files of a bundle.

    files: contents by paths relative to the Contents folder; executable: path of the main executable (it keeps the signature itself).
    """
    legacy, current = {}, {}

    for path, content in files.items():
        if path == executable or path.startswith('_CodeSignature/'):
            continue

        rule = _find_rule(RULES, path)
        if rule is not None and not rule.get('omit'):
            digest = hashlib.sha1(content).digest()
            legacy[path] = {'hash': digest, 'optional': True} if rule.get('optional') else digest

        rule = _find_rule(RULES2, path)
        if rule is None or rule.get('omit'):
            continue

        if rule.get('nested'):
            if not is_macho(content):
                raise MachOError(f'{path}: only code can be located here')
            cdhash = get_cdhash(content)
            current[path] = {'cdhash': cdhash, 'requirement': f'cdhash H"{cdhash.hex()}"'}
        else:
            current[path] = {'hash2': _hash(content)}
            if rule.get('optional'):
                current[path]['optional'] = True

    return plistlib.dumps({'files': legacy, 'files2': current, 'rules': RULES, 'rules2': RULES2})
