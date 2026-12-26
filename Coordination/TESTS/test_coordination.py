import tempfile,sys,unittest,csv,hashlib
from pathlib import Path
from independent import verify_binding,REPO
from intake import validate
from review import blockers
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from stem import validate_images

class Coordination(unittest.TestCase):
    def setUp(self):
        self.pr=dict(number=1,head=dict(sha='a'*40),base=dict(sha='b'*40,ref='develop'),
                     user=dict(login='shared'),draft=False,state='open',mergeable=True,labels=[])
        self.doc=dict(repo=REPO,pr=1,head='a'*40,base='b'*40,api='0.2',reviewer='observer',
                      author='creator',decision='BLOCKED',scope='sample',tests='none',not_run='all',findings='pending')

    def test_stale(self):
        for k in ('base','head'):
            with self.assertRaises(ValueError):verify_binding(dict(self.doc,**{k:'c'*40}),self.pr,'observer')
    def test_shared_or_self(self):
        for signer in ('shared','creator'):
            with self.assertRaises(ValueError):verify_binding(dict(self.doc,reviewer=signer),self.pr,signer)
    def test_no_implicit_approval(self):
        self.assertEqual(len(list(blockers(self.pr,[],[]))),3)
        verify_binding(self.doc,self.pr,'observer')
        with self.assertRaises(ValueError):verify_binding(dict(self.doc,decision='APPROVED'),self.pr,'observer')
    def test_handoff(self):
        m=dict(issue=1,owner='01',recipient='qa',priority='P0',api='0.2',module='A',head='a'*40,
               base='b'*40,acceptance='check',tests='none',not_run='all',rollback='revert',
               dependencies_licenses='none',evidence='issue',state='BLOCKED')
        validate(m)
        for field in ('recipient','head','api','acceptance','evidence'):
            with self.assertRaises(ValueError):validate(dict(m,**{field:''}))
    def test_manifest(self):
        from PIL import Image
        with tempfile.TemporaryDirectory() as d:
            m=Path(d)/'manifest.csv'
            rows=[]
            for i in range(63):
                p=m.with_name(f'{i}.png')
                Image.new('RGB',(2,2),(i,0,0)).save(p)
                rows.append([str(i),p.name,hashlib.sha256(p.read_bytes()).hexdigest()])
            def write(data):
                with m.open('w',newline='') as f:csv.writer(f).writerows([['id','path','sha256'],*data])
            write(rows);validate_images(m)
            for bad in (rows[:-1],rows[:-1]+[rows[0]],rows[:-1]+[['62','62.png','f'*64]],
                        rows[:-1]+[['62','../62.png','a'*64]]):
                write(bad)
                with self.assertRaises(ValueError):validate_images(m)

if __name__=='__main__':unittest.main()
