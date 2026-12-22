import tempfile
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
import unittest
import r13_exchange as x

class ExchangeTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.root=Path(self.tmp.name)/"share"
        self.report=Path(self.tmp.name)/"report.md"
        self.report.write_text("checkpoint report",encoding="utf-8")
        self.patch=Path(self.tmp.name)/"delta.patch"
        self.patch.write_bytes(b"example binary payload")
        self.sha="a"*40
    def tearDown(self):
        self.tmp.cleanup()
    def publish(self):
        return x.publish(self.root,"gemini","plus","G13.0",self.sha,self.sha,self.report,[self.patch])
    def test_roundtrip(self):
        ident=self.publish()
        m=x.verify(self.root,ident)
        self.assertEqual([f["name"] for f in m["files"]],["report.md","delta.patch"])
        self.assertEqual(len(x.inbox(self.root,"plus")),1)
        self.assertEqual(x.inbox(self.root,"gemini"),[])
    def test_reply(self):
        ident=self.publish()
        answer=x.publish(self.root,"plus","gemini","review",self.sha,self.sha,self.report,reply_to=ident)
        self.assertEqual(x.verify(self.root,answer)["reply_to"],ident)
    def test_corruption(self):
        ident=self.publish()
        (self.root/"ready"/ident/"delta.patch").write_bytes(b"changed")
        with self.assertRaises(ValueError):
            x.verify(self.root,ident)
    def test_missing_source_is_not_visible(self):
        with self.assertRaises(ValueError):
            x.publish(self.root,"gemini","plus","G13.0",self.sha,self.sha,self.report,[Path("absent.zip")])
        self.assertEqual(x.inbox(self.root,"plus"),[])
    def test_concurrent_publish(self):
        with ThreadPoolExecutor(max_workers=4) as pool:
            ids=list(pool.map(lambda _: self.publish(),range(8)))
        self.assertEqual(len(set(ids)),8)
        self.assertEqual(len(x.inbox(self.root,"plus")),8)
        self.assertEqual(list((self.root/"staging").iterdir()),[])
    def test_bad_reply(self):
        ident=self.publish()
        with self.assertRaises(ValueError):
            x.publish(self.root,"business10","gemini","reply",self.sha,self.sha,self.report,reply_to=ident)
    def test_no_traversal(self):
        for name in ("../x","a/b","NUL.txt","a\\b"):
            with self.assertRaises(ValueError):
                x.safe_name(name)
    def test_no_duplicates(self):
        with self.assertRaises(ValueError):
            x.publish(self.root,"gemini","plus","G13.0",self.sha,self.sha,self.report,[self.report])
if __name__ == "__main__":
    unittest.main(verbosity=2)
