"""Drop the page's control path and close real RTC peers. No reload or manual retry."""
import os, shutil, sys, subprocess, tempfile, time, math
from pathlib import Path
from playwright.sync_api import sync_playwright

def log(*a): print(*a,flush=True)
def until(tab,cond,timeout=12000):
    tab.wait_for_function("()=>"+cond,timeout=timeout)

# Validate both the frame's coded timestamp and a subsequent change. The producer
# and receiver share this machine's clock. Does not measure physical display lag.
probe="""()=>{
 let obj=mode==='rtc'?video:still, size=mode==='rtc'?video.videoWidth:still.naturalWidth
 if(!size || !shown || !$('screen').hidden || (mode==='rtc'&&video.readyState<2))return false
 const k=size/1920
 const cv=document.createElement('canvas');cv.width=800;cv.height=32
 const ctx=cv.getContext('2d',{willReadFrequently:true})
 ctx.drawImage(obj,560*k,1032*k,800*k,32*k,0,0,800,32)
 const pixels=ctx.getImageData(0,16,800,1).data
 let bits=0
 for(let i=0;i<25;i++)bits|=(pixels[(i*32+16)*4+1]>128?1:0)<<i
 const stamp=(bits&1048575)^((bits&1)*0xffffe), age=(Math.floor(performance.timeOrigin+performance.now())-stamp)&1048575
 if(!bits || (bits>>>20)!==stamp%31 || age>1000)return false
 return stamp
}"""

def run(b,url):
    errors=[]
    def page(w,h):
        p=b.new_page(viewport={'width':w,'height':h})
        p.on('pageerror',lambda ex:errors.append(type(ex).__name__))
        return p
    host=page(1366,768)
    host.goto(url)
    until(host,"frames>10 && shown && !stale")
    for mode,cycles in [('rtc',6),('jpeg',6)]:
        if mode=='jpeg':
            host.click('#source')
            host.select_option('#mode','jpeg')
            host.click('#demo')
            until(host,"frames>10 && mode==='jpeg' && shown")
        host.click('#invite')
        until(host,'!!invite')
        link=host.evaluate('invite.url')
        host.click('#close')
        guest=page(390,844)
        guest.goto(link.split('#')[0])
        guest.fill('#pin',host.evaluate("invite.code==='11111111'?'22222222':'11111111'"))
        guest.click('#entry button')
        until(guest,"$('note').textContent.includes('khớp')")
        assert guest.evaluate('!watch&&!video.srcObject&&!activeURL')
        log(mode,'PASS incorrect code refused')
        guest.goto(link.replace('/#','/?join#'))
        until(guest,'shown && frames>10')
        for turn in range(cycles):
            who=['source','viewer','both'][turn%3]
            victims={'source':[host],'viewer':[guest],'both':[host,guest]}[who]
            for p in victims:
                p.context.set_offline(True)
                p.evaluate("()=>{tx?.close();rx?.close()}")
            start=time.monotonic()
            affected=[host,guest] if host in victims else [guest]
            for p in affected:
                until(p,"!$('screen').hidden && !video.srcObject && !activeURL && !still.hasAttribute('src')",4200)
            before=host.evaluate("frames")
            time.sleep(max(0,10-(time.monotonic()-start)))
            if who=='viewer': assert host.evaluate('frames')>before+15
            for p in affected:
                assert p.evaluate("!video.srcObject && !activeURL && !stopped && !!watch")
            counts=[p.evaluate('frames') for p in affected]
            back=time.monotonic()
            for p in victims:p.context.set_offline(False)
            for p,count in zip(affected,counts):
                until(p,"shown && !stopped && $('screen').hidden && frames>"+str(count),5000)
                first_ms=round((time.monotonic()-back)*1000)
                p.wait_for_function(probe,timeout=2000)
                log("pixel probe",mode,turn+1,"host" if p is host else "viewer","first_frame_ms",first_ms,
                    "fresh_ms",round((time.monotonic()-back)*1000))
                assert p.evaluate("mode")==mode
            ms=(time.monotonic()-back)*1000
            first=guest.evaluate(probe)
            guest.wait_for_function("old=>{let now=("+probe+")();return now&&now!==old}",arg=first,timeout=2000)
            if mode=='rtc':
                until(guest,"failed===0 && rx?.connectionState==='connected' && !stale")
                assert guest.evaluate('video.videoHeight===1080')
            log(mode,turn+1,who,'10 s -> fresh pixels in all affected pages ms',math.ceil(ms), 'PASS' if ms<=5000 else 'FAIL')
            assert ms<=5000
        guest.close()
        until(host,"$('count').dataset.n==='0'",5000)
        log(mode,'PASS close released slot')
        host.click('#end')
        host.click('#stop')
        until(host,"stopped && !watch && !video.srcObject && !activeURL")
    assert not errors,errors
    log('PASS same browser sessions, no reload, no user retries, no page errors')

if __name__=='__main__':
    with tempfile.TemporaryDirectory() as d, sync_playwright() as pw:
        control=Path(d)/'access'
        relay=subprocess.Popen([str(Path(sys.argv[1]).resolve()),'-port','8818'],
            env=dict(os.environ,P09_CONTROL_FILE=str(control)),stdout=subprocess.DEVNULL)
        try:
            for _ in range(100):
                if control.exists() and control.stat().st_size:break
                time.sleep(.05)
            browser=pw.chromium.launch(executable_path=os.getenv('CHROME') or shutil.which('chromium'),
                args=['--disable-background-timer-throttling','--disable-renderer-backgrounding',
                      '--disable-backgrounding-occluded-windows','--disable-background-networking'])
            log('Chromium',browser.version,'SIMULATED media, HTTP offline + RTCPeerConnection.close')
            run(browser,control.read_text().strip())
            browser.close()
        finally:
            relay.terminate()
            relay.wait(timeout=10)
