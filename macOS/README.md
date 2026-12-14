# 黑猫 × 小鱼干 · Mac

[下载 Mac 通用版](https://github.com/SeasonCake/blackcat-fish-cursor/releases/latest/download/BlackCatFishCursor-macOS.zip) · macOS 13 及以上 · Apple 芯片和 Intel

解压后把 `BlackCatFishCursor.app` 放进「应用程序」，打开它。屏幕右上角菜单栏里那只抱着鱼的小猫就是设置入口。

Mac 版保留系统指针。小猫在旁边跟着跑，点一下会眯起眼睛，靠近屏幕边缘时会换到另一侧。想把小猫藏起来，就选「只挂小鱼干」。菜单里还可以换鱼骨、选自己的 PNG、调绳长、切换弹性和星光。

![从左至右依次为黑猫、按下、猫爪、选字和仅挂鱼干。图中只显示挂件层](../preview/mac.png)

这是挂件层的渲染预览。程序根据系统光标形状切换猫爪和探头动作。应用使用自定义指针时，可能仍然显示整只黑猫。

**首次打开**　这个版本只有本地签名，还没有 Apple 公证。若系统阻止打开，可用下方命令从源码构建。程序没有更改全局光标的步骤。

## English

Unzip the app, put it in Applications and open it. The cat in the menu bar controls motion, size, cord length, click sparkles, custom PNGs and launch at login. Choose **Charm only** for just the fish, **Pause** to hide it, or **Quit** to stop the app.

The app keeps the native pointer visible. A click-through panel draws the cat and charm next to it. Paw and text reactions depend on recognizing the cursor reported by the current app. Custom pointers may keep the default kitten.

The universal app is ad hoc signed and has no Apple notarization. To build locally with Xcode Command Line Tools, run the following from the repository root on a Mac.

```bash
bash macOS/build.sh
```

The build compiles both architectures, checks the signature, tests the physics, renders the preview and writes `dist/BlackCatFishCursor-macOS.zip`. Add `--smoke` to exercise the menu bar, overlay and pause on a logged-in Mac.

## 版本说明

Windows 版可以替换标准光标，另有可选的 17 种原生光标包。Mac 版的黑猫是跟随原生光标的挂件。两边都能换成小鱼骨，或者挂自己画的图。

[Mac 构建记录](https://github.com/SeasonCake/blackcat-fish-cursor/actions/runs/49221787901) · [返回项目](../README.md)
