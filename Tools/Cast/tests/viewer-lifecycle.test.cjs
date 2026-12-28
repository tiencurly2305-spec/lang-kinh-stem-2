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
  const elements = new Map(), events = new Map();
  const makeElement = () => ({
    hidden: false, disabled: false, dataset: {}, srcObject: null, paused: false, textContent: "",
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
    addEventListener(name, fn) {events.set(name, fn);}, setInterval() {}, cancelAnimationFrame() {},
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
    run, element, context, Peer, events, clock(ms) {now += ms;},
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

test('only one host source-open request may be in flight', async () => {
  const f = fixture();
  f.run("host=true; tick=async()=>{}; let opens=0,pending=[]; api=(path)=>{if(path!=='new')throw Error(path); opens++; return new Promise(ok=>pending.push(ok))}");
  const first = f.run("start('unity','rtc')");
  const second = f.run("start('unity','jpeg')");
  const calls = f.run('opens');
  f.run("pending.forEach(ok=>ok({watch:'host-grant',source:'',pair:'12345678',url:'https://relay.invalid',lan:true}))");
  await Promise.all([first,second]);
  assert.equal(calls, 1, 'a late /new could revoke the newer room on the relay');
  assert.equal(f.run('mode'),'rtc');
  assert.equal(f.element('device').disabled,false);
});

test('pair-code renewal is serialized with opening and ending sessions', async () => {
  const f = fixture();
  f.run("host=true; tick=async()=>{}; let paths=[],pending=[]; api=(path)=>{paths.push(path);return new Promise(ok=>pending.push(ok))}");
  const renew = f.element('newPair').onclick();
  const duplicate = f.element('newPair').onclick();
  const change = f.run("start('unity','jpeg')");
  const calls = f.run('JSON.stringify(paths)');
  f.run("pending.forEach(ok=>ok({pair:'23456789',watch:'unexpected',source:'',url:'https://relay.invalid',lan:true}))");
  await Promise.all([renew,duplicate,change]);
  assert.equal(calls,'["pair-code"]','renewal must not modify a different room');
  assert.match(f.element('pairStatus').textContent,/23456789/);
  assert.equal(f.element('newPair').disabled,false);
});

test('late pair-code result cannot restore a closed room code', async () => {
  const f = fixture();
  f.run("host=true; let resolvePair; api=()=>new Promise(ok=>{resolvePair=ok})");
  const renew = f.element('newPair').onclick();
  f.run("finish('Closed')");
  f.run("resolvePair({pair:'23456789'})");
  await renew;
  assert.equal(f.element('pairStatus').textContent,'');
  assert.equal(f.run('watch'),'');
});

test('a pending stop cannot overlap a new host room', async () => {
  const f = fixture();
  f.run("host=true; tick=async()=>{}; let paths=[],pending=[]; api=(path)=>{paths.push(path);return new Promise(ok=>pending.push(ok))}");
  const end = f.element('stop').onclick();
  const change = f.run("start('unity','jpeg')");
  const calls = f.run('JSON.stringify(paths)');
  f.run("pending.forEach(ok=>ok({watch:'unexpected',source:'',pair:'12345678',url:'https://relay.invalid',lan:true}))");
  await Promise.all([end,change]);
  assert.equal(calls,'["stop"]');
  assert.equal(f.run('watch'),'');
  assert.equal(f.element('device').disabled,false);
});

test('host control lock is released after failed transport', async () => {
  const f = fixture();
  f.run("host=true; tick=async()=>{}; api=async()=>{throw Error('network')}");
  await f.run("start('unity','rtc')");
  assert.equal(f.run('hostCommand'),null);
  assert.equal(f.element('device').disabled,false);
  f.run("api=async()=>({watch:'new',source:'',pair:'12345678',url:'https://relay.invalid',lan:true})");
  await f.run("start('unity','jpeg')");
  assert.equal(f.run('watch'),'new');
});

test('QR invitation cannot race with opening another room', async () => {
  const f = fixture();
  f.run("host=true; tick=async()=>{}; let requests=[],pending=[]; api=(path)=>{requests.push(path);return new Promise(ok=>pending.push(ok))}");
  const invite = f.run('inviteUsers()');
  const change = f.run("start('unity','jpeg')");
  const calls=f.run('JSON.stringify(requests)');
  f.run("pending.forEach(ok=>ok({seconds:120,qr:'data:image/png;base64,test',base:'https://relay.invalid',code:'12345678',watch:'unwanted',source:'',pair:'12345678',url:'https://relay.invalid',lan:true}))");
  await Promise.all([invite,change]);
  assert.equal(calls,'["invite"]');
  assert.equal(f.run('watch'),'test-grant');
  assert.equal(f.element('device').disabled,false);
  assert.equal(f.element('code').textContent,'12345678');
});

test('pair-code response does not overwrite confirmed pairing', async () => {
  const f = fixture();
  f.run("host=true; let resolvePair; api=()=>new Promise(ok=>{resolvePair=ok})");
  const pending=f.element('newPair').onclick();
  f.element('newPair').hidden=true;
  f.element('pairStatus').textContent='Đã ghép kính';
  f.run("resolvePair({pair:'23456789'})");
  await pending;
  assert.equal(f.element('pairStatus').textContent,'Đã ghép kính');
});

test('guest cannot invoke host source, stop or pair-code endpoints', async () => {
  const f = fixture();
  f.run("let calls=0; api=async()=>{calls++;return {}}");
  await Promise.all([f.run("start('unity','rtc')"), f.element('stop').onclick(), f.element('newPair').onclick()]);
  assert.equal(f.run('calls'),0);
  assert.equal(f.run('watch'),'test-grant');
});


for (const [endpoint, control] of [['stop','stop'], ['invite','invite'], ['pair-code','newPair']]) {
  test(endpoint+' uses the current room grant, never the relay administrator', async () => {
    const f = fixture();
    f.run("host=true; let requests=[]; api=async(path, token)=>{requests.push([path,token]); return {pair:'23456789',seconds:120,base:'https://relay.invalid',code:'12345678',qr:'data:image/png;base64,test'}}");
    await f.element(control).onclick();
    assert.equal(f.run('JSON.stringify(requests)'), JSON.stringify([[endpoint,'test-grant']]));
  });
  test(endpoint+' clears revoked grant without opening or mutating another room', async () => {
    const f = fixture();
    f.run("host=true; let requests=[]; api=async(path, token)=>{requests.push([path,token]); throw Object.assign(Error('revoked'),{status:403})}");
    await f.element(control).onclick();
    assert.equal(f.run('watch'), '');
    assert.equal(f.run('hostCommand'), null);
    assert.equal(f.run('JSON.stringify(requests)'), JSON.stringify([[endpoint,'test-grant']]));
  });
}
for (const host of [true,false]) {
  test((host?'host':'guest')+' pagehide releases only its own room grant', () => {
    const f = fixture(), requests=[];
    f.run("host="+host);
    f.context.fetch = async (path, opts) => {requests.push([path, opts.headers['X-Cast']]);};
    f.events.get('pagehide')();
    assert.deepEqual(requests, [[host?'/stop':'/leave','test-grant']]);
  });
}

const deferredTurn = () => new Promise(ok => setImmediate(ok));
test('stalled RTC statistics cannot block heartbeat, stale-media clearing, or reconnect', async () => {
  const f=fixture(), peer=new f.Peer();
  let release, reads=0;
  peer.getStats=()=>{reads++;return new Promise(ok=>{release=ok})};
  f.context.previousPeer=peer;
  f.run("rx=previousPeer; rxAt=1000; video.srcObject={old:true}");
  const pending=f.run('tick()');
  await deferredTurn();
  assert.equal(reads,1);
  f.status({live:false});
  f.clock(250);
  await f.run('tick()');
  const snapshot={live:f.run('relayLive'),closed:peer.closed,media:f.element('video').srcObject};
  release([]);
  await pending;
  await deferredTurn();
  assert.deepEqual(snapshot,{live:false,closed:true,media:null});
});
test('statistics errors do not masquerade as transport failure', async () => {
  const f=fixture();
  f.run("measure=async()=>{throw Error('stats unavailable')}");
  await f.run('tick()');
  await deferredTurn();
  assert.equal(f.run('relayLive'),true);
  assert.equal(f.run('stale'),0);
  assert.equal(f.run('watch'),'test-grant');
});
test('one pending statistics sample per receiver; replacement releases measurement slot', async () => {
  const f=fixture();
  f.run("let reads=0,releases=[]; measure=async()=>{reads++;await new Promise(ok=>releases.push(ok))}");
  const first=f.run('tick()');
  await deferredTurn();
  f.clock(1000);
  await f.run('tick()');
  assert.equal(f.run('reads'),1);
  f.run('clearMedia()');
  f.clock(1000);
  await f.run('tick()');
  const readsAfterReplacement=f.run('reads');
  f.run('releases.forEach(ok=>ok())');
  await first;
  await deferredTurn();
  assert.equal(readsAfterReplacement,2);
});
test('late RTC statistics cannot update metrics for a paused session', async () => {
  const f=fixture(), peer=new f.Peer();
  let release;
  peer.getStats=()=>new Promise(ok=>{release=ok});
  f.context.previousPeer=peer;
  f.run("rx=previousPeer; rxAt=1000; old=null");
  const pending=f.run('tick()');
  await deferredTurn();
  f.run('paused(true)');
  release([]);
  await pending;
  await deferredTurn();
  assert.equal(f.run('old'),null);
});
test('browser without canvas capture opens JPEG simulation directly, not an unusable RTC room', async () => {
  const f=fixture();
  f.run("host=true; tick=async()=>{}; let opened=[]; simulate=()=>{}; api=async(path,token,body)=>{opened.push([path,body.mode]); return {watch:'host-grant',source:'synthetic-source',pair:'',url:'https://relay.invalid',lan:true}}");
  await f.run("start('sim','rtc')");
  assert.equal(f.run('JSON.stringify(opened)'),'[["new","jpeg"]]');
  assert.equal(f.run('mode'),'jpeg');
});
test('failed synthetic initialization retires only the just-created room grant', async () => {
  const f=fixture();
  f.run("host=true; tick=async()=>{}; simulate=()=>{throw Error('capture failed')}; let calls=[]; api=async(path,token)=>{calls.push([path,token]);return {watch:'fresh-grant',source:'synthetic-source'}}");
  await f.run("start('sim','jpeg')");
  await deferredTurn();
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('JSON.stringify(calls)'),'[["new",null],["stop","fresh-grant"]]');
});
