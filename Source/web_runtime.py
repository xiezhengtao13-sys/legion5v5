"""Copy the desktop runtime into a separate WebGL scene project."""
import sys
from pathlib import Path
from shutil import copyfile

web=Path(sys.argv[1]).resolve()
source=Path(__file__).resolve().parent/'Runtime'
runtime=web/'Assets/Game/Runtime'
if not (web/'Assets/Game/Scenes/Legion5v5.unity').is_file():
    raise SystemExit('Expected a copy of the Unity scene project')
if runtime.resolve()==source.resolve():
    raise SystemExit('Use a separate WebGL project')
runtime.mkdir(exist_ok=True,parents=True)
res=web/'Assets/Resources'
res.mkdir(exist_ok=True)
copyfile(sys.argv[2],res/'LegionUI.ttf')
editor=web/'Assets/Editor'
editor.mkdir(exist_ok=True)
copyfile(source.parent/'LegionWeb.cs',editor/'LegionWeb.cs')
plugins=web/'Assets/Plugins/WebGL'
plugins.mkdir(exist_ok=True,parents=True)
copyfile(source.parent/'Legion.jslib',plugins/'Legion.jslib')
copyfile(source.parent/'WebPilot.cs',runtime/'WebPilot.cs')
for script in source.glob('*.cs'):
    p=runtime/script.name
    text=(source/p.name).read_text('utf-8-sig')
    text=text.replace('System.Environment.GetCommandLineArgs()', 'new string[0]').replace('Environment.GetCommandLineArgs()', 'new string[0]')
    text=text.replace('Font.CreateDynamicFontFromOSFont("Microsoft YaHei",20)','Resources.Load<Font>("LegionUI")')
    text=text.replace('Path.GetDirectoryName(Application.dataPath)','Application.persistentDataPath')
    if p.name=='MapLoadoutSelection.cs':
        text=text.replace('var args=new string[0];','WebGLInput.captureAllKeyboardInput=false;\n        var args=new string[0];')
    p.write_text(text,'utf8')
