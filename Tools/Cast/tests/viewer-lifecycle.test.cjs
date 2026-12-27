'use strict';
// Offline regression of the actual viewer script with deterministic DOM and transport
// doubles. This does not establish browser decoding, ICE, Unity or Wi-Fi performance.
const {test} = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(process.env.P09_VIEWER_APP || path.join(__dirname, '../viewer/app.js'), 'utf8');

function fixture() {
  const elements = new Map();
  const makeElement = () => ({
    hidden: false, disabled: false, dataset: {}, srcObject: null, paused: false,
    classList: {add() {}, remove() {}}, insertAdjacentHTML() {}, querySelectorAll() {return [];},
    removeAttribute(key) {delete this[key];}, close() {}, showModal() {}, replaceChildren() {}, append() {},
    pause() {this.paused = true;}, play() {this.paused = false; return Promise.resolve();},
  });
  const element = id => {
    if (!elements.has(id)) elements.set(id, makeElement());
    return elements.get(id);
  };
  class Peer {
    connectionState = 'connected';
    closed = false;
    close() {this.closed = true; this.connectionState = 'closed';}
    addTransceiver() {}
    async getStats() { return []; }
  }
  let now = 1000, status = {live: true, mode: 'rtc', kind: 'unity', paired: true, codec: '', epoch: 1, count: 3, left: 60};
  let statusError = false, latestCode = 204, onSleep = () => {};
  const context = vm.createContext({
    document: {body: makeElement(), getElementById: element, createElement: makeElement},
    location: {hash: ''}, history: {replaceState() {}}, URLSearchParams, Blob, AbortSignal,
    performance: {now: () => now}, RTCPeerConnection: Peer,
    addEventListener() {}, setInterval() {}, cancelAnimationFrame() {},
    setTimeout(fn) {queueMicrotask(() => {onSleep(); fn();});},
    URL: {revokeObjectURL() {}},
    fetch: async url => {
      if (url === '/status') {
        if (statusError) throw new Error('simulated network loss');
        return {ok: true, json: async () => status};
      }
      if (url === '/latest') return {ok: latestCode < 400, status: latestCode};
      throw new Error(`Unexpected mock request ${url}`);
    },
  });
  vm.runInContext(source, context, {filename: 'viewer/app.js'});
  const run = code => vm.runInContext(code, context);
  run("watch='test-grant'; mode='rtc'; kind='unity'");
  return {
    run, element, context, Peer, clock(ms) {now += ms;},
    status(patch) {status = {...status, ...patch};},
    networkError(value) {statusError = value;}, latest(value) {latestCode = value;},
    onSleep(fn) {onSleep = fn;},
  };
}

async function firstFrame(f) {
  await f.run('tick()');
  f.run('present(1)');
  assert.equal(f.element('screen').hidden, true, 'confirmed source plus new frame must be displayed');
}

test('late browser frame cannot turn a non-live source into live playback', async () => {
  const f = fixture();
  await firstFrame(f);
  f.status({live: false});
  f.clock(250);
  await f.run('tick()');
  assert.equal(f.element('screen').hidden, false);
  f.run('present(2)');
  assert.equal(f.element('screen').hidden, false, 'buffered frame must not dismiss reconnect status');
  assert.equal(f.run('frames'), 1, 'late frame is not a new live measurement');
});

test('network timeout requires fresh relay status before playback is marked live again', async () => {
  const f = fixture();
  await firstFrame(f);
  f.clock(250); f.networkError(true);
  await f.run('tick()');
  f.run('present(2)');
  assert.equal(f.element('screen').hidden, false);
  f.clock(250); f.networkError(false);
  await f.run('tick()');
  assert.equal(f.element('screen').hidden, false, 'a fresh status alone is not a new displayed frame');
  f.run('present(3)');
  assert.equal(f.element('screen').hidden, true);
});

test('receiver replacement detaches old decoded video and resets the per-peer frame baseline', async () => {
  const f = fixture();
  const peer = new f.Peer();
  f.context.previousPeer = peer;
  f.run('rx=previousPeer; video.srcObject={old:true}; lastFrame=1000; lastComposed=32; old={}; offer=async()=>{}');
  await f.run('receive(2)');
  assert.equal(peer.closed, true);
  assert.equal(f.element('video').srcObject, null);
  assert.equal(f.run('lastFrame'), 0);
  assert.equal(f.run('lastComposed'), 0);
  assert.equal(f.run('old'), null);
  assert.equal(f.run('grantEpoch'), 2);
});

for (const code of [403, 410]) {
  test(`JPEG ${code} revokes the session immediately without waiting for /status`, async () => {
    const f = fixture();
    f.latest(code);
    f.run("mode='jpeg'; still.src='blob:old'; still.hidden=false");
    // Prevent the pre-fix loop from hanging the negative-control run.
    f.onSleep(() => f.run('generation++'));
    await f.run('pull(generation)');
    assert.equal(f.run('watch'), '');
    assert.equal(f.run('stopped'), true);
    assert.equal(f.element('still').hidden, true);
    assert.equal(f.element('still').src, undefined);
  });
}

test('revoked RTC offer clears old grants and video immediately', async () => {
  const f = fixture();
  f.run('video.srcObject={old:true}; offer=async()=>{throw Object.assign(new Error("revoked"),{status:410})}');
  await f.run('receive(2)');
  assert.equal(f.run('watch'), '');
  assert.equal(f.run('stopped'), true);
  assert.equal(f.element('video').srcObject, null);
});

test('exhausted heartbeat retries detach the receiver without auto-pairing', async () => {
  const f = fixture();
  const peer = new f.Peer();
  f.context.previousPeer = peer;
  f.run('rx=previousPeer; video.srcObject={old:true}; stale=13');
  f.networkError(true);
  await f.run('tick()');
  assert.equal(peer.closed, true);
  assert.equal(f.element('video').srcObject, null);
  assert.equal(f.run('rx'), null);
  assert.equal(f.run('stale'), 14);
  assert.equal(f.run('watch'), 'test-grant', 'manual retry may still use the same grant until expiry');
});

test('duplicate guest join submissions do not consume multiple classroom slots', async () => {
  const f = fixture();
  f.run("watch=''; tick=async()=>{}; let joinCalls=0,resolveJoin; api=()=>{joinCalls++;return new Promise(ok=>{resolveJoin=ok})}");
  const first=f.run("join('12345678')");
  const second=f.run("join('12345678')");
  assert.equal(f.run('joinCalls'),1);
  f.run("resolveJoin({token:'guest-grant'})");
  await Promise.all([first,second]);
  assert.equal(f.run('watch'),'guest-grant');
  assert.equal(f.element('pin').value,'');
  await f.run("join('87654321')");
  assert.equal(f.run('joinCalls'),1);
});

test('a late join grant after leaving is returned to relay without resurrecting the session', async () => {
  const f=fixture();
  f.run("watch=''; tick=async()=>{}; let resolveJoin,returned=[]; api=(path,token)=>path==='join'?new Promise(ok=>{resolveJoin=ok}):(returned.push([path,token]),Promise.resolve({}))");
  const pending=f.run("join('12345678')");
  f.run("finish('Closed')");
  f.run("resolveJoin({token:'abandoned-grant'})");
  await pending;
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('stopped'),true);
  assert.equal(f.run('JSON.stringify(returned)'), '[["leave","abandoned-grant"]]');
});

test('a guest cannot request a classroom invite', async () => {
  const f=fixture();
  f.run("let calls=0; api=async()=>{calls++;return {}}");
  await f.run('inviteUsers()');
  assert.equal(f.run('calls'),0);
});

test('late QR invite after ending a session cannot reopen or restore its code', async () => {
  const f=fixture();
  f.run("host=true; let resolveInvite,inviteCalls=0; api=()=>{inviteCalls++;return new Promise(ok=>{resolveInvite=ok})}");
  const pending=f.run('inviteUsers()');
  const duplicate=f.run('inviteUsers()');
  assert.equal(f.run('inviteCalls'),1);
  f.run("finish('Closed')");
  f.run("resolveInvite({seconds:120,qr:'data:image/png;base64,test',base:'https://example.invalid',code:'12345678'})");
  await Promise.all([pending,duplicate]);
  assert.equal(f.element('code').textContent,'');
  assert.equal(f.element('qr').src,undefined);
  assert.equal(f.run('invite'),null);
  assert.equal(f.element('copy').disabled,true);
});
