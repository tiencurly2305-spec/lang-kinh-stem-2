import unittest,os,json
from unittest.mock import patch,MagicMock
from gemini_text import answer
class MockTests(unittest.TestCase):
 def test_matrix(self):
  with patch.dict(os.environ,dict(AURA_GEMINI='1',GEMINI_API_KEY='dummy',AURA_GEMINI_MODEL='gemini-test'),clear=True):
   for n,(k,ok,priv,status,part,reason,want,called) in enumerate([
    ('knowledge',True,True,200,{'text':'ok'},'STOP','ok',True),
    ('command',True,True,200,{},'STOP',None,False),
    ('vision',True,True,200,{},'STOP',None,False),
    ('knowledge',False,True,200,{},'STOP',None,False),
    ('knowledge',True,False,200,{},'STOP',None,False),
    ('knowledge',True,True,200,{'functionCall':{}},'STOP',None,True),
    ('knowledge',True,True,200,{'text':'cut'},'MAX_TOKENS',None,True)]+[('knowledge',True,True,s,{},'',None,True) for s in [403,429,503]]):
    with self.subTest(n=n):
     c=MagicMock();r=c.return_value.getresponse.return_value;r.status=status
     r.read.return_value=json.dumps({'candidates':[{'finishReason':reason,'content':{'parts':[part]}}]}).encode()
     self.assertEqual(answer('Quán tính là gì?',kind=k,consent=ok,privacy_ok=priv,connect=c),want)
     self.assertEqual(c.called,called)
