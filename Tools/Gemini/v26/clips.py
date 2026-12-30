"""Decode the actual committed clips. No playback or user recordings."""
import subprocess
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor

def decode(p):
    pcm = subprocess.run(['ffmpeg','-v','error','-xerror','-nostdin','-i',str(p),
                          '-map','0:a:0','-ac','1','-ar','22050','-f','s16le','pipe:1'],
                         check=True,capture_output=True).stdout
    if not any(pcm):
        raise ValueError('silence: '+p.name)
    return len(pcm)//2

files = list(Path('Assets/_Project/Resources/AURA/Voice').glob('*.ogg'))
if len(files)!=448:
    raise ValueError('clip count')
with ThreadPoolExecutor(max_workers=3) as pool:
    print('PASS 448/448 Ogg -> PCM mono, samples',sum(pool.map(decode,files)))
