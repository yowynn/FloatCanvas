# FloatCanvas 浮绘

<div align="center">

[简体中文](README.md) · **English**

</div>

A Windows screen annotation tool. Draw over your desktop, place images and edit objects, then return to the application underneath while your annotations stay visible.

![FloatCanvas preview showing a perspective grid, route annotations and the floating toolbar](https://github.com/yowynn/FloatCanvas/releases/download/v0.4.1/FloatCanvas-0.4.1-preview.png)

The current source version is **0.4.4**. See [Releases](https://github.com/yowynn/FloatCanvas/releases) for published versions and downloads, the [changelog](CHANGELOG.md) for important changes, and the [user guide](Docs/User-Guide.en.md) for instructions. Billboard placement and depth-priority occlusion are off by default.

Projects, prefabs and recovery files use **v22**. Older projects migrate when opened.

## Your first annotation

1. Get the installer from [Releases](https://github.com/yowynn/FloatCanvas/releases), or extract the entire ZIP and run FloatCanvas.exe.
2. Choose **Start drawing** on the welcome screen, press B for the pen, and drag to draw.
3. Press **Ctrl + backtick** to work in the application underneath. Press it again to resume drawing.
4. Press **Ctrl+S** in drawing mode to save an editable project.

## Download and install

Windows x64 binaries are provided through the repository's [Releases](https://github.com/yowynn/FloatCanvas/releases). Both unsigned formats below have their own `.sha256` checksum file:

- **Installer: `FloatCanvas-<version>-win-x64-Setup.exe`** lets you choose installation for yourself or all users. The initial default is the current user under `%LOCALAPPDATA%\Programs\FloatCanvas`; an all-users installation defaults to Program Files and requires administrator approval. If you change the all-users directory, choose a folder that every intended user can read and execute. It creates Start menu and Windows uninstall entries for the selected scope, with an optional desktop shortcut. It does not enable login startup automatically.
- **ZIP: `FloatCanvas-<version>-win-x64.zip`** lets you manage the application directory yourself. Extract it to a local folder writable by your Windows account, keep all files together, and run `FloatCanvas.exe`.

Both formats contain the same application files and exclude the .NET runtime and debug symbols (PDB files). Copies used by the same account share `%LOCALAPPDATA%\FloatCanvas` by default; an all-users installation still keeps each user's data separate. Uninstalling retains personal data by default, with an explicit account-and-directory choice to delete settings, presets, stamps and history. Projects saved elsewhere and custom profiles are retained. A compatible **.NET 10 Windows Desktop Runtime x64** is required. You can also build from source using the instructions below; a source checkout does not include packaged binaries.

The installer offers Simplified Chinese and English, initially follows the Windows display language, and lets you choose manually. It skips the runtime page when a compatible runtime is already present. Otherwise choose **Download and install .NET**: Setup downloads the correct x64 desktop runtime from Microsoft, verifies and installs it, then checks again and continues automatically. Windows may require administrator approval even for a current-user FloatCanvas install. Setup does not restart Windows automatically; failures allow a retry or the official download page. **Launch FloatCanvas** is selected on the completion page and can be cleared.

For the ZIP edition, a missing compatible runtime causes the launcher to display a .NET installation prompt. Click **Download** to open Microsoft's download page, download and run the **Windows Desktop Runtime x64** installer, then start FloatCanvas again. You can also find it on the official [.NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0). Running FloatCanvas does not require the SDK.

Click the version at the bottom of the welcome screen to open **Check for updates**. It checks this project's GitHub releases automatically and always links to the [project page](https://github.com/yowynn/FloatCanvas). Current-user installations and ZIP copies update through the official ZIP and restart automatically; installed copies also refresh their uninstall version and file inventory. All-users installations download and verify the new Setup package, then use its wizard with administrator approval. FloatCanvas saves the current canvas and exits only after Setup confirms it is ready. After installation, leave **Launch FloatCanvas** checked and choose Finish to resume work as the original user. Updates default to stable releases; enable **Include preview releases** to opt in. Current-version notes remain available when there is no update. See [updating the app](Docs/User-Guide.en.md#check-and-install-updates).

## Features

- **Draw and annotate.** Use freehand pen, highlighter, lines, shapes, text, numbers, symbols and emoji. Erase or restore part of a layer and save commonly used settings as presets. [Drawing tools](Docs/User-Guide.en.md#draw-select-and-adjust)
- **Organize a canvas.** Edit layers, nested groups and reusable prefabs across foreground, main and background canvases. Add grid, texture or perspective on the main canvas. [Canvas navigation and settings](Docs/User-Guide.en.md#canvas-navigation-independent-editing-and-screen-conversion)
- **Capture and share.** Capture the desktop as a layer, place images or animated GIF/WebP, and export the project or a high-resolution transparent PNG from a selected canvas region. Region export supports content outside the current view. [Save, export and recover](Docs/User-Guide.en.md#save-export-and-recover)
- **Present live.** Switch between drawing and pass-through, place stamps from the shortcut shelf, and display keyboard or pointer activity. Experimental window sources can add live windows as layers. [Presentation tools](Docs/User-Guide.en.md#presentation) · [Window sources](Docs/User-Guide.en.md#window-sources-experimental)

## Shortcuts

| Shortcut | Action |
| --- | --- |
| `` Ctrl+` `` | Switch edit/pass-through; annotations remain visible while you use the application underneath |
| `` Ctrl+Shift+` `` | Hide canvas / Show canvas; keep the current edit/pass-through mode |
| `Tab` | Expand/collapse the toolbar while editing; text fields, menus and dialogs keep their own key behavior |
| `Esc` | Cancel the operation or close child/unpinned panels first; then enter pass-through |
| `Ctrl+Z` / `Ctrl+Y` (or `Ctrl+Shift+Z`) | Undo/redo canvas edits and personal preset operations in order |
| `Ctrl+S` / `Ctrl+O` | Save/open an editable project |

Click the app icon on the left of the toolbar to open the main menu after a short delay, or right-click to open it immediately. Double-click the logo in either edit or pass-through mode to show/hide the canvas, and drag it to move it. Press `Tab` or use the main menu's first item, **Collapse toolbar / Expand toolbar**, to fold or unfold the toolbar; right-click still opens the menu when folded. Clicking or right-clicking the pass-through logo only enters editing and does not open the main menu. Settings and exit commands are available through the main menu and system tray. See the [user guide](Docs/User-Guide.en.md) for more.

Default tool keys: `V` select, `E` eraser, `B` freehand, `H` highlighter, `L` line, `R` rectangle, `O` circle, `T` text, `N` numbered marker, `S` symbol, `J` emoji, `C` Canvas and `P` Region capture. `I` opens **Import Content** and `M` opens **More**. Arrow styles and shape variants are selected through tool options or presets. Tap a tool key to switch, or hold it to use the tool temporarily and release to restore the previous tool. Letters remain normal text input while editing text.

Stamp Library uses the backtick key (labelled `~`); Create Stamp uses the equals key (labelled `+`). Neither requires Shift. The two keys to the right of `0` are labelled `-` and `+`. `F4` opens current tool options; `Enter` opens selected-layer properties; `F2` renames. Drag with the middle button or Space + left button to pan; Ctrl + wheel zooms. The wheel alone or with Shift does not pan. Settings lets you customize tool and command shortcuts, and bind global Region capture and the Mouse demonstration master switch.

## Languages and scope

Under **Main menu → Settings… → Language / 界面语言**, choose Automatic (`auto`), 简体中文 (`zh-CN`) or English (`en`). Save and restart to apply the change. Automatic follows the Windows display language: Chinese display languages use Simplified Chinese; other languages use English. Interface language is independent of annotation content, keyboard layout and input methods. [English](Docs/User-Guide.en.md) and [Chinese](Docs/User-Guide.md) guides are available.

The minimum system baseline is **Windows 10 1607 (build 14393) x64**, including LTSB 2016, LTSC 2019 and LTSC 2021; Windows 11 x64 is also targeted. Install a compatible .NET 10 Windows Desktop Runtime and keep Windows and the runtime updated. Microsoft's official support also depends on the Windows version, edition and lifecycle. Testing has mainly used Windows 11; earlier Windows 10/LTSB/LTSC versions still need testing on real systems. New configurations default to all screens, with a primary-screen-only option. Complete cross-screen, mixed-DPI and dual-4K behavior remain under development. Fullscreen compatibility depends on the application and display mode; not every exclusive-fullscreen scenario is guaranteed.

Choose the fullscreen overlay mode under **Settings → System**, then restart. Automatic falls back to ordinary desktop windows on current detection, initialization or recoverable runtime failures, retaining the canvas and undo history. Forced Enhanced has no automatic fallback; Ordinary does not load enhanced interfaces. If enhancement prevents startup, exit first and use `FloatCanvas.exe --desktop-mode` to open Settings. If the interface stalls while enhanced overlay holds external input, press `Ctrl+Alt+Shift+F12` to request release. On systems with cross-thread delegation, the watchdog can release input independently. See [Start and switch modes](Docs/User-Guide.en.md#start-and-switch-modes).

**Live blur and pixelation require Windows 10 2004 (build 19041) or later.** Earlier systems use static snapshots for new desktop filter regions; frozen-screenshot and image effects remain available. Existing live regions loaded from projects use solid coverage with a warning on earlier systems, retaining the original objects for editing on a supported system.

When the system supports session-local window exclusion, live filters exclude FloatCanvas only from its own capture, leaving the visible canvas available to other capture tools. Older systems use a compatibility path: external screenshots may omit the canvas while live blur or pixelation is visible. Use the in-app export for a complete composite, or remove or hide the live regions before capturing. Window detection in Windows Snipping Tool still has a known limitation.

Annotations stay at screen coordinates; they do not follow web scrolling, game cameras or objects. HDR color accuracy, pressure-sensitive pens, touch, OCR, recording, scrolling capture, cloud synchronization and uploads are outside the current scope.

Perspective calibration needs readjustment when the camera moves. Dense grids at high resolutions can noticeably slow CPU rendering; reduce the row or column count, or hide the grid.

## Build from source

Requires Windows x64, .NET SDK 10.0.402 (resolved according to `global.json`), and Visual Studio / Build Tools with **Desktop development with C++**, including the MSVC x64/x86 compiler and a Windows SDK. Both the native overlay and recovery launcher use this toolchain; the .NET SDK alone is insufficient.

Select that workload in Visual Studio Installer, or run the Microsoft Build Tools installer you downloaded:

```powershell
./vs_BuildTools.exe --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended --passive --wait
```

Default tests include native input contracts without injected input. Actual game and device tests remain separate.

```powershell
./scripts/Build.ps1
./scripts/Test.ps1
dotnet run --project src/FloatCanvas.App -c Release
```

Build a Windows Release package without the .NET runtime or PDB files, and check its extracted startup. The version is read automatically from the application project. The startup check requires a compatible desktop runtime:

```powershell
./scripts/Publish.ps1
./scripts/Smoke-Package.ps1
./scripts/Publish-Installer.ps1 -ZipPath ./dist/FloatCanvas-0.4.4-win-x64.zip
```

The installer script uses the verified ZIP to produce `-Setup.exe` and its `.sha256` file in the same directory. It downloads a pinned Inno Setup compiler; no code-signing certificate is required. Adjust the example version to match your build.

Optional output on another drive: `./scripts/Publish.ps1 -OutputDirectory 'C:\FloatCanvas\dist' -ArtifactsPath 'C:\FloatCanvas\build'`. Packages and main build intermediates use those locations; small publish dependency lock files remain in ignored source `obj` directories.

See the [performance regression checks](https://github.com/yowynn/FloatCanvas/blob/main/Docs/Performance.md) for latency and pixel checks on generated scenes and reference artwork.

## Release a source version

After pushing to a repository with GitHub Actions enabled, branch updates and pull requests run CI. To publish, push a `v<Version>` tag matching the application project's `Version`, or manually run the release workflow and select an existing tag. The workflow builds, tests, packages and smoke-tests the extracted app, then creates a Release with the ZIP, EXE installer and their individual SHA-256 files attached. Both formats are unsigned. Changing the version alone does not publish a release; existing releases and assets are not overwritten.

## License

Maintained by **Heptayo**. The project code is licensed under [MIT](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.md) / [licenses](licenses) for distributed dependencies.

FloatCanvas is independently developed. Early versions took limited inspiration from ppInk and ShareX.
