"""Read a target commit without changing any branch. Execute reviewed code only."""
from pathlib import Path
import argparse, subprocess, tempfile, sys, json, hashlib, re, csv

ROOT = Path(__file__).resolve().parent
BASE = 'ca5cdba7120cd9276bbef2e1a719fec015a8417c'
ROLES = {'01':'business01/aura','10':'business10/interaction','08':'business08/cast',
         'grap':'grap/models','gemini':'gemini/mr01','qa':'qa/acceptance','plus':'codex/integration'}
DIRS = ('Assets/External/Gemini/UI_MR01/Data','Assets/External/Gemini/BiologyNIH3D/Data',
        'Assets/_Project/Hands/Models')

def git(repo,*args):
    return subprocess.check_output(['git','-C',str(repo),*args],text=True).strip()

def inventory(repo):
    for role,name in ROLES.items():
        sha=git(repo,'rev-parse','--verify','origin/'+name+'^{commit}')
        git(repo,'merge-base','--is-ancestor',BASE,sha)
        for path in ('ProjectSettings/ProjectVersion.txt','QA/Hands/MATRIX-28.csv',
                     'Tools/Gemini/test_adapter.py','Tools/Cast/go.mod'):
            git(repo,'cat-file','-e',sha+':'+path)
        print(role,name,sha,'OK ancestry and test inputs')

def offline(repo,sha,diagnostic):
    if not re.fullmatch('[a-f0-9]{40}',sha):raise SystemExit('Use a full SHA')
    git(repo,'cat-file','-e',sha+'^{commit}')
    print('DIAGNOSTIC ONLY' if diagnostic else 'STRICT OFFLINE',sha,flush=True)
    with tempfile.TemporaryDirectory(prefix='stem-check-') as tmp:
        dest=Path(tmp)/'source'
        subprocess.run(['git','clone','-q','--shared','--no-checkout',str(repo.resolve()),str(dest)],check=True)
        git(dest,'checkout','-q','--detach',sha)
        if git(dest,'rev-parse','HEAD')!=sha:raise SystemExit('Wrong checkout')
        if diagnostic:
            for path in DIRS:
                folder=dest/path
                if not folder.exists() and Path(str(folder)+'.meta').is_file():
                    folder.mkdir()
                    print('Temporary empty directory:',path,flush=True)
            p=dest/'Tools/Cast/windows/settings.json'
            if not p.exists():
                p.parent.mkdir(exist_ok=True)
                p.write_text('{"controlPort":8796,"wifiPort":8797,"extraViewers":3}\n')
                print('Temporary TestDesktop fixture:',p.name,flush=True)
        tests=ROOT/'TESTS'
        def run(*args,sub='.'):
            subprocess.run(args,cwd=dest/sub,check=True)
        run(sys.executable,'-B',str(tests/'check.py'))
        run('bash',str(tests/'hands.sh'))
        suites=['test_adapter','test_aura_router','test_gemma_cloud']
        if (dest/'Tools/Gemini/test_a14.py').is_file():suites.append('test_a14')
        run(sys.executable,'-B','-m','unittest',*suites,sub='Tools/Gemini')
        if (dest/'Tools/Gemini/tests/voice.sh').is_file():run('bash','Tools/Gemini/tests/voice.sh')
        if (dest/'QA/Camera/preview.sh').is_file():run('bash','QA/Camera/preview.sh')
        run('go','test','-count=1','-mod=readonly','-v','./...',sub='Tools/Cast')
        print('DIAGNOSTIC ONLY - not release evidence' if diagnostic else 'Offline suite complete; Unity/device evidence still required')

def validate_images(manifest):
    from PIL import Image
    base=manifest.resolve().parent
    with manifest.open(encoding='utf-8-sig',newline='') as f:
        rows=list(csv.DictReader(f))
    if len(rows)!=63:raise ValueError(f'Expected 63 rows, got {len(rows)}')
    ids,paths,hashes=set(),set(),set()
    for row in rows:
        key=row['id'].strip()
        relative=Path(row['path'])
        p=(base/relative).resolve()
        if not key or key in ids or p in paths or relative.is_absolute() or not p.is_relative_to(base):
            raise ValueError('Invalid ID/path '+key)
        sha=hashlib.sha256(p.read_bytes()).hexdigest()
        if sha!=row['sha256'].lower() or sha in hashes:raise ValueError('Digest mismatch or duplicate image '+key)
        with Image.open(p) as im:
            if im.format not in ('PNG','JPEG','WEBP'):raise ValueError('Image format '+key)
            im.load()
        ids.add(key);paths.add(p);hashes.add(sha)
    return len(ids)

def main():
    parser=argparse.ArgumentParser()
    sub=parser.add_subparsers(dest='action',required=True)
    sub.add_parser('inventory')
    o=sub.add_parser('offline')
    o.add_argument('--sha',required=True)
    o.add_argument('--diagnostic',action='store_true')
    m=sub.add_parser('mr01')
    m.add_argument('manifest',type=Path)
    args=parser.parse_args()
    if args.action=='inventory':inventory(Path.cwd())
    if args.action=='offline':offline(Path.cwd(),args.sha,args.diagnostic)
    if args.action=='mr01':print(validate_images(args.manifest),'images verified. Source and visual review still required.')

if __name__=='__main__':
    try:main()
    except (subprocess.CalledProcessError,ValueError,OSError,KeyError) as e:sys.exit(str(e))
