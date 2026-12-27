// Original animated test card. No camera, microphone, network asset or scientific model.
function testCard(canvas){
 const ctx=canvas.getContext('2d',{alpha:false}),base=document.createElement('canvas');
 let c=ctx,seq=0;
 function text(t,x,y,size,color='#effcff',weight=600,align='left'){
   c.fillStyle=color;c.font=weight+' '+size+'px "Segoe UI",Arial,sans-serif';c.textAlign=align;c.fillText(t,x,y)
 }
 function path(d,fill,stroke,w=1){
   let p=new Path2D(d);if(fill){c.fillStyle=fill;c.fill(p)}if(stroke){c.strokeStyle=stroke;c.lineWidth=w;c.stroke(p)}
 }
 function round(x,y,w,h,r,fill){c.fillStyle=fill;c.beginPath();c.roundRect(x,y,w,h,r);c.fill()}
 function gradient(x,y,x2,y2,...colors){let g=c.createLinearGradient(x,y,x2,y2);colors.forEach((s,i)=>g.addColorStop(i/(colors.length-1),s));return g}
 const labels=[
  ['Tĩnh mạch chủ trên',154,280,785,330],['Tâm nhĩ phải',154,407,808,463],
  ['Van ba lá',154,534,866,535],['Tâm thất phải',154,661,910,683],['Tĩnh mạch chủ dưới',154,788,813,763],
  ['Động mạch chủ',1766,245,1035,257],['Động mạch phổi',1766,373,1138,359],
  ['Tâm nhĩ trái',1766,501,1148,484],['Van hai lá',1766,629,1092,578],['Tâm thất trái',1766,757,1105,717]
 ];
 function build(){
  base.width=canvas.width;base.height=canvas.height;c=base.getContext('2d',{alpha:false});
  c.scale(base.width/1920,base.height/1080);
  let bg=c.createRadialGradient(966,473,38,966,493,1150);bg.addColorStop(0,'#195163');bg.addColorStop(.54,'#0e2f42');bg.addColorStop(1,'#081b2b');c.fillStyle=bg;c.fillRect(0,0,1920,1080);
  for(let x=8;x<1920;x+=36)for(let y=0;y<1080;y+=36){c.fillStyle='#7498ab33';c.fillRect(x,y,2,2)}
  for(const radius of [354,410,465]){c.strokeStyle='#70dcd81e';c.lineWidth=2;c.beginPath();c.arc(960,525,radius,0,Math.PI*2);c.stroke()}
  round(68,62,8,99,4,'#66e4e0');text('SINH HỌC    /    BÀI 16',98,91,28,'#81e8e4',700);text('Hệ tuần hoàn',96,151,54,'#fff',700)
  round(1436,67,410,62,31,'#173f50');text('SIMULATED   •   HÌNH THỬ',1641,107,25,'#8df4e4',700,'center');
  c.lineJoin='round';c.lineCap='round'
  const blue=gradient(736,310,1070,630,'#56cbec','#1775b3','#124377','#081e50');
  const red=gradient(900,280,1190,720,'#ff987a','#e5474d','#992440','#571d3d');
  function tube(d,w,c1,c2,c3){path(d,null,c1,w+9);path(d,null,c2,w);c.save();c.translate(-w*.19,0);path(d,null,c3,w*.21);c.restore()}
  const vein=(d,w)=>tube(d,w,'#0b305d','#267eb0','#62bade')
  const artery=(d,w)=>tube(d,w,'#87263d','#dc5553','#ff9281')
  vein('M772 214 Q811 351 781 443 L810 799',67);
  vein('M924 460 Q962 350 781 349 L688 367',49)
  for(let i=0;i<2;i++)artery('M1058 '+(429+i*58)+' Q1170 '+(437+i*52)+' 1240 '+(394+i*60),39)
  artery('M1010 320 Q957 245 906 177',37);artery('M1012 280 L1000 153',41);artery('M1028 257 Q1094 197 1100 172',34)
  artery('M914 461 C927 175 1109 186 1106 363 L1082 538',85)
  path('M810 385 C637 380 691 661 849 741 L1034 865 Q1187 945 1213 735 C1280 460 1133 394 987 432 Z',red,'#ff9484',5)
  path('M821 383 C671 344 673 556 795 577 Q889 561 932 492 L905 415 Z',blue,'#51a8d2',5)
  path('M1019 468 Q1110 359 1193 465 Q1251 552 1114 552 L1053 557 Z','#f77571','#ffaea1',5)
  path('M807 598 Q865 564 964 554 Q961 692 1109 846 Q880 765 807 598Z',blue,'#86d1f2',11)
  path('M1047 576 Q1256 477 1135 818 Q1071 770 1047 576Z','#661635','#ff9780',16)
  path('M1060 636 Q1112 693 1135 788 L1152 653 Q1110 681 1060 636Z','#d64659')
  vein('M936 528 C909 371 1077 367 1194 336',70)
  path('M824 531 L862 581 L870 535 L895 565 L916 517 M1047 544 L1088 594 L1107 537 L1131 578 L1164 534','#ffe2bb','#ffaf9b',5)
  path('M756 463 C657 647 883 776 1080 869 M1186 466 Q1288 598 1171 799',null,'#ffb4a975',8)
  for(const [t,x,y,u,v] of labels){
   let side=x<900,active=t==='Tâm thất trái',col=active?'#67f4e4':'#92cada';
   let bend=side?605:1315, end=side?532:1388
   path('M'+u+' '+v+' L'+bend+' '+y+' H'+end,null,col,2)
   c.fillStyle=col;c.beginPath();c.arc(u,v,7,0,2*Math.PI);c.fill()
   if(active)round(1402,y-40,396,80,17,'#66e7da')
   text(t,side?x:x-4,y+12,35,active?'#08323e':'#ecfaff',600,side?'left':'right')
  }
  round(68,933,1784,92,20,'#05121ed9')
  text('Tâm thất trái – H₂',109,993,38,'#a3f9ec',600)
  text(canvas.width+' × '+canvas.height,662,993,32,'#a2bfca')
  c=ctx
 }
 function draw(){
  if(base.width!==canvas.width||base.height!==canvas.height)build()
  c.drawImage(base,0,0);c.save();c.scale(canvas.width/1920,canvas.height/1080)
  let now=performance.now(),q=(now%1800)/1800;
  c.strokeStyle='#6bffea';c.lineWidth=5;c.beginPath();c.arc(1105,717,12+14*q,0,Math.PI*2);c.stroke()
  let y=695-q*280;round(1070+Math.cos(q*4)*30,y,17,17,9,'#fff5ba')
  round(508,979,121,4,2,'#294456');round(508+q*110,970,11,22,5,'#57e9dc')
  text('KHUNG  '+String(++seq).padStart(6,'0'),1017,993,30,'#b7d7e1',600)
  text(new Date().toISOString().slice(11,23)+' UTC',1805,993,37,'#ffffff',600,'right')
  // Timestamp-only test strip. Same-host probe decodes 20 ms bits + 5 check bits.
  let stamp=Math.floor(performance.timeOrigin+performance.now())&1048575
  // Keep upper test cells changing across keyframes. An unchanged block
  // can otherwise retain a pre-reconnect bit despite moving video.
  let code=stamp^((stamp&1)*0xffffe)
  let bits=code|((stamp%31)<<20)
  for(let i=0;i<25;i++){c.fillStyle=((bits>>>i)&1)?'#e6fffa':'#02060a';c.fillRect(560+32*i,1032,32,32)}
  c.restore()
 }
 return draw
}
