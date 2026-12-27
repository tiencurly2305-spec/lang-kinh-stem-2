const {test}=require('node:test')
const assert=require('node:assert/strict')
const vm=require('node:vm')
const fs=require('node:fs')
const file=fs.readFileSync('viewer/app.js','utf8')
const measure=file.slice(file.indexOf('function fmt('),file.lastIndexOf('if(host)start('))
test('an early stats tick retains counters until the next full sample',async()=>{
 const clock={now:0}
 const context={performance:{now:()=>clock.now},mode:'jpeg',kind:'sim',playout:null,jpegReceived:0,
  still:{naturalHeight:720,naturalWidth:1280},callbacks:0,frames:0,bytes:0,skips:0,
  frozen:0,stats:[],old:null,$:()=>({open:false})}
 vm.runInNewContext(measure,context)
 for (const ms of [0,950,1800,2850,3800]){
   clock.now=ms; context.frames=Math.round(ms*.03)
   await context.measure({count:1,codec:'JPEG'},0)
 }
 assert.equal(context.stats.reduce((n,s)=>n+s.interval_ms,0),3800)
 assert.equal(context.stats.reduce((n,s)=>n+s.presented_n,0),114)
})
test('outbound encode, receive, decode, and present are independent, no inferred XR',async()=>{
 const clock={now:0}
 const v={type:'outbound-rtp',kind:'video',id:'sender',mediaSourceId:'input',framesEncoded:0,framesSent:0}
 const r={type:'inbound-rtp',kind:'video',framesReceived:0,framesDecoded:0,framesDropped:0,bytesReceived:123}
 const source={frames:0}
 const ctx={performance:{now:()=>clock.now},mode:'rtc',kind:'sim',playout:null,generation:1,
  video:{requestVideoFrameCallback(){},videoHeight:1080,videoWidth:1920},callbacks:0,frames:0,bytes:0,skips:0,
  frozen:0,stats:[],old:null,$:()=>({open:false}),rx:{getStats:async()=>[r]},
  tx:{getStats:async()=>new Map([['v',v],['input',source]])}}
 vm.runInNewContext(measure,ctx)
 await ctx.measure({count:0},1)
 clock.now=1000
 source.frames=32;v.framesEncoded=31;v.framesSent=30;r.framesReceived=29;r.framesDecoded=28;ctx.frames=27
 await ctx.measure({count:0},1)
 const row=ctx.stats[0]
 assert.deepEqual([row.input_fps,row.encode_fps,row.sent_fps,row.received_fps,row.decoded_fps,row.present_fps,row.xr_fps,row.e2e_ms],[32,31,30,29,28,27,null,null])
 clock.now=2000;ctx.tx=null;await ctx.measure({count:0},1)
 assert.equal(ctx.stats[1].encode_fps,null)
})
