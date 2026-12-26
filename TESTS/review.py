"""Read-only review guard. Does not approve or merge."""
import json, subprocess, sys

def api(path):
    return json.loads(subprocess.check_output(['gh','api','repos/tiencurly2305-spec/lang-kinh-stem-2/'+path]))

def blockers(pr,reviews,runs):
    sha=pr['head']['sha']
    if pr['state']!='open' or pr['draft'] or pr['mergeable'] is not True:
        yield 'PR not ready'
    if pr['base']['ref']=='main' and pr['head']['ref']!='develop':
        yield 'main requires develop'
    if any(l['name'] in ('BLOCKED','DEVICE-TEST-PENDING') for l in pr['labels']):
        yield 'Blocking label'
    latest={}
    for r in reviews:
        if r['state'] in ('APPROVED','CHANGES_REQUESTED','DISMISSED'):
            latest[r['user']['login']]=r
    if any(r['state']=='CHANGES_REQUESTED' for r in latest.values()):
        yield 'Changes requested'
    if not any(u!=pr['user']['login'] and r['commit_id']==sha and r['state']=='APPROVED'
               for u,r in latest.items()):
        yield 'No independent approval on this SHA'
    for name in ('contracts','unity'):
        matching=[r for r in runs if r['name']==name and r['app']['slug']=='github-actions' and r['head_sha']==sha]
        if not matching or max(matching,key=lambda r:r['id'])['conclusion']!='success':
            yield 'Missing successful check: '+name

if __name__=='__main__':
    path='pulls/'+str(int(sys.argv[1]))
    pr=api(path)
    reviews=api(path+'/reviews?per_page=100')
    checks=api('commits/'+pr['head']['sha']+'/check-runs?per_page=100')
    if len(reviews)>=100 or checks['total_count']>100:sys.exit('Manual review required for pagination')
    reasons=list(blockers(pr,reviews,checks['check_runs']))
    if api(path)['head']['sha']!=pr['head']['sha']:reasons.append('PR changed during review')
    if reasons:sys.exit('STOP\n'+'\n'.join(reasons))
    print('Preliminary checks only. Verify hardware logs and module owners before manual decision.')
