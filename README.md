# 浮绘 FloatCanvas

<div align="center">

**简体中文** · [English](README.en.md)

</div>

Windows 屏幕标注工具。直接在桌面上绘画、贴图和调整对象，再切回下层应用操作，标注持续可见。

![浮绘 FloatCanvas 预览：透视网格、路线标注与浮动工具条](https://github.com/yowynn/FloatCanvas/releases/download/v0.4.1/FloatCanvas-0.4.1-preview.png)

当前源码版本为 **0.4.4**。已发布的版本与下载见 [Releases](https://github.com/yowynn/FloatCanvas/releases)，重要改动和操作说明见[更新日志](CHANGELOG.md)与[使用指南](Docs/User-Guide.md)。立牌与深度优先遮挡默认关闭。

工程、预制体和恢复包使用 **v22**。旧工程在读取时迁移。

## 第一次标注

1. 从 [Releases](https://github.com/yowynn/FloatCanvas/releases) 下载安装版，或完整解压 ZIP 后运行 FloatCanvas.exe。
2. 点击欢迎页的「开始绘制」，按 B 选画笔，在屏幕上拖出第一笔。
3. 按 **Ctrl＋反引号** 回到下层应用；再次按下继续标注。
4. 在绘制模式按 **Ctrl+S** 保存可编辑工程。

## 下载与安装

Windows x64 二进制包由仓库的 [Releases](https://github.com/yowynn/FloatCanvas/releases) 提供。同一版本提供以下两种无签名包，各附独立的 `.sha256` 校验文件：

- **安装版 `FloatCanvas-<version>-win-x64-Setup.exe`**：可选“仅为我安装”或“为所有用户安装”。首次默认当前用户，目录为 `%LOCALAPPDATA%\Programs\FloatCanvas`；所有用户安装默认使用 Program Files，需要管理员确认。更改系统安装目录时，请选择所有使用者都有读取和执行权限的目录。提供对应范围的开始菜单入口、Windows 卸载项和可选桌面快捷方式，不自动开启登录启动。
- **ZIP 版 `FloatCanvas-<version>-win-x64.zip`**：解压到当前用户可写的本地目录，保留全部文件，运行 `FloatCanvas.exe`，适合自行管理程序目录。

两种包使用相同的程序文件，不附带 .NET 运行时或调试符号文件（PDB）。同一用户默认共用 `%LOCALAPPDATA%\FloatCanvas` 中的资料；系统安装仍为每个用户分别保存资料。卸载默认保留资料，也可按账户和明确目录选择删除配置、预设、印章和历史；另存的作品及自定义资料目录保留。电脑已有兼容的 **.NET 10 Windows Desktop Runtime x64** 时可直接启动。也可按下文从源码构建；源代码检出不包含打包产物。

安装版提供简体中文和 English 界面，首次默认跟随 Windows 显示语言，也可手动选择。已有兼容运行时时直接跳过运行环境页；缺少时，点击“下载并安装 .NET”，安装器从微软下载正确的 x64 桌面运行时，校验后安装，并自动重新检测、继续。Windows 可能要求管理员确认，即使浮绘选择当前用户安装也是如此；不会自动重启电脑。失败时可重试或打开官方下载页。完成页默认勾选“启动浮绘”，可以取消。

ZIP 版缺少兼容运行时时，启动程序会显示 .NET 安装提示。点击 **Download** 前往微软官方下载页面，下载并运行 **Windows Desktop Runtime x64** 安装程序，完成后重新启动浮绘。也可从 [.NET 10 官方下载页](https://dotnet.microsoft.com/download/dotnet/10.0)选择该运行时；运行浮绘无需安装 SDK。

点击欢迎页底部的版本号打开“检查更新”；面板自动检查本项目的 GitHub Release，并始终提供[项目主页](https://github.com/yowynn/FloatCanvas)链接。当前用户安装和 ZIP 版使用官方 ZIP 原地更新、自动重启，安装版同时刷新卸载版本和文件清单。所有用户安装下载并校验新版 Setup，通过管理员确认后继续安装向导；浮绘会先保存当前画布，确认向导就绪后才退出。完成安装后，保留完成页的“启动浮绘”勾选并点击完成，即可用原用户身份恢复工作。默认只接收正式版本，可开启“接收预览版本更新”；没有更新时仍可查看当前版本日志。详见[更新说明](Docs/User-Guide.md#检查与安装更新)。

## 功能

- **绘画与标注。** 使用画笔、荧光笔、线条、形状、文字、序号、符号和表情，局部擦除或刷回图层内容，也可把常用参数保存为预设。[绘制、选择和调整](Docs/User-Guide.md#绘制选择和调整)
- **组织画布。** 在前景、主画布与背景上管理图层、嵌套组和可复用的预制体，并在主画布上设置网格、材质或透视。[画布导航与设置](Docs/User-Guide.md#查看画布独立编辑与跨屏转换)
- **截图与导出。** 将桌面截图作为图层置入，也可导入图片和 GIF／WebP 动图。支持整幅导出和画布区域高清透明 PNG，区域可超出当前视图。[保存工程、导出和恢复](Docs/User-Guide.md#保存工程导出和恢复)
- **实时演示。** 在绘制和穿透模式之间切换，从快捷栏放置印章，并演示键盘与鼠标操作。也可使用实验性的窗口源将实时窗口加为图层。[演示工具](Docs/User-Guide.md#演示工具) · [窗口源](Docs/User-Guide.md#窗口源实验性)

## 操作快捷键

| 快捷键 | 操作 |
| --- | --- |
| `` Ctrl+` `` | 编辑／穿透切换；穿透时标注保留，下层应用可正常操作 |
| `` Ctrl+Shift+` `` | 隐藏画布／显示画布；保留当前编辑／穿透状态 |
| `Tab` | 编辑模式下展开／收起工具条；输入框、菜单和对话框保留自身按键行为 |
| `Esc` | 取消当前操作、关闭子面板或未固定面板；最后返回穿透 |
| `Ctrl+Z`／`Ctrl+Y`（或 `Ctrl+Shift+Z`） | 按顺序撤销／重做画布编辑及个人预设操作 |
| `Ctrl+S`／`Ctrl+O` | 保存／打开可编辑工程 |

单击工具条左侧应用图标延迟打开主菜单，右键立即打开；编辑和穿透模式下双击图标都切换画布显隐，拖动图标移动位置。按 `Tab` 或使用主菜单第一项“收起工具条／展开工具条”切换折叠状态，收起后仍可右键图标打开菜单。穿透图标的单击／右键只进入编辑，不打开主菜单。主菜单和系统托盘提供设置与退出入口；更多操作见[使用指南](Docs/User-Guide.md)。

默认工具键：`V` 选择、`E` 橡皮、`B` 自由画笔、`H` 荧光笔、`L` 直线、`R` 矩形、`O` 圆形、`T` 文字、`N` 序号、`S` 符号、`J` Emoji、`C` 画布、`P` 区域截图；`I` 打开“置入内容”，`M` 打开“更多”。直线的箭头样式和形状变体通过工具参数或预设选择。工具切换键短按切换、按住临时使用，松开恢复原工具；输入文字时字母用于正常输入。

印章库使用反引号键（标签 `~`），添加印章使用等号键（标签 `+`），均无需按 Shift；数字 `0` 右侧两键的标签分别为 `-`、`+`。`F4` 打开当前工具参数，`Enter` 打开所选图层属性，`F2` 重命名。中键拖动或 Space＋左键拖动平移视图，Ctrl＋滚轮缩放；普通滚轮和 Shift＋滚轮不移动画布。设置可调整工具及命令快捷键，并为全局区域截图和鼠标演示总开关绑定快捷键。

## 语言与适用范围

在“主菜单 → 设置…”的“界面语言 / Language”中，可选择自动（`auto`）、简体中文（`zh-CN`）或 English（`en`），保存后重启生效。自动模式跟随 Windows 显示语言：中文系使用简体中文，其他语言使用英文。界面语言与标注内容、键盘布局和输入法相互独立。提供[中文指南](Docs/User-Guide.md)和[English guide](Docs/User-Guide.en.md)。

最低系统基线为 **Windows 10 1607（内部版本 14393）x64**，包含 LTSB 2016、LTSC 2019、LTSC 2021，亦面向 Windows 11 x64。需安装兼容的 .NET 10 Windows Desktop Runtime，并保持系统与运行时更新；微软官方支持范围还取决于具体系统版本、版本类型及生命周期。当前实测主要在 Windows 11，较早 Windows 10／LTSB／LTSC 尚待实机确认。新配置默认全部屏幕，可选择仅主屏；完整跨屏、混合 DPI 与双 4K 体验仍待完善。全屏应用的兼容性取决于具体应用和显示方式，不保证所有独占全屏场景。

全屏覆盖模式在“设置 → 性能与系统”中选择，重启生效。自动模式在当前检测、初始化或可恢复的运行故障时回退普通桌面窗口，保留画布与撤销记录；强制增强不做自动回退，普通模式不加载增强接口。启动遇到增强问题时，可先退出再用 `FloatCanvas.exe --desktop-mode` 打开设置。增强覆盖占用外部输入且界面卡住时，可按 `Ctrl+Alt+Shift+F12` 请求交还输入。支持跨线程释放的系统可以立即处理；详见[启动与切换](Docs/User-Guide.md#启动与切换)。

**实时模糊与马赛克需要 Windows 10 2004（内部版本 19041）或更新版本。** 较早系统新建桌面滤镜区域时使用操作时的静态截图效果；冻结截图和图片效果仍可使用。打开含动态区域的旧工程时，较早系统以实色覆盖并提示，保留原对象以便在支持的系统继续编辑。

系统支持会话级窗口排除时，实时滤镜仅从浮绘自己的采集中排除界面，其他截图软件仍可捕获可见画布。较旧系统使用兼容采集，存在可见实时模糊或马赛克时，外部截图可能不包含画布；可使用浮绘内的导出保留完整合成，或删除、隐藏动态区域后再截图。Windows 自带截图的窗口识别仍有已知限制。

标注固定在屏幕坐标，不随网页滚动、游戏镜头或物体移动。HDR 色彩准确性、压感笔、触控、OCR、录屏、滚动截图、云同步和上传不在当前版本范围内。

透视校准需要在镜头变化后重新调整。高分辨率下的密集网格可能明显拖慢 CPU 绘制；可减少列数或行数，或关闭网格。

## 从源码构建

需要 Windows x64、.NET SDK 10.0.402（补丁版本由 `global.json` 解析），以及 Visual Studio / Build Tools 的“使用 C++ 的桌面开发”工作负载，包含 MSVC x64/x86 编译器和 Windows SDK。原生覆盖层与恢复启动器使用该工具链；仅安装 .NET SDK 不能完成构建。

可在 Visual Studio Installer 中勾选上述工作负载，或运行已下载的微软 Build Tools 安装器：

```powershell
./vs_BuildTools.exe --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended --passive --wait
```

默认测试包括不注入输入的原生输入契约检查；真实游戏与设备测试仍需单独执行。

```powershell
./scripts/Build.ps1
./scripts/Test.ps1
dotnet run --project src/FloatCanvas.App -c Release
```

生成不附带 .NET 运行时和 PDB 的 Windows Release 包，并检查解压启动；版本自动读取应用工程，运行检查需要已安装兼容的桌面运行时：

```powershell
./scripts/Publish.ps1
./scripts/Smoke-Package.ps1
./scripts/Publish-Installer.ps1 -ZipPath ./dist/FloatCanvas-0.4.4-win-x64.zip
```

安装包脚本从已验证的 ZIP 生成同目录下的 `-Setup.exe` 和 `.sha256`，自动获取固定版本的 Inno Setup 编译器，不需要代码签名证书。示例版本号应与本次构建一致。

可选跨盘输出：`./scripts/Publish.ps1 -OutputDirectory 'C:\FloatCanvas\dist' -ArtifactsPath 'C:\FloatCanvas\build'`；包和主要构建中间文件写入指定位置，少量发布依赖锁文件仍保留在源码的忽略目录 `obj` 中。

性能与像素回归的运行方式及阈值见[性能回归检查](https://github.com/yowynn/FloatCanvas/blob/main/Docs/Performance.md)。

## 发布源码版本

推送到已启用 GitHub Actions 的仓库后，普通分支更新和 PR 会运行 CI。发布时，推送与应用工程 `Version` 一致的 `v<Version>` 标签，或手动运行发布工作流并选择已有标签；工作流会构建、测试、打包、检查解压启动，再创建同时附带 ZIP、EXE 安装包及各自 SHA-256 文件的 Release。两种包均不签名。仅修改版本号不会自动发布，已有 Release 和资产不会被覆盖。

## 许可证

由 **Heptayo** 维护。项目代码采用 [MIT 许可证](LICENSE)，发行依赖许可见[第三方声明](THIRD-PARTY-NOTICES.md)及 [licenses](licenses)。

浮绘独立开发，早期版本曾少量参考 ppInk 与 ShareX 的设计。
