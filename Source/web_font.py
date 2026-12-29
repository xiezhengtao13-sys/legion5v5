"""fontTools: create a static web UI font from Noto Sans SC and this build's actual text."""
import sys, re
from pathlib import Path
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

web=Path(sys.argv[1])
points=set(range(32,256))|set(range(0x2000,0x2070))|set(range(0x3000,0x3040))|set(range(0xff01,0xff60))
for f in (web/'Assets/Game').rglob('*'):
    if f.suffix not in ('.cs','.json','.unity','.prefab'):continue
    text=f.read_text('utf8',errors='ignore')
    points.update(map(ord,set(text)))
    points.update(int(x,16) for x in re.findall(r'\\u([0-9A-Fa-f]{4})',text))
font=TTFont(sys.argv[2])
s=subset.Subsetter()
s.populate(unicodes=points)
s.subset(font)
if 'fvar' in font: instantiateVariableFont(font,{'wght':500},inplace=True)
font.save(sys.argv[3])
print('glyphs',len(font.getBestCmap()),'bytes',Path(sys.argv[3]).stat().st_size)
