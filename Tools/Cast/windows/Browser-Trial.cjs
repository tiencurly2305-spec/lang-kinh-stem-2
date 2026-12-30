// CI only. Fresh local Chromium profile and synthetic canvas. No screenshots,
// microphone, real lesson or saved media. Never print a control URL or an SDP.
const {spawn}=require('node:child_process'),fs=require('node:fs'),path=require('node:path')
const delay=ms=>new Promise(ok=>setTimeout(ok,ms))
const dir=fs.mkdtempSync(path.join(require('node:os').tmpdir(),'stem-ci-'))
const control=path.join(dir,'control'),profile=path.join(dir,'profile')
let chrome,relay,ws,primary,stage='start',id=0
const waiting=new Map()
async function until(fn,seconds=18) {
 const stop=Date.now()+seconds*1000
 while(Date.now()<stop){const value=await fn();if(value)return value;await delay(220)}
 throw Error('timeout')
}
function rpc(method,params={},sessionId) {
 return new Promise((ok,fail)=>{
  if(!sessionId&&!method.startsWith("Target."))sessionId=primary
  waiting.set(++id,{ok,fail,method})
  ws.send(JSON.stringify({id,method,params,sessionId}))
 })
}
async function value(expression,session){
 const r=await rpc('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true},session)
 if(r.exceptionDetails)throw Error('page '+(r.exceptionDetails.exception?.className||'error'))
 return r.result.value
}
async function classroom(mode){
 stage=mode+' invitation'
 await value("inviteUsers()")
 if(!await value("invite.qr.startsWith('data:image/png;base64,')"))throw Error('qr')
 const url=await value("invite.url")
 await value("document.querySelector('#close').click()")
 const guests=[]
 try{
  for(let i=0;i<3;i++){
   stage=mode+' guest '+(i+1)
   const {targetId}=await rpc('Target.createTarget',{url:'about:blank',newWindow:true,width:800,height:600})
   const {sessionId}=await rpc('Target.attachToTarget',{targetId,flatten:true})
   guests.push({targetId,sessionId})
   await rpc('Emulation.setFocusEmulationEnabled',{enabled:true},sessionId)
   const nav=await rpc('Page.navigate',{url},sessionId)
   if(nav.errorText)throw Error('navigation')
   stage+=' playback'
   try{await until(()=>value("typeof watch==='string' && !!watch && !host && mode==='"+mode+"' && shown && frames>=2",sessionId))}
   catch(e){
    const s=await value('typeof watch==="string"?[!!watch,host,mode,shown,frames,failed,rx?.connectionState,video.videoWidth,document.visibilityState]:["no script"]',sessionId)
    console.log("Diagnostics (no URL)",s)
    throw e
   }
  }
  stage=mode+' simultaneous'
  const readers=[undefined,...guests.map(g=>g.sessionId)]
  const readings=()=>Promise.all(readers.map(s=>value('({n:frames,w:mode==="jpeg"?still.naturalWidth:video.videoWidth,h:mode==="jpeg"?still.naturalHeight:video.videoHeight,t:performance.now()})',s)))
  async function sample(label){
   const first=await readings()
   await delay(3200)
   const last=await readings()
   const report=last.map((r,i)=>{
    const fps=(r.n-first[i].n)*1000/(r.t-first[i].t)
    if(!(r.w>0&&r.h>0&&fps>0))throw Error('no media progress')
    return r.w+'x'+r.h+' '+fps.toFixed(1)+'fps'
   })
   console.log('PASS Windows Chromium localhost '+label+' (host + 3) '+report.join(', '))
   return last
  }
  await sample(mode==='rtc'?'RTC 1080 request':'JPEG')
  if(mode==='rtc'){
   stage='rtc adaptive resolution'
   await value("document.querySelector('#size').value='1440';resize()")
   await delay(2800)
   const high=await sample('RTC 1440 request')
   if(!high.every(r=>r.w===2560&&r.h===1440))console.log('LIMIT Chromium resized below 1440p on at least one receiver')
   await value("document.querySelector('#size').value='1080';resize()")
   await delay(1300)
  }
  stage=mode+' revoke'
  await until(()=>value("document.querySelectorAll('#dViewers button').length===3"))
  await value("document.querySelector('#dViewers button').click()")
  await until(async()=> (await Promise.all(guests.map(g=>value('!!watch',g.sessionId)))).filter(Boolean).length===2)
  console.log('PASS Windows Chromium '+mode+' QR invite URL and individual revoke')
 }finally{
  for(const g of guests)await rpc('Target.closeTarget',{targetId:g.targetId})
 }
}
async function trial(){
 const binary=[process.env.ProgramFiles,process.env['ProgramFiles(x86)']].filter(Boolean)
  .flatMap(root=>['Google/Chrome/Application/chrome.exe','Microsoft/Edge/Application/msedge.exe'].map(n=>path.join(root,n))).find(p=>fs.existsSync(p))
 if(!binary)throw Error('browser')
 relay=spawn(process.argv[2],['-unified','-port','18693'],{cwd:dir,stdio:'ignore',env:{...process.env,P09_CONTROL_FILE:control}})
 await until(()=>fs.existsSync(control)&&fs.statSync(control).size>32)
 chrome=spawn(binary,['--headless=new','--disable-background-timer-throttling','--disable-renderer-backgrounding','--disable-backgrounding-occluded-windows','--no-first-run','--no-default-browser-check','--disable-background-networking','--disable-sync','--disable-extensions','--autoplay-policy=no-user-gesture-required','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],{stdio:'ignore'})
 stage='browser startup'
 const file=path.join(profile,'DevToolsActivePort')
 await until(()=>fs.existsSync(file)&&fs.statSync(file).size>8)
 const port=Number(fs.readFileSync(file,'utf8').split('\n')[0])
 const page=await until(async()=>(await (await fetch('http://127.0.0.1:'+port+'/json/list')).json()).find(t=>t.type==='page'))
 ws=new WebSocket((await (await fetch('http://127.0.0.1:'+port+'/json/version')).json()).webSocketDebuggerUrl)
 await new Promise((ok,fail)=>{ws.onopen=ok;ws.onerror=fail})
 ws.onmessage=e=>{
  const r=JSON.parse(e.data),cb=waiting.get(r.id)
  if(cb){waiting.delete(r.id);if(r.error)cb.fail(Error('rpc '+cb.method+' '+r.error.code));else cb.ok(r.result)}
 }
 primary=(await rpc('Target.attachToTarget',{targetId:page.id,flatten:true})).sessionId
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
  await classroom(m)
 }
 stage='shutdown'
 await value("api('desktop/shutdown',admin).then(()=>true)")
 await until(()=>relay.exitCode===0)
}
const timeout=setTimeout(()=>{console.error('FAIL browser timeout '+stage);cleanup();process.exit(1)},160000)
function cleanup(){
 clearTimeout(timeout)
 ws?.close();chrome?.kill();relay?.kill()
 try{fs.rmSync(dir,{recursive:true,force:true,maxRetries:4})}catch{}
}
trial().catch(e=>{console.error('FAIL Windows trial at '+stage,/^(rpc [a-zA-Z.]+ -?[0-9]+|page [a-zA-Z]+|timeout|navigation|no media progress)$/.test(e.message)?e.message:'other');process.exitCode=1}).finally(cleanup)
