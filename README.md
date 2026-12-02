# 兰斯8 存读档助手 · RanceQuestSaveHelper

给《兰斯8 Quest / Magnum》的游戏内系统菜单加入 20 个存档槽和同进程读档。另附一个可拖动的 Windows 悬浮窗，与游戏内菜单共用槽位。

## 兼容版本

- Windows，使用系统内置的 .NET Framework 4.8。
- 已测试哈尼喵汉化 **2.082** 构建。安装器校验原版 AIN 和游戏程序，遇到未知版本或第三方脚本补丁会提示并停止。
- 浮窗通过 Windows 的「文档」位置和 `AliceStart.ini` 确定默认存档目录。游戏放在哪个盘均可。

受支持的原版 AIN SHA-256 为 `e82e1196e5635d1820b8b27977e9b78d257590022703f1494e28d0b02c6ac0a3`。

## 安装、恢复和卸载

1. 从 [最新 Release](https://github.com/Tequilasu/RanceQuestSaveHelper/releases/latest) 下载 `RanceQuestSaveHelper-1.3.0-Setup.exe`。ZIP 也包含安装器和独立卸载器。
2. 退出游戏。把安装器放到与 `RanceQuest.exe`、`AliceStart.ini` 同一目录，双击运行。也可在安装器里选择游戏目录。
3. 点 **安装 / 更新**，然后照常启动游戏。

安装器把原版脚本保存在 `RanceQuestSaveHelper-original.ain.bak`，把原版游戏程序保存在 `RanceQuest-original.exe`。通过平时的游戏快捷方式或 `RanceQuest.exe` 启动时，启动入口会同时打开游戏和助手。安装版移除旧版的 Windows 启动快捷方式。桌面上的「兰斯8 存读档助手」可用于游戏关闭时手动打开面板。

要还原，先退出游戏，再运行同一个安装器，点 **恢复原版**。原版 AIN 和游戏程序会按备份校验后恢复，助手的快捷方式会移除。手动存档槽和旧版备份文件会保留，再安装后可继续用。

要卸载，先退出游戏，再打开悬浮窗点「卸载」，或运行 Release 中的 `RanceQuestSaveHelper-1.3.0-Uninstall.exe`。独立卸载器可以从任意目录运行，也支持清理游戏已删除后留下的助手。如果只是移动了游戏，请先在卸载器里选择新的游戏目录。卸载器会校验并还原助手改过的游戏文件，删除助手的程序、隐藏设置、安装记录和快捷方式。

卸载会保留游戏存档和助手的存档备份。确认不再需要助手的备份后，可以删除 `%LOCALAPPDATA%\RanceQuestSaveHelper`。游戏目录中的安装器下载文件可自行删除。

## 怎么使用

- **保存当前进度**。进入游戏左下角「系统 → SAVE」，从 01–20 中选一个槽位。空槽会标明，覆盖旧档前会询问。任务地图可以保存当前地图进度。
- **原地读档**。点「系统 → LOAD」，选择已有槽位。城镇和任务地图会在同一游戏进程内重新载入。列表也保留「最近自动存档」。
- **悬浮窗**。拖住小浮钮或展开后的标题栏即可移动。用它备份现有普通档或中断档时，结果也会出现在游戏内列表。从浮窗读档会自动重启并进入所选存档。
- **本次隐藏**。点浮窗右上方的「本次隐藏」后，同一个游戏进程内浮窗一直隐藏。下次启动游戏恢复显示。
- **永久隐藏**。点「永久隐藏」后，重新启动游戏或重启电脑也会保持隐藏。要恢复，手动打开桌面上的「兰斯8 存读档助手」或 `%LOCALAPPDATA%\RanceQuestSaveHelper\RanceQuestSaveHelper.exe`，点击「显示」。
- 战斗回合以及没有系统菜单的剧情画面无法保存当前状态。任务地图的 SAVE 菜单仍可选择「中断并退出」。

## 构建

需要 Windows、.NET Framework 4.8、Node.js，以及 [sys4lang v0.10.0](https://github.com/kichikuou/sys4lang/releases/tag/v0.10.0) 的 `sys4c.exe` 和 `sys4dc.exe`。从 PowerShell 运行以下命令，传入自己游戏的原版 AIN 或安装器保留的原版备份。

```powershell
.\BuildRelease.ps1 -ToolDirectory 'C:\tools\sys4lang' -InputAin 'D:\RanceQuest\RanceQuestSaveHelper-original.ain.bak'
```

`dist` 会生成安装器、独立卸载器、ZIP 和 SHA-256 文件。发布包包含补丁差分及助手，不含原版 AIN、游戏资源或存档。
