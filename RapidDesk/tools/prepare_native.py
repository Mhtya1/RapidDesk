"""Prepare app-local Microsoft redistributable DLLs, without installing them.

Developer prerequisites: 7-Zip, Windows 10 SDK UCRT redistributable directory,
and the signed VS 2019 x64 redistributable downloaded by Prepare-Native.ps1.
"""
import hashlib
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parent.parent
sevenzip = Path(sys.argv[1])
ucrt = Path(sys.argv[2])
sdk_license = Path(sys.argv[3])
archive = root / '.cache/vc_redist2019.x64.exe'
destination = root / '.cache/crt'
destination.mkdir(parents=True, exist_ok=True)
raw = archive.read_bytes()
offset = 0
cabinets = []
while True:
    offset = raw.find(b'MSCF', offset)
    if offset < 0:
        break
    size = struct.unpack_from('<I', raw, offset + 8)[0]
    if size > 36 and offset + size <= len(raw) and raw[offset + 4:offset + 8] == b'\0' * 4:
        cabinet = destination / ('part%d.cab' % len(cabinets))
        cabinet.write_bytes(raw[offset:offset + size])
        cabinets.append(cabinet)
    offset += 4
if len(cabinets) != 2:
    raise SystemExit('Unexpected redistributable archive layout; review this version before use.')


def extract(source, target):
    subprocess.run([str(sevenzip), 'x', str(source), '-o' + str(target), '-y'], check=True, stdout=subprocess.DEVNULL)


extract(cabinets[0], destination / 'license')
extract(cabinets[1], destination / 'payload')
manifest = ET.parse(destination / 'license/0')
payload = next(e.get('SourcePath') for e in manifest.iter() if e.get('FilePath', '').lower() == r'packages\vcruntimeminimum_amd64\cab1.cab')
extract(destination / 'payload' / payload, destination / 'x64')
runtime = root / 'runtime'
licenses = root / 'licenses'
licenses.mkdir(exist_ok=True)
records = []
for name in ('msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll'):
    dll = destination / 'x64' / name
    data = dll.read_bytes()
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    if struct.unpack_from('<H', data, pe + 4)[0] != 0x8664:
        raise SystemExit('Expected x64 DLL: ' + name)
    shutil.copy2(dll, runtime / name)
    records.append({'file': name, 'source': 'Microsoft VS 2019 signed redistributable', 'sha256': hashlib.sha256(data).hexdigest()})
for dll in sorted(ucrt.glob('*.dll')):
    shutil.copy2(dll, runtime / dll.name)
    records.append({'file': dll.name, 'source': str(ucrt), 'sha256': hashlib.sha256(dll.read_bytes()).hexdigest()})
shutil.copy2(destination / 'license/u4', licenses / 'VC2019-license.rtf')
shutil.copy2(sdk_license, licenses / 'Windows-SDK-license.rtf')
(runtime / 'native-manifest.json').write_text(json.dumps({'redistributable_sha256': hashlib.sha256(raw).hexdigest(), 'files': records}, indent=2), encoding='utf-8')
print('App-local native runtime prepared. No system installation or registry changes.')
