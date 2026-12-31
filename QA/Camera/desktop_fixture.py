"""Launch relay tests with pinned AURA inputs on Linux, not a portable Windows build."""
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[2]
os.chdir(root)
spec = runpy.run_path('Tools/Cast/windows/Build-Desktop.py')
with tempfile.TemporaryDirectory() as tmp:
    stage = Path(tmp)
    for rel, expected in spec['AURA'].items():
        dest = stage / rel
        dest.parent.mkdir(exist_ok=True, parents=True)
        if dest.name in ('desktop_host.py', 'DESKTOP-HOST.md'):
            dest.write_bytes(subprocess.check_output(['git', 'show', spec['AURA_REF']+':'+rel]))
        else:
            shutil.copyfile(root/rel, dest)
        if spec['blob'](dest) != expected:
            raise ValueError('AURA input differs: '+rel)
    print('PASS pinned AURA blobs',len(spec['AURA']),flush=True)
    d = stage/'Tools/Gemini'
    shutil.copyfile(stage/'AURA-Local/cards.json', d/'offline-cards.json')
    (d/'manifest.json').write_text(json.dumps(dict(source_sha=spec['AURA_SOURCE'], pr_sha=spec['AURA_REF'],
        api='0.2', control=1, files=spec['AURA'])),encoding='utf-8')
    # The bundled supervisor is Windows-only. On Linux use the upstream
    # two-process harness, without changing production platform guards.
    test = stage/'desktop_parallel.py'
    test.write_bytes(subprocess.check_output(['git','show',spec['AURA_REF']+':Tools/Gemini/tests/desktop_parallel.py']))
    subprocess.run(['go','build','-mod=readonly','-o',stage/'relay','./relay'],cwd=root/'Tools/Cast',check=True)
    subprocess.run([sys.executable,'-B',test,'--cast',stage/'relay','--worker',d/'desktop_host.py'],
                   check=True, timeout=140)
