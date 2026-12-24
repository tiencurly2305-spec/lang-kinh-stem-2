"""Laptop only. Call from authenticated Core after local routing, never directly from Unity."""
import os,json,http.client,re,asyncio

def answer(text,*,kind,consent,privacy_ok,model=None,connect=http.client.HTTPSConnection):
    key=os.getenv('GEMINI_API_KEY')
    model=model or os.getenv('AURA_GEMINI_MODEL','')
    if not (kind=='knowledge' and consent is True and privacy_ok is True and
            os.getenv('AURA_GEMINI')=='1' and key and re.fullmatch('gemini-[a-zA-Z0-9.-]+',model)):
        return None
    if not isinstance(text,str) or not 1<=len(text.strip())<=1200 or re.search(r'@|https?://|mật khẩu|\d{9}',text,re.I):
        return None
    body={'system_instruction':{'parts':[{'text':'Bạn là trợ giảng AURA. Trả lời ngắn gọn bằng tiếng Việt, đúng kiến thức THPT. Nêu rõ khi thiếu dữ kiện. Chỉ trả lời văn bản.'}]},
          'contents':[{'role':'user','parts':[{'text':text}]}]}
    c=None
    try:
        c=connect('generativelanguage.googleapis.com',timeout=6)
        c.request('POST','/v1beta/models/'+model+':generateContent',json.dumps(body).encode(),
            {'Content-Type':'application/json','x-goog-api-key':key})
        r=c.getresponse()
        if r.status!=200:return None
        data=r.read(131073)
        if len(data)>131072:return None
        return complete_text(json.loads(data))
    except (OSError,http.client.HTTPException,ValueError,KeyError,IndexError,TypeError,RecursionError):
        return None
    finally:
        if c:c.close()

def complete_text(payload):
    first = payload["candidates"][0]
    if first["finishReason"] != "STOP":
        return None
    parts = first["content"]["parts"]
    if not isinstance(parts, list) or not all(
            isinstance(p, dict) and isinstance(p.get("text"), str)
            and not p.keys() - {"text", "thought", "thoughtSignature"} for p in parts):
        return None
    text = "".join(p["text"] for p in parts if not p.get("thought")).strip()
    return text if 0 < len(text) <= 4000 else None


async def ask(text,**kwargs):
    return await asyncio.wait_for(asyncio.to_thread(answer,text,**kwargs),8)
