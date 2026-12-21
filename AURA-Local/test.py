import server,threading,json,http.client
s=server.ThreadingHTTPServer(('127.0.0.1',8791),server.Handler)
threading.Thread(target=s.serve_forever,daemon=True).start()
def post(path,x,code=200):
 c=http.client.HTTPConnection(server.host,timeout=3)
 c.request('POST','/'+path,json.dumps(x),{'X-Aura':'local-v1'})
 r=c.getresponse();assert r.status==code
 return json.loads(r.read()) if code==200 else None
u=dict(scene='lobby',focus='',topic=-1,ack='')
assert not post('state',{})['live']
for i in range(16):
 assert not post('unity',u)
 cmd=dict(command='open',topic=i)
 post('cmd',cmd);m=post('unity',u)
 assert m['topic']==i and not post('unity',u)
 u.update(topic=i,ack=m['id']+':ok')
 post('unity',u)
 assert post('state',{})['status']=='Unity đã thực hiện.'
post('cmd',dict(command='invalid',topic=1),400)
s.shutdown()
print('OK 16 mock Unity topics, ACK, no duplicate delivery, rejected invalid command')
