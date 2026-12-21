import bridge,threading,http.client,unittest
from unittest.mock import Mock,patch
class Test(unittest.TestCase):
    def test_all(self):
        answer=Mock(return_value='Lời giải')
        with bridge.server(answer,0) as s:
            threading.Thread(target=s.serve_forever,daemon=True).start()
            def ask(topic,header='university-1'):
                c=http.client.HTTPConnection(*s.server_address,timeout=3)
                c.request('POST','/ask',topic.encode(),{'X-Aura':header})
                r=c.getresponse()
                result=r.status,r.read().decode()
                c.close()
                return result
            try:
                self.assertEqual(ask('Tim','bad')[0],403)
                self.assertEqual(ask('Unknown')[0],400)
                for topic in bridge.cards:
                    s.last=-100
                    self.assertEqual(ask(topic),(200,'Lời giải'))
                    self.assertEqual(ask(topic)[0],200)
                self.assertEqual(answer.call_count,16)
                s.cache.clear()
                s.last=bridge.time.monotonic()
                self.assertEqual(ask('Tim')[0],429)
                s.last=-100
                answer.side_effect=TimeoutError()
                self.assertEqual(ask('Tim')[0],502)
            finally: s.shutdown()
    def test_api(self):
        with patch.object(bridge,'call',return_value={'candidates':[{'finishReason':'STOP','content':{'parts':[{'text':'OK'}]}}]}) as call:
            self.assertEqual(bridge.draft('fake','models/gemini-test','Tim'),'OK')
            self.assertEqual(call.call_args.args[1],'models/gemini-test:generateContent')
if __name__=='__main__': unittest.main()
