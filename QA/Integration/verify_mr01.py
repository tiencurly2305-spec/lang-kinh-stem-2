"""Verify the published MR-01 v2 source. Does not export images or require a checkout."""
import collections
import hashlib
import io
import json
import subprocess
from pathlib import PurePosixPath
from PIL import Image

REF = '84f4996c3721c473ed83000360be639db9b489a0'
ROOT = 'DESIGN-SYSTEM/MR01/v2'

def git(*args):
    return subprocess.check_output(['git', *args])

def require(value, name):
    if not value:
        raise ValueError(name)

def verify():
    tree = {}
    for entry in git('ls-tree','-r','-z',REF+':'+ROOT).decode().strip('\0').split('\0'):
        spec,name=entry.split('\t',1)
        mode,kind,oid=spec.split()
        require(mode=='100644' and kind=='blob','Unexpected entry '+name)
        tree[name]=oid
    def read(name):
        return git('cat-file','blob',tree[name])
    doc=json.loads(read('manifest.json'))
    sums=read('SHA256SUMS.txt').decode('utf-8-sig').splitlines()
    checksums={name:sha for sha,name in (line.split('  ',1) for line in sums)}
    require(doc['version']=='MR-01 V2' and len(doc['files'])==doc['count']==len(sums)==len(checksums)==63,'Count or version')
    require(set(tree)==set(checksums)|{'README.md','manifest.json','SHA256SUMS.txt'},'Tree differs from inventory')
    ids=set()
    hashes=set()
    groups=collections.Counter()
    size=0
    for row in doc['files']:
        name,key=row['path'],row['id']
        path=PurePosixPath(name)
        require(key and key not in ids and path.name.startswith(key+'_') and len(path.parts)==2,name)
        data=read(name)
        sha=hashlib.sha256(data).hexdigest()
        require(len(data)==row['bytes'] and tree[name]==row['git_blob_sha1'],name+' blob')
        require(sha==checksums[name]==row['sha256'] and sha not in hashes,name+' digest')
        with Image.open(io.BytesIO(data)) as image:
            require(image.format=='PNG' and image.size==(row['width'],row['height']),name+' format')
            require(image.size==((756,1344) if key=='P04' else (1344,756)),name+' orientation')
            image.verify()
        with Image.open(io.BytesIO(data)) as image:
            image.load()
        ids.add(key)
        hashes.add(sha)
        groups[path.parent.name]+=1
        size+=len(data)
    require(len(groups)==10 and 'P04' in ids,'Categories')
    return dict(ref=REF,files=len(hashes),ids=len(ids),bytes=size,groups=groups,portrait='P04',
                checks='SHA256SUMS, manifest, Git blob, dimensions, PNG verify and decode',
                unity_comparison='NOT TESTED')

if __name__=='__main__':
    print(json.dumps(verify(),indent=2))
