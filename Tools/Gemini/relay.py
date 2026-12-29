"""Optional HTTPS LAN relay for approved lesson topics only. No request logs."""
import os,ssl,secrets,json,threading,time,ipaddress,sys
from pathlib import Path
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
if __name__ == "__main__":
 sys.path.insert(0, str(Path(__file__).resolve().parent))
from aura_router import default_router, format_reply
cards=json.loads(Path(__file__).with_name('cards.json').read_text(encoding='utf8'))
lock=threading.Lock()
def answer(topic, router, on_source=None, canceled=None):
 reply=router.answer(topic,supplemental=True,canceled=canceled)
 if reply:
  if on_source is not None:on_source(reply.origin)
  elif os.getenv("AURA_TRACE")=="1":print("AURA reply source="+reply.origin,flush=True)
 return format_reply(reply) if reply else None

class Handler(BaseHTTPRequestHandler):
 def log_message(self,*args):pass
 def setup(self):
  super().setup();self.connection.settimeout(10)
 def do_POST(self):
  if self.path!='/ask':return self.send_error(404)
  if self.server.revoked.is_set():return self.send_error(403)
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
   if self.server.revoked.is_set():return self.send_error(403)
   result=answer(topic,self.server.router,self.server.on_source,self.server.revoked.is_set)
   if self.server.revoked.is_set():
    self.close_connection=True
    return
   if not result:return self.send_error(503)
   data=result.encode()
   if len(data)>3900:return self.send_error(503)
   self.send_response(200);self.send_header('Content-Type','text/plain; charset=utf-8')
   self.send_header('Content-Length',str(len(data)));self.send_header('Cache-Control','no-store')
   self.end_headers();self.wfile.write(data)
  finally:lock.release()
class BoundedRelay(ThreadingHTTPServer):
    """Limit TLS handlers even when the one inference slot is busy."""
    request_queue_size = 8

    def __init__(self, address, handler):
        self.slots = threading.BoundedSemaphore(8)
        super().__init__(address, handler)

    def process_request(self, request, address):
        if not self.slots.acquire(blocking=False):
            self.shutdown_request(request)
            return
        try:
            super().process_request(request, address)
        except Exception:
            self.slots.release()
            raise

    def process_request_thread(self, request, address):
        try:
            super().process_request_thread(request, address)
        finally:
            self.slots.release()

    def handle_error(self, request, address):
        # Never send request details, addresses or TLS exceptions over the control pipe.
        pass


def serve(ip,cert,key,token,port=8788,router=None,*,server_type=ThreadingHTTPServer,on_source=None):
 addr=ipaddress.IPv4Address(ip)
 if not any(addr in ipaddress.ip_network(net) for net in ['10.0.0.0/8','172.16.0.0/12','192.168.0.0/16','127.0.0.0/8']) or len(token)<32:raise ValueError('LAN or token')
 ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(cert,key)
 router=router if router is not None else default_router()
 if {topic:pair[0] for topic,pair in router.cards.items()}!=cards:raise ValueError('AURA card catalog mismatch')
 s=server_type((ip,port),Handler);s.token=token;s.after=0;s.router=router
 s.on_source=on_source;s.revoked=threading.Event()
 s.socket=ctx.wrap_socket(s.socket,server_side=True,do_handshake_on_connect=False)
 return s
if __name__=='__main__':
 args = [os.environ['AURA_'+k] for k in ['IP','CERT','TLS_KEY','SESSION']]
 if Path(__file__).with_name("offline-cards.json").is_file():
  serve(*args,server_type=BoundedRelay,on_source=lambda _source:None).serve_forever()
 else:
  serve(*args).serve_forever()
