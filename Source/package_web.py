"""Run with Python 3.10+ and the path to Unity's Web/Build directory."""
import gzip, hashlib, json, sys
from pathlib import Path

def digest(data):
    return hashlib.sha256(data).hexdigest()

def package(source, docs):
    dest=docs/'Build'
    dest.mkdir(exist_ok=True)
    loader,=source.glob('*.loader.js')
    prefix=loader.name.removesuffix('.loader.js')
    js=loader.read_bytes()
    # Supply the already verified, uncompressed ArrayBuffer once. Avoid a Blob and a second fetch.
    hook=b'p(n="dataUrl"),e=c.fetchWithProgress'
    if js.count(hook)!=1: raise RuntimeError("Review Unity loader integration for this editor version")
    js=js.replace(hook,b'p(n="dataUrl"),e=c.takeVerifiedData||c.fetchWithProgress')
    info={'format':3,'bytes':0,'loader':'loader-'+digest(js)[:16]+'.js'}
    (dest/info['loader']).write_bytes(js)
    for key,ext,mime in [('code','.wasm','application/wasm'),('framework','.framework.js','application/javascript'),('data','.data','application/octet-stream')]:
        data=(source/(prefix+ext)).read_bytes()
        entry=info[key]={'size':len(data),'type':mime,'parts':[]}
        compressed=gzip.compress(data,compresslevel=6,mtime=0)
        step=4*1024**2
        for offset in range(0,len(compressed),step):
            buf=compressed[offset:offset+step]
            sha=digest(buf)
            name=f'{key}-{sha[:20]}.bin'
            (dest/name).write_bytes(buf)
            entry['parts'].append({'name':name,'bytes':len(buf),'hash':sha})
            info['bytes']+=len(buf)
        print(key,len(data),len(compressed))
    (docs/'build.json').write_text(json.dumps(info,indent=2)+'\n',encoding='utf8')

if __name__=='__main__':
    package(Path(sys.argv[1]),Path(__file__).resolve().parents[1]/'docs')
