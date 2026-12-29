"""Prepare an isolated WebGL project copy. Build references only; never delete a source clip."""
import json, re, struct, sys
from collections import Counter
from pathlib import Path
from shutil import copy2

def prepare(web, backup):
    if not (web/'web-copy.flag').is_file() or backup.exists():
        raise ValueError("Expected isolated project with web-copy.flag and new backup path")
    assets=web/'Assets'
    game=assets/'Game'
    scene=(game/'Scenes/Legion5v5.unity').read_text('utf8')
    roster=re.findall(r'^  - heroId: (\d+)\n    skinId: .+\n    weaponId: .+\n    heroName: .+\n    prefab: [^\n]+guid: ([a-f0-9]{32})',scene,re.M)
    heroes={guid:hero for hero,guid in roster}
    assert len(set(heroes.values()))==66
    assert set(re.findall(r'^ +animation: (\S+)',scene,re.M))=={'skill_q','skill_w','skill_e'}
    def guid(path):
        return re.search(r'^guid: (\w+)',Path(str(path)+'.meta').read_text('utf8'),re.M)[1]
    clips={guid(p):p.stem for p in game.rglob('*.anim')}
    stats=Counter()
    kept=set()
    edits={}
    seen=set()
    for p in assets.rglob('*.prefab'):
        key=guid(p)
        if key not in heroes:continue
        seen.add(key)
        hero=heroes[key]
        text=p.read_text('utf8')
        def trim(match):
            refs=re.findall(r'guid: (\w+)',match[0])
            names={clips.get(g) for g in refs}
            if not {'stand','skill_q','skill_w','skill_e'}<=names:return match[0]
            # Preserve both form variants, projectiles, summons and all named alias states.
            drop={'battlerun','huicheng','fall','hit','shengli','attack_bomb','battlehit_1','battlehit_2','battlehit_3'}
            if hero not in ('429','430','504','418'):
                drop.update(('attack2','attack3','attack4'))
            defaults=set(re.findall(r'm_Animation: .*?guid: (\w+)',text))
            def row(m):
                g=m[1];name=clips.get(g,'')
                if g not in defaults and (name in drop or name.startswith('new_attack')):
                    stats[name]+=1
                    return ''
                kept.add(g)
                return m[0]
            return re.sub(r'^  - \{fileID: 7400000, guid: (\w+), type: 2\}\n',row,match[0],flags=re.M)
        out=re.sub(r'  m_Animations:\n(?:  - \{fileID: 7400000, guid: \w+, type: 2\}\n)+',trim,text)
        if out!=text:edits[p]=out
    assert seen==set(heroes)
    print('hero prefabs',len(seen),'changed',len(edits),'references removed',sum(stats.values()),stats)
    print('remaining unique hero clips',len(kept))
    for p in (game/'Data').glob('*.json'):
        original=json.loads(p.read_text('utf8'))
        compact=json.dumps(original,ensure_ascii=False,separators=(',',':'))
        assert json.loads(compact)==original
        edits[p]=compact
    scaled=0
    for folder in [assets/'res/animation',assets/'res/effectres']:
        for png in folder.rglob('*.png'):
            with png.open('rb') as stream:
                stream.seek(16)
                w,h=struct.unpack('>II',stream.read(8))
            if max(w,h)<=256:continue
            meta=Path(str(png)+'.meta')
            data=meta.read_text('utf8')
            out=re.sub(r'(maxTextureSize: )(\d+)',lambda m:m[1]+str(min(256,int(m[2]))),data)
            if data!=out:
                edits[meta]=out
                scaled+=1
    print("256px texture cap",scaled)
    for path,text in edits.items():
        save=backup/path.relative_to(web)
        save.parent.mkdir(parents=True,exist_ok=True)
        copy2(path,save)
        path.write_text(text,'utf8')

if __name__=='__main__':
    prepare(Path(sys.argv[1]).resolve(),Path(sys.argv[2]).resolve())
