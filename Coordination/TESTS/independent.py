"""Verify a reviewer's detached signature. Never produces a GitHub approval."""
import argparse, hashlib, json, re, subprocess, sys
from pathlib import Path
from review import api

NAMESPACE='stem-review-v1'
REPO='tiencurly2305-spec/lang-kinh-stem-2'

def verify_binding(doc,pr,signer):
    expected=dict(repo=REPO,pr=pr['number'],head=pr['head']['sha'],base=pr['base']['sha'],
                  reviewer=signer,api='0.2')
    if any(doc.get(k)!=v for k,v in expected.items()):raise ValueError('Wrong PR, signer, API or commit')
    if pr['state']!='open' or not re.fullmatch('[A-Za-z0-9_.@-]{2,80}',signer):
        raise ValueError('Closed PR or invalid reviewer')
    if signer.casefold()==pr['user']['login'].casefold() or signer.casefold()==doc['author'].casefold():
        raise ValueError('Shared login or self-review')
    if doc['decision'] not in ('REPRODUCED','CHANGES_REQUESTED','BLOCKED'):
        raise ValueError('Invalid technical decision')
    for key in ('author','scope','tests','not_run','findings'):
        if not isinstance(doc.get(key),str) or not doc[key].strip():raise ValueError('Missing '+key)

def main():
    p=argparse.ArgumentParser()
    p.add_argument('pr',type=int)
    p.add_argument('report',type=Path)
    p.add_argument('log',type=Path)
    p.add_argument('--trust',type=Path,required=True)
    p.add_argument('--reviewer',required=True)
    args=p.parse_args()
    trust=args.trust.resolve(strict=True)
    if any((d/'.git').exists() for d in trust.parents) or trust.is_relative_to(Path(__file__).resolve().parents[1]):
        sys.exit('Use a private owner-managed trust file outside checkouts')
    raw=args.report.read_bytes()
    subprocess.run(['ssh-keygen','-Y','verify','-f',str(trust),'-I',args.reviewer,
                    '-n',NAMESPACE,'-s',str(args.report)+'.sig'],input=raw,check=True)
    doc=json.loads(raw)
    if doc['log_sha256']!=hashlib.sha256(args.log.read_bytes()).hexdigest():sys.exit('Wrong evidence')
    verify_binding(doc,api('pulls/'+str(args.pr)),args.reviewer)
    print('Authentic technical report:',doc['decision'],'- owner decision still required')
    if doc['decision']!='REPRODUCED':sys.exit(1)

if __name__=='__main__':main()
