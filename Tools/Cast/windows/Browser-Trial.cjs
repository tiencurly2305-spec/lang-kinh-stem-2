// CI only. Fresh local Chromium profile and synthetic canvas. No screenshots,
// microphone, real lesson or saved media. Never print a control URL or an SDP.
const {spawn}=require('node:child_process'),fs=require('node:fs'),path=require('node:path')
const delay=ms=>new Promise(ok=>setTimeout(ok,ms))
const dir=fs.mkdtempSync(path.join(require('node:os').tmpdir(),'stem-ci-'))
const control=path.join(dir,'control'),profile=path.join(dir,'profile')
let chrome,relay,ws,stage='start',id=0
const waiting=new Map()
async function until(fn,seconds=18) {
 const stop=Date.now()+seconds*1000
 while(Date.now()<stop){const value=await fn();if(value)return value;await delay(220)}
 throw Error('timeout')
}
function rpc(method,params={}) {
 return new Promise((ok,fail)=>{
  waiting.set(++id,{ok,fail})
  ws.send(JSON.stringify({id,method,params}))
 })
}
async function value(expression){
 const r=await rpc('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true})
 if(r.exceptionDetails)throw Error('page')
 return r.result.value
}
async function trial(){
 const binary=[process.env.ProgramFiles,process.env['ProgramFiles(x86)']].filter(Boolean)
  .flatMap(root=>['Google/Chrome/Application/chrome.exe','Microsoft/Edge/Application/msedge.exe'].map(n=>path.join(root,n))).find(p=>fs.existsSync(p))
 if(!binary)throw Error('browser')
 relay=spawn(process.argv[2],['-unified','-port','18693'],{cwd:dir,stdio:'ignore',env:{...process.env,P09_CONTROL_FILE:control}})
 await until(()=>fs.existsSync(control)&&fs.statSync(control).size>32)
 chrome=spawn(binary,['--headless=new','--no-first-run','--no-default-browser-check','--disable-background-networking','--disable-sync','--disable-extensions','--autoplay-policy=no-user-gesture-required','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],{stdio:'ignore'})
 stage='browser startup'
 const file=path.join(profile,'DevToolsActivePort')
 await until(()=>fs.existsSync(file)&&fs.statSync(file).size>8)
 const port=Number(fs.readFileSync(file,'utf8').split('\n')[0])
 const page=await until(async()=>(await (await fetch('http://127.0.0.1:'+port+'/json/list')).json()).find(t=>t.type==='page'))
 ws=new WebSocket(page.webSocketDebuggerUrl)
 await new Promise((ok,fail)=>{ws.onopen=ok;ws.onerror=fail})
 ws.onmessage=e=>{
  const r=JSON.parse(e.data),cb=waiting.get(r.id)
  if(cb){waiting.delete(r.id);if(r.error)cb.fail(Error('rpc'));else cb.ok(r.result)}
 }
 stage='open desktop'
 await rpc('Page.navigate',{url:fs.readFileSync(control,'utf8').trim()})
 await until(()=>value("!!document.querySelector('#dDemo')"))
 await value("document.querySelector('#dOpen').click()")
 await until(()=>value("!!watch && kind==='unity' && !pendingOpen && document.querySelector('#newPair').hidden"))
 console.log('PASS Windows Chromium unified dashboard, no manual headset prompt')
 for(const m of ['rtc','jpeg']){
  stage='media '+m
  await value("document.querySelector('#dMode').value='"+m+"';document.querySelector('#dDemo').click()")
  await until(()=>value("mode==='"+m+"' && kind==='sim' && relayLive && shown && frames>=4 && "+(m==='rtc'?"rx?.connectionState==='connected' && tx?.connectionState==='connected' && video.videoWidth>0":"still.naturalWidth>0")),24)
  if(m==='rtc'){
   const codec=await value("(async()=>{const s=await rx.getStats();for(const r of s.values())if(r.type==='inbound-rtp'&&r.framesDecoded>0)return s.get(r.codecId)?.mimeType})()")
   if(!['video/H264','video/VP8'].includes(codec))throw Error('codec')
   console.log('PASS Windows Chromium WebRTC synthetic loopback encoded, forwarded and decoded '+codec)
  }else console.log('PASS Windows Chromium JPEG synthetic loopback decoded')
 }
 stage='shutdown'
 await value("api('desktop/shutdown',admin).then(()=>true)")
 await until(()=>relay.exitCode===0)
}
const timeout=setTimeout(()=>{console.error('FAIL browser timeout '+stage);cleanup();process.exit(1)},88000)
function cleanup(){
 clearTimeout(timeout)
 ws?.close();chrome?.kill();relay?.kill()
 try{fs.rmSync(dir,{recursive:true,force:true,maxRetries:4})}catch{}
}
trial().catch(()=>{console.error('FAIL Windows trial at '+stage);process.exitCode=1}).finally(cleanup)
