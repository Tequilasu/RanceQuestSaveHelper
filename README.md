# 兰斯8 存读档助手 · RanceQuestSaveHelper

给《兰斯8 Quest / Magnum》的游戏内系统菜单加入 20 个存档槽和同进程读档。另附一个可拖动的 Windows 悬浮窗，与游戏内菜单共用槽位。

## 兼容版本

- Windows，使用系统内置的 .NET Framework 4.8。
- 已测试哈尼喵汉化 **2.082** 构建。安装器核对原版 AIN 的 SHA-256，遇到未知版本或第三方脚本补丁会提示并停止。
- 浮窗通过 Windows 的「文档」位置和 `AliceStart.ini` 确定默认存档目录。游戏放在哪个盘均可。

受支持的原版 AIN SHA-256 为 `e82e1196e5635d1820b8b27977e9b78d257590022703f1494e28d0b02c6ac0a3`。

## 安装和恢复

1. 从 Releases 下载 `RanceQuestSaveHelper-1.1.0-Setup.exe`。ZIP 也包含同一个安装器。
2. 退出游戏。把安装器放到与 `RanceQuest.exe`、`AliceStart.ini` 同一目录，双击运行。也可在安装器里选择游戏目录。
3. 点 **安装 / 更新**，然后照常启动游戏。

安装器将原版脚本备份到游戏目录的 `RanceQuestSaveHelper-original.ain.bak`，并安装当前 Windows 用户的桌面和开机快捷方式。早期手工安装版可更新。若安装器提示旧助手仍在运行，从托盘退出旧助手后再试。

要还原，先退出游戏，再运行同一个安装器，点 **恢复原版**。原版 AIN 会按备份校验后恢复，助手的快捷方式会移除。手动存档槽和旧版备份文件会保留，再安装后可继续用。

## 怎么使用

- **保存当前进度**。进入游戏左下角「系统 → SAVE」，从 01–20 中选一个槽位。空槽会标明，覆盖旧档前会询问。任务地图可以保存当前地图进度。
- **原地读档**。点「系统 → LOAD」，选择已有槽位。城镇和任务地图会在同一游戏进程内重新载入。列表也保留「最近自动存档」。
- **悬浮窗**。拖住小浮钮或展开后的标题栏即可移动。用它备份现有普通档或中断档时，结果也会出现在游戏内列表。从浮窗读档会自动重启并进入所选存档。
- 战斗回合以及没有系统菜单的剧情画面无法保存当前状态。任务地图的 SAVE 菜单仍可选择「中断并退出」。

## 构建

需要 Windows、.NET Framework 4.8、Node.js，以及 [sys4lang v0.10.0](https://github.com/kichikuou/sys4lang/releases/tag/v0.10.0) 的 `sys4c.exe` 和 `sys4dc.exe`。从 PowerShell 运行以下命令，传入自己游戏的原版 AIN 或安装器保留的原版备份。

```powershell
.\BuildRelease.ps1 -ToolDirectory 'C:\tools\sys4lang' -InputAin 'D:\RanceQuest\RanceQuestSaveHelper-original.ain.bak'
```

`dist` 会生成独立安装器、ZIP 和 SHA-256 文件。发布包包含补丁差分及助手，不含原版 AIN、游戏资源或存档。
