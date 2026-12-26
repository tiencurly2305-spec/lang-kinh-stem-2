"""Offline checks for the tracked Unity project. Never print matching credential data."""
from pathlib import Path as P
import hashlib,json,re,subprocess,sys

def read(p):
    return json.loads(P(p).read_bytes())

def digest(p):
    return hashlib.sha256(P(p).read_bytes()).hexdigest()

def audit():
    errors=[]
    ids={}
    assemblies=set()
    files=subprocess.check_output(['git','ls-files','-z']).decode().strip('\0').split('\0')
    secret=rb'(?i)(?:-----BEGIN [A-Z ]*PRIVATE KEY-----|gh[pousr]_[a-z0-9]{30,}|github_pat_[a-z0-9_]{30,}|AIza[\w-]{35}|sk-[\w-]{24,}|(?:api[_-]?key|password|access_token)\s*[:=]\s*["\x27][^"\x27\n]{10,}["\x27])'
    for name in files:
        p=P(name)
        if p.is_symlink() or not p.is_file():
            errors.append('Not a regular file '+name)
            continue
        if p.name.startswith('.env') or p.suffix.lower() in ('.key','.pem','.jks','.keystore','.apk','.aab','.pfx','.p12') or re.search(secret,p.read_bytes()):
            errors.append('Review sensitive file '+name)
        if p.parts[0]!='Assets' or p.name.startswith('.'): continue
        if p.suffix=='.meta':
            match=re.search(rb'(?m)^guid: ([a-f0-9]{32})\r?$',p.read_bytes())
            if not match or match[1] in ids: errors.append('GUID invalid/duplicate '+name)
            else: ids[match[1]]=name[:-5]
            if not p.with_suffix('').exists():errors.append('Orphan '+name)
            continue
        for entry in [p,*p.parents]:
            if entry==P('Assets'): break
            if entry.as_posix()+'.meta' not in files:errors.append('Missing meta '+str(entry))
        if p.suffix=='.asmdef':
            assembly=read(p)['name']
            if assembly in assemblies: errors.append('Duplicate assembly '+name)
            assemblies.add(assembly)
        if p.suffix in ('.unity','.prefab','.asset'):
            count=p.read_bytes().count(b'm_Script: {fileID: 0}')
            if count:
                print('REVIEW',count,'null scripts',name)
                if name!='Assets/Settings/DefaultVolumeProfile.asset' or digest(p)!=LEGACY: errors.append('Missing script '+name)
    scenes=re.findall(rb'enabled: 1\s+path: ([^\r\n]+)\s+guid: ([a-f0-9]{32})',P('ProjectSettings/EditorBuildSettings.asset').read_bytes())
    if len(scenes)!=12 or scenes[0][0]!=b'Assets/_Project/Scenes/Core.unity':errors.append('Scene order/count')
    for path,guid in scenes:
        if ids.get(guid)!=path.decode(): errors.append('Scene GUID '+path.decode())
    deps=read('Packages/manifest.json')['dependencies']
    lock=read('Packages/packages-lock.json')['dependencies']
    for k,v in deps.items():
        if k not in lock or (re.fullmatch(r'\d+\.\d+\.\d+',v) and lock[k]['version']!=v):errors.append('Dependency '+k)
    models={p.as_posix():digest(p) for p in P('Assets').rglob('*') if p.suffix.lower() in ('.fbx','.obj','.glb','.gltf','.blend')}
    if models!=read(P(__file__).resolve().parents[1]/'DESIGN-SYSTEM/models.json'): errors.append('Model inventory changed. Review sources, licenses and hashes.')
    manifest=read('Assets/External/Gemini/ChemistryMR/Data/cc0-downloaded-models-manifest.json')
    for a in manifest['assets']:
        if not a['license'] or not a['sourceUrl'] or models.get(a['relativePath'])!=a['sha256']:errors.append('Model '+a['assetId'])
    print(len(ids),'GUIDs,',len(assemblies),'assemblies,',len(scenes),'scenes,',len(deps),'direct packages,',len(models),'models')
    if errors:sys.exit('\n'.join(sorted(set(errors))))
    print('Static baseline OK. Volume profile still requires Editor review.')

LEGACY='463776c51ae49d4fef980e8fd268081b2f505610d79315003faae1acff8f4115'
if __name__=='__main__':audit()
