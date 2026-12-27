"""Optional HTTPS LAN relay for approved lesson topics only. No request logs."""
import os,ssl,secrets,json,threading,time,ipaddress
from pathlib import Path
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from aura_router import default_router, format_reply
cards=json.loads(Path(__file__).with_name('cards.json').read_text(encoding='utf8'))
lock=threading.Lock()
def answer(topic, router):
 reply=router.answer(topic,supplemental=True)
 if reply and os.getenv("AURA_TRACE")=="1":print("AURA reply source="+reply.origin,flush=True)
 return format_reply(reply) if reply else None

class Handler(BaseHTTPRequestHandler):
 def log_message(self,*args):pass
 def setup(self):
  super().setup();self.connection.settimeout(10)
 def do_POST(self):
  if self.path!='/ask':return self.send_error(404)
  if not secrets.compare_digest(self.headers.get('Authorization','').encode(),('Bearer '+self.server.token).encode()):return self.send_error(403)
  try:
   n=int(self.headers.get('Content-Length','0'))
   if not 0<n<=256 or 'Transfer-Encoding' in self.headers:raise ValueError
   raw=self.rfile.read(n)
   if len(raw)!=n:raise ValueError
   topic=raw.decode()
   if topic not in cards:raise ValueError
  except (ValueError,KeyError):return self.send_error(400)
  if not lock.acquire(False):return self.send_error(429)
  try:
   if time.monotonic()<self.server.after:return self.send_error(429)
   self.server.after=time.monotonic()+3
   result=answer(topic,self.server.router)
   if not result:return self.send_error(503)
   data=result.encode()
   if len(data)>3900:return self.send_error(503)
   self.send_response(200);self.send_header('Content-Type','text/plain; charset=utf-8')
   self.send_header('Content-Length',str(len(data)));self.send_header('Cache-Control','no-store')
   self.end_headers();self.wfile.write(data)
  finally:lock.release()
def serve(ip,cert,key,token,port=8788,router=None):
 addr=ipaddress.IPv4Address(ip)
 if not any(addr in ipaddress.ip_network(net) for net in ['10.0.0.0/8','172.16.0.0/12','192.168.0.0/16','127.0.0.0/8']) or len(token)<32:raise ValueError('LAN or token')
 ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(cert,key)
 router=router if router is not None else default_router()
 if {topic:pair[0] for topic,pair in router.cards.items()}!=cards:raise ValueError('AURA card catalog mismatch')
 s=ThreadingHTTPServer((ip,port),Handler);s.token=token;s.after=0;s.router=router
 s.socket=ctx.wrap_socket(s.socket,server_side=True,do_handshake_on_connect=False)
 return s
if __name__=='__main__':
 serve(*(os.environ['AURA_'+k] for k in ['IP','CERT','TLS_KEY','SESSION'])).serve_forever()
