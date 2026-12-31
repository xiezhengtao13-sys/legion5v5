"""Run with Python 3.10+ and the path to Unity's Web/Build directory."""
import gzip, hashlib, json, struct, sys
from pathlib import Path

def digest(data):
    return hashlib.sha256(data).hexdigest()

def verify_scene(path, looks, roster):
    """Reject stale Unity scene references before publishing hashed bundle URLs."""
    import UnityPy
    data=path.read_bytes()
    start,size,n=struct.unpack_from('<III',data,20)
    if not data.startswith(b'UnityWebData1.0') or data[32:32+n]!=b'data.unity3d':
        raise ValueError("Expected Unity WebGL data.unity3d")
    project=UnityPy.load(data[start:start+size])
    def field(value):
        raw=value.encode('utf8')
        return struct.pack('<I',len(raw))+raw+bytes(-len(raw)%4)
    def record(x):
        crc=int(roster[x['key']]['name'].split('-')[1].removesuffix('.bin'))
        return (b''.join(field(x[k]) for k in ('hero','skin','weapon','name'))
                +bytes(12)+struct.pack('<I',crc))
    expected=[(x,record(x)) for x in looks if x['hero']!='202']
    for obj in project.objects:
        if obj.type.name!='MonoBehaviour' or obj.byte_size<30000:
            continue
        raw=obj.get_raw_data()
        if expected[0][1][:24] not in raw:
            continue
        missing=[x['skin'] for x,signature in expected if signature not in raw]
        if not missing:
            print("Verified streamed loadouts",len(expected))
            return
        raise ValueError(f"Stale or missing scene entries ({len(missing)}): {missing[:4]}")
    raise ValueError("Loadout component missing from WebGL data")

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
    info={'format':4,'bytes':0,'loader':'loader-'+digest(js)[:16]+'.js'}
    (dest/info['loader']).write_bytes(js)
    for key,ext,mime in [('code','.wasm','application/wasm'),('framework','.framework.js','application/javascript'),('data','.data','application/octet-stream')]:
        data=(source/(prefix+ext)).read_bytes()
        if key=="framework":
            # Unity 2022 assumes a 60 Hz screen when converting target FPS to a RAF divisor.
            divisor=b"Browser.mainLoop.timingValue>1&&Browser.mainLoop.currentFrameNumber%Browser.mainLoop.timingValue!=0"
            if data.count(divisor)!=1: raise RuntimeError("Check WebGL frame pacing hook for this Unity version")
            data=data.replace(divisor,b'(window.skipLegionFrame?window.skipLegionFrame(performance.now()):'+divisor+b')')
            data=add_scheduler(data)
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
    bundles=source.parents[1]/"Heroes"
    folder=docs/"Heroes"
    folder.mkdir(exist_ok=True)
    roster={}
    for row in (bundles/"roster.txt").read_text().splitlines():
        name,crc=row.split()
        assert name.startswith("hero") and name[4:].isdigit() and crc.isdigit()
        body=(bundles/name).read_bytes()
        assert body.startswith(b"UnityFS")
        path=name+"-"+crc+".bin"
        (folder/path).write_bytes(body)
        roster[name[4:]]=dict(name=path,bytes=len(body),hash=digest(body))
    looks=json.loads((bundles/"looks.json").read_bytes())["looks"]
    assert len({x["hero"] for x in looks})==66
    assert len({x["skin"] for x in looks})==169
    assert {x["key"] for x in looks if x["hero"]!="202"}==set(roster)
    verify_scene(source/(prefix+'.data'),looks,roster)
    (folder/"looks.json").write_text(json.dumps(looks,ensure_ascii=False,separators=(",",":")),encoding="utf8")
    (folder/"index.json").write_text(json.dumps(roster,indent=2)+"\n",encoding="utf8")
    (folder/"gallery.jpg").write_bytes((bundles/"gallery.jpg").read_bytes())
    print("On demand",len(roster),sum(item["bytes"] for item in roster.values()))
    (docs/'build.json').write_text(json.dumps(info,indent=2)+'\n',encoding='utf8')

def add_scheduler(data):
    call=b'Browser.requestAnimationFrame(Browser.mainLoop.runner)'
    if data.count(call)!=1: raise RuntimeError("Check Unity WebGL RAF scheduler")
    return data.replace(call,b'(window.scheduleLegionFrame||Browser.requestAnimationFrame)(Browser.mainLoop.runner)')

if __name__=='__main__':
    package(Path(sys.argv[1]),Path(__file__).resolve().parents[1]/'docs')
