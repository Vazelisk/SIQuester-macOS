#!/usr/bin/env python3
"""Builds SIQuester.app and packs it into .dmg and .zip files. Works on Windows, Linux and macOS, Apple tools are not required.

usage: python package.py [--runtime osx-arm64 osx-x64] [--output dist] [--publish-dir FOLDER]

Requirements: .NET 10 SDK, Python 3.10+, "pip install pycdlib".
On a Mac the simplest way is build.sh, which uses codesign and hdiutil.
"""
import argparse
import hashlib
import io
import pathlib
import plistlib
import re
import subprocess
import tempfile
import zipfile

import dmg
import macho

FOLDER = pathlib.Path(__file__).resolve().parent
ROOT = FOLDER.parent.parent
PROJECT = ROOT / 'src/SIQuester/SIQuester.Avalonia/SIQuester.Avalonia.csproj'

APP = 'SIQuester.app'
EXECUTABLE = 'MacOS/SIQuester'
RUNTIMES = {'osx-arm64': ('arm64', 'Apple-Silicon'), 'osx-x64': ('x86_64', 'Intel')}

FILE_MODE, EXECUTABLE_MODE, FOLDER_MODE, LINK_MODE = 0o100644, 0o100755, 0o040755, 0o120755

# Folders with these names also tell macOS to show its own panels in the corresponding language
LANGUAGES = ('ru', 'en')


def get_version():
    text = (ROOT / 'Directory.Build.props').read_text(encoding='utf-8-sig')
    return re.search(r'<SIQuesterAvaloniaVersion>(.+?)</SIQuesterAvaloniaVersion>', text).group(1)


def publish(runtime, folder):
    subprocess.run(
        [
            'dotnet', 'publish', str(PROJECT), '-c', 'Release', '-r', runtime, '--self-contained', 'true',
            '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=false', '-p:DebugType=none', '-p:DebugSymbols=false',
            '-o', str(folder), '-v', 'quiet', '--nologo'
        ],
        check=True)


def create_info_plist(version):
    info = plistlib.loads((FOLDER / 'Info.plist').read_bytes())
    info['CFBundleShortVersionString'] = info['CFBundleVersion'] = version
    return plistlib.dumps(info)


def create_bundle(published, architecture, version):
    """Returns contents of all files of the application by their paths relative to the Contents folder."""
    files = {}

    for path in sorted(item for item in published.rglob('*') if item.is_file()):
        name = path.relative_to(published).as_posix()
        content = path.read_bytes()

        # Only code is allowed in the MacOS folder. Everything else is located in Resources, the application looks for it there
        if macho.is_macho(content):
            files[f'MacOS/{name}'] = macho.thin(content, architecture)
        elif not name.endswith(('.pdb', '.xml')):  # Debug symbols and code documentation
            files[f'Resources/{name}'] = content

    if EXECUTABLE not in files or not any(name.endswith('.dylib') for name in files):
        raise SystemExit('Published files are incomplete')

    info_plist = files['Info.plist'] = create_info_plist(version)
    files['PkgInfo'] = b'APPL????'

    for name in ('AppIcon.icns', 'Document.icns'):
        files[f'Resources/{name}'] = (FOLDER / 'icons' / name).read_bytes()

    for language in LANGUAGES:
        name = f'{language}.lproj/InfoPlist.strings'
        files[f'Resources/{name}'] = (FOLDER / name).read_bytes()

    resources = macho.create_code_resources(files, EXECUTABLE)
    files['_CodeSignature/CodeResources'] = resources
    files[EXECUTABLE] = macho.sign(files[EXECUTABLE], plistlib.loads(info_plist)['CFBundleIdentifier'], info_plist, resources)
    return files


def get_mode(path):
    return EXECUTABLE_MODE if path.startswith('MacOS/') else FILE_MODE


def verify_bundle(files):
    """Checks signatures of all code and hashes of all other files."""
    info_plist, resources = files['Info.plist'], files['_CodeSignature/CodeResources']
    sealed = plistlib.loads(resources)['files2']
    problems = []

    for path, content in files.items():
        if path == EXECUTABLE:
            problems += [f'{path}: {problem}' for problem in macho.verify(content, info_plist, resources)]
        elif path.startswith('MacOS/'):
            problems += [f'{path}: {problem}' for problem in macho.verify(content)]
            if sealed[path]['cdhash'] != macho.get_cdhash(content):
                problems.append(f'{path}: wrong code hash')
        elif path not in ('Info.plist', 'PkgInfo', '_CodeSignature/CodeResources'):
            if sealed.get(path, {}).get('hash2') != hashlib.sha256(content).digest():
                problems.append(f'{path}: wrong hash')

    problems += [f'{path}: the file is missing' for path in sealed if path not in files]

    if problems:
        raise SystemExit('The application is damaged:\n' + '\n'.join(problems))


def write_zip(files, path):
    """Writes an archive with Unix permissions."""
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for name, content in sorted(files.items()):
            info = zipfile.ZipInfo(f'{APP}/Contents/{name}', (2026, 1, 1, 0, 0, 0))
            info.create_system = 3
            info.external_attr = get_mode(name) << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(info, content)


def create_volume(files):
    """Creates ISO 9660 volume with the application, a link to the Applications folder and an instruction."""
    import pycdlib

    iso = pycdlib.PyCdlib()
    iso.new(interchange_level=4, vol_ident='SIQuester', rock_ridge='1.09')

    folders = {'': ''}

    def add_folder(path):
        if path not in folders:
            parent, _, name = path.rpartition('/')
            add_folder(parent)
            folders[path] = f'{folders[parent]}/D{len(folders):04}'
            iso.add_directory(folders[path], rr_name=name, file_mode=FOLDER_MODE)
        return folders[path]

    def add_file(path, content, mode):
        parent, _, name = path.rpartition('/')
        add_file.count += 1
        iso.add_fp(io.BytesIO(content), len(content), f'{add_folder(parent)}/F{add_file.count:04}', rr_name=name, file_mode=mode)

    add_file.count = 0

    for name, content in sorted(files.items()):
        add_file(f'{APP}/Contents/{name}', content, get_mode(name))

    add_file('README.txt', (FOLDER / 'README.txt').read_text(encoding='utf-8').encode('utf-8-sig'), FILE_MODE)
    iso.add_symlink('/APPS', rr_symlink_name='Applications', rr_path='/Applications')

    result = io.BytesIO()
    iso.write_fp(result)
    iso.close()
    return result.getvalue()


def read_volume(volume):
    """Reads files of the volume with their permissions."""
    import pycdlib

    iso = pycdlib.PyCdlib()
    iso.open_fp(io.BytesIO(volume))
    result = {}

    def walk(iso_path, path):
        for child in iso.list_children(iso_path=iso_path):
            if child.is_dot() or child.is_dotdot():
                continue

            name = child.rock_ridge.name().decode('utf-8')
            child_path = f'{iso_path.rstrip("/")}/{child.file_identifier().decode()}'
            mode = child.rock_ridge.get_file_mode()

            if child.is_dir():
                walk(child_path, f'{path}{name}/')
            elif child.rock_ridge.is_symlink():
                result[path + name] = (mode, child.rock_ridge.symlink_path())
            else:
                content = io.BytesIO()
                iso.get_file_from_iso_fp(content, iso_path=child_path)
                result[path + name] = (mode, content.getvalue())

    walk('/', '')
    iso.close()
    return result


def verify_volume(volume, files):
    """Checks that the volume contains the same application."""
    actual = read_volume(volume)
    expected = {f'{APP}/Contents/{name}': (get_mode(name), content) for name, content in files.items()}

    for path, item in expected.items():
        if actual.pop(path, None) != item:
            raise SystemExit(f'Wrong file in the disk image: {path}')

    if actual.pop('Applications', (0, b''))[1] != b'/Applications' or list(actual) != ['README.txt']:
        raise SystemExit('Unexpected files in the disk image')


def build(runtime, output, published=None):
    architecture, title = RUNTIMES[runtime]
    version = get_version()

    with tempfile.TemporaryDirectory(prefix='siquester-') as temporary:
        folder = published or pathlib.Path(temporary)
        if published is None:
            publish(runtime, folder)
        files = create_bundle(folder, architecture, version)

    verify_bundle(files)
    output.mkdir(parents=True, exist_ok=True)

    archive = output / f'SIQuester-{version}-{title}.zip'
    write_zip(files, archive)

    image = output / f'SIQuester-{version}-{title}.dmg'
    dmg.write(create_volume(files), image)
    verify_volume(dmg.read(image), files)

    for path in (image, archive):
        print(f'{path.name}: {path.stat().st_size / 1024 / 1024:.1f} MB, SHA-256 {hashlib.sha256(path.read_bytes()).hexdigest()}')


def main():
    parser = argparse.ArgumentParser(description='Builds SIQuester for macOS')
    parser.add_argument('--runtime', nargs='+', choices=RUNTIMES, default=list(RUNTIMES))
    parser.add_argument('--output', type=pathlib.Path, default=ROOT / 'dist')
    parser.add_argument('--publish-dir', type=pathlib.Path, help='folder with already published files (only for a single runtime)')
    arguments = parser.parse_args()

    if arguments.publish_dir and len(arguments.runtime) > 1:
        parser.error('--publish-dir requires a single --runtime')

    for runtime in arguments.runtime:
        build(runtime, arguments.output, arguments.publish_dir)


if __name__ == '__main__':
    main()
