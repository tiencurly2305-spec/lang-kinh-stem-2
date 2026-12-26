from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
import json,time,webbrowser,secrets,threading
from pathlib import Path
base=Path(__file__).parent
host='127.0.0.1:8791'
last=-1000
state={'topic':-1,'scene':'','focus':''}
pending=None
status=''
lock=threading.Lock()
def process(path,x):
 global state,pending,status,last
 now=time.monotonic()
 if pending and now>pending['until']:
  pending=None;status='Hết thời gian chờ. Kiểm tra cảnh trên kính.'
 if path=='/unity':
  t=x['topic']
  if type(t)!=int or not -1<=t<=15: raise ValueError
  disconnected=now-last>=3
  state={k:x[k] for k in state};last=now
  if pending and disconnected:
   pending=None;status='Phiên kính đã đổi. Hãy chọn lại lệnh.'
  if pending:
   if pending['sent'] and x.get('ack') in [pending['id']+':ok',pending['id']+':fail']:
    status='Unity đã thực hiện.' if x['ack'].endswith(':ok') else 'Unity từ chối. Kiểm tra bài và đóng thẻ AURA.'
    pending=None
   elif not pending['sent']:
    if pending['scope']!=(state['scene'],state['topic'],state['focus']):
     pending=None;status='Bài học hoặc đối tượng đã đổi. Hãy chọn lại lệnh.'
    elif pending['confirmed']:
     pending['sent']=True
     return {k:pending[k] for k in ('command','id','topic')}
  return {}
 live=now-last<3
 if path=='/cmd':
  if not live:return {'message':'Unity chưa sẵn sàng.'}
  if x.get('execute') is not False:raise ValueError
  if x.get('confirm') is not None:
   if not pending or pending['id']!=x['confirm'] or pending['scope']!=(state['scene'],state['topic'],state['focus']) or pending['sent']:
    raise ValueError
   if x.get('approved') is not True:
    pending=None;status='Đã hủy đề xuất.'
   else:
    pending['confirmed']=True
    status='Đang chờ Unity xác nhận…'
   return {'message':status}
  if pending:return {'message':'Đang có một đề xuất hoặc lệnh chờ.'}
  if x['command'] not in 'open lobby rotate reset split join play pause'.split() or type(x['topic'])!=int or not -1<=x['topic']<=15:raise ValueError
  if x['command'] not in ('lobby','open') and x['topic']!=state['topic']:raise ValueError
  pending=dict(command=x['command'],topic=x['topic'],id=secrets.token_hex(6),until=now+12,sent=False,
               confirmed=False,scope=(state['scene'],state['topic'],state['focus']))
  status='Chờ người dùng xác nhận đề xuất.'
  return {'message':status,'proposal':pending['id'],'execute':False}
 if path=='/state':return dict(state,live=live,status=status)
 raise ValueError
class Handler(BaseHTTPRequestHandler):
 def log_message(self,*a):pass
 def do_GET(self):
  if self.headers.get('Host')!=host or self.path!='/':return self.send_error(404)
  self.send_response(200);self.send_header('Content-Type','text/html;charset=utf-8');self.end_headers();self.wfile.write((base/'AURA.html').read_bytes())
 def do_POST(self):
  if self.headers.get('Host')!=host or self.headers.get('X-Aura')!='local-v1' or self.headers.get('Origin','http://'+host)!='http://'+host:return self.send_error(403)
  try:
   n=int(self.headers['Content-Length'])
   if not 0<n<4096:raise ValueError
   x=json.loads(self.rfile.read(n))
   with lock:result=process(self.path,x)
  except (TypeError,KeyError,ValueError,AttributeError):return self.send_error(400)
  self.send_response(200);self.send_header('Content-Type','application/json');self.end_headers();self.wfile.write(json.dumps(result).encode())
if __name__=='__main__':
 server=ThreadingHTTPServer(('127.0.0.1',8791),Handler)
 print('AURA Local http://'+host+' | Ctrl+C de dung')
 webbrowser.open('http://'+host+'/')
 server.serve_forever()
