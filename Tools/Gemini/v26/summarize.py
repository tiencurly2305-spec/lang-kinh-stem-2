"""Summarize known synthetic stimuli only. A mismatch is not an automatic command."""
from pathlib import Path
import math, re, sys

def parse(log):
    lines=[]
    for line in log.read_text(encoding='utf8').splitlines():
        m=re.fullmatch(r'tts_ms=(\d+) asr_ms=(\d+) (.+?) -> (.*)',line)
        if m: lines.append((m[3],m[4],int(m[1]),int(m[2])))
        elif line.startswith('no endpoint: '): lines.append((line[13:],'',None,None))
    return lines

def report(label, rows, wanted):
    if len(rows)!=wanted: raise ValueError(label)
    correct=sum(a==b for a,b,*_ in rows)
    no_result=sum(not b for _,b,*_ in rows)
    print(f'{"PASS" if correct==wanted else "FAIL"} {label}: exact={correct}/{wanted} empty={no_result}, different={wanted-correct-no_result}')
    return correct

root=Path(sys.argv[1])
single=parse(root/'synthetic.log')
report('Vietnamese standalone commands',single[:30],30)
report('isolated VI/EN turn fixtures',single[30:50],20)
report('wake and distractor fixtures (all transcripts)',single[50:],10)
runs=[]
for i in range(1,4):
    rows=parse(root/f'wake-{i}.log')
    report(f'invocation + command trial {i}',rows,30)
    runs.extend(rows)
report('invocation + command total',runs,90)
report('alternate wording, polite suffix',parse(root/'polite.log'),30)
for col,label in [(2,'Piper generation'),(3,'Zipformer recognition')]:
    values=sorted(r[col] for j,r in enumerate(runs) if j%30!=0 and r[col]!=None)
    print(f'Linux x64 warm {label} only n={len(values)} p50={values[math.ceil(.50*len(values))-1]}ms p95={values[math.ceil(.95*len(values))-1]}ms')
print('NOT RUN HONOR playback, real speech, false wake/hour, latency end of speech to acoustic output')
