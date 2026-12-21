import ssl,threading,http.client,sys
import relay
from unittest.mock import patch
def test(cert,key):
 s=relay.serve('127.0.0.1',cert,key,'a'*32,0)
 t=threading.Thread(target=s.serve_forever,daemon=True);t.start()
 try:
  with patch('relay.answer',return_value='Tâm thất trái') as m:
   for token,body,expect in [('', 'Tim',403),('a'*32,'Lệnh',400),('a'*32,'Tim',200),('a'*32,'Tim',429)]:
    c=http.client.HTTPSConnection('127.0.0.1',s.server_port,context=ssl.create_default_context(cafile=cert),timeout=3)
    c.request('POST','/ask',body.encode(),{'Authorization':'Bearer '+token})
    r=c.getresponse();d=r.read();c.close()
    assert r.status==expect and (expect!=200 or d.decode()=='Tâm thất trái')
    print(expect,'PASS')
   assert m.call_count==1
 finally:s.shutdown();s.server_close();t.join()
if __name__=='__main__':test(*sys.argv[1:])
