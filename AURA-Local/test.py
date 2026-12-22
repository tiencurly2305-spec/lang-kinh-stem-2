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
 cmd=dict(command='open',topic=i,execute=False)
 proposal=post('cmd',cmd)
 assert proposal['execute'] is False and not post('unity',u)
 post('cmd',dict(confirm='other',approved=True,execute=False),400)
 post('cmd',dict(confirm=proposal['proposal'],approved=True,execute=False))
 m=post('unity',u)
 assert m['topic']==i and not post('unity',u)
 u.update(topic=i,ack=m['id']+':ok')
 post('unity',u)
 assert post('state',{})['status']=='Unity đã thực hiện.'
post('cmd',dict(command='invalid',topic=1,execute=False),400)
post('cmd',dict(command='open',topic=1,execute=True),400)
post('cmd',dict(command='rotate',topic=0,execute=False),400)
u['ack']=''
proposal=post('cmd',dict(command='open',topic=5,execute=False))
post('cmd',dict(confirm=proposal['proposal'],approved=False,execute=False))
assert not post('unity',u)
proposal=post('cmd',dict(command='open',topic=5,execute=False))
u['scene']='biology'
assert not post('unity',u)
post('cmd',dict(confirm=proposal['proposal'],approved=True,execute=False),400)
s.shutdown()
print('PASS 16 mock Unity topics, explicit confirmation, refusal, stale scope, rejected wrong topic and ACK')
