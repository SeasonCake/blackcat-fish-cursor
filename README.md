# 黑猫 × 小鱼干 · Black Cat Fish Cursor

给自己做了个小黑猫鼠标指针，感觉还挺可爱的，就放上来分享一下。

选字的时候它只露个头，小鱼干倒是整条都带上了。

**[下载 Windows 版](https://github.com/SeasonCake/blackcat-fish-cursor/releases/latest/download/BlackCatFishCursor-Windows.zip)**　·　**[下载 Mac 版](https://github.com/SeasonCake/blackcat-fish-cursor/releases/latest/download/BlackCatFishCursor-macOS.zip)**　·　[全部版本](https://github.com/SeasonCake/blackcat-fish-cursor/releases)

Windows 上，黑猫就是鼠标指针。Mac 上，黑猫跟在系统指针旁边。两边都可以只挂一条鱼。Windows 也能只留弹性黑猫。

On Windows the cat is your cursor. On Mac it follows the pointer. You can keep just the fish on either one.

[Windows 使用说明 / Quick start](START-HERE.md)　·　[Mac 使用说明 / Quick start](macOS/README.md)

![点击冒星星，划过菜单变猫爪，选字时小猫从光标旁边探头](preview/windows.gif)

*Windows 11 实录，半速播放 · Windows screen recording at half speed*

## Mac

macOS 13 及以上，支持 Apple 芯片和 Intel。打开应用，点菜单栏的小猫就能调挂件。[安装和构建说明](macOS/README.md)

![Mac 挂件层预览。黑猫、点击、猫爪、探头和只挂小鱼干](preview/mac.png)

## Windows


1. 下载上面的 ZIP，完整解压到有写入权限的目录。双击 `BlackCatFishCursor.exe`。日常运行无需 Python 或管理员权限。
2. 甩一下鼠标，急停，再按住鼠标主键。试试把指针移到链接上，或划选一行文字。
3. 左键点击任务栏托盘里的抱鱼黑猫调参数，设置中可开启「开机自动启动」。右键可以直接选果冻拉伸、Q 弹微倾或随向旋转。挂件可以换成鱼骨，也可以用你自己的透明 PNG。

| 想要的效果 | 在哪里选 |
| --- | --- |
| 整只猫会回弹，点一下有星光 | 托盘 → 弹性黑猫 + 挂小鱼干 |
| 只要弹性黑猫，隐藏绳子和挂件 | 托盘 → 仅弹性黑猫，星光可单独开关 |
| 保持自己的鼠标，只挂一条鱼 | 托盘 → 仅挂小鱼干 |
| 关掉挂件，仍用原生黑猫 | 先装可选原生包，再退出托盘程序 |

**随时恢复**　双击 `一键恢复指针.bat` 会重新载入当前 Windows 方案并切到「仅挂小鱼干」。`还原系统光标.bat` 专门用于卸载可选的原生包，两者用途不同。详见[恢复说明](START-HERE.md)。

### Windows quick start

Extract the entire release ZIP and run `BlackCatFishCursor.exe`. The tray menu is in Chinese. Left-click the cat to adjust the physics or enable login startup. Right-click for modes and charms. Choose **仅弹性黑猫** for the elastic cursor without a charm. Use **仅挂小鱼干** to keep your current pointer, or **暂停** to pause. The separate 17-role Windows theme is optional.

**Recovery**　Run `BlackCatFishCursor.exe --native` to reload your Windows scheme and keep the fish. Use `--quit` to close the tray app. See the [bilingual guide](START-HERE.md) for the optional theme and how to remove it.

## 挂件和指针

[鱼干与鱼骨的动画演示 / Charm demo](preview/play.gif) · [浅色与深色背景](preview/motion.gif) · [17 种原生光标](preview/cursor-sheet.png)

![弹性黑猫的静止、运动、按下和猫爪状态](preview/demo_1x.png)

## Windows 工作原理

- [Physics.cs](src/Physics.cs) 固定点击热点，用弹簧处理倾斜和按下反馈。绳子由六个相连的点组成，急停时鱼干会继续摆动。
- [VisiblePointer.cs](src/VisiblePointer.cs) 为当前标准角色绘制可见的 Windows 光标。绳子和鱼干在独立的可穿透窗口中绘制。弹性模式可能会临时改变其他应用里同一角色的系统指针。
- [ExitWatch.cs](src/ExitWatch.cs) 在弹性模式下启动一个恢复进程，主进程异常退出时尝试重新载入用户方案。切换桌面或被系统拒绝时可能需要等待。快速甩动时，部分录屏里光标和挂件可能相差几帧。
- [美术记录](art/prompts.md) 保留初始图像生成说明。原图经裁切、绘制和编码生成随包的指针与挂件。

## 从源码构建 Windows 版 / Build for Windows

Windows 上从仓库根目录运行。仓库已包含处理好的素材。仅重做素材时才需要 Python、Pillow、NumPy 和 SciPy。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\test-native.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\test_scripts.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\package.ps1
```

The build uses the Windows .NET Framework 4.x C# compiler. The native tests create private cursor images and mock the global writes. Packaging copies only the runtime files. To regenerate the original artwork derivatives, run the following before building, then rebuild the executable.

```powershell
python -B tools\process_art.py
python -B tools\build_cursors.py
python -B tests\test_cursors.py
```

If you report an issue, include your Windows version, display scaling, selected mode and whether the problem appears on screen or only in a recording. 请勿上传个人配置、原生方案备份或带有隐私信息的桌面截图。
