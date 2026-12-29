# Legion 5v5 · 自由之战人机试玩

[浏览器试玩](https://xiezhengtao13-sys.github.io/legion5v5/) · [Windows x64 下载](https://github.com/xiezhengtao13-sys/legion5v5/releases/latest/download/Legion5v5-Windows-x64.zip)

单人控制一名英雄，与 4 名 AI 队友迎战 5 名 AI 对手。选择英雄和分路，跟随兵线推塔，摧毁对方主水晶获胜。可选简单、标准、困难三档难度，也可进入自由练习。对战在本机运行，无需账号，不含联机匹配。

![对局实机画面](docs/lane.png)

## 进入游戏

浏览器版请用支持 WebGL 2 的桌面浏览器，点击「开始试玩」，在选人页设置阵容和难度后点击「开始 5v5 人机对战」。需要键盘和鼠标。加载较慢或显存不足时，可以下载 Windows 版，完整解压后运行 Legion5v5.exe。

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

非官方重建版本，部分技能、装备时序、视野和 AI 判断采用近似实现。网页字体使用 Noto Sans SC，见 [SIL Open Font License](docs/OFL.txt)。游戏名称、美术和音效归相应权利人所有。
