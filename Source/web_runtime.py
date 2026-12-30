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
copyfile(source.parent/'WebClips.cs',editor/'WebClips.cs')
copyfile(source.parent/'LegionWeb.cs',editor/'LegionWeb.cs')
# Some independent bundles reference Avatar even though the first hero only
# needs legacy animation. The linker sees just the initial scene.
(res.parent/'link.xml').write_text('<linker><assembly fullname="UnityEngine.AnimationModule"><type fullname="UnityEngine.Avatar" preserve="all"/></assembly></linker>\n',encoding='utf8')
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
        text=text.replace('var args=new string[0];','#if !UNITY_EDITOR\n        WebGLInput.captureAllKeyboardInput=false;\n#endif\n        var args=new string[0];')
    # The editor uses special placeholder objects for missing components.
    if p.name in ('HeroActor.cs','CombatDemo.cs','CombatUnit.cs'):
        import re
        def editor_missing(match):
            statement,lookup,kind,create=match.group(0),*match.groups()
            check=f'{lookup} is var found{kind} && found{kind} ? found{kind} : {create}'
            return f'#if UNITY_EDITOR\n{statement.replace(lookup+" ?? "+create,check)}\n#else\n{statement}\n#endif'
        text=re.sub(r'^.*?([\w.]*GetComponent<([A-Za-z]+)>\(\)) \?\? ([\w.]*AddComponent<\2>\(\)).*$',editor_missing,text,flags=re.M)
    p.write_text(text,'utf8')

# The isolated build only uses Unity's built-in bundle downloader.
import json
manifest=web/'Packages/manifest.json'
modules=json.loads(manifest.read_text(encoding='utf8'))
for key in ('assetbundle','unitywebrequest','unitywebrequestassetbundle'):
    modules['dependencies']['com.unity.modules.'+key]='1.0.0'
manifest.write_text(json.dumps(modules,indent=2)+'\n',encoding='utf8')
