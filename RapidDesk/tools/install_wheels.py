"""Extract predownloaded wheels into the external embedded Python directory.

This is dependency preparation for the trial, not an executable packager.
"""
import hashlib
import json
from pathlib import Path
import sys
import zipfile

root = Path(__file__).resolve().parent.parent
runtime = root / 'runtime'
packages = runtime / 'Lib' / 'site-packages'
requirements = [line.strip().lower().replace('-', '_').split('==') for line in (root / 'requirements-win7.txt').read_text().splitlines() if line.strip() and not line.startswith('#')]
wheels = list((root / '.cache/wheels-win7').glob('*.whl'))
for name, version in requirements:
    if not any(w.name.lower().startswith(name + '-' + version + '-') for w in wheels):
        raise SystemExit('Missing wheel: %s==%s. Download all requirements first.' % (name, version))
packages.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(root / '.cache/python-3.8.10-embed-amd64.zip') as archive:
    archive.extractall(runtime)
(runtime / 'python38._pth').write_text('python38.zip\n.\nLib/site-packages\nimport site\n', encoding='utf-8')
records = []
for wheel in sorted((root / '.cache/wheels-win7').glob('*.whl')):
    with zipfile.ZipFile(wheel) as archive:
        for member in archive.infolist():
            # .data/purelib and .data/platlib are wheel installation roots.
            parts = Path(member.filename).parts
            if member.is_dir():
                continue
            if parts[0].endswith('.data'):
                if len(parts) < 3 or parts[1] not in ('purelib', 'platlib'):
                    continue
                target = packages.joinpath(*parts[2:])
            else:
                target = packages / member.filename
            if packages.resolve() not in target.resolve().parents:
                raise ValueError('Unsafe wheel path')
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(archive.read(member))
    records.append({'file': wheel.name, 'sha256': hashlib.sha256(wheel.read_bytes()).hexdigest()})
(runtime / 'dependency-manifest.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
print('External runtime prepared:', runtime)
