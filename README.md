# Legion 5v5 · 自由之战人机试玩

[浏览器试玩](https://xiezhengtao13-sys.github.io/legion5v5/) · [Windows x64 下载](https://github.com/xiezhengtao13-sys/legion5v5/releases/latest/download/Legion5v5-Windows-x64.zip)

> **[版权声明](NOTICE.md)**　本项目为非官方学习项目，仅供参考与学习使用，不涉及任何商业价值，不用于任何商业用途。游戏名称、商标、角色、美术、音效等相关内容的版权及其他权利归原权利人所有。如有侵权，请通过 [GitHub Issues](https://github.com/xiezhengtao13-sys/legion5v5/issues/new) 联系，核实后将及时删除。

单人控制一名英雄，与 4 名 AI 队友迎战 5 名 AI 对手。选择英雄和分路，跟随兵线推塔，摧毁对方主水晶获胜。可选简单、标准、困难三档难度，也可进入自由练习。对战在本机运行，无需账号，不含联机匹配。

![对局实机画面](docs/lane.png)

## 网页版 v0.3.0

游戏运行资源由 93.4 MiB 降至 69.6 MiB。调整了网页副本的部分纹理尺寸，移除不参与本场景的备用动作引用，减少加载时的数据复制。WebAssembly 初始堆由 256 MiB 调整至 192 MiB，实际容量可随运行增长。可用 Node.js 22 或以上版本运行 `node Source/check_web.cjs` 和 `node Source/check_loader.cjs`，检查资源、输入指令、缓存与单块修复。

## 进入游戏

请使用支持 WebGL 2 的新版浏览器，点击「开始试玩」，在选人页设置阵容和难度后点击「开始 5v5 人机对战」。电脑支持键鼠，手机建议横屏全屏，并选用「玩家」界面。加载较慢或显存不足时，可以下载 Windows 版，完整解压后运行 Legion5v5.exe。

### 手机与平板

触屏设备默认启用「触控」和「流畅」，也可以用窗口下方的按钮手动切换。横屏效果最佳。手机浏览器需支持 WebGL 2、WebAssembly 和流式解压，实际表现取决于设备内存和浏览器。

- 左侧摇杆移动，松开停止。「普攻」选取附近可攻击的可见目标，按住可持续索敌。「停」中止追击。
- 点按 Q、W、E 自动选取目标，拖动改变技能方向与距离，松手施放，拖出红圈或拖至「取消」后松手撤销。按住技能可查看战场范围和锁定提示。按钮显示解锁等级或冷却时间，点「＋」升级。
- 高清为 1280 × 720。流畅模式上限为 30 帧，根据帧率在 960 × 540 和 768 × 432 之间调节。点窗口下方帧率查看当前分辨率和 WebAssembly 堆容量，后者不代表设备总内存占用。
- 首次加载时，游戏按 4 MiB 分块下载、校验并解压。浏览器允许本地缓存时，后续只需读取缓存或下载缺失分块。

### 键鼠

| 操作 | 按键 |
| --- | --- |
| 移动或攻击 / 停止 | 鼠标右键 / S |
| 技能 / 技能升级 | Q W E / Ctrl + 技能键 |
| 回城 / 商店 / 主动装备 | R / B / 1–6 |
| 购眼 / 插眼 / 扫描 | G / Z / X |
| 全图 / 跟随 / 缩放 | F / 空格 / 滚轮 |
| 战况 / 开发者界面 | F9 / F10 |
| 暂停 / 返回选人 | Esc / Tab |

## 仓库范围

- `docs` 用于 GitHub Pages，包含试玩页面和浏览器运行资源。
- `Source/Runtime` 和 `Source/Data` 收录桌面版的 Unity C# 对战逻辑、配置与测试代码。网页端沿用同一场景，改用内置中文字体、浏览器持久化路径并停用桌面命令行参数。
- `Source/LegionWeb.cs` 是 Unity 2022.3.62f3 的网页构建入口。仓库未附带可编辑的场景、美术工程、原始安装包或解包工具。直接试玩请使用上方链接。

## 部署与更新

将 Pages 的发布目录设为 main 分支的 `/docs`。本地预览可在仓库根目录运行 `python -m http.server 8080 --bind 127.0.0.1 --directory docs`，再打开 [本机试玩页](http://127.0.0.1:8080/)。加载器依赖安全上下文，请使用 HTTPS 或本机地址。

网页端修改只用于场景副本，Windows 下载包仍为 v0.1.0。已有完整场景工程时，在单独的工程副本上使用 `python Source/web_runtime.py <工程副本路径> <NotoSansSC.ttf路径>` 将运行脚本和字体写入副本。若要生成精简资源，先用 fontTools 和 `Source/web_font.py <工程副本路径> <NotoSansSC.ttf路径> <输出字体>` 生成字体，并将输出字体作为运行脚本的字体参数。将 `Source/WebClips.cs` 放到副本的 `Assets/Editor` 下，在副本根目录新建 `web-copy.flag`，执行一次 `WebClips.Optimize`。该步骤会改写动画资源，请勿对原始工程使用。再运行 `python Source/web_assets.py <工程副本路径> <新的备份目录>`，仅在隔离副本中筛选动画引用、精简配置并调整纹理导入设置。用 WebGL 目标执行 `LegionWeb.Build`，然后在仓库下执行 `python Source/package_web.py <工程副本路径>/Web/Build` 来打包浏览器资源。

非官方重建版本，部分技能、装备时序、视野和 AI 判断采用近似实现。网页字体使用 Noto Sans SC，见 [SIL Open Font License](docs/OFL.txt)。游戏名称、美术和音效归相应权利人所有。
