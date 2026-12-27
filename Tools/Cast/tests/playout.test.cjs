// Inject a deterministic display clock and a mock video reader/writer. No browser flags.
const test = require('node:test')
const assert = require('node:assert/strict')
const vm = require('node:vm')
const fs = require('node:fs')
const src = fs.readFileSync('viewer/playout.js','utf8')
const settle = () => new Promise(resolve => setImmediate(resolve))
function rig() {
  let now=0, next=1, feed, resume, rejected=false, blocked=false, failures=0, closed=0
  const frames=[], submitted=[], ticks=new Map()
  const sandbox = {
    performance:{now:()=>now},
    requestAnimationFrame:fn=>{ticks.set(next,fn);return next++},
    cancelAnimationFrame:key=>ticks.delete(key),
    MediaStreamTrackProcessor:class {
      constructor(opts) {
        assert.equal(opts.maxBufferSize,2)
        this.discardedFrames=0
        this.readable={getReader:()=>({
          read:()=>new Promise(resolve=>{feed=resolve}),
          cancel:async()=>{if(feed)feed({done:true})}
        })}
      }
    },
    MediaStreamTrackGenerator:class {
      constructor() {
        this.writable={getWriter:()=>({
          write:async frame=>{
            if(rejected)throw Error('test write failure')
            if(blocked)await new Promise(resolve=>resume=resolve)
            submitted.push(frame.id)
          },
          abort:async()=>{if(resume)resume()}
        })}
      }
      stop(){closed++}
    }
  }
  vm.runInNewContext(src,sandbox)
  const state=sandbox.pacedReceiver({},()=>failures++)
  return {
    state,frames,submitted,sandbox,
    async input(ms) {
      now=ms
      const frame={id:frames.length,closed:0,close(){this.closed++}}
      frames.push(frame)
      feed({value:frame})
      await settle()
    },
    async redraw(ms) {
      now=ms
      const list=[...ticks.values()]
      ticks.clear()
      for(const fn of list)fn(ms)
      await settle()
    },
    block(){blocked=true},
    unblock(){blocked=false;resume()},
    reject(){rejected=true},
    async finish(expected=0){
      state.stop();state.stop();await settle()
      assert.equal(failures,expected)
      assert.equal(closed,1)
      assert.equal(ticks.size,0)
      assert.ok(state.peak<=2)
      assert.ok(frames.every(frame=>frame.closed===1))
      assert.equal(new Set(submitted).size,submitted.length)
      assert.deepEqual(submitted,[...submitted].sort((a,b)=>a-b))
    }
  }
}
for(const hz of [60,90,120])test('30 fps; '+hz+' Hz synthetic display with jitter',async()=>{
  const r=rig()
  let frame=0
  const offsets=[2,1,7,0,4,6,2,9,5,0]
  for(let t=0;t<10*hz+12;t++){
    const now=1000*t/hz,arrival=1000*frame/30+offsets[frame%10]
    if(frame<300&&arrival<=now){await r.input(arrival);frame++}
    await r.redraw(now)
  }
  assert.equal(frame,300)
  assert.equal(r.state.sent,300)
  assert.equal(r.state.discard,0)
  await r.finish()
})
test('slow writer retains only the newest waiting frame',async()=>{
  const r=rig();r.block()
  await r.input(0);await r.redraw(0);await r.redraw(17)
  for(let i=1;i<=12;i++)await r.input(i*30)
  assert.equal(r.state.discard,11)
  assert.equal(r.state.peak,2)
  r.unblock();await settle();await r.redraw(370)
  assert.deepEqual(r.submitted,[0,12])
  await r.finish()
})
test('expired frames and paused content never replay',async()=>{
  const r=rig()
  await r.input(0);await r.redraw(105)
  await r.input(125);r.state.suspend(true);await r.input(140)
  r.state.suspend(false);await r.input(200)
  await r.redraw(210);await r.redraw(227)
  assert.deepEqual(r.submitted,[3])
  await r.finish()
})
test('stop during write cancels scheduling',async()=>{
  const r=rig();r.block()
  await r.input(0);await r.redraw(0);await r.redraw(17)
  await r.input(35)
  await r.finish()
})
test('writer failure invokes fallback exactly once',async()=>{
  const r=rig();r.reject()
  await r.input(0);await r.redraw(0);await r.redraw(17)
  r.state.fail()
  assert.equal(r.state.discard,1)
  await r.finish(1)
})
test('unsupported and constructor error select direct video',async()=>{
  const r=rig()
  await r.finish()
  const s=r.sandbox
  s.MediaStreamTrackProcessor=undefined
  assert.equal(s.pacedReceiver({}),null)
  s.MediaStreamTrackProcessor=class {constructor(){throw Error('unsupported')}}
  assert.equal(s.pacedReceiver({}),null)
})
