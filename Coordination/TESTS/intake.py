"""Inspect a checkpoint already fetched into the source repo. Never checkout or import."""
import json,re,sys,subprocess
from pathlib import Path

ROLES=('01','10','08','grap','gemini','plus','qa')
def validate(m):
    if type(m['issue'])!=int or m['issue']<1 or m['api']!='0.2' or m['priority'] not in ('P0','P1','P2'):
        raise ValueError('Issue, priority or API')
    if m['owner'] not in ROLES or m['recipient'] not in ROLES or m['recipient']==m['owner']:
        raise ValueError('Need different owner and recipient')
    if m['state'] not in ('BLOCKED','NEEDS-INTEGRATION','READY-FOR-REVIEW','DEVICE-TEST-PENDING'):
        raise ValueError('State')
    for k in ('base','head'):
        if not re.fullmatch('[0-9a-f]{40}',m[k]):raise ValueError(k)
    for k in ('module','acceptance','dependencies_licenses','tests','not_run','rollback','evidence'):
        if not isinstance(m[k],str) or not m[k].strip():raise ValueError(k)

def inspect(m):
    validate(m)
    base,head=m['base'],m['head']
    subprocess.run(['git','merge-base','--is-ancestor',base,head],check=True)
    changes=subprocess.check_output(['git','diff','--no-renames','--name-only','-z',base,head]).decode().split('\0')[:-1]
    if not changes:sys.exit('Empty diff')
    for path in changes:
        if path.startswith(('Assets/','ProjectSettings/','Packages/','.github/','Coordination/','API-CONTRACTS/','TESTS/')):
            print('PLUS + QA REVIEW',repr(path))
        else:print('OWNER + QA REVIEW',repr(path))
    subprocess.run(['git','-c','core.whitespace=cr-at-eol','diff','--check',base,head],check=True)
    print('Inventory only, no import.',m['state'])
    if m['state']=='BLOCKED':sys.exit(1)

if __name__=='__main__':inspect(json.loads(Path(sys.argv[1]).read_bytes()))
