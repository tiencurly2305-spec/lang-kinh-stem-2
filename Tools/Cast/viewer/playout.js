'use strict';

// One decoded frame per submit. The input stays owned by the WebRTC peer.
// The browser may own additional buffers. The application owns at most two
// outstanding frames, including the current write, and never clones pixels.
function pacedReceiver(input, fallback) {
  if (typeof MediaStreamTrackProcessor !== 'function' ||
      typeof MediaStreamTrackGenerator !== 'function') return null
  const interval = 1000 / 30
  const queue = []
  let processor, reader, writer, output
  let closed = false, writing = false, paused = false, raf = 0
  let due = -1, previous = -1
  const state = {
    track: null, lastReadAt: -Infinity, read: 0, sent: 0, discard: 0, peak: 0,
    get processorDrops() { return processor?.discardedFrames ?? null },
    stop, suspend, fail
  }
  try {
    output = new MediaStreamTrackGenerator({kind:'video'})
    processor = new MediaStreamTrackProcessor({track:input, maxBufferSize:2})
    reader = processor.readable.getReader()
    writer = output.writable.getWriter()
    state.track = output
  } catch {
    stop()
    return null
  }

  function discardOldest() {
    queue.shift().frame.close()
    state.discard++
  }
  function clear() {
    if (raf) cancelAnimationFrame(raf)
    raf = 0
    while (queue.length) discardOldest()
    due = previous = -1
  }
  function suspend(value) {
    if (closed || paused === value) return
    paused = value
    clear()
  }
  function stop() {
    if (closed) return
    closed = true
    clear()
    reader?.cancel().catch(()=>{})
    writer?.abort().catch(()=>{})
    output?.stop()
  }
  function fail() {
    if (closed) return
    stop()
    fallback()
  }
  function schedule() {
    if (!closed && !paused && !writing && !raf && queue.length)
      raf = requestAnimationFrame(paint)
  }
  async function paint(now) {
    raf = 0
    if (closed || paused) return
    // Do not replay old frames after tab suspension or a long compositor stall.
    const cutoff = performance.now() - 100
    while (queue.length && queue[0].at < cutoff) discardOldest()
    if (!queue.length) return
    if (due < 0) due = now + interval / 2
    // Align to display ticks. A full queue may release early. Bound phase
    // correction so a missed slot never causes a train of catch-up writes.
    if ((now + 6 < due && queue.length === 1) ||
        (previous >= 0 && now - previous < 12)) {
      schedule()
      return
    }
    previous = now
    due = Math.max(now + interval * .7, Math.min(now + interval * 1.3, due + interval))
    const {frame} = queue.shift()
    writing = true
    try {
      await writer.write(frame)
      state.sent++
    } catch {
      state.discard++
      fail()
    } finally {
      frame.close()
      writing = false
      schedule()
    }
  }
  async function pump() {
    try {
      while (!closed) {
        const {done,value} = await reader.read()
        if (done) { fail(); return }
        if (closed || paused) { value.close(); continue }
        state.read++
        const inFlight = writing ? 1 : 0
        if (queue.length + inFlight >= 2) discardOldest()
        state.lastReadAt = performance.now()
        queue.push({frame:value, at:state.lastReadAt})
        state.peak = Math.max(state.peak, queue.length + inFlight)
        schedule()
      }
    } catch { fail() }
  }
  pump()
  return state
}
