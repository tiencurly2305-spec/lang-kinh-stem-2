"""Summarize an annotated camera run. Never infer device acceptance from a CSV."""
import csv
import json
import math
import re
import sys
from pathlib import Path

FIELDS = Path(__file__).with_name('measurements.csv').read_text().strip().split(',')

def check(ok, why):
    if not ok:
        raise ValueError(why)

def summarize(rows):
    groups={}
    for n,row in enumerate(rows,2):
        check(set(row)==set(FIELDS) and None not in row.values(),f'columns at line {n}')
        check(re.fullmatch('[a-f0-9]{40}',row['source_sha']),f'SHA at line {n}')
        check(row['source'] in ('rgb','ar','marker') and row['eye'] in ('mono','left','right'),f'channel at line {n}')
        check(row['arcore'] in ('on','off') and row['device'].strip(),f'context at line {n}')
        digest=row['apk_sha256']
        check((row['source']=='marker' and not digest) or re.fullmatch('[a-f0-9]{64}',digest),f'APK at line {n}')
        w,h,r=map(int,(row['width_px'],row['height_px'],row['rotation_deg']))
        check(min(w,h)>0 and r in (0,90,180,270),f'geometry at line {n}')
        key=tuple(row[k] for k in FIELDS[:9])
        g=groups.setdefault(key,dict(frames=0,last=-1,pose_lost=0,anchors=0,errors=[],maxima=[0]*4))
        t=int(row['time_ms'])
        check(t>g['last'],f'out of order at line {n}')
        g['last']=t
        g['frames']+=1
        edges=[int(row[k]) for k in FIELDS[10:14]]
        check(min(edges)>=0 and sum(edges[:2])<=w and sum(edges[2:])<=h,f'edges at line {n}')
        for i,e in enumerate(edges):
            g['maxima'][i]=max(g['maxima'][i],e)
        pose,anchor=int(row['pose_valid']),int(row['anchor_valid'])
        check(0<=anchor<=pose<=1,f'inconsistent validity at line {n}')
        g['pose_lost']+=1-pose
        g['anchors']+=anchor
        coords=[row[k] for k in FIELDS[16:20]]
        if anchor:
            x,y,a,b=map(float,coords)
            check(0<=x<w and 0<=a<w and 0<=y<h and 0<=b<h,f'point at line {n}')
            g['errors'].append(math.hypot(x-a,y-b))
        else:
            check(not any(coords),f'points without anchor at line {n}')
    check(groups,'No measurements')
    output=[]
    for key,g in groups.items():
        errors=sorted(g.pop('errors'))
        maxima=g.pop('maxima')
        w,h=int(key[6]),int(key[7])
        output.append(dict(**dict(zip(FIELDS[:9],key)),frames=g['frames'],
            max_edges_px=dict(zip(('left','right','top','bottom'),maxima)),
            max_edge_percent=100*max(e/d for e,d in zip(maxima,(w,w,h,h))),
            invalid_pose_frames=g['pose_lost'],valid_anchor_frames=g['anchors'],
            anchor_p95_px=errors[math.ceil(.95*len(errors))-1] if errors else None,
            anchor_max_px=max(errors) if errors else None))
    return output

if __name__=='__main__':
    with open(sys.argv[1],encoding='utf-8-sig',newline='') as f:
        data=csv.DictReader(f)
        check(data.fieldnames==FIELDS,'Use measurements.csv header')
        print(json.dumps(summarize(data),ensure_ascii=False,indent=2,allow_nan=False))
