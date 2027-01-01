'use strict';
const $=id=>document.getElementById(id),video=$('video'),still=$('still');
const frag=new URLSearchParams(location.hash.slice(1)),admin=frag.get('admin'),voucher=frag.get('v');
history.replaceState(null,'','/');
const icons={
 full:'M8 3H3v5m13-5h5v5M3 16v5h5m8 0h5v-5',invite:'M3 3h6v6H3zM15 3h6v6h-6zM3 15h6v6H3zM15 15h2v2h-2zm6 0v3m-6 3h6',
 settings:'M3 5h9m4 0h5M3 12h3m4 0h11M3 19h10m4 0h4M12 3v4M6 10v4M13 17v4',
 end:'M5 5h14v14H5z', pause:'M8 5v14m8-14v14',play:'M7 4l12 8-12 8z',
 source:'M3 17V4h18v13h-6m-7 0H3m5 4 4-7 4 7z', people:'M3 20v-2a6 6 0 0112 0v2M9 10a4 4 0 100-8 4 4 0 000 8m7-7a4 4 0 010 7m2 3q4 1 4 7'
}
function icon(n){return '<svg aria-hidden="true" viewBox="0 0 24 24"><path d="'+icons[n]+'"/></svg>'}
for(const n of ['full','invite','settings','end','pause','source'])$(n).insertAdjacentHTML('afterbegin',icon(n));
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
let statusTimes=[];
let watch='',pub='',rx,tx,canvas,stream,animation,grantEpoch=0,generation=0,mode='',kind='',lastStatus=0;
let host=!!admin,hold=false,getting=false,posting=false,trying=false,connecting=false,stopped=false,failed=0,sourceFail=0,lastFrame=0,frames=0,bytes=0,skips=0,prevSeq=0,frozen=0,shown=false,invite,expires,stats=[],old,rxAt=0,txAt=0,stale=0,activeURL='';
if(host){document.body.classList.add('host');$('source').hidden=false;$('entry').hidden=true}
async function api(path,token='',body={},extra={},deadline=4500){
 const r=await fetch('/'+path,{method:'POST',headers:{'X-P09':'1','X-Cast':token,...extra},cache:'no-store',body:body instanceof Blob?body:JSON.stringify(body),signal:AbortSignal.timeout(deadline)})
 if(!r.ok)throw Object.assign(new Error('P09'),{status:r.status});
 return path==='latest'?r:r.json()
}
function screen(title,note='',retry=false,form=false){
 $('screen').hidden=false;$('title').textContent=title;$('note').textContent=note;
 $('actions').hidden=!retry;$('entry').hidden=!form;
 $('state').classList.remove('live');$('label').textContent=retry?'Gián đoạn':'Chờ kết nối'
}
let joining=null,inviting=null,jpegReceived=0,relayLive=false
// These relay admin operations mutate a single active room. Ignoring a late
// response alone is insufficient: an overlapping request can revoke the room
// on the laptop. Keep the lock across disconnect()/finish() until settlement.
let hostCommand=null,pendingOpen=null,pageHidden=false
const hostButtons=['source','demo','device','end','stop','newPair','invite','renew']
function beginHostCommand(){
 if(!host||hostCommand||pageHidden)return null
 const command={};hostCommand=command
 for(const id of hostButtons)$(id).disabled=true
 return command
}
function endHostCommand(command){
 if(hostCommand!==command)return
 hostCommand=null
 for(const id of hostButtons)$(id).disabled=false
}

let callbacks=0,lastComposed=0,playout=null,trackSerial=0
let pendingMeasure=null
function invalidateMeasure(){
 pendingMeasure=null;old=null
}
// Optional telemetry must never delay the relay heartbeat or cause a reconnect.
function queueMeasure(info,n){
 if(pendingMeasure)return
 const request={};pendingMeasure=request
 measure(info,n,request).catch(()=>{}).finally(()=>{
  if(pendingMeasure===request)pendingMeasure=null
 })
}
function releasePlayout(){
 const previous=playout
 playout=null
 previous?.stop()
}
// Keep the room grant, but discard the old media before any reconnect.
function clearMedia(){
 trackSerial++
 releasePlayout()
 rx?.close()
 rx=null
 video.srcObject=null
 still.hidden=true
 still.removeAttribute('src')
 if(activeURL)URL.revokeObjectURL(activeURL)
 activeURL=''
 invalidateMeasure()
 lastComposed=lastFrame=0
}
function attachReceiver(pc,receiver,track){
 releasePlayout();invalidateMeasure()
 try{if('jitterBufferTarget' in receiver)receiver.jitterBufferTarget=45}catch{}
 const current=++trackSerial
 function play(t){
  if(rx!==pc||trackSerial!==current)return
  lastComposed=0;old=null;rxAt=performance.now()
  video.srcObject=new MediaStream([t])
  if(!hold)video.play().catch(()=>{})
 }
 function direct(){
  if(rx!==pc||trackSerial!==current)return
  releasePlayout()
  play(track)
 }
 try{
  playout=pacedReceiver(track,direct)
  playout?.suspend(hold)
  play(playout?.track??track)
 }catch{direct()}
}
function present(composed=0){
 const t=performance.now();
 // Status must be fresh and live before buffered media can prove current playback.
 if(!watch||stopped||hold||!relayLive||stale||t-lastStatus>=3000)return;
 if(lastFrame&&t-lastFrame>500)frozen++;lastFrame=t;callbacks++;frames+=lastComposed>0&&composed>lastComposed?composed-lastComposed:1;lastComposed=composed;
 if(!shown||!$('screen').hidden){
  $('screen').hidden=true;$('state').classList.add('live');$('pause').disabled=false;shown=true;
  $('label').textContent=kind==='sim'?'Đang phát · Mô phỏng':'Đang phát'
 }
}
function callback(t,m){if(!video.paused&&video.srcObject&&mode==='rtc')present(m.presentedFrames);video.requestVideoFrameCallback(callback)}
if(video.requestVideoFrameCallback)video.requestVideoFrameCallback(callback)
else video.ontimeupdate=()=>{if(video.srcObject&&!video.paused)present()}
function pop(id){
 for(const el of $('dialog').querySelectorAll('section'))el.hidden=el.id!==id
 if(!$('dialog').open)$('dialog').showModal()
}
$('close').onclick=()=>$('dialog').close();
function disconnect(){
 statusTimes=[];generation++;clearMedia();tx?.close();tx=null;stream?.getTracks().forEach(t=>t.stop());stream=null;
 cancelAnimationFrame(animation);video.hidden=false;
 watch=pub='';paused(false);grantEpoch=lastStatus=lastFrame=frames=bytes=prevSeq=skips=frozen=failed=sourceFail=rxAt=txAt=stale=0;
 jpegReceived=callbacks=lastComposed=0;posting=trying=getting=connecting=shown=relayLive=false;joining=inviting=null;old=null;mode=kind='';
 $('invite').hidden=$('end').hidden=$('newPair').hidden=true;$('pause').disabled=true;
 delete $('count').dataset.n;$('count').textContent='0 người xem';$('mobileCount').textContent='';$('pairStatus').textContent='';$('qr').removeAttribute('src');$('code').textContent='';$('address').textContent='';$('ttl').textContent='';$('pin').value='';$('copy').disabled=true;invite=null;$('dialog').close();
}
function finish(msg='Phiên đã kết thúc'){
 stopped=true;disconnect();$('stats').textContent='Đã ngắt luồng';
 screen(msg,host?'Chọn Đổi nguồn để mở phiên mới.':'Xin mã mới từ người trình chiếu.',false,!host)
}
function paused(val){
 invalidateMeasure()
 if(mode==='jpeg'&&val)trackSerial++
 hold=val;playout?.suspend(val);lastComposed=0;old=null;$('pause').innerHTML=icon(val?'play':'pause')+(val?'Xem tiếp':'Tạm dừng')
 if(val){lastFrame=0;video.pause();$('label').textContent='Tạm dừng tại máy'}
 else if(video.srcObject){rxAt=performance.now();shown=false;video.play().catch(()=>{})}else if(watch)shown=false
}
$('pause').onclick=()=>paused(!hold);
$('full').onclick=async()=>{
 try{if(document.fullscreenElement)await document.exitFullscreen();else if(document.body.requestFullscreen)await document.body.requestFullscreen();else video.webkitEnterFullscreen()}
 catch{$('hint').textContent='Hãy xoay ngang điện thoại để xem toàn màn hình.'}
}
$('source').onclick=()=>pop('sources');$('end').onclick=()=>pop('confirm')
$('stop').onclick=async()=>{
 if(!host||pageHidden)return
 // A pending /new has no room grant yet. Cancel local consent immediately,
 // but keep its command serialized until the reply/timeout settles.
 if(pendingOpen&&pendingOpen.generation===generation&&!watch){
  finish('Đã hủy mở phiên')
  $('end').disabled=$('stop').disabled=true
  return
 }
 if(!watch)return
 const command=beginHostCommand();if(!command)return
 const n=generation
 try{await api('stop',watch);if(n===generation)finish()}
 catch(e){if(n===generation){if([403,410].includes(e.status))finish();else{$('dialog').close();screen('Chưa xác nhận dừng','Hãy thử lại hoặc dừng relay tại laptop.',true)}}}
 finally{endHostCommand(command)}
}
$('leave').onclick=()=>{if(host){pop('confirm');return}if(watch)api('leave',watch).catch(()=>{});finish('Bạn đã rời phiên')}
addEventListener('pagehide',()=>{
 if(pageHidden)return
 const grant=watch,action=host?'/stop':'/leave'
 pageHidden=true
 // Invalidate even with no grant: /new or /join may still return one.
 // Clear all playback and pairing UI before bfcache can snapshot the page.
 finish();stats=[]
 if(grant)fetch(action,{method:'POST',keepalive:true,headers:{'X-P09':'1','X-Cast':grant}}).catch(()=>{})
})
addEventListener('pageshow',()=>{
 // bfcache restores a CLOSED page, never renews a grant or restarts media.
 // A pending command remains locked until its response/timeout settles.
 pageHidden=false
})
function clearInvite(message){
 invite=null
 $('qr').removeAttribute('src')
 $('code').textContent=$('address').textContent=''
 $('copy').disabled=true
 $('ttl').textContent=message
}
async function inviteUsers(){
 if(!host||!watch||inviting)return;
 const command=beginHostCommand();if(!command)return
 const n=generation,request={};inviting=request;
 try{
  const result=await api('invite',watch);
  if(n!==generation||inviting!==request||!watch)return;
  invite=result;$('copy').disabled=false;expires=Date.now()+invite.seconds*1000;$('qr').src=invite.qr;
  $('address').textContent=invite.base;$('code').textContent=invite.code;$('copy').textContent='Sao chép liên kết';
  $('lanNote').textContent=invite.base.startsWith('https:')?'Cùng Wi-Fi, quét QR hoặc nhập địa chỉ và mã. Chỉ có quyền xem.':'Thử trên laptop này. Bật chế độ Wi-Fi trong LAN.md để mời điện thoại.'
  $('ttl').textContent='Còn 120 giây';pop('invitation')
 }catch(e){if(n===generation&&inviting===request){if([403,410].includes(e.status))finish();else screen('Không tạo được mã','Kiểm tra phiên trên laptop.',true)}}
 finally{if(inviting===request)inviting=null;endHostCommand(command)}
}
$('renew').onclick=$('invite').onclick=inviteUsers;
$('copy').onclick=async()=>{try{await navigator.clipboard.writeText(invite.url);$('copy').textContent='Đã sao chép'}catch{$('copy').textContent='Dùng mã bên trên'}}
setInterval(()=>{if(invite){let n=Math.ceil((expires-Date.now())/1000);if(n<=0)clearInvite('Mã đã hết hạn');else $('ttl').textContent='Còn '+n+' giây'}},500)
$('settings').onclick=()=>{ $('sizeControl').hidden=!pub||mode!=='rtc';$('exitViewer').hidden=host||!watch;pop('metrics') };
$('exitViewer').onclick=()=>$('leave').click()
$('export').onclick=()=>{
 if(!stats.length)return;
 const u=URL.createObjectURL(new Blob([[Object.keys(stats[0]),...stats.map(Object.values)].map(x=>x.join(',')).join('\n')],{type:'text/csv'}));
 const a=document.createElement('a');a.href=u;a.download='P09-stats.csv';a.click();setTimeout(()=>URL.revokeObjectURL(u),5000)
}
async function join(code){
 if(pageHidden||host||!code||watch||joining)return;
 const n=generation,request={};joining=request;
 try{
  const result=await api('join','',{code});
  if(n!==generation||joining!==request){
   // A grant awarded to an abandoned request must not occupy a viewer slot.
   if(result.token)api('leave',result.token).catch(()=>{});return;
  }
  watch=result.token
  if(typeof result.viewer==='string'&&/^[0-9a-f]{6}$/.test(result.viewer))$('viewMode').textContent='Máy '+result.viewer+' · Chỉ xem'
  $('pin').value='';stopped=false;generation++;stats=[];screen('Đang kết nối…');tick()
 }catch(e){if(n===generation&&joining===request){
  $('pin').value='';screen('Chưa thể tham gia',({410:'Mã đã hết hạn. Xin mã mới.',409:'Phiên đã đủ người xem.',403:'Mã không khớp. Kiểm tra lại.',429:'Hãy chờ một phút rồi thử lại.'})[e.status]||'Kiểm tra Wi-Fi của lớp.',false,true)
 }}finally{if(joining===request)joining=null}
}
$('entry').onsubmit=e=>{e.preventDefault();join($('pin').value.trim())}
async function offer(pc,token){
 const o=await pc.createOffer();await pc.setLocalDescription(o)
 if(pc.iceGatheringState!=='complete')await new Promise(ok=>{pc.onicegatheringstatechange=()=>{if(pc.iceGatheringState==='complete')ok()};setTimeout(ok,850)})
 let sdp=pc.localDescription.sdp
 const a=await api('rtc',token,{sdp}, {},6000)
 // Chromium otherwise begins with a very small estimate even on loopback.
 if(pc===tx)a.sdp=a.sdp.replace(/(a=fmtp:\d+ [^\r\n]*packetization-mode=1[^\r\n]*)/g,'$1;x-google-start-bitrate=6000')
 // For a VP8-only synthetic publisher use a startup budget as for AVC.
 // Keep the original answer for the normal H.264 path and all receivers.
 if(pc===tx&&!/ H264\/90000/i.test(a.sdp)){
  const m=a.sdp.match(/^a=rtpmap:(\d+) VP8\/90000[^\r\n]*/im)
  if(m){
   const fmt=new RegExp('^a=fmtp:'+m[1]+' [^\\r\\n]*','m')
   a.sdp=fmt.test(a.sdp)?a.sdp.replace(fmt,'$&;x-google-start-bitrate=4000'):
     a.sdp.replace(m[0],m[0]+'\r\na=fmtp:'+m[1]+' x-google-start-bitrate=4000')
  }
 }
 await pc.setRemoteDescription({type:'answer',sdp:a.sdp})
}
function bitrate(h){return h===1440?15000000:h===1080?8000000:4000000}
async function sendRTC(){
 if(connecting||!pub||sourceFail>=7)return;connecting=true;const n=generation;
 tx?.close();txAt=performance.now()
 try{
  const pc=tx=new RTCPeerConnection({iceServers:[]})
  stream.getVideoTracks()[0].contentHint='motion';const tr=pc.addTransceiver(stream.getVideoTracks()[0],{direction:'sendonly',streams:[stream],sendEncodings:[{maxBitrate:bitrate(canvas.height)}]})
  const codecs=RTCRtpSender.getCapabilities('video').codecs;
  const avc=codecs.filter(c=>c.mimeType==='video/H264'&&c.sdpFmtpLine?.includes('packetization-mode=1'))
  const vp=codecs.filter(c=>c.mimeType==='video/VP8')
  if(tr.setCodecPreferences&&(avc.length+vp.length))tr.setCodecPreferences(sourceFail>=2&&vp.length?vp:[...avc,...vp])
  await offer(pc,pub)
  let params=tr.sender.getParameters();params.degradationPreference='maintain-resolution'
  await tr.sender.setParameters(params).catch(()=>{})
 }catch{if(generation===n){tx?.close();tx=null;sourceFail++}}
 finally{if(generation===n)connecting=false}
}
async function receive(epoch){
 if(trying||failed>=8||!watch)return
 const n=generation;trying=true;clearMedia();rxAt=performance.now();failed++;grantEpoch=epoch;
 let pc;
 try{
  pc=rx=new RTCPeerConnection({iceServers:[]})
  pc.addTransceiver('video',{direction:'recvonly'})
  pc.ontrack=e=>{if(rx===pc)attachReceiver(pc,e.receiver,e.track)}
  await offer(pc,watch)
 }catch(e){if(generation===n){
  if([403,410].includes(e.status))finish();else if(rx===pc)clearMedia();
 }}
 finally{if(n===generation)trying=false}
}
function resize(){
 canvas.height=mode==='jpeg'?720:Number($('size').value);canvas.width=canvas.height*16/9
 const sender=tx?.getSenders()[0];if(sender){let p=sender.getParameters();if(p.encodings?.length){p.encodings[0].maxBitrate=bitrate(canvas.height);sender.setParameters(p).catch(()=>{})}}
}
$('size').onchange=()=>{if(canvas&&pub)resize()}
function supportsSyntheticRTC(){
 return typeof RTCPeerConnection==='function' &&
  typeof document.createElement('canvas').captureStream==='function'
}
function simulate(){
 const n=generation;canvas=document.createElement('canvas');resize()
 const draw=testCard(canvas);draw()
 let seq=0,next=0,jpegPeriod=1000/15
 if(mode==='rtc'){
  // Capability preflight runs before opening a relay room. A runtime failure
  // still flows through start()'s cleanup under the room-bound grant.
  stream=canvas.captureStream(typeof CanvasCaptureMediaStreamTrack!=='undefined' &&
   'requestFrame' in CanvasCaptureMediaStreamTrack.prototype?0:30);sendRTC()
 }
 function render(t){
  if(n!==generation)return
  animation=requestAnimationFrame(render)
  if(t+1<next||t-lastStatus>3000)return;
  let interval=mode==='rtc'?1000/30:jpegPeriod
  next+=Math.max(1,Math.floor((t+1-next)/interval)+1)*interval
  draw();if(mode==='rtc')stream?.getVideoTracks()[0].requestFrame?.()
  if(mode==='jpeg'&&!posting){
   posting=true;canvas.toBlob(async b=>{
    if(n!==generation)return
    try{if(b){jpegPeriod=Math.max(1000/15,b.size/1000);await api('frame',pub,b,{'X-Seq':String(++seq)},1700)}}catch{}finally{if(n===generation)posting=false}
   },'image/jpeg',.78)
  }
 }
 animation=requestAnimationFrame(render)
}
async function pull(n){
 if(getting||stale>=14)return;getting=true
 try{
 while(n===generation&&watch&&mode==='jpeg'&&stale<14){
  if(hold||stale||(!relayLive&&lastStatus)){await sleep(120);continue}
  const serial=trackSerial
  const begin=performance.now()
  if(!hold&&!stale){
   try{
    const r=await api('latest',watch,{}, {'X-Seq':String(prevSeq),'X-Frame-Wait':'1'},1800)
    if(r.status===200){
     const b=await r.blob(),s=Number(r.headers.get('X-Seq'))
     if(n!==generation)return
     // No pending frame queue. Recheck the same session, heartbeat and
     // age after decode, including resume from a suspended browser tab.
     const current=()=>n===generation&&serial===trackSerial&&!hold&&!stale&&relayLive&&
      mode==='jpeg'&&performance.now()-lastStatus<3000&&performance.now()-begin<500
     if(!current()||!Number.isSafeInteger(s)||s<=prevSeq){await sleep(33);continue}
     jpegReceived++
     const u=URL.createObjectURL(b)
     try{
      const temp=new Image();temp.src=u;await temp.decode()
      if(!current()){URL.revokeObjectURL(u);await sleep(33);continue}
      still.src=u
     }catch{URL.revokeObjectURL(u);await sleep(80);continue}
     if(activeURL)URL.revokeObjectURL(activeURL);activeURL=u
     if(prevSeq)skips+=Math.max(0,s-prevSeq-1)
     prevSeq=s;bytes+=b.size;video.hidden=true;still.hidden=false;present()
    }
   }catch(e){
    if(generation!==n)return
    if([403,410].includes(e.status)){finish();return}
    await sleep(320)
   }
  }
  await sleep(Math.max(5,33-(performance.now()-begin)))
 }
 }finally{if(n===generation)getting=false}
}
async function start(k,m){
 if(globalThis.STEM_DESKTOP===true&&!globalThis.STEM_DESKTOP_READY)return
 const command=beginHostCommand();if(!command)return
 disconnect();stopped=false;const n=generation,request={generation:n};pendingOpen=request
 screen('Đang mở phiên…')
 // Allow canceling the pending open, not issuing another /new.
 $('end').hidden=false;$('end').disabled=$('stop').disabled=false
 try{
  if(k==='sim'&&m==='rtc'&&!supportsSyntheticRTC())m='jpeg'
  const v=await api('new',admin,{kind:k,mode:m,minutes:45})
  if(n!==generation||pageHidden||pendingOpen!==request){
   // The reply can arrive after pagehide/stop (including bfcache restore).
   // Revoke only the returned room grant; never use the relay administrator.
   // If the reply or cleanup cannot reach the relay, its host lease expires.
   if(typeof v?.watch==='string'&&v.watch)api('stop',v.watch).catch(()=>{})
   return
  }
  if(typeof v?.watch!=='string'||!v.watch)throw Error('Missing room grant')
  watch=v.watch;pub=v.source;kind=k;mode=m;stats=[];$('mode').value=m;lastStatus=performance.now();
  $('invite').hidden=$('end').hidden=false
  if(pub)simulate()
  else if(globalThis.STEM_DESKTOP===true){
   $('pairStatus').textContent='Bật Trình chiếu trên kính và đối chiếu dấu tin cậy.'
   $('newPair').hidden=$('invite').hidden=true
  }else{
   $('pairStatus').textContent='Địa chỉ relay: '+v.url+'\nMã ghép kính: '+v.pair+' · 120 giây'+(v.lan?'':'\nChỉ thử nội bộ máy này. Đọc LAN.md để kết nối kính.')
   $('newPair').hidden=false;pop('sources')
  }
  tick()
 }catch{if(n===generation){
  const abandoned=watch;finish('Không mở được phiên')
  // Source initialization failed after /new succeeded. Revoke only this room.
  if(abandoned)api('stop',abandoned).catch(()=>{})
 }}
 finally{
  if(pendingOpen===request)pendingOpen=null
  endHostCommand(command)
 }
}
$('newPair').onclick=async()=>{
 if(!watch||kind!=='unity'||$('newPair').hidden)return
 const command=beginHostCommand();if(!command)return
 const n=generation
 try{
  const o=await api('pair-code',watch)
  if(n===generation&&watch&&!$('newPair').hidden)
   $('pairStatus').textContent=$('pairStatus').textContent.split('\n')[0]+'\nMã ghép kính: '+o.pair+' · 120 giây'
 }catch(e){if(n===generation&&watch){if([403,410].includes(e.status))finish();else if(!$('newPair').hidden)$('pairStatus').textContent='Đã ghép kính hoặc phiên đã đóng.'}}
 finally{endHostCommand(command)}
}
$('demo').onclick=()=>start('sim',$('mode').value);$('device').onclick=()=>start('unity',$('mode').value);
$('retry').onclick=()=>{failed=sourceFail=stale=0;rxAt=txAt=0;relayLive=false;clearMedia();if(pub&&mode==='rtc')sendRTC();tick()}
let busyTick=false
function percentile(p){
 if(!statusTimes.length)return null
 const ordered=statusTimes.slice().sort((a,b)=>a-b)
 return ordered[Math.ceil(ordered.length*p)-1]
}
function reportReceiver(now){
 if(host||hold||!relayLive||stale||!stats.length||!statusTimes.length)return {}
 const r=stats[stats.length-1]
 if(!r.width||!r.height||now-r.ms>3000||r.mode!==mode||r.present_fps==null||r.mbps==null)return {}
 return {receiver:{width:r.width,height:r.height,fps:r.present_fps,mbps:r.mbps,drops:r.drops,rtt50:percentile(.5),rtt95:percentile(.95)}}
}
async function tick(){
 if(!watch||busyTick||stale>=14)return;busyTick=true
 const n=generation
 try{
  const sent=performance.now()
  let info=await api('status',watch,reportReceiver(sent), {},1600)
  if(n!==generation)return
  if(mode&&mode!==info.mode){clearMedia();prevSeq=0;failed=0;grantEpoch=0;old=null;shown=false}
  const now=performance.now();statusTimes.push(Math.max(0,Math.round(now-sent)))
  if(statusTimes.length>60)statusTimes.shift()
  info.rtt50=percentile(.5);info.rtt95=percentile(.95)
  stale=0;lastStatus=now;relayLive=info.live===true;mode=info.mode;kind=info.kind
  if($('count').dataset.n!==String(info.count)){
   $('count').dataset.n=String(info.count);$('count').innerHTML=icon('people')+' '+info.count+' người xem'
   $('mobileCount').textContent=info.count+' người xem'
  }
  const lesson=kind==='sim'?'Hệ tuần hoàn · Hình mô phỏng':'Trình chiếu từ kính'
  if($('lesson').textContent!==lesson)$('lesson').textContent=lesson
  if(info.paired&&kind==='unity'&&!$('newPair').hidden){$('pairStatus').textContent='Đã ghép kính';$('newPair').hidden=true}
  if(!info.live && (rx||activeURL||getting))clearMedia()
  if(mode==='jpeg')pull(n)
  else{
   if(pub){
    if(info.live)sourceFail=0;
    if(!info.live&&now-txAt>3400&&!connecting){
     if(tx)sourceFail++
     if(sourceFail>=3&&!shown){start('sim','jpeg');return}
     sendRTC()
    }
   }
   // A gap before decoding cannot be fixed by dropping the playout adapter.
   // Only use native fallback when the adapter is still getting fresh input.
   if(info.live&&playout&&!hold&&!document.hidden&&rx?.connectionState==='connected'&&
      now-Math.max(lastFrame,rxAt)>2300&&now-playout.lastReadAt<500)playout.fail()
   if(info.live&&info.codec&&(info.epoch!==grantEpoch||(!rx&&now-rxAt>800)||(['closed','failed','disconnected'].includes(rx?.connectionState)&&now-rxAt>900)||(!hold&&now-Math.max(lastFrame,rxAt)>3500)))receive(info.epoch)
  }
  if(now-lastFrame<1200&&lastFrame)failed=0
  if(!info.live||(!hold&&(!lastFrame||now-lastFrame>1900))){
   if(!info.paired)screen('Chờ ghép kính',host?globalThis.STEM_DESKTOP===true?'Bật trình chiếu trên kính.':'Mở Đổi nguồn để xem mã ghép kính.':'Chờ người trình chiếu bắt đầu.')
   else if(failed>=8||sourceFail>=7)screen('Không nhận được hình',host?'Thử lại hoặc chọn JPEG trong Đổi nguồn.':'Hãy xin người trình chiếu kiểm tra nguồn.',true)
   else screen(shown?'Đang kết nối lại…':'Đang nhận hình…',shown?'Kiểm tra Wi-Fi. Phiên còn hiệu lực sẽ tự nối lại.':'Chờ khung hình đầu tiên.',shown)
  }
  if(!hold)queueMeasure(info,n)
 }catch(e){
  if(n!==generation)return
  relayLive=false;
  if([403,410].includes(e.status)){finish();return}
  stale++;clearMedia();screen(stale>=14?'Không thể kết nối':'Đang kết nối lại…','Kiểm tra Wi-Fi hoặc xin mã mới.',true)
  if(stale>=14){tx?.close();tx=null}
 }finally{busyTick=false}
}
// Network restoration can occur after automatic retries have paused.
// Probe only a retained room grant. Never reopen, pair or rejoin implicitly.
addEventListener('online',()=>{
 if(pageHidden||stopped||!watch||busyTick)return
 if(stale>=14)stale=13
 return tick()
})
setInterval(tick,950)
function fmt(v){return v==null||!isFinite(v)?'—':Number(v.toFixed(2))}
async function measure(info,n,request){
 let packet=null,outbound=null,source=null
 if(mode==='rtc'&&rx){
  const pc=rx;const reports=await pc.getStats().catch(()=>[])
  if(pc!==rx||n!==generation)return
  reports.forEach(v=>{if(v.type==='inbound-rtp'&&v.kind==='video')packet=v})
 }
 if(mode==='rtc'&&tx){
  const sender=tx, reports=await sender.getStats().catch(()=>new Map())
  if(sender!==tx||n!==generation)return
  reports.forEach(v=>{if(v.type==='outbound-rtp'&&v.kind==='video')outbound=v})
  if(outbound)source=reports.get(outbound.mediaSourceId)
 }
 // A retired peer, pause, retry or disconnected session cannot publish samples.
 if(request&&(pendingMeasure!==request||hold||n!==generation))return
 const now=performance.now()
 const quality=mode==='rtc'?video.getVideoPlaybackQuality?.():null
 let cur={time:now,sourceId:outbound?.id,input:source?.frames,encoded:outbound?.framesEncoded,sent:outbound?.framesSent,callbacks,playbackDrop:quality?.droppedVideoFrames,playbackTotal:quality?.totalVideoFrames,
  decoded:packet?.framesDecoded,read:playout?.read,written:playout?.sent,discard:playout?.discard,
  processor:playout?.processorDrops,frames,bytes:packet?.bytesReceived??bytes,received:packet?.framesReceived??(mode==='jpeg'?jpegReceived:null),drop:packet?.framesDropped??skips,freeze:frozen}
 // A short tick is not a sample. Keep its time and counters in the next window.
 if(old&&now-old.time<900)return
 if(old){
  let dt=(now-old.time)/1000,render=mode==='rtc'&&!video.requestVideoFrameCallback?null:(frames-old.frames)/dt
  const delta=k=>cur[k]!=null&&old[k]!=null?cur[k]-old[k]:null
  const rate=k=>{const d=delta(k);return d==null||d<0||cur.sourceId!==old.sourceId?null:fmt(d/dt)}
  const row={input_fps:rate('input'),encode_fps:rate('encoded'),sent_fps:rate('sent'),decoded_fps:rate('decoded'),ms:Math.round(now),interval_ms:Math.round(dt*1000),kind,mode,codec:info.codec||'',width:mode==='jpeg'?still.naturalWidth:video.videoWidth,height:mode==='jpeg'?still.naturalHeight:video.videoHeight,
   received_fps:cur.received!=null&&old.received!=null?fmt((cur.received-old.received)/dt):null,present_fps:render==null?null:fmt(render),
   callback_fps:fmt((callbacks-old.callbacks)/dt),playback_drops:cur.playbackDrop!=null&&old.playbackDrop!=null?cur.playbackDrop-old.playbackDrop:null,drops:cur.drop-old.drop,freeze_500ms:cur.freeze-old.freeze,jitter_ms:packet?.jitter!=null?fmt(packet.jitter*1000):null,mbps:fmt((cur.bytes-old.bytes)*8/1e6/dt),viewers:info.count,thermal:null,xr_fps:null,e2e_ms:null,
   control_rtt_p50_ms:info.rtt50??null,control_rtt_p95_ms:info.rtt95??null,
   renderer:mode==='jpeg'?'jpeg':playout?'paced':'native',received_n:delta('received'),decoded_n:delta('decoded'),
   presented_n:render==null?null:delta('frames'),playback_total:delta('playbackTotal'),processor_drops:delta('processor'),
   pacer_read:delta('read'),pacer_sent:delta('written'),pacer_drops:delta('discard'),pacer_peak:playout?.peak??null}
  if(stats.length>=5400)stats.shift();stats.push(row)
  $('stats').textContent=(row.height?row.height+'p':'—')+'  ·  '+(row.present_fps??'—')+' fps  ·  '+(row.codec.replace('video/','')||'…')
  if(!$('dialog').open||$('metrics').hidden){old=cur;return}
  $('details').replaceChildren()
  for(let [label,value] of [['Đường truyền',mode==='rtc'?'WebRTC':'JPEG'],['Kích thước giải mã',row.width+' × '+row.height],['Băng thông nhận',row.mbps+' Mbps'],['Khung nhận / giây',row.received_fps??'—'],['Khung trình bày / giây',row.present_fps??'—'],['RTT điều khiển p50 / p95',row.control_rtt_p50_ms==null?'—':row.control_rtt_p50_ms+' / '+row.control_rtt_p95_ms+' ms'],['Jitter',row.jitter_ms==null?'—':row.jitter_ms+' ms'],['Rơi RTP / bỏ JPEG',row.drops],['Rơi khi phát video',row.playback_drops??'—'],['Phiên còn',Math.ceil(info.left/60)+' phút']]){
    let el=document.createElement('div'),b=document.createElement('b');b.textContent=value;el.append(label,b);$('details').append(el)
  }
 }
 old=cur
}
if(host)start('sim','rtc');else if(voucher)join(voucher)
