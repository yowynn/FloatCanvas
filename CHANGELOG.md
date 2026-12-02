# 更新日志 / Changelog

按用户影响归纳主要变化；新版本使用显式语言与分类标记。写作和发布格式见 [发布规范](Docs/Release-Trust.md)。
Major user-facing changes, with explicit language and category markers. See the [release guide](Docs/Release-Trust.md).

## [Unreleased]

## [0.4.5] - 2026-12-03

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **全局截图输出可选。** 截图可置入画布、仅复制到剪贴板，或复制并保存 PNG。仅截图时可继续使用当前应用，并保留浮绘的编辑模式和画布显隐状态。

#### 修复
<!-- category:fix -->
- **多屏截图。** 修复高分辨率多屏桌面上连小选区也无法截图的问题。全局截图直接从冻结画面裁取选区，支持跨屏和大范围原分辨率输出。
- **隐藏画布操作。** 隐藏时仍可切换根画布、编辑图层和调整视图，操作成功后自动显示。新建或清空空画布也会显示，并修复了缩放或平移后在隐藏画布上落笔的偏移。

#### 兼容性
<!-- category:compatibility -->
- **继续使用工程格式 v22。** 现有工程、预制体和恢复包可直接使用。包含超出旧版图片尺寸上限的截图时，请用 0.4.5 或更新版本打开工程。

<!-- /lang -->

### English
<!-- lang:en -->

#### Features
<!-- category:feature -->
- **Global screenshot output options.** Insert a screenshot into the canvas, copy it to the clipboard, or copy and save it as PNG. Clipboard modes keep your current app available and preserve FloatCanvas's editing mode and canvas visibility.

#### Fixes
<!-- category:fix -->
- **Multi-display screenshots.** Fixed captures failing on high-resolution multi-display desktops even for small selections. Global capture crops directly from frozen frames and supports full-resolution output across displays.
- **Hidden canvas actions.** Switch canvas roots, edit layers or adjust the view while the canvas is hidden. Completed actions reveal the canvas, including creating or clearing an empty canvas. Fixed stroke placement after zooming or panning a hidden canvas.

#### Compatibility
<!-- category:compatibility -->
- **Scene format stays at v22.** Existing projects, prefabs and recovery files continue to work. Use 0.4.5 or later to open projects containing screenshots that exceed the older image size limit.

<!-- /lang -->

## [0.4.4] - 2026-11-30

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **画布区域高清导出。** 从「浏览视图」截取当前视图或自选区域，按指定宽度保存或复制透明 PNG。选区可覆盖视图外的内容，也可用键盘调整。

#### 改进
<!-- category:improvement -->
- **复杂画布更流畅。** 加快组合旋转预览、密集表情与纹理画布重绘、局部模糊更新和无损 PNG 编码。
- **图层与印章管理。** 大型工程可直接在图层面板选择移动目标，减少打开等待。印章库刷新和搜索更快。额外工具条收起后，标题条最远可延伸到主工具条的右边缘。
- **增强模式紧急释放输入。** 增强覆盖占用外部输入时，支持独立释放的系统可按 `Ctrl+Alt+Shift+F12` 在界面无响应时交还输入。

#### 修复
<!-- category:fix -->
- **选框与变换。** 修复组合局部轴、旋转角度和立牌尺寸调整，统一隐藏或锁定图层的选框行为。
- **画面与弹窗。** 修复部分操作中的预览闪帧和共享实例不透明度更新。图层右键菜单按实际内容定位，翻到点击点上方后仍贴住点击点。
- **保存与配置。** 文件被占用时，保存会结束等待并提供另存选项。新版视图配置会保留，快捷键导出中断时可保留原备份。

#### 兼容性
<!-- category:compatibility -->
- **继续使用工程格式 v22。** 0.4.3 的工程、预制体和恢复包可直接使用。

<!-- /lang -->

### English
<!-- lang:en -->

#### Features
<!-- category:feature -->
- **High-resolution canvas export.** Capture the current view or a chosen region from Navigate view and save or copy a transparent PNG at your chosen width. A region can include content outside the current view and can be adjusted with the keyboard.

#### Improvements
<!-- category:improvement -->
- **Faster complex canvases.** Group-rotation previews, dense emoji and textured-canvas rendering, local blur updates and lossless PNG encoding are faster.
- **Layers and stamps.** In large projects, choose a move destination inside the Layers panel for a faster opening. The stamp library refreshes and searches faster. The title strip can extend to the main toolbar's right edge when More tools are closed.
- **Emergency input release in enhanced mode.** While the enhanced overlay owns external input, press `Ctrl+Alt+Shift+F12` to return input even when the UI thread is unresponsive on systems with independent release support.

#### Fixes
<!-- category:fix -->
- **Selection and transforms.** Corrected local group axes, rotation angles and billboard sizing. Hidden and locked layers now use consistent selection frames.
- **Preview and menus.** Fixed flashes during some preview transitions and stale opacity on shared instances. The layer context menu uses its final size so it stays next to the click when opening upward.
- **Saving and settings.** Saving a busy file times out and offers Save As. Newer view settings are preserved, and an interrupted shortcut export preserves an existing backup.

#### Compatibility
<!-- category:compatibility -->
- **Scene format stays at v22.** Projects, prefabs and recovery files from 0.4.3 continue to work.

<!-- /lang -->

## [0.4.3] - 2026-11-28

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **局部擦除与恢复。** 橡皮擦可调大小、硬度和流量，支持擦去图层的一部分，再用恢复笔刷刷回。每笔都可撤销，保存工程后仍可恢复擦去的内容。
- **画布材质与自定义背景。** 新增 16 种内置材质，也可导入自己的图片，调整铺放方式、缩放、染色和透明度。自定义纹理可随工程和个人画布预设保存。
- **从图层取用工具参数。** 在画布上调好图层后，可将参数应用到对应工具，或以图层名新建个人预设。两种操作都保留当前工具和选区。
- **图层翻转。** 在「位置与尺寸」中可水平或垂直翻转图层。多选时可镜像整个排列，也可让每个图层原地翻转。

#### 改进
<!-- category:improvement -->
- **工具与画布预设。** 按标注用途重整官方预设，新增横线手写纸、方格制图、镜头分镜等画布配置。
- **表情与序号。** 表情支持调整描边颜色和宽度，并提供「庆祝贴纸」预设。自定义序号可显示彩色表情。
- **键盘演示。** 键盘图层可在输入文字时隐藏按键，支持复制同一按键的键帽、超过 128 个键位的布局，以及手柄左右扳机（LT/RT）。
- **图层与印章管理。** 在属性面板可直接显隐、锁定或定位选中的图层。印章库会随窗口宽度调整列数，较长的名称可分两行显示。
- **纹理画布与透视绘图。** 在带纹理的画布上连续绘制和缩放后落笔更流畅。开启笔迹修整时，透视画布上的线条可沿所在位置的网格方向吸附。

#### 修复
<!-- category:fix -->
- **荧光笔长笔画卡顿。** 修复圆头和扁头荧光笔绘制虚线、点划线时，笔画越长越卡的问题。
- **输入焦点与工具切换。** 修复 Windows 表情面板打开后搜索输入被浮绘截走，以及取色或画布校准被其他工具打断后仍响应点击的问题。

#### 兼容性
<!-- category:compatibility -->
- **工程格式升级至 v22。** 旧版 v21 工程、预制体和恢复包可直接读取。新保存的文件需要支持 v22 的浮绘；需要与旧版交换文件时，请保留原件。
<!-- /lang -->

### English
<!-- lang:en -->

#### Features
<!-- category:feature -->
- **Local erase and restore.** Adjust eraser size, hardness and flow to remove part of a layer or brush it back. Each stroke is undoable, and erased content can still be restored after saving the project.
- **Canvas materials and custom backgrounds.** Choose from 16 built-in materials or import an image. Adjust placement, scale, tint and opacity. Custom textures travel with projects and personal canvas presets.
- **Use settings from a layer.** After adjusting a layer on the canvas, apply its settings to the corresponding tool or create a personal preset named after the layer. Both actions preserve the active tool and selection.
- **Flip layers.** Flip horizontally or vertically in Position and size. With multiple layers selected, mirror their arrangement or flip each layer around its own center.

#### Improvements
<!-- category:improvement -->
- **Tool and canvas presets.** Official presets are organized around common annotation tasks, with canvas options for ruled notes, grid drawings and storyboards.
- **Emoji and number badges.** Adjust emoji outline color and width, or start with the Celebration sticker preset. Custom numbering sequences can display color emoji.
- **Keyboard demos.** Keyboard layers can hide keystrokes while typing. Layouts support duplicate keycaps for one input, more than 128 keys and the left and right gamepad triggers (LT/RT).
- **Managing layers and stamps.** Show, hide, lock or locate selected layers directly from Properties. The stamp library adapts its column count to the window width and shows longer names on two lines.
- **Drawing on textured and perspective canvases.** Continuous drawing and starting a stroke after zooming are smoother on textured canvases. On a perspective canvas, stroke correction can snap to the local grid direction.

#### Fixes
<!-- category:fix -->
- **Long highlighter strokes.** Fixed increasing lag when drawing long dashed or dash-dot strokes with either the round or chisel tip.
- **Input focus and tool switching.** Fixed FloatCanvas intercepting search input in the Windows emoji panel. Color picking and canvas calibration now stop handling clicks when interrupted by another tool.

#### Compatibility
<!-- category:compatibility -->
- **Scene format advances to v22.** Existing v21 projects, prefabs and recovery files open directly. Newly saved files require a version of FloatCanvas that supports v22. Keep originals when exchanging files with older versions.
<!-- /lang -->

## [0.4.2] - 2026-11-27

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **笔迹修整和扁头荧光笔。** 自由画笔可实时修整笔迹。荧光笔支持可旋转的扁头和单笔连续积墨，画布上会预览实际笔头。
- **可编辑弧线与线型。** 直线工具可沿鼠标轨迹拟合半椭圆，选中后可拖动弧线手柄。新增点划线，矩形可在画布上直接调圆角。
- **文字样式和编号。** 文字支持普通、描边和标签样式。序号支持字母、罗马数字、中文数字和自定义序列。
- **自定义符号。** 提供 18 个内置符号，也能从所选图层提取单色矢量轮廓，调整不透明度阈值与轮廓细节后保存为预设。
- **完整的表情选择器。** 按类别、关键词和肤色选择表情，最近使用会保留。表情图层拥有独立样式，可按需下载 Google、OpenMoji 和 Blobmoji 字体。
- **实时键盘布局编辑。** 多选移动和调整键位，为单键覆盖字体、字号或颜色，并可录入鼠标按键、滚轮方向和手柄按键。

#### 改进
<!-- category:improvement -->
- **快捷键查找。** 在设置中按命令或按键搜索，查看绑定的生效条件，也可以在键盘预览中检查组合键。
- **普通与增强模式切换。** 可从托盘菜单双向切换，保留当前画布、文件绑定和撤销记录。
- **样式与色板。** 形状和序号采用实心与描边选项，多选按主次颜色合并。色板可切换颜色组、设为透明和恢复本次打开时的颜色。

#### 修复
<!-- category:fix -->
- **编辑焦点与历史恢复。** 改善弹窗关闭、恢复历史画布和普通模式下使用中文输入法时的输入行为。恢复历史时，绑定工程且有修改的画布才询问保存。
- **合成与缩放。** 透明箭头与线身、文字与背景、形状描边与填充的接合更干净。旋转后的单图层沿选框自己的方向缩放。
- **复制与印章。** 复制图层和生成印章快照时排除画布网格。剪贴板被占用只在工具条提示。印章按槽位高亮，缩略图保留完整轮廓。

#### 兼容性
<!-- category:compatibility -->
- **工程格式升级至 v21。** 已发布的 v20 和更早的已发布格式在读取时转换。新保存的工程、预制体及恢复文件需要支持 v21 的浮绘。需要降级或与旧版交换时，请保留保存前的原文件。
<!-- /lang -->

### English
<!-- lang:en -->

#### Features
<!-- category:feature -->
- **Stroke correction and chisel-tip highlighter.** The freehand pen can refine strokes while you draw. The highlighter supports a rotatable chisel tip and ink buildup within a stroke. Both tools preview their tips on the canvas.
- **Editable arcs and line patterns.** The line tool fits a half-ellipse to the drag path and exposes an arc handle when selected. Dash-dot lines are available, and rectangle corners can be rounded directly on the canvas.
- **Text styles and numbering.** Text supports plain, outlined and label styles. Number badges support letters, Roman numerals, Chinese numerals and custom sequences.
- **Custom symbols.** Choose from 18 built-in designs or extract a monochrome vector shape from selected layers. Adjust the opacity threshold and contour detail before saving it as a preset.
- **Complete emoji picker.** Browse by category, search by name, choose skin tones and return to recently used emoji. Emoji layers have independent styles, with Google, OpenMoji and Blobmoji fonts available on demand.
- **Live keyboard layout editing.** Move and resize multiple keys, override font, text size or colors per key, and capture mouse buttons, wheel directions and gamepad buttons.

#### Improvements
<!-- category:improvement -->
- **Shortcut discovery.** Search commands or key combinations, check when each shortcut applies, and inspect combinations in the keyboard preview.
- **Switch between Ordinary and Enhanced modes.** Both directions are available from the tray menu while the current canvas, file association and undo history stay available.
- **Styles and palettes.** Shapes and number badges offer filled and outlined styles, with shared primary and secondary colors in multi-selection. Switch palettes, set transparency or restore the color from when the picker opened.

#### Fixes
<!-- category:fix -->
- **Editing focus and history recovery.** Improve input after closing dialogs or restoring canvas history, and when using a Chinese input method in Ordinary mode. Restoring history asks to save only when the current canvas has unsaved changes to a bound project.
- **Compositing and resizing.** Improve joins between translucent arrows and lines, text and backgrounds, and shape outlines and fills. Resizing a single rotated layer follows the axes of its selection box.
- **Copy and stamps.** Canvas grids stay out of copied layers and stamp thumbnails. Clipboard contention appears in the toolbar. Stamp slots highlight independently and previews retain their full outlines.

#### Compatibility
<!-- category:compatibility -->
- **Scene format advances to v21.** Published v20 and earlier released formats migrate on read. Newly saved projects, prefabs and recovery files require v21 support. Keep the original files when exchanging with older versions or downgrading.
<!-- /lang -->

## [0.4.1] - 2026-11-17

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **全局区域截图。** 从全局快捷键触发时先冻结屏幕并显示暗色选区，沿用截图工具的矩形、圆形或套索样式，并支持透视画布。选区完成后才显示画布、进入编辑并置入截图，保留原来使用的工具。
- **组与多选透明度。** 组和共享实例可独立调整不透明度，保留子图层原有设置；普通多选可统一赋值。复制、创建印章和解除组合时保留相应的透明度效果。

#### 改进
<!-- category:improvement -->
- **键盘布局编辑。** 支持多选、批量拖动、空格启用或禁用所选键，以及双击切换单键状态。修改布局后保持键盘坐标对齐，隐藏外围按键不会使剩余按键在画布上移位；区域辅助框仅用于两种按键记录样式。
- **快捷键与工具入口。** 印章库和添加印章改用反引号键与等号键，工具条显示 `~` 和 `+`；“贴图”更名为“置入内容”，保留 `I`。移除冗余全局命令和旧样式的独立工具绑定，鼠标演示快捷键直接切换总开关，快捷键帮助只显示已绑定项。
- **鼠标演示与画布一致。** 鼠标效果位于前景内容最上方，跟随画布整体显隐和不透明度，同时保留自身的总开关及效果设置。
- **属性与校准操作。** “各自变换”下输入 X、Y 会分别设置每个选中对象的位置；网格局部校准使用完全不透明的参考线预览。统一样式选择控件，并清理属性面板中没有控件的空标题和空行。

#### 修复
<!-- category:fix -->
- **画布闪烁。** 改善前台窗口切换、编辑与穿透切换、窗口源操作和视图移动时的画布连续显示，修复键盘演示状态变化引起的整张画布短暂消失。
- **图层创建与窗口源。** 修复拖放图片及立牌模式下部分内容无法创建的问题，以及添加窗口源时的无效窗口句柄错误；重新裁剪窗口源后恢复画布快捷键响应。
- **编辑入口与截图恢复。** 在进入编辑及对话框返回等关键时机校对按键状态，减少过期按下记录阻塞编辑，并补充间歇性问题诊断。修复截图异常后无法再次触发，以及穿透模式截图沿用旧编辑视角的问题。

#### 兼容性
<!-- category:compatibility -->
- **工程格式升级至 v20。** 可读取 v1～v19 工程，读取时不改写原文件；新保存的工程、恢复文件和预制体包含组透明度信息，旧版应用无法读取。需要与旧版交换或降级时，请保留升级前的文件副本。
<!-- /lang -->

### English
<!-- lang:en -->

#### Features
<!-- category:feature -->
- **Global region capture.** A global shortcut freezes the screen and opens a dimmed selection surface, using the capture tool's rectangle, ellipse or lasso style and supporting perspective canvases. Completing the selection reveals the canvas, enters editing and inserts the capture while keeping the previous tool.
- **Group and multi-selection opacity.** Groups and shared instances have independent opacity while retaining child settings; ordinary multi-selection can assign one value to every selected item. Copying, creating stamps and ungrouping preserve the corresponding appearance.

#### Improvements
<!-- category:improvement -->
- **Keyboard layout editing.** Select and drag multiple keys, use Space to enable or disable the selection, or double-click to toggle one key. Layout changes retain keyboard coordinate alignment, so hiding outer keys does not move remaining keys on the canvas. Region helper frames appear only for the two key-recording styles.
- **Shortcuts and tool entries.** Stamp Library and Create Stamp use the backtick and equals keys, labeled `~` and `+` on the toolbar. Image becomes Import Content and keeps `I`. Redundant global commands and standalone legacy style bindings are removed; the mouse shortcut toggles its master switch, and shortcut help lists assigned bindings only.
- **Mouse presentation follows the canvas.** Pointer effects appear above foreground content and inherit overall canvas visibility and opacity, while retaining their own master switch and effect settings.
- **Properties and calibration.** In Individual transform mode, entering X or Y assigns that coordinate to each selected object. Local grid calibration uses fully opaque reference guides. Style selectors are more consistent, and empty property rows and headings are removed.

#### Fixes
<!-- category:fix -->
- **Canvas flicker.** Improve continuity during foreground-window changes, editing/pass-through transitions, window-source operations and view navigation; fix brief disappearance of the entire canvas caused by keyboard-presentation state changes.
- **Layer creation and window sources.** Fix image drag-and-drop and content creation failures in billboard mode, invalid window-handle errors when adding window sources, and lost canvas shortcut response after recropping a source.
- **Editing entry and capture recovery.** Reconcile key state when entering editing and returning from dialogs to reduce stale pressed-key blockers, with diagnostics for intermittent cases. Fix capture becoming unavailable after an error and pass-through capture using a stale editing view.

#### Compatibility
<!-- category:compatibility -->
- **Scene format advances to v20.** Versions v1–v19 remain readable without rewriting the source on load. Newly saved projects, recovery files and prefabs include container opacity and cannot be opened by older apps. Keep original copies when exchanging with older versions or downgrading.
<!-- /lang -->

## [0.4.0] - 2026-11-16

<!-- floatcanvas-notes:1 -->
### 简体中文
<!-- lang:zh-CN -->

#### 新功能
<!-- category:feature -->
- **多画布与独立编辑。** 新增前景、主画布和背景三个根画布，主画布可独立设置透视。普通组、共享内容和子工程支持独立画布编辑，并可切回完整工程查看。
- **共享预制体与链接工程。** 从选择创建可重复放置的共享内容，修改后同步实例，也可解除链接。新增工程资源面板和自包含 `.floatprefab` 文件，外部工程支持离线预览、刷新来源和转为内部内容。
- **画布浏览与分辨率转换。** 支持平移、缩放、适配内容及本机视角记忆，也可将取景应用到作品并撤销。跨分辨率打开工程时，可保持原尺寸或转换副本；整幅导出保留完整创作范围。
- **键盘与鼠标演示。** 键盘演示支持按键记录、实时键盘和可编辑布局，并可按图层设置采集范围。鼠标演示提供可独立配置的指针高亮、点击反馈和轨迹。
- **窗口源（实验性）。** 将窗口的实时画面放入画布，支持裁剪、暂停和冻结为普通图片。入口明确标注实验性；工程保存离线画面，重新打开后需手动绑定窗口。

#### 改进
<!-- category:improvement -->
- **统一快捷键与鼠标交互。** 新增命令搜索、主键与备用键自定义、导入导出，以及可选全局快捷键。工具键支持短按切换、按住临时使用；中键或 Space+左键平移，Ctrl+滚轮缩放，普通滚轮不再误移画布。
- **嵌套组合与图层操作。** 通过面包屑和当前层级列表浏览组合，拖动调整层级，支持深层选择、Alt 拖动复制及整体或分别变换。组变换保留内部坐标，旧工程的交错图层保持原有显示顺序。
- **画布校准与立牌放置。** 画布尺寸、网格间距和原点可独立调整，提供纸张比例与三交点辅助标定。图片、截图、文字及整组内容使用统一的立牌放置规则，可在放置后调整高度。
- **工具预览、预设与属性。** 统一图标对齐和实时预览，改善画笔、荧光笔的线型与粗细展示；重新整理官方预设、数值范围和键盘步长。F4 统一打开当前工具属性，数值长按调整合并为一次撤销操作。
- **更新说明与手动更新。** 更新窗口按分类显示当前语言的日志，汇总已安装版本到目标版本之间的变化。自动更新不可用时，可直接前往官方发布页手动下载安装包。

#### 修复
<!-- category:fix -->
- **画布编辑稳定性。** 修复取消或撤销时闪帧、导航卡顿、靠边拖动回弹，以及空白画布误报未保存等问题。恢复鼠标优先的键盘规则，避免隐藏焦点导致误操作。
- **多屏编辑。** 修复副屏文字输入与输入法定位、显示器变化导致意外退出编辑等问题。多屏取景统一参考主屏，穿透展示保留完整根工程。
- **图片粘贴。** 修复从 Photoshop 等应用复制图片后，画布只出现选框、图片不可见的问题。

#### 兼容性提示
<!-- category:compatibility -->
- **工程格式升级至 v19。** 支持读取并迁移 v1–v18 工程，读取不会改写原文件；新保存的工程需要支持 v19 的版本打开。旧印章库继续可用，新印章使用 `.floatprefab` 格式；与旧版本交换文件前请保留原件。

<!-- /lang -->

### English
<!-- lang:en -->

#### New features
<!-- category:feature -->
- **Multiple canvases and independent editing.** Foreground, main and background roots let the main canvas use its own perspective. Edit groups, shared content and subprojects on independent canvases, then return to the full project view.
- **Shared prefabs and linked projects.** Create reusable shared content from selections, update its instances together or detach a copy. A project resources panel and self-contained `.floatprefab` files support offline previews, source refresh and conversion of external projects to internal content.
- **Canvas navigation and resolution conversion.** Pan, zoom, fit content and remember local views, or apply a view to artwork with undo. Keep original dimensions or convert a copy when opening on another resolution; full exports retain the entire authored area.
- **Keyboard and mouse demonstration.** Show key logs or a live keyboard with editable layouts and per-layer input scope. Configure pointer highlights, click feedback and mouse trails independently.
- **Window sources (Experimental).** Place live window content on the canvas, crop it, pause it or freeze it as an ordinary image. Entry points identify the feature as experimental. Projects retain offline images; opening a project requires manually binding its windows again.

#### Improvements
<!-- category:improvement -->
- **Unified shortcuts and mouse gestures.** Search commands, customize primary and alternate bindings, import/export them and configure optional global shortcuts. Tap a tool key to switch or hold it to borrow the tool temporarily. Middle-drag or Space+left-drag pans, Ctrl+wheel zooms, and the ordinary wheel no longer moves the canvas accidentally.
- **Nested groups and layer operations.** Browse groups with breadcrumbs and a current-level list, drag to change hierarchy, select nested objects, Alt-drag to copy, and transform selections together or individually. Group transforms preserve local coordinates; interleaved layers in older projects retain their paint order.
- **Canvas calibration and billboard placement.** Adjust canvas dimensions, grid spacing and origin independently, with paper ratios and three-intersection calibration. Images, captures, text and whole groups share billboard placement rules, with height adjustable after placement.
- **Tool previews, presets and properties.** Align icons and live previews, improve pen and highlighter stroke-style and width previews, and revise official presets, numeric ranges and keyboard steps. F4 consistently opens the current tool properties; a held numeric adjustment becomes one undo operation.
- **Release notes and manual updates.** The update window groups notes in your application language and includes changes between your installed and target versions. If automatic updating is unavailable, open the official release page to download an installer manually.

#### Fixes
<!-- category:fix -->
- **Canvas editing reliability.** Fix flashes during cancellation or undo, navigation stalls, drag rollback during edge panning and false unsaved-work prompts on empty canvases. Restore mouse-first keyboard behavior to prevent unintended actions through invisible focus.
- **Multi-monitor editing.** Fix text input and IME positioning on secondary screens and unexpected exits from editing on display changes. Multi-monitor framing uses the primary screen, and pass-through retains the complete root project.
- **Image pasting.** Fix images copied from applications such as Photoshop appearing invisible with only a selection box on the canvas.

#### Compatibility
<!-- category:compatibility -->
- **Project format v19.** Read and migrate v1–v18 projects without rewriting their source files. Newly saved projects require a version that supports v19. Existing stamp libraries remain usable; new stamps use `.floatprefab` files. Keep originals before exchanging files with older versions.

<!-- /lang -->

## [0.3.2] - 2026-10-31

- **编辑交互。** 修复新建画布后 Esc 无法返回，以及增强模式下 Peek 等外部快捷键干扰编辑的问题。
- **Editing interaction.** Fix Esc after creating a canvas and prevent external shortcuts such as Peek from disrupting enhanced editing.

- **虚线性能。** 改善画笔和荧光笔使用虚线时的绘制及显示流畅度。
- **Dashed strokes.** Improve drawing and display performance for dashed pen and highlighter strokes.

- **等比缩放。** 统一工具预设、创建图层和属性调整的比例规则，修复 Shift 临时切换失效。
- **Aspect ratios.** Align aspect behavior across tool presets, new layers and property edits, and restore temporary Shift overrides.

- **更新可靠性。** 修复旧版 ZIP 跨版本升级失败及回滚不完整的问题，改善更新异常提示。
- **Reliable updates.** Fix legacy ZIP upgrades and incomplete rollback, with clearer update failure messages.

## [0.3.1] - 2026-10-30

- **安装、更新与卸载。** 新增简体中文／英文无签名 EXE 安装程序，与 ZIP 使用相同程序文件，各附 SHA-256 校验。支持当前用户或所有用户安装，缺少 .NET 10 桌面运行时 x64 时可下载、校验、安装并重新检测。当前用户安装继续使用 ZIP 更新并刷新卸载清单；系统安装通过安装向导更新。卸载清理不依赖 .NET，默认保留资料，删除资料需明确选择账户与目录；另存作品、自定义资料目录和其他安装的注册保留。
- **Install, update and uninstall.** Add an unsigned Simplified Chinese/English EXE installer using the same application files as the ZIP, each with its own SHA-256 checksum. Choose current-user or all-users installation; missing .NET 10 Desktop Runtime x64 can be downloaded, verified, installed and checked again. Current-user updates use the ZIP and refresh uninstall metadata; machine installations update through Setup. Uninstall cleanup does not depend on .NET and retains personal data unless explicitly selected by account and directory. Projects saved elsewhere, custom profiles and other installations' registrations are preserved.

- **颜色复制与粘贴。** 两级当前颜色控件均提供复制／粘贴菜单，支持 `#RRGGBB`、`#AARRGGBB`、`rgb()`、`rgba()`、`hsl()`、`hsla()`，八位 HEX 明确按 Alpha 在前解释。不带 Alpha 的颜色粘贴时保留当前不透明度，无效文本禁用粘贴。左键二级预览直接复制 `#AARRGGBB`，复制成功短暂显示“已复制”；一级菜单独立提供“置为透明”。
- **Color copy and paste.** Both current-color controls offer Copy/Paste menus for `#RRGGBB`, `#AARRGGBB`, `rgb()`, `rgba()`, `hsl()` and `hsla()`, with Alpha first in eight-digit hex. Pasting without Alpha preserves opacity; invalid text disables Paste. Left-click the secondary preview to copy `#AARRGGBB`; successful copies briefly show Copied. The primary menu has a separate Set to transparent action.

- **选色与面板交互。** 加高自定义选色区域，色相条改用彩虹轨道和细长拨杆，可从轨道或拨杆按下并连续拖动。`Esc` 先取消正在修改的色值或色相、不透明度、谱面拖动，再按一次关闭颜色窗口；仅进入色值输入框而未修改时，一次即可关闭。打开颜色菜单或执行复制会保留来源工具／属性窗口，复制提示保持在来源窗口上方。
- **Color picking and panels.** Enlarge the spectrum and use a rainbow hue track with a slim lever, supporting continuous dragging from either. `Esc` first cancels an edited color value or a hue, opacity or spectrum drag; press it again to close the color window. Focusing the unchanged hex input still allows one-press dismissal. Color menus and copy commands keep their source Tool options or Properties open, with copy receipts above the source.

- **工具条边界。** 限制工具条拖动和展开后的屏幕边界：展开时图标与完整工具条保持可见，收起时保留整个图标；仅主屏／指定屏幕限制在所选屏幕内，全部屏幕允许跨相邻接缝但不进入屏幕间的空隙，拖动过程中实时调整。
- **Toolbar bounds.** Constrain toolbar dragging and expansion to the selected drawing displays. Keep the full expanded toolbar and icon visible, or the whole icon when collapsed. Primary/individual-display scope stays on that display; All screens permits continuous display seams while excluding gaps, with live adjustment during dragging.

- **印章库。** 修复印章库在深色主题下仍显示白色列表背景的问题。选中快捷槽后点击印章仅设置一次，成功后自动取消槽位选择；失败时保留选择以便重试。
- **Stamp library.** Fix the stamp gallery retaining a white background in dark mode. Selecting a slot and clicking a stamp now assigns it once and clears the slot selection on success; failures keep the selection for retry.

- **数值与透明度控件。** 数值滑块按下不跳值，拖动保留按下偏移；点击输入框外可用左右键微调。拖动和回填最多显示三位小数，保留数据精度；细化各属性的滑条常用范围，网格数量滑条为 1～32，直接输入与图标拖动仍保留原有合法范围。工具条整体不透明度改为带空心滑块的渐宽色带，轨道与滑块均可连续拖动；画布参数和整体透明度一次拖动合并为一步撤销，取消恢复原值。
- **Numeric and opacity controls.** Thumb presses no longer jump; drags retain their initial offset, and clicks outside text inputs allow arrow-key adjustment. Dragged and refreshed values show up to three decimals without losing stored precision. Refine common slider ranges, including 1–32 for grid counts, while direct entry and icon scrubbing retain their full legal ranges. Toolbar opacity uses a widening ribbon and hollow handle with continuous dragging from either the rail or handle. Canvas-parameter and opacity drags each create one undo step and restore their starting values on cancellation.

- **透视截图与遮挡。** 新建透视贴面截图的选框按实际选区和可见外描边计算，不再被 PNG 透明角落扩大，原始截图像素及轮廓随保存、内部复制和裁剪保留。修复深度优先遮挡下底色与网格的平面遮挡：按深度和实际透明度覆盖没入平面下方的立牌部分，深度相同时仍位于对象下方。画布“透视”选项改为与“平面”对应的梯形网格图标。
- **Perspective captures and occlusion.** New Surface capture frames use their actual contours and visible outside borders instead of transparent PNG corners, preserving original pixels and contours through saving, internal copying and cropping. Restore depth-aware ground-color and grid occlusion: submerged billboard portions are covered according to depth and actual alpha, with the ground below objects at equal depth. The Perspective option now uses a trapezoid grid matching the Flat icon.

- **画布默认值与工程打开。** 首次启动的空画布与新建画布统一采用第一个官方画布预设的完整配置，已有工程和恢复记录保留原配置。双击工程启动浮绘时进入编辑；已运行时保持当前编辑／穿透模式。成功打开工程自动显示画布，取消或打开失败保留原显隐状态。
- **Canvas defaults and project opening.** Fresh startup canvases and new canvases use the complete first official canvas preset; existing projects and recovered workspaces retain their settings. Opening a project to launch FloatCanvas enters editing; an already running instance preserves its edit/pass-through mode. A successful open reveals the canvas, while cancellation or failure preserves visibility.

工程格式仍为 v8。包含本版新增截图轮廓的工程需要 0.3.1 或更新版本；降级到 0.3.0 前请保留原始工程副本。
The project schema remains v8. Projects containing the new capture-contour data require 0.3.1 or later; keep original project copies before downgrading to 0.3.0.

## [0.3.0] - 2026-10-28

0.3.0 带来可选全屏增强覆盖、更流畅的复杂画布编辑，以及统一的属性、预设与颜色交互。以下汇总相对 0.2.1 的主要变化。

Version 0.3.0 adds optional enhanced fullscreen overlays, more responsive editing of complex canvases, and consistent property, preset and color controls. These are the main changes since 0.2.1.

- **全屏覆盖与截图交接。** 新增自动、增强、普通三种覆盖模式。自动模式每次启动检测当前接口能力，遇到可恢复故障可保留画布、文件关联和撤销记录后回退普通模式。增强覆盖可向 Windows 系统截图和 ShareX 全屏截图／编辑界面让出显示及输入，避免实时画布盖住冻结截图。系统文件框正常取得焦点；增强兼容性仍取决于 Windows 和目标应用。
- **Fullscreen overlays and capture handoff.** Choose Automatic, Enhanced or Ordinary mode. Automatic checks current capabilities at startup and can recover to Ordinary while retaining the canvas, file binding and undo history. Enhanced presentation yields display and input to Windows screen clipping and ShareX fullscreen capture/editor surfaces, keeping the live canvas off frozen captures. System file dialogs receive normal focus; enhanced compatibility still depends on Windows and the target application.

- **复杂画布响应。** 画布、网格及图像效果预览移至后台，复用未变内容并只发布变化区域；选择框与透视手柄保持独立反馈。减少半透明笔迹、透视调整和图片描边的重复计算，将精确拾取、历史预览和内容哈希移出界面线程；连续笔画保留路径和最终输入，预览失败支持恢复。
- **Responsive complex canvases.** Render canvas, grid and image-effect previews in the background, reuse unchanged content and publish changed regions while keeping selection and perspective guides responsive. Reduce repeated work for translucent ink, perspective adjustments and image outlines. Move precise picking, history previews and content hashing off the UI thread, preserve stroke paths and final input, and recover from preview failures.

- **透视画布与精确网格。** 画布成为独立工具，支持九宫格钉点、固定参照、精确格长与调整时锁定网格大小；非透视网格固定于主屏中心，缩放不再跳动。透视禁区提供提示，并可保留原图层，临时裁剪危险部分，调回安全范围后恢复。工程格式升级至 **v8**，可读取 **v1～v7**；旧版应用无法读取新保存的 v8 工程，与旧版交换时请保留原文件。
- **Perspective canvases and precise grids.** Canvas is a dedicated tool with nine-point pinning, a fixed reference, exact spacing and grid-size locking during adjustment. Flat grids stay anchored to the primary-screen center without scale jumps. Unsafe perspective regions are highlighted; layers can be retained with unsafe portions temporarily clipped until safe geometry is restored. Projects now use **v8** and read **v1–v7**. Older apps cannot read newly saved v8 files; retain originals for exchange with older versions.

- **统一属性编辑。** 工具配置与图层属性共享直接输入、图标拖值、范围滑轨、分段选项及宽高比例锁链，补齐各类型参数和负数序号。参数修改即时预览，取消恢复原值，一次拖动合并为一次撤销；合法的兼容数值可完整显示。底色与网格始终位于图层下方，整体透明度统一作用于完整画布。
- **Consistent property editing.** Tool options and layer properties share direct entry, icon scrubbing, range rails, segmented choices and aspect locks, with complete type-specific controls and negative numbered labels. Preview edits immediately, restore values on cancellation and undo each drag as one action; display valid compatible values accurately. Background and grid remain beneath layers, with canvas opacity applied to the complete composition.

- **完整且独立的预设。** 整理 18 个工具族、62 项官方预设，统一标准尺寸、样式与预览。官方和个人预设应用完整参数，不再意外继承上一个工具的状态；个人预设和各工具工作状态继续保留。工具、画布及色板预设的新增、覆盖、删除、重命名和排序统一纳入画布撤销／重做，修改提示采用内侧三角标记。
- **Complete, independent presets.** Organize 62 official presets across 18 tool families with consistent default sizes, styles and previews. Official and personal presets apply complete parameters without accidentally inheriting another tool's state, while preserving personal presets and independent working settings. Tool, canvas and swatch preset creation, overwrite, deletion, renaming and ordering share canvas undo/redo; an inset triangle marks modified presets.

- **图片外观与截图。** 图片新增可编辑的 Alpha 轮廓外描边，按图片内容和动画帧缓存；新置图可应用预设不透明度。置图、截图及相关类型参数统一进入属性流程；矩形与圆形截图默认自由比例，按住 Shift 临时约束为 1:1。形状支持边框与填充颜色联动。
- **Images and capture.** Add editable outlines following image alpha contours, cached by image content and animation frame. Newly inserted images can apply preset opacity. Unify image, capture and type-specific property controls. Rectangular and circular captures use free proportions by default; hold Shift for a temporary 1:1 constraint. Shapes support linked outline/fill colors.

- **颜色、选择与撤销可靠性。** 颜色窗口采用可拖动的双栏布局，支持最近使用、个人色板与取色。统一颜色手势的预览、提交和取消，避免旧草稿覆盖撤销结果；最近颜色记录保存失败不再阻断基本改色。点选与框选依据可见像素和当前呈现的动画帧，透明内容、相同深度及重叠选框的渲染与选择顺序保持一致。
- **Reliable color, selection and undo.** Use movable two-column color windows with recent colors, personal swatches and eyedropper access. Share preview, commit and cancellation rules so stale drafts cannot overwrite undo results; recent-color history write failures no longer block basic color changes. Point and rectangle selection follow visible pixels and the presented animation frame, with consistent handling of transparency, equal depth and overlapping selection frames.

- **窗口焦点与多屏。** 统一所属窗口、菜单、颜色子窗口及模态对话框的焦点与层级，改进屏幕边缘放置和退出清理；固定窗口可在下次进入编辑时恢复。绘图范围支持具体显示器，断开时回退主屏、重连时恢复，并保留画布映射。修复编辑入口残留按键导致的等待、快捷键松开后的选框及临时窗口状态。
- **Window focus and multiple displays.** Unify focus and ordering for owned windows, menus, color panels and modal dialogs, improve edge placement and exit cleanup, and restore pinned windows on the next editing session. Select individual displays, fall back to the primary display on disconnect and restore the selection on reconnect while preserving canvas mapping. Fix entry waits caused by stale keys, selection feedback after shortcut release and temporary window state.

- **文件、历史与配置。** 文件关联菜单新增“还原改动”，支持撤销／重做；保存后立即刷新文件状态，历史画布可双击恢复。统一编辑、保存与恢复的容量限制，检测外部文件变更，防止跨画布类型恢复破坏会话。配置兼容保留未知字段，损坏时可先备份再修复；退出与历史写入补齐恢复和诊断处理。
- **Files, history and configuration.** Add undoable Revert changes to the bound-file menu, refresh file state immediately after saving and restore canvas history with a double-click. Align editing, save and recovery limits, detect external file changes and reject restores across canvas kinds. Retain unknown configuration fields across compatible edits and offer backup before repairing damaged configuration; strengthen shutdown, history writes and diagnostics.

- **日常绘制操作。** 隐藏画布时仍可创建新内容，仅预览本次新增内容，提交后显示并选中，取消则保持隐藏。头像双击统一切换显隐，`Tab` 折叠／展开工具条；补齐置图、截图、透明度和窗口快捷键。更新头像、工具图标及中英文帮助，保留输入框、菜单与对话框自身的按键行为。
- **Everyday drawing.** Create while the canvas is hidden, preview only new content, reveal and select it on commit, or remain hidden on cancellation. Double-click either launcher to toggle visibility and use `Tab` to fold or unfold the toolbar. Complete image, capture, opacity and window shortcuts, refresh artwork and bilingual help, and preserve text-field, menu and dialog key handling.

- **更新与故障恢复。** 更新安装使用独立启动器和可恢复事务，发行提供无签名 ZIP 与 SHA-256 校验文件，保留依赖锁、软件物料清单和更新包完整性检查。浮绘不再因慢绘制或界面超时主动结束进程；紧急快捷键请求正常释放输入，界面完全阻塞时仍须等待其恢复或由 Windows／用户处理。
- **Updates and failure recovery.** Use an independent launcher and recoverable update transactions, with unsigned ZIP releases, SHA-256 checksums, locked dependencies, a software bill of materials and update-package integrity checks. Slow rendering or UI timeouts no longer terminate the app automatically. The emergency shortcut requests normal input release; a fully blocked UI must still resume or be handled by Windows or the user.

## [0.2.1] - 2026-10-21

0.2.1 放宽强透视的调整范围，并完善安全区内的绘制与图层处理；同时修复编辑窗口拖动、快捷键、印章预览与高 DPI 图层排序等问题。工程格式继续使用 v6。

Version 0.2.1 expands perspective adjustment with safe-area drawing and layer handling, and fixes tool-window dragging, shortcuts, stamp previews and high-DPI layer ordering. Projects continue to use format v6.

- 放宽四点透视校准，允许地平线进入屏幕，统一安全区网格／贴面／效果裁剪与输入保护；立牌顶部仍可越过天际线并选取。调整松手后提供取消、整组移回开阔安全位置或明确删除，保留原始内容和尺寸，整次一步撤销；预设及工程重开保留强透视。
- Allow four-corner calibration with the horizon on screen, sharing safe-domain clipping and input protection across grids, Surface content and effects. Billboard tops remain visible and selectable above the horizon. On release, cancel, move affected groups to open safe positions, or explicitly delete them; preserve content and logical size with one undo step. Presets and reopened projects retain strong perspective.

- 修复编辑态拖动或缩放图层、属性等辅助窗口时明显卡顿并意外退出编辑的问题；连续刷新的画面优先让输入得到处理，正常的原生窗口移动和缩放保持编辑会话。
- Fix severe lag and unintended exits from drawing mode when moving or resizing tool windows such as Layers and Properties. Continuous canvas refreshes yield to pending input, and normal native window movement and resizing retain the editing session.

- “放置方式”的工具提示只显示名称和当前模式，主菜单同步；两种模式共用居中的大菱形地面和同一人物轮廓，默认模式沿正方形自身轴向平躺投影、略微缩小，立牌形象立于中央、圆头略高于菱形尖点，并断开被遮挡的地面线条，保持单色线条风格；加宽“置入图片”图标。
- Show only the Placement name and selected mode in its tooltip, synchronized with the main menu. Both icons share a large central diamond and one figure outline. Default mode projects the figure flat along the square's own axes at a slightly smaller scale; Billboard mode stands it at the center with its round head just above the top corner and gaps in the occluded ground outline. Retain monochrome strokes and widen the image-import icon.

- 修复立牌及贴面／立牌混合的可编辑印章悬停预览偏移、裁切的问题，缩放时同步处理地面锚点与离地高度；已有印章无需重新保存。
- Fix shifted and clipped hover previews for editable billboard and mixed Surface/Billboard stamps by scaling ground anchors and elevation together with the artwork. Existing stamps do not need to be saved again.

- 为矩形、椭圆、符号、序号和 Emoji 的单击放置增加 6 个逻辑像素的拖拽容差，按起始屏幕 DPI 换算；轻微抖动保留预设尺寸，超过容差后自由定大小。
- Add a six-DIP drag tolerance to click placement for rectangles, ellipses, symbols, numbered markers and emoji, scaled for the starting monitor's DPI. Slight movement keeps the configured size; crossing the tolerance starts free sizing.

- 统一画布、工具条与各编辑面板的快捷键路由，补齐属性、图层、画布设置和印章库的主命令入口；保留文本、列表、滑块、下拉框和预设的本地操作。支持行内文字及图层重命名先提交再执行工程命令，修复 Alt／Win 组合误触发和长按工具键反复开关参数的问题。
- Unify shortcut routing across the canvas, toolbar and editing panels, including missing Properties, Layers, canvas settings and stamp-library command routes. Preserve local text, list, slider, dropdown and preset operations; commit inline text and layer renames before project commands, reject Alt/Win aliases, and prevent held tool keys from toggling options repeatedly.

- 修复属性双击配对及 Enter 单选／多选入口，补齐属性窗口的编组快捷键；Ctrl 仅隐藏选框并保留选择。新增中键临时移动、Ctrl+N 新建及 Ctrl+Backspace／Ctrl+Delete 清空；Win+空格切换输入法不再仅因 Win 按下就退出编辑。
- Fix property double-click pairing and Enter routing for single and multiple selections, and forward grouping commands from Properties while Ctrl hides only selection handles. Add temporary Move with the middle button, Ctrl+N for a new canvas, and Ctrl+Backspace/Ctrl+Delete to clear. Preserve editing when Win+Space switches input methods instead of exiting on Win keydown.

- 修复启动早期或工程转交失败时错误弹窗黑底黑字的问题；提前初始化主题并提供独立配色兜底，同时让工程转交确认在保存对话框之前完成。
- Keep early startup and project-handoff error dialogs readable with startup theme initialization and a fallback palette, and acknowledge queued project handoffs before save confirmation dialogs.

- 在前台窗口或窗口层级变化后检查并恢复画布的实际置顶顺序，保留输入层、工具窗口和对话框的相对顺序，并避开截图期间的临时隐藏状态。
- Restore the canvas's actual topmost order after foreground or window-order changes while preserving input, tool and dialog order and temporary capture visibility.

- 修复高 DPI 下图层拖动排序松手后偏离占位符的问题，统一屏幕像素与列表逻辑坐标转换，单层与多选排序均保持预览落点。
- Fix layer drops shifting away from the insertion marker at high DPI by converting Thumb's screen-pixel completion endpoint back to list coordinates for both single-layer and multi-layer reordering.

## [0.2.0] - 2026-10-19

0.2.0 正式发布，整合本轮预览版反馈，完善绘图、工程与历史画布流程。立牌和深度优先遮挡保留实验性标记并默认关闭。新工程格式为 v6，可读取 v1～v5；旧版应用不能读取新保存的 v6 工程。

Version 0.2.0 completes this preview cycle with drawing, project and canvas-history improvements. Billboard placement and depth-priority occlusion remain experimental and off by default. New projects use format v6 and read versions 1–5; older apps cannot read newly saved v6 projects.

- 优化开启“深度优先遮挡”后的画布调整：普通画面只合成各输出当前可见区域，并复用有内存上限的 CPU 工作缓冲，减少多屏拖动画布边时的重复计算与分配；保持原投影、网格和深度遮挡规则。
- Speed up canvas adjustment with Depth-priority occlusion by composing ordinary scenes only within each output's visible region and reusing bounded CPU scratch surfaces. This reduces repeated work and allocations during multi-monitor edge dragging while preserving projection, grid and occlusion rules.

- 新增默认关闭的“调整时锁定网格大小”：锁定显示网格格长与原点，保留原透视算法，倾斜四点调整时网格交点与图层锚点保持对齐；行列改为实时只读小数覆盖量。校准增加原点标记，普通／参考网格及四点预览共用格距；撤销、工程和恢复数据保留锁定，重置／应用预设解除锁定。v6 兼容读取 v1～v5。
- Add opt-in **Lock grid size while adjusting**, retaining fixed display-grid spacing and origin with the existing projection algorithm. Tilted calibration keeps intersections aligned with anchors; row/column coverage updates as read-only fractional values. Calibration adds an origin marker; ordinary/reference grids and four-point previews share spacing. Undo, projects and recovery retain the lock; reset/presets release it. Version 6 reads versions 1–5.

- 透视画布的图层窗口新增默认关闭的“深度优先遮挡”。立牌锚点深度优先，完全同深度沿用图层顺序；画布底色、网格和贴面沿等深线参与局部遮挡。统一空间选取、截图／导出、缓存与实时滤镜的有序后方采样；关闭透视保留选择。v6 工程保存此开关，兼容读取 v1～v5。
- Add opt-in Depth-priority occlusion to Layers for perspective canvases. Anchor depth orders billboards, with layer-order ties only at identical depth; canvas color, the grid and Surface content participate in partial occlusion. Spatial picking, captures/exports, cache routing and finite rear-scene live-filter sampling follow the same rules. Disabling perspective retains the choice. Version 6 stores the option and reads versions 1–5.

- 新增默认关闭的“立牌模式（实验性）”，与原“贴面”放置共存。透视下先预览并点击固定等深线，再沿用原工具输入；创建期间显示中心与屏幕竖直锚点连线，完成后辅助线随选中轮廓显示。主体移动地面锚点，中心手柄调整正负离地高度，角点以中心缩放；混合组合旋转只影响贴面成员。逻辑尺寸、描边和高度按同一深度比例显示，宽高由屏幕拖拽反算，描边预设 5 始终保留逻辑值 5。文件／位图插入及合并印章遵循新建方式，可编辑组合印章和内部复制保留各图层数据。v6 工程保存放置数据，兼容读取 v1／v2／v3／v4／v5，不承诺旧版应用读取新格式。
- Add opt-in Billboard mode (experimental) alongside Surface placement. In perspective, preview and fix an equal-depth line before using the original tool gesture; show the center and vertical anchor connection while drawing and with selection handles afterwards. Moving the body moves the ground anchor, the center handle changes signed elevation, and corner resizing uses the center. Mixed-group rotation affects only Surface members. Logical dimensions, strokes and elevation share one depth scale: drag sizes are inverse-mapped, while a stroke preset of 5 stays logically 5. Fresh images and flattened stamps use new-object placement; editable stamps and internal copies retain per-layer metadata. Version 6 retains placement data and reads v1/v2/v3/v4/v5, without promising older-app support for new files.

- 新增通用 Shift 拖动移动约束：以本次拖动最初起点为基准，仅沿画布 X／Y 轴移动，中途切换 Shift 不重设原点；立牌同样约束地面锚点，不沿屏幕或等深线方向。
- Hold Shift while moving to constrain movement to canvas X/Y axes through the original drag start; changing Shift mid-drag never resets that origin. Billboard movement constrains its ground anchor rather than screen or equal-depth directions.

- 固定按钮与显隐按钮统一二态强调，开启时同时改变图标、边框和背景。画布调整入口按透视状态显示完整强调，点击仍打开画布设置。
- Unify active pin and visibility feedback across icon, border and background. The canvas settings action reflects perspective with its full active style while continuing to open settings on click.

- 透视贴面矩形／椭圆截图选区按画布平面投影，关闭透视后恢复对应几何形状；自由与多边形套索保持屏幕轮廓。立牌截图先选深度，保留捕获像素并反算逻辑尺寸。
- Project Surface rectangle/ellipse captures from canvas-plane geometry so their intended shape returns with perspective disabled; freehand and polygon lassos retain screen contours. Billboard captures choose depth first, preserve captured pixels and derive logical dimensions.

- 绑定工程时在工具条上方显示随折叠的文件名气泡，标记未保存修改；右键可取消绑定及打开位置。印章槽右键仅保留重命名、覆盖、删除、取消固定四项维护操作；使用与使用可编辑源仍位于印章库，取消固定仅移除当前槽。
- Show a folding filename bubble with unsaved state above the toolbar; detach or locate the file from its context menu. Limit stamp-slot menus to Rename, Overwrite, Delete and Unpin; use and editable-source actions remain in the library, and Unpin affects only the clicked slot.

- 第二轮反馈：新增手动欢迎页入口和署名项目链接；浮动图标默认开启并可从主菜单、托盘及设置切换。统一固定按钮、恢复色板透明棋盘格、关闭 Tab 焦点轮转与焦点框，重绘固定像素取色光标；文字编辑框增加留白及独立粗光标，修复鼠标移动干扰闪烁。透视画布新增任意顺序四点定位与逐点网格预览，固定双行调整／重置按钮，并修复角点快速重复点击时的 Ctrl 拖动起拖。精简双语提示，调整欢迎页和设置宽度以避免英文意外换行。
- Round two: reopen a persistent welcome page from menus and open the project from its credits. Enable the floating logo by default with menu, tray and settings switches. Unify pin buttons, restore transparency checkerboards for color controls, disable Tab focus navigation and rings, and redraw the fixed-size eyedropper. Add text editing padding and a distinct caret; keep idle mouse movement from resetting its blink. Add unordered four-corner perspective placement with progressive previews, fixed two-row controls, and corner double-click dragging with Ctrl. Shorten bilingual hints and improve English layout.

- “将标注移回可见屏幕”仅恢复完全屏外内容，保留已可见和部分可见对象；按当前多屏范围选择最近可放置位置，分组保留间距，透视外观不变，整次一步撤销，重复操作不再偏移。
- Recover only wholly offscreen content, leaving visible and partly visible objects untouched. Use the nearest usable position across the active displays, retain editable group spacing and projected appearance, and make recovery one undo step with no repeated drift.

- 新增默认关闭的预览版更新开关，可在设置及更新面板持久修改；当前运行预览版也须主动开启才接收新预览版。没有可用更新时仍展示当前版本发行日志，日志获取不依赖可安装包。
- Add a persistent preview-update switch, off by default, in Settings and the update panel. Preview builds also require opt-in for newer previews. Show current-version release notes even when no update is available, independently of installable assets.

- 审查并补齐主菜单、嵌套菜单、画布操作、屏幕重置、印章槽位与托盘图标；移除通用方框占位，菜单工具显示对应图形，穿透菜单与工具条共用对号，检查更新使用循环箭头。
- Audit main, nested, canvas, display-reset, stamp-slot and tray menu icons. Remove generic box placeholders, use distinct tool symbols, share the toolbar check mark for pass-through, and add circular arrows for updates.

- 设置按四类组织，统一卡片、间距与固定底部操作；新增可选的穿透模式吉祥物。复用原图与显隐眼睛状态，支持延迟单击／即时右键进入绘画、双击切换显隐，以及带阈值的独立拖动和每次启动位置重置。
- Group settings into four categories with consistent cards, spacing and fixed footer actions. Add an optional pass-through mascot using the same artwork and visibility states, delayed single-click or immediate right-click entry, double-click canvas visibility, threshold-based independent dragging and position reset on restart.

- 统一预设、色板、印章和图层排序的拖动预览及蓝线双端圆点；修复非首项快照空白、同一空隙重复插入位置和边缘裁切。跟随图可移出原窗口，多图层预览显示数量，取消和完成均清理浮层与原项状态。
- Unify drag previews and blue insertion lines with endpoint dots across presets, swatches, stamps and layers. Fix blank non-first-item snapshots, duplicate gap positions and edge clipping. Previews follow beyond the source window, show multi-layer counts and clean up fully on completion or cancellation.

- Shift 统一临时反转形状、截图、裁剪和滤镜矩形区域的等比开关；画笔、荧光笔及自由套索支持一次拖动中的分段直线，直线／箭头端点和多边形套索支持八方向约束。按键时的指针位置随输入包传递，松键立即固定终点。
- Shift temporarily inverts aspect constraints for shapes, snapshots, crops and rectangular filter regions. Freehand, Highlighter and freehand lassos support straight segments within one drag; line/arrow endpoints and polygon lassos support eight-direction snapping. Key packets carry pointer positions so releasing Shift fixes the endpoint immediately.

- 图层等比偏好随工程和撤销保留，Shift 临时反转；文字默认自由缩放并在边框内调整字号和换行。属性内容优先、几何信息最后，支持固定、衍生弹窗保留，以及双击／多选 Enter 在鼠标附近打开。
- Persist layer aspect preferences with Shift inversion; resize text by fitting its font and wrapping inside the frame. Prioritize content in Properties, put geometry last, and support pinning, nested focus retention and pointer-adjacent opening from double-click or multi-selection Enter.

- 文字改为画布内输入、选择和光标编辑，支持旋转／透视位置映射；Shift+Enter 换行，Enter 提交并保留选中，失焦自动提交，Ctrl 点击强制新建文字层。移除旧文字输入窗口，序号改由属性面板编辑。
- Edit text, selections and carets directly on the canvas with rotation/perspective mapping. Shift+Enter adds a line; Enter commits and keeps selection; blur commits; Ctrl-click forces a new text layer. Remove the old text dialog and edit numbers through Properties.

- 颜色即时应用并保留预览透明度，关闭二级面板只记录最终颜色；色板命名保留父弹窗，取色支持指针颜色气泡及面板恢复。
- Apply colors live with alpha-preserving previews and one final recent-color entry; retain the parent popup during swatch naming and restore panels after eyedropper sampling with a live color bubble.

- 修复部分透视实时效果印章的提示预览被拉伸，按图像实际比例展示并更新水平／竖直比例提示。
- Preserve pixel aspect in projected live-effect stamp previews and report their actual horizontal/vertical display scales.

- preview.4 反馈：画布行列并排、透视平面重置分裂按钮和屏幕回退缓存；官方预设恢复默认平面，工具条反映透视状态，单角拖动支持吸附及 Ctrl／Shift。
- preview.4 feedback: paired row/column controls, a display-aware split reset button with persisted fallback, default planes for official presets, perspective toolbar state and corner snapping with Ctrl/Shift.

- 工具条保留灰色新建与右侧红色扫把，移除画布下拉和新建默认画布。新建按文件及修改状态确认；清空立即执行、可撤销且不入历史。历史过滤空白与重复版本，恢复保留原排序，设置新增历史上限（默认 60）。
- Keep gray New and a red broom for immediate, undoable Clear without a history entry; remove the canvas dropdown and default-canvas command. Confirm New according to file and edit state; filter blank/duplicate history, preserve restore ordering and add a configurable 60-version default history limit.

- 新配置的绘图范围默认使用“全部屏幕”，仍可选择“仅主屏”；已有保存的范围选择保持不变。范围在设置保存后立即生效，无需重启；显式启动参数仍优先决定本次运行范围。
- New configurations default to All screens, with Primary screen only still available; existing saved scope choices are retained. Saving the scope in Settings applies it immediately, without restarting. Explicit startup options still determine the scope for that run.

- 画布面板的“重置透视平面”分裂按钮可选择屏幕并立即重建参考平面，主按钮重复上次选择；默认使用主屏，失效选择回退默认。选择作为应用偏好跨启动保留，不属于预设或工程。中央四向把手或框内空白处可整体跨屏移动校准框；调整透视遇到安全边界时以琥珀色提示，并限制在有效范围内。
- The canvas panel's Reset perspective plane split button selects a display and immediately rebuilds the plane; its main action repeats the last choice. The default uses the primary screen and unavailable choices fall back to it. This is an application preference retained across restarts, independent of presets and projects. Move the entire frame across displays with the central four-way handle or its interior. Perspective adjustments show an amber warning at the safe boundary and remain within the valid range.

- 新保存或覆盖的个人画布预设包含四角位置和完整透视校准，应用时恢复保存状态；官方预设恢复默认平面并关闭透视。缺少校准的旧个人预设继续保留当前四角、应用面板参数；旧预设无法找回从未保存的四角，需重新校准后覆盖保存。个人预设不会根据重置屏幕偏好自动缩放或搬移校准。
- Newly saved or overwritten personal canvas presets include corner positions and complete perspective calibration, restoring their saved state. Official presets restore the default plane and disable perspective. Older personal presets without calibration preserve current corners while applying panel parameters. Older presets cannot recover corners they never saved; recalibrate and overwrite them. Personal presets do not automatically scale or move calibration to the reset-display preference.

- 九种官方符号预设的默认插入尺寸统一为 100×100，重新选择旧版使用过的官方预设时同样应用；个人预设和已有对象的尺寸保持不变。
- All nine official symbol presets now use a 100×100 default insertion size, including when reselecting an official preset used in an earlier version. Personal presets and existing objects keep their dimensions.

## [0.2.0-preview.4] - 2026-10-18

- 恢复画布显示时保留窗口层级，避免绘画内容短暂盖住工具条或面板；截图临时隐藏后的界面恢复使用同一保序方式。
- Restoring canvas visibility preserves window stacking so artwork does not briefly cover the toolbar or panels. Visuals temporarily hidden for capture use the same stacking-preserving restore.

- 新增画布背景与透视校准面板：背景颜色和透明度独立于标注透明度；可设置网格列行、显隐、颜色、透明度、线宽和线型。拖动四角、边缘或内部校准平面，形状、文字、图片与动图随之变换，截图按选定屏幕位置逆变换放置。新保存的 v3 工程保留画布设置，旧 v1／v2 工程仍可读取，缺少的设置使用默认值。
- Added canvas background and perspective settings. Background color and opacity are independent of annotation opacity; configure grid rows, columns, visibility, color, opacity, width and pattern. Calibrate by dragging corners, edges or the interior; shapes, text, images and animations follow the plane, and snapshots are inverse-projected into their selected screen position. New v3 projects retain canvas settings; v1/v2 projects remain readable and use defaults for missing settings.

- 画布面板左侧显示属性，右侧提供官方与个人预设；预设可保存背景、网格及透视开关，保留当前校准角点和原点，按新行列数重新定标，一次应用可一次撤销。个人预设支持覆盖、重命名、删除与排序。
- The canvas panel shows properties on the left and official/personal presets on the right. Presets save background, grid and projection preferences while preserving the current calibrated corners and origin, recalibrating for new row/column counts in one undo step. Personal presets support overwrite, rename, deletion and reordering.

- 校准时显示全屏单像素黑白交替参考线，预览自定义网格时减淡，退出校准后隐藏；列行滑块按整数跳转，线型选项带有图示。密集网格自动减少可见线条，修复某些透视下行列数从 7 增至 8 时整片网格突然抽稀的问题。
- Calibration displays single-pixel alternating black/white guides across the screen, dims them beneath the configured grid and hides them when calibration ends. Row/column sliders use integer steps, and line patterns have illustrated choices. Dense grids reduce visible lines automatically, fixing abrupt grid-wide thinning when a count increased from 7 to 8 under certain projections.

- 印章库新增按 1–9、0 排列的紧凑十格快捷栏，支持拖放或选槽后点击固定、清空与按槽位顺序逐个取消固定。搜索与操作同排，说明收进问号帮助，印章按完整列宽连续滚动，移除分页；列表顺序会保存，并显示首个固定槽序号和组合／图片标识。
- Added a compact stamp shelf ordered 1–9, then 0, supporting drag-and-drop or click-to-assign pinning, clearing and one-binding-at-a-time unpinning in shelf order. Search shares the action row and instructions are in Help. Stamps scroll continuously in complete columns without pagination; entries retain their order and show the first assigned slot and group/image type.

- 印章库按钮空闲时与“新建印章”一样使用灰底，从库中选用印章时显示缩略图和蓝色选框，切换工具或快捷槽后恢复。动图小缩略图静止，悬停大预览播放；含实时桌面效果的组合保留静态预览回退。
- The idle stamp-library button uses the same gray surface as New stamp, shows a thumbnail with a blue outline for a stamp chosen from the library, and resets when switching tools or shortcut slots. Small animated-stamp thumbnails remain still while hover previews animate; groups containing live desktop effects retain a static preview fallback.

- 个人预设、色板和印章拖动排序时显示本地半透明跟随图和目标插入线，拖放到印章快捷槽时高亮目标槽；取消拖动不触发点击应用。
- Reordering personal presets, saved colors and stamps shows a local translucent preview and destination insertion line; dropping onto a stamp shelf highlights the target slot. Cancelling a drag does not apply the item.

- 属性面板随选择自动刷新，有效数值与颜色实时生效并支持撤销；多选仅显示共同适用的属性，移除手动确认和刷新按钮。
- Properties follows selection automatically, applies valid values and colors immediately with undo support, and shows common applicable fields for multiple objects, without Apply or Refresh buttons.

- 主菜单与当前工具条同步，快捷键右对齐，调整工具条分组顺序，禁用裁剪仍有提示。移除实色工具的创建入口和旧截图草稿操作入口；旧工程中的实色效果和冻结截图保留读取兼容。设置入口统一命名为“设置”，快捷键角标开关只保留在设置中。
- Synchronized the main menu with current tools, right-aligned shortcut labels, reordered toolbar action groups and retained disabled-crop tooltips. Removed solid-redaction authoring and obsolete capture-draft actions while retaining older solid effects and frozen projects. The settings entry is now named Settings, with shortcut-badge preferences available there.

- 工具条清空按钮改为红色软毛扫把，底色尺寸与同排按钮一致，二次确认保持不变；印章图标强化握柄和压印底座。增强工具条和面板共用按钮的悬停反馈，明暗主题同步。
- The toolbar clear action now uses a red broom button with the same surface size as its neighbors and retains second-click confirmation. Stamp icons have a clearer grip and stamping base. Shared toolbar and panel buttons have stronger hover feedback in both themes.

- 隐藏画布时应用角色图标同步闭眼；睁闭切换仅改变眼部，其他像素与透明度保持一致。工具条、托盘和任务栏使用对齐的原图和一致的缩放方式，避免切换抖动。
- The mascot closes its eyes while the canvas is hidden. Only the eye areas change; the remaining artwork and transparency stay identical. Toolbar, tray and taskbar states use aligned originals and matching scaling to avoid jitter.

- 新增默认关闭的当前用户登录启动设置，以及 `.floatcanvas` 工程打开方式注册、命令行打开和运行中实例的文件转交。注册结果显示在设置按钮下方，已有 Windows 默认应用选择保持不变。
- Added optional per-user sign-in startup, off by default, plus `.floatcanvas` registration, command-line opening and project handoff to the running instance. Registration results appear beneath the settings button, and existing Windows default-app choices are preserved.

## [0.2.0-preview.3] - 2026-10-18

- 实时滤镜创建先等待有效画面，显隐保留同一画布的最后有效缓存，消除等待新帧时的灰色闪框；准备中取消不新增对象或撤销记录。实时采集改为新帧通知唤醒并只处理最新合格帧，目标跟随显示刷新率、最高 60 FPS，不承诺与下层应用同帧。
- Live filters wait for valid pixels before insertion and retain the same canvas's last valid cache across visibility changes, avoiding gray flashes while awaiting a new frame. Cancelling preparation adds no object or undo entry. Capture wakes on new-frame notifications and processes only the newest valid frame, targeting the display refresh rate up to 60 FPS without promising synchronization with the underlying application's frames.

- 实时滤镜优先使用会话级窗口排除，避免将画布从其他截图软件中一并排除；按实际接口能力检测，旧系统保留兼容路径与说明。动图复用两侧静态标注缓存，动图及桌面滤镜的逐帧更新不再重复刷新面板。
- Live filters prefer session-local window exclusion so the canvas remains available to other capture tools. Actual interface availability is checked; older systems retain the compatibility path and a notice. Animated images reuse cached static annotations on either side, and animation/live-desktop frames no longer repeatedly refresh panels.

- 新增默认开启的“优先使用 GPU 加速”设置：滤镜场景在 GPU 上绘制整幅画布，轻量场景保留 CPU 缓存以减少读回开销。保存后无需重启即可生效，GPU 不可用或失败时回退 CPU；设置显示最近一帧实际后端、选择原因、设备、绘制耗时及帧数，不因查看状态而触发绘制。解码、采集读回和窗口提交仍包含 CPU 工作，已有配置保留兼容。
- Added **Prefer GPU acceleration**, enabled by default. Filter scenes render the entire canvas on the GPU, while light scenes retain CPU caching to avoid readback overhead. Changes apply on save without restarting, and unavailable or failed GPU rendering falls back to the CPU. Settings shows the last frame's actual backend, selection reason, device, draw time and frame counts without triggering rendering. Decoding, capture readback and window submission still involve CPU work; existing settings remain compatible.

- 工具条显隐按钮以睁眼表示可见、琥珀色强调的闭眼表示隐藏，悬停提示显示下一步操作。
- The toolbar visibility button shows an open eye when visible and a closed eye with an amber accent when hidden; its hover tooltip describes the next action.

- 实时画布新增动态模糊，与动态马赛克一样持续处理桌面及更低图层对象，移动区域会重新采样；模糊边缘使用额外采样范围。工程、恢复与可编辑印章保留动态区域，导出和合并图片使用当时的静态结果。实时滤镜需要 Windows 10 2004；较早系统继续静态降级，应用最低基线仍为 Windows 10 1607。
- Added live blur alongside live pixelation on the live canvas. Both process the desktop and lower objects and resample when moved; blur samples beyond its visible edge. Projects, recovery and editable stamps retain live regions; exports and merged images use a static result. Live filters require Windows 10 2004, with static fallbacks on earlier systems and the application minimum unchanged at Windows 10 1607.

- GIF 与动态 WebP 可从原始文件、编码剪贴板数据、文件复制粘贴或拖放导入并播放；工程、恢复、内部对象复制及可编辑组合印章保留原始动图，重开印章库后盖出仍播放。PNG／Bitmap 来源只能得到静态图，不按网址联网追原图。隐藏画布停止刷新，穿透仍播放；播放不产生撤销或自动保存，按需解码使用有界缓存。截图、PNG／JPEG 导出和合并图片取操作时一帧，缩略图静态，暂无播放控制、播放进度持久化或动画导出。
- GIF and animated WebP play when imported from original files, encoded clipboard data, copied/pasted files or drag and drop. Projects, recovery, internal object copying and editable group stamps retain the original animation, including stamps placed after reopening the library. PNG/Bitmap sources remain static; URLs are not fetched for originals. Hiding stops refresh while pass-through continues playback. Playback adds no undo or recovery writes and uses bounded on-demand decoding. Snapshots, PNG/JPEG exports and merged images take one current frame; thumbnails remain static. Playback controls, position persistence and animated export are not available.

- “更多”收拢为模糊和马赛克；实色遮盖保留主菜单与原快捷键入口。裁剪移至主工具条导入、截图之后，仅单选一张可编辑且未锁定图片时启用；无选、多选、图文混选和锁定状态禁用，不在空选时裁剪背景。
- More now contains Blur and Pixelate. Solid redaction retains its main-menu and existing shortcut entries. Crop is on the main toolbar after import and capture, enabled only for one selected editable, unlocked image. It is disabled for empty, multiple, mixed or locked selections and does not crop the background on an empty selection.

- 背景截图保留当前编辑和输入会话，不再先退出绘制再恢复，也不依赖外部窗口名单决定返焦。优先从采集中排除浮绘界面；必要时仅短暂隐藏视觉界面，旧系统保留兼容路径。每次重新采集当前桌面，静止画面无需人为触发更新。采集失败时，健康的编辑会话继续保留；真正外切、退出、隐藏或画布变化会取消插入，不抢回前台。
- Background snapshots retain the current editing and input session instead of exiting and re-entering drawing, without external-window allowlists for focus restoration. FloatCanvas first excludes its interface from capture, briefly hiding visual surfaces when necessary and retaining a compatibility path for older systems. Each request captures the current desktop, including static content without requiring an artificial update. Capture failures retain a healthy editing session; actual application switches, exit, hiding or canvas changes cancel insertion without reclaiming focus.

- 新增有大小上限的本地运行诊断与异常日志，记录采集方式、准备和取帧阶段、取消／失败原因及异常堆栈，并区分被抑制的按键尾流与真正外部输入。意外失败提示日志位置，主动取消仍保持安静。
- Added bounded local diagnostic and exception logs for capture strategy, readiness and frame acquisition, cancellation/failure reasons and exception stacks, distinguishing suppressed trailing key events from actual external input. Unexpected failures show the log location; intentional cancellation remains quiet.

- 截图改为实时画布上的原位静像：先选矩形、椭圆、自由套索或多边形套索，完成后才采集并作为普通图片插入，不再新建独立冻结草稿。可选仅背景、背景＋画布、保留透明度的仅画布及图片边框；保持截图工具便于连续操作。原有对象、旧冻结工程和历史草稿保留。
- Capture now places a static snapshot on the live canvas: select a rectangle, ellipse, freehand lasso or polygon lasso before capture, then insert an ordinary image without creating a separate frozen draft. Choose background only, background + canvas, or canvas only with transparency, plus an optional image border. The capture tool stays active for consecutive captures. Original objects, older frozen projects and history drafts are retained.

- 序号与 Emoji 新增拖动确定插入尺寸，实时预览并整体等比缩放；单击仍按配置尺寸居中插入，拖动不改写工具配置。松开后一次提交，取消不跳序号；保留选中后调整及 Ctrl 重叠创建。
- Numbered markers and emoji can now be sized by dragging, with a live preview and proportional scaling of the whole object. Clicking still inserts at the configured size, centered on the click, and dragging leaves tool settings intact. Release commits one operation; cancellation does not skip a number. Selection editing and Ctrl-based overlapping creation remain available.

- 修复恢复历史画布并在保存确认中选择“不保存”后意外退出绘制的问题。恢复、取消或失败保留原编辑／穿透模式；中途切到其他应用或主动退出时不抢回前台。历史列表新增保存时间和透明画布缩略图，仅保留浮绘自身标注；旧历史按需生成预览，预览不可用不影响恢复。损坏图片导致可选缩略图生成失败时，也不会阻止有效恢复存档的保存。
- Fixed restoring workspace history unexpectedly leaving edit mode after choosing **Don't save**. Restoration, cancellation and failures retain the original edit/pass-through mode without reclaiming focus after you switch applications or explicitly leave editing. History now shows save times and transparent canvas thumbnails containing only FloatCanvas annotations. Older history gets previews on demand, and unavailable previews do not prevent restoration. A failed optional thumbnail, including corrupt image data, no longer blocks saving otherwise valid recovery data.

- 统一内部窗口与弹层的焦点交接，修复印章重命名后关闭印章库可能使工具条消失、意外退出绘制的问题。点击画布会同时收起相关临时子层和未固定面板，并保留原始画布操作；固定面板保留，模态对话框仍需确认或取消。切换到其他应用仍释放输入，迟到的异步回调不抢回前台。
- Unified focus handoffs between app windows and popups, fixing the toolbar disappearing and editing ending unexpectedly after renaming a stamp and closing the library. Clicking the canvas dismisses related temporary child panels and unpinned panels together while retaining the original canvas action. Pinned panels remain open, and modal dialogs still require confirmation or cancellation. Switching to another application releases input; late asynchronous callbacks do not reclaim focus.

- 修复按住 Ctrl 从已有选框内连续绘制时，新图形未创建、原对象反而被移动的问题。拖动从按下鼠标时确定为创建或调整，中途松开 Ctrl 不改变本次操作。
- Fixed Ctrl-drawing from inside an existing selection moving the selected object instead of creating a new one. Each drag keeps the create-or-adjust action chosen at mouse-down, even when Ctrl is released before the mouse button.

- 修复通过 `=`／`+` 快捷键新建印章时，触发按键或长按重复字符覆盖默认名称的问题。工具条、画布和工具参数窗口入口均保留默认名称；松开快捷键后可正常输入。
- Fixed `=` / `+` stamp-creation shortcuts replacing the default name with the triggering character or its held-key repeats. Toolbar, canvas and tool-options entry points retain the default name; normal typing works after releasing the shortcut.

## 0.2.0-preview.2 — 2026-10-17

- Windows x64 最低启动基线降至 Windows 10 1607（内部版本 14393），包含 LTSB 2016、LTSC 2019 和 LTSC 2021，移除原先 22H2 的过高门槛。较早系统采用兼容的 DPI 与截图路径；动态桌面马赛克仍需 Windows 10 2004，新建区域在旧系统使用静态截图效果，已有动态区域以实色覆盖并提示。冻结截图和图片效果继续可用；较早 Windows 10 实机验证仍待补充。
- Lowered the Windows x64 startup baseline to Windows 10 1607 (build 14393), including LTSB 2016, LTSC 2019 and LTSC 2021, removing the overly restrictive 22H2 requirement. Earlier systems use compatible DPI and capture paths. Live desktop pixelation still requires Windows 10 2004; newly created regions use static snapshots on earlier systems, and existing live regions use solid coverage with a warning. Frozen-screenshot and image effects remain available. Testing on earlier Windows 10 systems is still pending.

- 各工具的基础预设与完整当前参数自动保存，切换工具、关闭参数窗口、切换模式及退出重启不再还原；从工具条重新进入箭头或圆角矩形时也保留修改。官方基线与预览同样持久保留，显式重选预设才恢复基线。临时调整不覆盖用户预设或已有对象，窗口布局仍每次启动重置。
- Each tool now saves its base preset and complete current parameters across tool switches, options-window closure, mode changes and app restarts, including when returning to arrows or rounded rectangles through the toolbar. Official baselines and previews persist too; explicitly reselect a preset to restore its baseline. Temporary changes leave personal preset definitions and existing objects intact, while window layouts still reset on startup.

- 修复三位及更长序号换行、超出标记的问题；数字按单行自动缩小适配，保留标记大小与设置字号，画布和导出一致。
- Fixed three-digit and longer numbered labels wrapping or overflowing their badges. Labels shrink to fit on one line, keeping the marker size and configured font size, consistently on the canvas and in exports.

- 官方工具默认前景色改为色板红（`#E03E3E`），填充保持透明；已有对象、用户预设和已保存的工具参数不变，界面选中强调色仍为蓝色。
- Official tool defaults now use the palette's red (`#E03E3E`) foreground with transparent fill. Existing objects, personal presets and saved tool parameters are retained; the interface selection accent stays blue.

- 工具条“新建画布”改为红底删除图标的“清空画布”：首次点击显示确认对号和红底白字的“确定清除吗？”气泡，再次点击执行，也可快速双击。点击其他位置、按 Esc 或退出编辑取消确认；保留清空前归档和历史恢复。
- Replaced the toolbar's New canvas action with a red **Clear canvas** delete button. Click once for a confirmation checkmark and a red **Clear canvas?** bubble with white text, then again to clear; a quick double-click also works. Click elsewhere, press Esc or leave edit mode to cancel. Archiving before clearing and workspace-history restoration are retained.

## 0.2.0-preview.1 — 2026-10-17

本版本更新：

- 欢迎页版本号可打开检查更新面板，自动查询本项目的 GitHub Release，并常显项目链接。支持下载进度、取消、校验和应用内安装；完整 ZIP 位于用户可写的本地目录时，可自动替换程序、重启并恢复画布。正式版只接收正式更新，预览版也接收更新的预发布版本。

- 修复首次切换工具时继承其他工具临时颜色和线型的问题；各工具独立初始化并保留自身参数，官方预览不随临时编辑变化。统一官方与个人预设标题下方的留白。

- 统一各级小色块的直角弱描边，并按当前 DPI 对齐尺寸与间距；颜色填满通用圆角按钮内侧。二级色板每排十色，官方与个人工具预设每排五项，滚动条出现后仍保留完整列宽。个人预设区域最少四排，并随参数面板高度伸展；更多预设在区域内滚动。

- 默认快捷键使用 Ctrl＋抑音符号切换编辑／穿透，Ctrl＋Shift＋抑音符号切换画布显隐，保留已有自定义绑定。编辑与显隐独立，隐藏时不能添加内容。每次启动显示精简欢迎页与红色爱心署名，窗口布局在重启后复位。
- 两排紧凑工具条保留选择／橡皮与十项绘图入口，下排提供印章库、新建印章和十格快捷槽；上下留白与两排间距统一为 2 DIP，保持顶边位置并收紧底部，液晶屏与下排对齐，按钮和槽位统一为 3 DIP 圆角。空槽、已绑定槽与选中槽的边框逐级增强，空槽和已绑定槽使用较轻的中性轮廓，选中蓝框保持清楚。上排角标位于右上，下排位于左下，所有角标可统一显隐；M 打开更多，主键盘 -／+ 打开印章库／保存选择为印章。
- 提高工具条快捷键角标的清晰度，修复 150% 缩放时角标被裁剪，缩窄底色遮罩以保留相邻边框；统一绘图工具图标的有效视觉大小，并改善印章槽边框和缩略图的辨识度。
- 工具参数改为可自由拖动的独立窗口，标题使用当前工具名。初次打开靠近工具条，工具条收起时可在鼠标附近召唤；移动或收起工具条不移动面板。Esc 逐层关闭颜色子面板与未固定面板。修复子面板关闭、命名和主题应用导致父面板或工具条消失的问题。
- 官方与我的预设统一为小方形预览，悬停显示名称；我的预设只显示当前工具并在独立区域内滚动，每个工具至少有一个官方预设。点击立即应用，参数修改保留选中，再点可还原；支持左键拖排、右键管理和统一命名窗口，删除选中项回到首个官方预设。
- 颜色主行新增两排十色直达，色值按钮使用完整颜色底与对比文字。二级面板保留色谱、色相、透明度与最近 20 色，关闭时自动应用；新增可命名、拖排和右键管理的我的色板。颜色控件、数值和下拉输入不触发绘图快捷键。
- 自由画笔、荧光笔和印章绘制后不自动选中；线条及箭头仅拖动创建。形状、文字、序号和表情支持连续插入后直接调整，Ctrl 可重叠创建。线型与箭头选项增加图示，线宽增加视觉预览。
- 矩形、椭圆和符号的非等比调整修改真实几何并保留线宽与圆角；符号支持默认宽高。文字及序号提供系统字体选择与预览，序号字号影响实际尺寸，支持开始值、步进和独立保存在画布中的当前计数；表情使用“大小”与更大的滑块范围。
- 实时画布新增动态马赛克区域，从更多工具打开，持续处理其下的桌面和浮绘元素，可移动、旋转、缩放并保存工程；采集不可用时实色覆盖。截图及图片保留静态效果，导出、图片复制和合并印章使用操作时快照。存在可见动态区域时，外部截图可能不包含其他标注；应用内导出保留完整合成，删除或隐藏动态区域后恢复正常捕获。
- 清空入口改为新建画布，先归档当前工作区，再从空白开始；可从历史恢复。正常启动保持空白，提交内容自动保存恢复数据；修复退出时取消恢复写入可能引发异常的问题。
- 使用简化的小图灵托腮握笔透明图标，PNG／ICO 按主体等比撑满。角色向左上放大，皇冠超出条身并覆盖左侧圆角；支持单击菜单、双击展开／收起与拖动工具条。状态屏使用灰绿／暗棕的计算器式配色，长信息悬停滚动。
- 属性与图层使用统一圆角悬浮面板、匹配的帮助／关闭图标和双斜线缩放角，移除最小化与最大化，修复 Windows 11 圆角重复描边。属性连续显示适用字段，底部应用／重载保持可见；图层支持显示、锁定、排序、重命名、编组与解组。
- 新增可编辑及合并图片印章、保留的源对象、搜索管理、十格数字快捷栏和大图悬停预览。新印章自动填入首个空槽；放置保持保存尺寸。
- 工程格式升级为 v2，继续读取 v1，新保存使用 v2；旧版明确拒绝不兼容格式，避免重存丢失新信息。改善系统勿扰及 ShareX 窗口识别兼容；Windows 自带截图的窗口识别仍有已知限制。

Changes in this version:

- Click the welcome-screen version to check this project's GitHub releases, with a persistent project link. Added download progress, cancellation, verification and in-app installation. Complete ZIP packages in a writable local folder can replace the app, restart and restore the canvas automatically. Stable versions receive stable updates; previews also receive newer prereleases.

- Fix first-use tools inheriting another tool's temporary color and line pattern. Tools initialize independently and retain their own state; official previews remain stable during edits. Match the spacing below official and personal preset headings.

- Small color swatches share square corners, subtle outlines and DPI-aware pixel spacing. Color fills the inside of rounded value buttons. Secondary palettes fit ten colors per row, and tool presets fit five tiles, including when scrollbars are present. The personal preset viewport accommodates at least four rows and expands alongside taller tool options; additional presets scroll within it.

- Default shortcuts use Ctrl plus backtick for edit/pass-through and Ctrl+Shift plus backtick for visibility, retaining custom bindings. Editing and visibility are independent; hidden canvases cannot accept new content. A concise welcome with a red-heart credit appears on startup, and window layout resets after restart.
- The compact two-row toolbar includes Select/Eraser, ten drawing entries, stamp management and ten stamp slots. Top, middle and bottom inner spacing is 2 DIP, tightening the bottom while keeping the top fixed; the status display aligns with the lower row, and buttons and slots use matching 3 DIP corners. Slot outlines progress from faint empty slots through moderate assigned slots to the unchanged selected blue frame. Hints sit at the upper right or lower left and can all be hidden together. M opens More; main-keyboard -/+ opens the stamp library or saves the selection as a stamp.
- Improved toolbar shortcut readability, fixed clipped hints at 150% scaling, and narrowed their background masks to preserve neighboring frames. Balanced the visible size of drawing-tool icons and improved stamp-slot outlines and thumbnails.
- Tool options use a freely movable window titled with the current tool. It initially opens near the toolbar, or near the pointer when the bar is collapsed; toolbar movement or collapse leaves it in place. Escape closes the color child panel before an unpinned tool window. Fixed child-panel, naming and theme actions dismissing parent panels or the toolbar.
- Official and personal presets share compact preview tiles with names on hover. Personal recipes are filtered by tool and scroll within their own viewport; every tool has an official default. Click to apply, retain selection while editing, and click again to restore. Added left-drag reordering, context management and a shared name dialog; deleting the selected personal recipe applies the first official one.
- Color inputs offer ten quick colors beside a full-color value button with contrasting text. The secondary picker retains spectrum, hue, opacity and the 20 most recent colors, applying drafts when it closes. My swatches supports naming, reordering and context management. Input in color, numeric and dropdown controls does not trigger drawing shortcuts.
- Freehand, Highlighter and stamps remain unselected after drawing; lines and arrows require dragging. Shapes, text, numbers and emoji support consecutive insertion and immediate adjustment, with Ctrl for overlapping creation. Line patterns and arrowheads include diagrams; stroke width has a visual preview.
- Non-proportional rectangle, ellipse and symbol editing changes actual geometry while retaining stroke width and corners. Symbols have default dimensions. Text and numbered markers offer system-font previews; marker font size affects actual dimensions, with a starting value, increment and document-owned current counter. Emoji uses a Size label and a larger slider range.
- Added live pixelation regions through More. They continuously process the desktop and FloatCanvas elements underneath, support transforms and project saving, and use solid coverage when capture is unavailable. Screenshots and image effects remain static; export, image copying and merged stamps use operation-time snapshots. While live regions are visible, external capture may omit other annotations; use in-app export for the complete composite. Removing or hiding live regions restores normal capture behavior.
- Replaced Clear with New canvas, archiving the current workspace before starting blank. Restore it through workspace history. Normal startup stays blank, with automatic recovery saves for committed edits. Fixed an exception when shutdown cancels a recovery write.
- Added the simplified transparent Little Turing mascot, fitted proportionally in PNG/ICO. It extends above and left of the bar, covering its left corners, with click-menu, double-click collapse and drag movement. The scrolling status display uses calculator-inspired gray-green and dark-brown colors.
- Properties and Layers share rounded floating panels, matching help/close icons and a small diagonal resize grip. Removed minimize/maximize and duplicate Windows 11 corner outlines. Properties keeps applicable fields together and Apply/Reload visible; layers support visibility, locking, ordering, naming, grouping and ungrouping.
- Added editable and flattened stamps, retained editable sources, library search/management, ten number-key slots and larger hover previews. New stamps fill empty slots automatically and retain their saved placement size.
- Upgraded projects to v2 while retaining v1 reading support; older apps reject incompatible formats to prevent data loss. Improved Do Not Disturb and ShareX window-detection compatibility. Window detection in Windows Snipping Tool still has a known limitation.

## 0.1.1-preview.9 — 2026-10-16

- 默认 Windows Release 包不再附带 .NET 运行时，并排除调试符号文件（PDB），减小下载与解压体积。
- 启动需要兼容的 .NET 10 Windows Desktop Runtime x64。缺少时显示 .NET 安装提示，用户可前往微软下载并安装，完成后再次启动浮绘。
- 发布时仅保留简体中文和英文的依赖语言资源。

- The default Windows Release package no longer bundles the .NET runtime and excludes debug symbols (PDB files), reducing download and extracted size.
- A compatible .NET 10 Windows Desktop Runtime x64 is required. If it is missing, a .NET installation prompt links to Microsoft's download page; install the runtime, then start FloatCanvas again.
- Dependency language resources are limited to Simplified Chinese and English when publishing.

## 0.1.1-preview.8 — 2026-10-16

- 直接向画布拖入图片，取代临时“拖入图片…”窗口。拖住图片时按切换快捷键展开画布，松手后图片中心对准落点；多图略微错开，可整体撤销。
- 文件选择和剪贴板粘贴继续在可见画布中央插入图片。网页链接不作为图像导入，浏览器拖入取决于来源提供的图像内容。

- Drag images directly onto the canvas instead of using the temporary **Drag in images…** window. Hold the image, use the toggle shortcut to open the canvas, and release to center it on the drop point. Multiple images are offset slightly and can be undone together.
- File-picker and clipboard imports remain centered in the visible canvas. Web links are not imported as images; browser dragging depends on the image content provided by the source.

## 0.1.1-preview.7 — 2026-10-15

- 修复操作画布后工具条无法点击的问题。
- 透明 PNG 图片导入时保留原始图片精度。

- Fixed the toolbar becoming unclickable after interacting with the canvas.
- Preserve original image precision when importing transparent PNG images.

## 0.1.1-preview.6 — 2026-10-15

- 自定义快捷键后，工具提示、辅助访问名称和已打开的欢迎说明同步显示当前组合。
- 使用指南补充被系统或其他应用截获的快捷键如何处理。

- Tooltips, accessibility names and an open welcome screen now show the current custom shortcuts.
- The user guides explain combinations intercepted by Windows or another application.

## 0.1.1-preview.5 — 2026-10-15

- 新增临时“拖入图片…”窗口，可在操作桌面时向原画布或截图草稿导入图片。
- 图层列表可单独收起，保留属性面板中的输入。
- 改善自动发布失败后的任务重试，保持构建产物与发布内容一致。

- Added a temporary **Drag in images…** window for importing into the original canvas or capture draft while using the desktop.
- The layer list can be collapsed independently while retaining property input.
- Improved workflow retries after a release failure while keeping publication tied to its verified build artifact.

## 0.1.1-preview.4 — 2026-10-15

- 裁剪及图片效果要求单选一张未锁定图片，避免误改截图背景。
- 从外部剪贴板粘贴图片后自动切换到选择工具，可直接移动图片。
- “移回可见屏幕”保留锁定、隐藏对象及截图裁剪框，维持对象间距。
- 截图草稿完全落在活动屏幕外时，自动把视图平移回主屏，保留原图与标注。

- Cropping and image effects require one unlocked image, preventing unintended edits to the screenshot background.
- Pasting an external clipboard image switches to selection so it can be moved immediately.
- Moving annotations into view preserves locked and hidden objects, object spacing and the screenshot crop.
- Screenshot drafts completely outside active screens are brought back onto the primary screen without changing the source image or annotations.

## 0.1.1-preview.3 — 2026-10-15

- 编辑文字或序号时，若目标随后被锁定或删除，提交会保留输入并说明原因；解锁或撤销删除后可重试。

- When a text or number target is locked or deleted while its editor is open, submitting keeps the draft and explains the problem. Unlock the target or undo its deletion to retry.

## 0.1.1-preview.2 — 2026-10-15

- 新增自动、简体中文和英文界面语言设置，保存后重启生效。界面语言不改变用户内容或输入法。
- 提供中英文 README 和使用指南。
- 默认仅在主屏绘图和截图，也可在设置中选择全部屏幕。
- 改善编辑时的键盘接管、图片导入后的快捷键焦点及截图工具条显示。
- 提供项目 MIT 许可证和按版本 tag 打包发布的工作流。

这是预览版本。Windows 10、物理双屏、完整全屏应用兼容和长期稳定性仍需更多验证。

- Added Automatic, Simplified Chinese, and English interface settings, applied after restarting. Interface language does not change user content or input methods.
- Added Chinese and English READMEs and user guides.
- Drawing and capture use the primary screen by default; all-screen mode remains available in Settings.
- Improved keyboard ownership while editing, shortcut focus after importing an image, and capture toolbar visibility.
- Added the project's MIT license and a version-tag release workflow.

This is a preview release. Windows 10, physical dual-monitor use, broader fullscreen compatibility, and long-term stability need further validation.

## 0.1.1-preview.1 — 2026-10-15

- 增加主屏工作范围设置，保留标注的原始位置。
- 改善文字续编、截图处理、图像导出和编辑状态保留。

- Added primary-screen scope while preserving annotation coordinates.
- Improved text re-editing, capture processing, image export, and editing-state continuity.

## 0.1.0 — 2026-10-15

- 初始 Windows 预览：屏幕标注、工具条、对象编辑、贴图、截图与工程保存。

- Initial Windows preview with screen annotation, a floating toolbar, editable objects, images, capture, and project saving.
