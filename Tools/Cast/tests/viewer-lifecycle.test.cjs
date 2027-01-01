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

// C08.13: lifecycle regression reproduced by independent QA on exact PR28.
// Use only synthetic room grants; never contact a real relay in these mocks.
function deferredOpen(f) {
  f.run("host=true; tick=async()=>{}; let calls=[],opens=[],stops=[],simCalls=0; simulate=()=>{simCalls++}; api=(path,token)=>{calls.push([path,token]); if(path==='new')return new Promise((ok,fail)=>opens.push({ok,fail})); if(path==='stop'){stops.push(token);return Promise.resolve({ended:true})} throw Error('unexpected request')}");
}
function openReply(f,index=0,grant='late-room',source='') {
  f.run("opens["+index+"].ok({watch:"+JSON.stringify(grant)+",source:"+JSON.stringify(source)+",pair:'12345678',url:'https://relay.invalid',lan:true})");
}
test('C08.13 QA repro: pagehide before deferred Unity /new ACK never resurrects watch', async () => {
  const f=fixture();deferredOpen(f);
  const pending=f.run("start('unity','jpeg')");
  assert.equal(f.run('watch'),'');
  f.events.get('pagehide')({persisted:false});
  openReply(f,0,'late-room');
  await pending;
  assert.deepEqual([f.run('watch'),f.run('pub'),f.run('stopped'),f.run('simCalls'),f.run('JSON.stringify(stops)')],['','',true,0,'["late-room"]']);
  assert.equal(f.element('pairStatus').textContent,'');
});
test('C08.13 bfcache: restore does not reopen, and an explicit new start waits for old ACK', async () => {
  const f=fixture();deferredOpen(f);
  const first=f.run("start('unity','jpeg')");
  f.events.get('pagehide')({persisted:true});
  f.events.get('pageshow')?.({persisted:true});
  await f.run("start('unity','rtc')"); // old /new still serialized
  assert.equal(f.run('opens.length'),1);
  openReply(f,0,'abandoned-room');
  await first;
  const closed=[f.run('watch'),f.run('stopped'),f.element('pairStatus').textContent,f.run('JSON.stringify(stops)')];
  const second=f.run("start('unity','rtc')");
  openReply(f,1,'fresh-room');
  await second;
  assert.deepEqual(closed,['',true,'','["abandoned-room"]']);
  assert.equal(f.run('watch'),'fresh-room');
  assert.equal(f.run('mode'),'rtc');
});
test('C08.13 stop is available during pending open and revokes eventual grant only', async () => {
  const f=fixture();deferredOpen(f);
  const pending=f.run("start('unity','jpeg')");
  const controls=[f.element('end').hidden,f.element('end').disabled,f.element('stop').disabled];
  await f.element('stop').onclick();
  const stopped=f.run('stopped');
  await f.run("start('unity','rtc')");
  assert.equal(f.run('opens.length'),1,'do not race two /new requests');
  openReply(f);
  await pending;
  assert.deepEqual(controls,[false,false,false]);
  assert.equal(stopped,true);
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('JSON.stringify(stops)'),'["late-room"]');
});
test('C08.13 late scoped stop ACK cannot close a subsequently opened room', async () => {
  const f=fixture();deferredOpen(f);
  f.run("let releaseOldStop; const oldAPI=api; api=(path,token,body)=>path==='stop'?(stops.push(token),new Promise(ok=>{releaseOldStop=ok})):oldAPI(path,token,body)");
  const first=f.run("start('unity','jpeg')");
  f.events.get('pagehide')({persisted:true});
  f.events.get('pageshow')?.({persisted:true});
  openReply(f,0,'old-room');await first;
  const second=f.run("start('unity','jpeg')");
  openReply(f,1,'new-room');await second;
  f.run('if(releaseOldStop)releaseOldStop({ended:true})');
  await deferredTurn();
  assert.equal(f.run('JSON.stringify(stops)'),'["old-room"]');
  assert.equal(f.run('watch'),'new-room');
  assert.equal(f.run('stopped'),false);
});
test('C08.13 pagehide active host clears media and codes before bfcache, no auto-resume', () => {
  const f=fixture(),calls=[];
  f.run("host=true; video.srcObject={old:true}; still.src='blob:old'; activeURL='blob:old'; invite={url:'https://relay.invalid'}; $('qr').src='data:image/png;base64,test'; $('code').textContent='12345678'");
  f.context.fetch=async(path,opts)=>{calls.push([path,opts.headers['X-Cast'],opts.keepalive])};
  f.events.get('pagehide')({persisted:true});
  f.events.get('pageshow')?.({persisted:true});
  assert.deepEqual(calls,[['/stop','test-grant',true]]);
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('invite'),null);
  assert.equal(f.element('video').srcObject,null);
  assert.equal(f.element('still').src,undefined);
  assert.equal(f.element('qr').src,undefined);
  assert.equal(f.element('code').textContent,'');
  assert.equal(f.run('stopped'),true);
});
test('C08.13 pending guest join on pagehide returns late viewer grant, never revives playback',async()=>{
  const f=fixture();
  f.run("watch=''; tick=async()=>{}; let resolveLate,returned=[]; api=(path,token)=>path==='join'?new Promise(ok=>{resolveLate=ok}):(returned.push([path,token]),Promise.resolve({}))");
  const pending=f.run("join('12345678')");
  f.events.get('pagehide')({persisted:true});
  f.events.get('pageshow')?.({persisted:true});
  f.run("resolveLate({token:'late-viewer'})");
  await pending;
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('JSON.stringify(returned)'),'[["leave","late-viewer"]]');
});
test('C08.13 pagehide blocks further host commands until pageshow',async()=>{
  const f=fixture();deferredOpen(f);f.run("watch=''");
  f.events.get('pagehide')({persisted:true});
  const blocked=f.run("start('unity','jpeg')");
  const count=f.run('opens.length');
  if(count)openReply(f,0,'unexpected-room'); // negative control must settle
  await blocked;
  assert.equal(count,0);
  assert.equal(f.run('watch'),'');
});
test('C08.13 failed late revocation is best-effort and does not revive abandoned room',async()=>{
  const f=fixture();deferredOpen(f);
  f.run("const original=api; api=(path,token,body)=>path==='stop'?(stops.push(token),Promise.reject(Error('offline'))):original(path,token,body)");
  const pending=f.run("start('unity','jpeg')");
  f.events.get('pagehide')({persisted:false});
  openReply(f);
  await pending;await deferredTurn();
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('JSON.stringify(stops)'),'["late-room"]');
  assert.equal(f.run('hostCommand'),null);
});
test('C08.13 canceled pending open that times out never clears later session',async()=>{
  const f=fixture();deferredOpen(f);
  const first=f.run("start('unity','jpeg')");
  f.events.get('pagehide')({persisted:true});
  f.events.get('pageshow')?.({persisted:true});
  f.run("opens[0].fail(Error('timeout'))");await first;
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('stopped'),true);
  const second=f.run("start('unity','rtc')");
  openReply(f,1,'fresh-room');await second;
  assert.equal(f.run('watch'),'fresh-room');
});

test('C08.13 late synthetic source grant cannot start camera-free simulation or playback',async()=>{
  const f=fixture();deferredOpen(f);
  const pending=f.run("start('sim','jpeg')");
  f.events.get('pagehide')({persisted:true});
  openReply(f,0,'late-sim-room','synthetic-source');
  await pending;
  assert.equal(f.run('simCalls'),0);
  assert.equal(f.run('pub'),'');
  assert.equal(f.run('watch'),'');
  assert.equal(f.run('JSON.stringify(stops)'),'["late-sim-room"]');
});

test('R42 online retries the current lease only and never reopens a closed room', async () => {
  const f=fixture();
  await firstFrame(f);
  f.run('stale=14; relayLive=false; clearMedia()');
  await f.events.get('online')();
  assert.equal(f.run('stale'),0);
  assert.equal(f.run('relayLive'),true);
  assert.equal(f.run('watch'),'test-grant');
  assert.equal(f.run('lastFrame'),0);
  f.events.get('pagehide')();
  f.run('tick=()=>{throw Error("stale grant")}');
  await f.events.get('online')();
  assert.equal(f.run('watch'),'');
});

test('R42 JPEG reader asks for fresh frames and drops a decode after a heartbeat gap',async()=>{
  const f=fixture();
  f.run("mode='jpeg';relayLive=true;lastStatus=performance.now();still.hidden=true");
  f.context.URL.createObjectURL=()=> 'blob:synthetic';
  let revoked=0,wait;
  f.context.URL.revokeObjectURL=()=>revoked++;
  f.context.Image=class {
    async decode(){f.clock(3400);}
  };
  f.context.fetch=async(url,options)=>{
    wait=options.headers['X-Frame-Wait'];
    return {ok:true,status:200,headers:{get:()=> '12'},blob:async()=>new Blob(['test'])};
  };
  f.onSleep(()=>f.run('generation++'));
  await f.run('pull(generation)');
  assert.equal(wait,'1');
  assert.equal(revoked,1);
  assert.equal(f.element('still').hidden,true);
  assert.equal(f.run('frames'),0);
});
