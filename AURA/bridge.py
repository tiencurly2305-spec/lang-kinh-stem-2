"""AURA University bridge, Python 3.9+."""
import getpass, json, urllib.request, urllib.error, sys, re

BASE = 'https://generativelanguage.googleapis.com/v1beta/'

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args):
        return None

def call(key, path, payload=None):
    data = None if payload is None else json.dumps(payload).encode()
    req = urllib.request.Request(BASE+path,data,{'x-goog-api-key':key,'Content-Type':'application/json'})
    with urllib.request.build_opener(NoRedirect()).open(req,timeout=35) as res:
        return json.load(res)

def models(response):
    return [m['name'] for m in response['models'] if 'generateContent' in m.get('supportedGenerationMethods',[]) and re.fullmatch(r'models/gemini-[A-Za-z0-9._-]+',m['name'])]

def draft(key, model, topic):
    prompt = 'Bạn là AURA. Giải thích câu hỏi sau cho sinh viên bằng tiếng Việt, tối đa 32 từ, văn bản thường. Nêu nguyên lí thay vì chỉ đáp án. Không tự nhận thấy mô hình. '+topic
    r = call(key,model+':generateContent',{'contents':[{'role':'user','parts':[{'text':prompt}]}]})
    c = r['candidates'][0]
    if c.get('finishReason')!='STOP': raise ValueError()
    answer = ' '.join(p.get('text','') for p in c['content']['parts'] if not p.get('thought')).strip()
    if not answer: raise ValueError()
    return answer

from http.server import HTTPServer, BaseHTTPRequestHandler
from pathlib import Path
import time
cards=json.loads(Path(__file__).with_name('cards.json').read_text(encoding='utf8'))

class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def reply(self,status,text=''):
        data=text.encode()
        self.send_response(status)
        self.send_header('Content-Type','text/plain; charset=utf-8')
        self.send_header('Content-Length',str(len(data)))
        self.end_headers()
        self.wfile.write(data)
    def do_POST(self):
        s=self.server
        self.connection.settimeout(5)
        if self.path!='/ask' or 'Origin' in self.headers or self.headers.get('X-Aura')!='university-1':
            return self.reply(403)
        try:
            n=int(self.headers.get('Content-Length','0'))
            if not 0<n<=128: return self.reply(400)
            topic=self.rfile.read(n).decode()
            if topic not in cards: return self.reply(400)
            if topic not in s.cache:
                if time.monotonic()-s.last<2 or s.remaining<=0: return self.reply(429)
                s.last=time.monotonic()
                s.remaining-=1
                answer=' '.join(s.answer(topic+' — '+cards[topic]).split())
                if not answer: raise ValueError()
                s.cache[topic]=answer if len(answer)<=210 else answer[:207].rsplit(' ',1)[0]+'…'
            return self.reply(200,s.cache[topic])
        except urllib.error.HTTPError as e:
            print('Gemini HTTP',e.code)
            return self.reply(e.code if e.code in (400,403,429) else 502)
        except (BrokenPipeError,ConnectionResetError): pass
        except (OSError,ValueError,KeyError,IndexError,TypeError): self.reply(502)

def server(answer,port=8787):
    s=HTTPServer(('127.0.0.1',port),Handler)
    s.answer=answer
    s.cache={}
    s.last=-100
    s.remaining=32
    return s

def main():
    if input('Chỉ dành cho nhóm đại học 18+ đã kiểm soát truy cập. Nhập 18+ để bật: ').strip()!='18+': return
    if '--demo' in sys.argv:
        answer=lambda topic:'Kiểm tra kết nối thành công. Đây là phản hồi mẫu, chưa gọi Gemini.'
    else:
        key=getpass.getpass('Gemini API key: ').strip()
        if not key: return
        choices=models(call(key,'models?pageSize=1000'))
        if not choices: sys.exit('Không có mô hình phù hợp.')
        for i,m in enumerate(choices,1): print(i,m)
        i=int(input('Chọn số mô hình: '))
        if not 1<=i<=len(choices): return
        answer=lambda topic:draft(key,choices[i-1],topic)
    with server(answer) as s:
        print('AURA 127.0.0.1:8787 · Ctrl+C để dừng')
        s.serve_forever()

if __name__=='__main__':
    try: main()
    except urllib.error.HTTPError as e: print('API HTTP',e.code)
    except (OSError,ValueError,KeyError,IndexError,TypeError): print('Kiểm tra mạng, cổng 8787 và mô hình.')
    except (KeyboardInterrupt,EOFError): pass
