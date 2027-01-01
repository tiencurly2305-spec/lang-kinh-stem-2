
;(() => {
 if(!host || globalThis.STEM_DESKTOP!==true)return
 globalThis.STEM_DESKTOP_READY=true
 document.body.classList.add('desktop')
 document.title='Lăng Kính STEM Desktop R4.2'
 const brand=document.querySelector('.brand span');if(brand)brand.textContent='CAST + AURA · Điều khiển lớp học'
 const panel=document.createElement('section')
 panel.id='desktopPanel'
 panel.innerHTML='<div class="desk-title"><div><h2>Trình chiếu lớp học · R4.2</h2><p id="dNet">Đang kiểm tra…</p></div><button id="dExit" class="danger">Tắt hệ thống</button></div><div class="desk-grid"><div><h3>CAST trực tiếp</h3><p id="dPair">Chưa chuẩn bị phiên.</p><label for="dMode">Đường truyền</label><select id="dMode"><option value="jpeg">JPEG · mặc định</option><option value="rtc">WebRTC · thử nghiệm H.264</option></select><div class="desk-buttons"><button class="prime" id="dOpen">Chuẩn bị ghép kính</button><button id="dDemo">Thử đường truyền</button><button id="dQR">Tạo mã QR xem</button></div><div id="dRequest" hidden><strong>Kính yêu cầu kết nối</strong><p id="dMark" role="alert"></p><p>Chỉ chấp nhận khi hai dấu trùng nhau. Không cần nhập mã trên kính.</p><label><input type="checkbox" id="dConsent"> Cho phép AURA gửi chủ đề học liệu</label><div class="desk-buttons"><button class="prime" id="dAccept">Đồng ý</button><button class="danger" id="dReject">Từ chối</button></div></div></div><div><h3>AURA · xử lý trên laptop</h3><p id="dAura">Chưa cấp quyền</p><label for="dModel">Mô hình (áp dụng khi chấp nhận)</label><select id="dModel"><option value="off">Thẻ ngoại tuyến · không cần Ollama</option><option value="qwen3:0.6b">Qwen3 0.6B · Ollama đã cài</option><option value="gemma3:1b">Gemma 3 1B · Ollama đã cài</option><option value="qwen3:4b">Qwen3 4B · Ollama đã cài</option></select><p>Không tải mô hình tự động. Nếu thiếu mô hình hoặc hết thời gian, trả thẻ học liệu. Không gửi camera/mic hay lệnh điều khiển.</p><button id="dAuraStop">Tắt AURA</button><h3 id="dViewTitle">Người xem (0/3)</h3><div id="dViewers"></div><button id="dRevoke">Ngắt mọi máy xem</button></div></div><p id="dError" role="status"></p>'
 document.querySelector('header').after(panel)
 $('dQR').onclick=()=>inviteUsers()
 $('dOpen').onclick=()=>start('unity',$('dMode').value)
 $('dDemo').onclick=()=>start('sim',$('dMode').value)
 let current=null,busy=false,stopping=false,initial=true
 const say=s=>{$('dError').textContent=s}
 async function refresh(){
  if(busy||stopping||pageHidden)return
  busy=true
  try{
   const epoch=generation
   const visibleInvite=invite
   const v=await api('desktop/status',admin)
   if(epoch!==generation)return
   if(initial&&!pageHidden&&!stopping){
    initial=false
    if(v.lan&&v.castState==='stopped'&&!watch&&!hostCommand){await start('unity',$('dMode').value);return}
   }
   if(pageHidden||stopping)return
   if(current?.id!==v.id)$('dConsent').checked=false
   current=v
   $('dNet').textContent=v.lan?'LAN HTTPS · tối đa 3 điện thoại ngoài laptop':'Chỉ máy này · chạy Cau-Hinh-WiFi.bat để chọn Wi-Fi riêng hoặc hotspot đã xác minh'
   $('dPair').textContent=({stopped:'Chưa chuẩn bị phiên',pending:'Chờ kính gửi yêu cầu / xác nhận',starting:'Đã ghép · đang chờ khung hình',ready:'Đang nhận hình',failed:'Gián đoạn · chờ kết nối lại'})[v.castState]??'Chưa rõ trạng thái CAST' 
   $('dMark').textContent=v.pending&&v.mark?v.device+' · '+v.mark:''
   $('invite').hidden=!v.paired||!watch
   $('dOpen').disabled=!!hostCommand||!!v.paired||!!v.pending
   $('dRequest').hidden=!v.pending||!watch||kind!=='unity'
   $('dAccept').disabled=!!v.waitingHeadset
   $('dAccept').textContent=v.waitingHeadset?'Chờ kính xác nhận':'Đồng ý'
   $('dReject').textContent=v.waitingHeadset?'Rút chấp nhận':'Từ chối'
   $('dConsent').disabled=!v.wantsAura||v.waitingHeadset
   if(!v.wantsAura)$('dConsent').checked=false
   $('dAura').textContent=({stopped:'Đang tắt',pending:'Đã chấp thuận · đang xếp hàng',starting:'Đang xác minh worker và TLS',ready:'Host HTTPS đã xác minh',failed:'AURA lỗi · CAST vẫn hoạt động'})[v.aura]+' · '+v.model+(v.auraReason==='model_unavailable_cards'?' · Model không khả dụng, dùng thẻ':v.provider&&v.provider!=='disabled'?' · '+({ready:'Model đã xác minh',checking:'Đang kiểm tra model',model_missing:'Thiếu model',model_too_large:'Model quá lớn',unavailable:'Ollama không khả dụng'})[v.provider]:'')
   if(invite&&visibleInvite===invite&&v.inviteActive===false)clearInvite('Cần tạo mã mới để mời thêm')
   $('dQR').disabled=!watch||!v.paired||!v.lan||v.viewers.length>=3
   $('dDemo').disabled=!!v.pending||v.paired&&kind==='unity'
   if(v.paired&&mode==='jpeg')$('dPair').textContent+=' · JPEG thích ứng'
   $('dAuraStop').disabled=['stopped','failed'].includes(v.aura)
   $('dViewTitle').textContent='Người xem ('+v.viewers.length+'/3)'
   const el=$('dViewers');el.replaceChildren()
   for(const item of v.viewers.slice().sort((a,b)=>a.id.localeCompare(b.id))){
    const p=document.createElement('p'),btn=document.createElement('button')
    const s=item.sample
    p.textContent='Máy '+item.id.slice(0,6)+' · '+(s?s.width+'×'+s.height+' · '+s.fps+' fps · '+s.mbps+' Mbps · RTT p50/p95 '+s.rtt50+'/'+s.rtt95+' ms · bỏ '+s.drops:'Chờ số liệu')+' '
    btn.textContent='Ngắt';btn.onclick=()=>act('viewer-revoke',{id:item.id})
    p.append(btn);el.append(p)
   }
   $('dRevoke').disabled=!watch
  }catch{say('Chưa nhận trạng thái hệ thống. Kiểm tra kết nối.')}
  finally{busy=false}
 }
 async function act(path,body={},authority=watch){
  if(!authority||pageHidden||stopping)return
  try{
   await api('desktop/'+path,authority,body)
   if(path==='viewer-revoke'&&authority===watch){
    inviting=null;clearInvite('Đã thu hồi mã')
    say('Đã ngắt. Tạo QR mới nếu cần mời thêm.')
   }else say('Đã cập nhật')
   await refresh();return true
  }
  catch{say('Yêu cầu không còn hợp lệ. Kiểm tra lại phiên.');return false}
 }
 $('dAccept').onclick=()=>current?.pending&&act('decision',{id:current.id,decision:'accept',model:$('dModel').value,aura:$('dConsent').checked})
 $('dReject').onclick=()=>current?.pending&&act('decision',{id:current.id,decision:'reject',model:'off',aura:false})
 $('dAuraStop').onclick=()=>act('aura-stop',{},admin)
 $('dRevoke').onclick=()=>act('viewer-revoke',{id:'all'})
 $('dExit').onclick=async()=>{
  if(stopping||!confirm('Dừng CAST, AURA và thu hồi mọi quyền xem?'))return
  stopping=true
  try{await api('desktop/shutdown',admin);finish('Đã tắt hệ thống');say('Đã gửi lệnh tắt. Có thể đóng trình duyệt.')}
  catch{stopping=false;say('Chưa xác nhận dừng. Hãy đóng phiên hoặc dừng EXE.')}
 }
 window.addEventListener('pagehide',()=>{current=null;$('dMark').textContent='';$('dConsent').checked=false;$('dRequest').hidden=true})
 setInterval(refresh,1000);refresh()
})()
