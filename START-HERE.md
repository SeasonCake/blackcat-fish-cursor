# 黑猫 × 小鱼干 / Black Cat Fish Cursor

## 中文

**第一次运行**　将整个 ZIP 解压到固定且可写的目录，双击 `BlackCatFishCursor.exe`。默认开启弹性黑猫。请保留旁边的 `assets` 文件夹。右下角托盘里的小猫可能收在上箭头中。左键点击打开设置，右键切换模式，选择「退出」关闭程序。程序已运行时，再次双击 EXE 也能打开设置。

**只要小猫**　右键托盘图标选「仅弹性黑猫」，或在设置的「模式」中选择。绳子、挂环和挂件会一起隐藏，弹性风格和点击星光仍可调整。切回带挂件的模式会沿用上次的挂件和绳长。无需安装原生包。

**只挂小鱼干**　双击 `一键恢复指针.bat`。它会重载当前 Windows 光标并保存「仅挂小鱼干」。如果遇到指针异常，也可以在此文件夹中运行 `BlackCatFishCursor.exe --native`。「立即还原系统光标」只临时暂停，点设置里的「立即重试」回到原模式。要记住暂停状态，请直接选择「暂停」。若系统仍未恢复，先保存工作，再注销重新登录。

**挂件与动效**　设置里可以调光标大小、挂件大小、绳长和弹性。自定义挂件用透明 PNG，建议把挂点留在顶部中央，宽高各不超过 4096。程序会记住图片路径。若图片暂时无法读取，会先显示小鱼干。图片恢复后可点「立即重试」。

**开机自启**　在设置中勾选「开机自动启动」，移动目录后可点「修复自启路径」。若 Windows 已禁用自启，请在任务管理器的「启动应用」中启用。也可用 `开机自启-设置.bat` 或 `开机自启-取消.bat` 管理快捷方式。

**可选原生包**　只有想在程序退出后继续用黑猫光标时，才需要运行 `安装原生黑猫光标.bat`。它会修改当前用户的 17 种 Windows 光标，并在 `cursor-pack/backup-cursors.json` 备份原有方案。安装或还原会让托盘程序临时暂停，保留上次选择的模式。系统会直接引用文件，请保留整个目录。要卸载原生包，请在**当初安装的同一目录**运行 `还原系统光标.bat`，没有备份时会停止操作。

**升级或删除**　先退出托盘程序。升级时保留原来的 `settings.ini` 和 `cursor-pack/backup-cursors.json`，解压新版本到原目录。删除前先取消已设置的自启，若已装原生包，先用同一目录的还原脚本卸载。备份和设置可能含本机路径，请勿分享。

## English

Extract the complete ZIP to a writable folder. Run `BlackCatFishCursor.exe` and look for the cat in the system tray. Keep the assets folder next to the app. Left-click the cat or launch the EXE again to open Settings. Right-click for the menu. The interface is in Chinese.

| Tray label | Action |
| --- | --- |
| 弹性黑猫 + 挂小鱼干 | Elastic cat, click effects and swinging charm |
| 仅弹性黑猫 | Elastic cat without rope or charm. Click sparkles are optional. |
| 仅挂小鱼干 | Keep the current Windows pointer and add a charm |
| 暂停 / 退出 | Pause / exit |
| 弹性风格 | Stretch, tilt or rotate |
| 切换挂件 | Fish, fish bone or custom PNG |
| 点击星光特效 | Toggle click sparkles |
| 开机自动启动 | Start at login with `--startup`. A second login launch exits quietly. |
| 立即还原系统光标 / 立即重试 | Restore and pause temporarily / retry the saved mode |

Run `BlackCatFishCursor.exe --native` to reload your scheme and keep the charm. The optional Windows theme changes your current user's cursor settings. Only install it if you want the cat without the tray app. Run `安装原生黑猫光标.bat` to install, and `还原系统光标.bat` in the same folder to restore the original scheme. Keep that folder and its backup in place until restoration. The two startup scripts enable (设置) or disable (取消) a login shortcut for the current user.

For updates, exit the app and preserve your settings and cursor backup. Before deleting the folder, disable any startup shortcut and restore the previous theme if installed. Keep private settings and backups out of shared files.
