const {test}=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
const card=fs.readFileSync('viewer/scene.js','utf8')
const encoder=Function('stamp',card.match(/let code=stamp[^\n]+\n  let bits=[^\n]+/)[0]+'\nreturn bits')
const decode=Function('bits','return '+fs.readFileSync('tests/probe.js','utf8').match(/let value=([^\n]+)/)[1])
test('all 20-bit timestamps round-trip, checksum rejects a stale 2048-ms cell',()=>{
 for(let i=0;i<1048576;i++){
  const bits=encoder(i)
  if(decode(bits)!==i||i%31!==(bits>>>20))assert.fail('stamp '+i)
  // Single high-cell damage must never be accepted with the original check.
  const bad=bits^2048
  if(decode(bad)%31===bad>>>20)assert.fail('stale bit '+i)
 }
})
