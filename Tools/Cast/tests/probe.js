// Only valid for the synthetic card and receiver running on the same Chromium clock.
()=>{
 const cv=document.createElement('canvas');cv.width=800;cv.height=32
 const ctx=cv.getContext('2d',{willReadFrequently:true})
 let n=0
 window.delays=[]
 function read(t,m){
  if(window.endProbe)return
  video.requestVideoFrameCallback(read)
  if(++n%6||video.videoHeight!==1080)return
  ctx.drawImage(video,560,1032,800,32,0,0,800,32)
  let row=ctx.getImageData(0,16,800,1).data, bits=0
  for(let i=0;i<25;i++)bits|=(row[(i*32+16)*4+1]>128?1:0)<<i
  let value=(bits&1048575)^((bits&1)*0xffffe)
  let delta=(Math.round(performance.timeOrigin+m.expectedDisplayTime)-value)&1048575
  window.delays.push([n,Math.round(t),delta,Number((bits>>>20)===value%31&&bits!==0)])
 }
 video.requestVideoFrameCallback(read)
}
