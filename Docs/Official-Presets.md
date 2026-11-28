# 官方预设与工具命名设计

本文规定官方内容、排序、名称与交互契约；完整参数以 `ToolPresetLibrary`、`CanvasPresetLibrary` 为准。

## 内容原则与兼容边界

- 每个工具族的第一项是最通用的标准范式，其后是有明确用途的常用组合。分类是内容设计规则，图库继续使用现有“官方预设 / 我的预设”布局，不增加分组控件。
- 标准范式使用软件前景色板红色 `#E03E3E`。文字、描边、序号底色及预留截图边框均如此；序号的白色文字、表情本色、透明画布背景属于用途本身。
- 常用组合使用完整、确定、互相独立的参数快照；切换预设不继承上一工具的颜色、尺寸、箭头、序号或其他参数。符号工具保留首项 `official.triangle` ID，移除重复的逐几何官方项并使用新的样式 ID；个人预设不删除。其他工具的已有官方 ID 保持。
- 浅红填充使用软件背景色板红色 `#FFDCDC`。黄色、绿色、蓝色、黑色分别取软件前景色板 `#CB912F`、`#448361`、`#2383E2`、`#252525`。
- 不迁移或覆盖个人预设；不修改通用模型的缺字段默认语义。旧个人预设仍按原兼容逻辑读取。
- 选择、橡皮擦、印章没有可区分的工具外观参数，因此只保留一个标准范式。印章内容仍由素材库决定，不用重复预设伪造不同效果。

## 官方清单与顺序

每个工具族的第一项为标准配置，其余为常用组合。尺寸、线宽与字号使用逻辑像素。

| 工具 | 官方顺序（中文 / English） | 主要组合与用途 |
| --- | --- | --- |
| 选择 | 标准选择 / Standard selection | 标准指针选择；无外观变体。 |
| 橡皮擦 | 标准橡皮擦 / Standard eraser | 标准擦除；无可保存的粗细或范围模式。 |
| 画笔 | 标准画笔 / Standard pen、精细画笔 / Fine pen、粗笔标注 / Bold pen、点状画笔 / Dotted pen | 红、蓝、橙、紫，线宽依次为 6、2、16、24 px。最后一项为点线。 |
| 荧光笔 | 标准荧光笔 / Standard highlighter、黄色宽幅荧光笔 / Wide yellow highlighter、蓝色扁头荧光笔 / Blue flat-tip highlighter、点划荧光笔 / Dash-dot highlighter | 红色圆头 24 px、黄色圆头 48 px、蓝色扁头 32 px（0°），以及绿色圆头点划线 16 px。 |
| 直线 | 标准直线 / Standard line、指示箭头 / Pointing arrow、弧形箭头 / Curved arrow、双向箭头 / Double arrow、参考虚线 / Dashed reference line | 红色直线宽 4、蓝色实心箭头宽 6、紫色弧线开放箭头宽 4、绿色双端开放箭头宽 3、黑色虚线宽 2。 |
| 矩形 | 标准矩形 / Standard rectangle、圆角标注框 / Rounded annotation box、半透明重点区 / Translucent highlight box、虚线参考框 / Dashed reference box、深色底板 / Dark backing | 自由比例，首项为红色 4 px 描边。圆角框用蓝色 4 px 描边及 12 px 圆角，点按为 144×96。重点区用橙色 3 px 描边和 40% 不透明度的浅黄色填充。参考框用深灰 2 px 虚线，底板为深灰实心，点按为 144×96。 |
| 圆形 | 标准圆形 / Standard circle、正圆圈注 / Circle annotation、椭圆高亮 / Ellipse highlight、实心圆点 / Solid dot | 首项为红色 4 px 描边，点按为 108×108，拖动为自由比例。正圆用蓝色 4 px 描边并锁定 1:1。椭圆高亮用橙色 2 px 描边和 40% 不透明度的浅黄色填充，点按为 144×96。实心圆点用绿色填充并锁定 1:1，点按直径 36 px。 |
| 文字 | 标准文字 / Standard text、正文注释 / Body note、居中注释 / Centered annotation、白字深边 / Outlined white text、蓝色标签 / Blue label | 前三项是普通文字，分别为红色 36、黑色 24、蓝色居中 28。白字深边为 36，蓝色标签为 28。五项都可继续编辑主色、字体、字号和对齐。 |
| 序号 | 一级序号 / Level 1、二级序号 / Level 2、三级序号 / Level 3 | 均为实心白字，从 1 开始、步长为 1。一级为 72 px 红底数字（1、2、3），二级为 64 px 蓝底小写字母（a、b、c），三级为 56 px 绿底小写罗马数字（i、ii、iii）。 |
| 符号 | 标准符号 / Standard symbol、对话注释 / Callout、完成标记 / Completion mark、错误标记 / Error mark、位置标记 / Location marker | 依次为红色空心五角星、蓝边半透明浅蓝对话框、绿色实心对勾、红色实心叉号和深灰实心定位针。点按长边分别为 72、160、48、48、64 px。 |
| 表情 | 标准表情 / Standard emoji、看这里 / Look here、小提示 / Tip、请注意 / Heads up、庆祝一下 / Celebrate | 依次是 😀、👀、💡、⚠️、🎉，点按大小为 72、48、64、72、88 px，统一使用 Windows 样式。 |
| 模糊 | 标准模糊 / Standard blur、强效模糊 / Strong blur | 强度分别为 12 和 24。 |
| 马赛克 | 标准马赛克 / Standard mosaic、粗格马赛克 / Coarse mosaic | 标准和粗格预设分别使用默认格长和较大格长。 |
| 裁剪 | 自由裁剪 / Free crop、正方形裁剪 / Square crop | 自由比例、锁定 1:1；由实际图片局部坐标约束路径执行。 |
| 置入内容 | 基础图片 / Basic image、半透明参考图 / Half-opacity reference、淡色描摹底图 / Faint tracing reference | 三项图片预设的不透明度为 100%、50%、25%，适用于导入、粘贴和拖放的贴面及立牌图片。替换资源保留既有图片外观。 |
| 截图 | 矩形截图 / Rectangle capture、圆形截图 / Circle capture、含标注截图 / Capture with annotations、红框截图 / Red-border capture、自由套索截图 / Freehand lasso capture、多边形套索截图 / Polygon lasso capture | 首项矩形、仅背景、无边框；圆形；矩形且包含画布；矩形红框宽 4；自由套索；多边形套索。无边框组合仍保存红色边框色；全部官方项显式关闭持久等比，矩形／圆形仅按住 Shift 时临时 1:1。 |
| 印章 | 标准印章 / Standard stamp | 使用素材库选择的实际印章。 |
| 键盘演示 | 标准键盘演示 / Standard keyboard demo、按键跟练 / Key practice、实时键盘 / Live keyboard | 三项均为白字配半透明深灰底。标准预设记录快捷键，最多 2 条，松开后 1500 ms 淡出；按键跟练用仿真键帽记录所有按键，最多 3 条，1200 ms 淡出；实时键盘支持编辑布局。 |
| 鼠标演示 | 标准鼠标演示 / Standard mouse demo、点击提示 / Click effects、拖动示意 / Drag demo | 标准预设显示 30% 不透明度的黄光圈和点击环；点击提示使用半径 30 px、时长 600 ms 的点击环；拖动示意显示黄光圈与 3 px 蓝色轨迹，轨迹在 600 ms 内淡出。左、右、中键点击环分别用色板黄、蓝、紫。 |
| 画布 | 透明画布 / Transparent canvas、讲解白板 / Presentation whiteboard、课堂黑板 / Classroom chalkboard、手写笔记 / Ruled notebook、方格制图 / Diagram grid、镜头分镜 / Storyboard、透视搭景 / Perspective layout | 依次用于屏幕标注、白板讲解、暗底板书、48 px 行距的笔记、48 px 可隐藏蓝色网格、150% 的分镜纸，以及在原画面上校准近宽远窄的透明地面。 |

符号形状选择器继续使用 `Symbol.*` 双语资源，四项预设与其余普通工具内容使用 `Recipe.*` 双语资源，画布沿用 `CanvasPreset.*`。工具显示名称与官方配方名称分离，今后调整配方名不会改动工具条显示名。

## 画布与可选参数的启用规则

项目当前没有独立的 Board/画板工具或图层模型。白板、黑板属于 `EditorTool.Canvas` 对应的 `SceneDocument.Canvas` 设置，由 `CanvasPresetLibrary` 应用；普通矩形等属于 `ToolPresetLibrary`。

| 参数 | 行为 |
| --- | --- |
| 关闭的画布网格 | transparent、whiteboard、blackboard 均显式保存 `GridVisible=false`、色板红色、线宽 1、正行列数。只打开一次“显示网格”即可看到网格。 |
| 透视参考 | 前六项默认平面，打开透视即可校准。透视搭景直接按当前参考屏幕生成梯形四角。个人预设恢复保存的四角。 |
| 截图边框 | 0 宽直接表达“无边框”，没有另一个开关；边框色保持不透明红色，单次提高宽度即可显示。 |
| 直线箭头 | None 表达关闭端点；箭头尺寸 0 有自动尺寸语义，不是无效尺寸。选一次端点样式即可显示。 |
| 图形填充 | 透明色直接表达“无填充”，没有独立填充开关；轮廓标准保持透明内填。实心样式用主要颜色填充。切到描边后，主要颜色用于描边，次要颜色用于填充。 |
| 可见内容与特效 | 有效描边、文字颜色、总体不透明度、字号、尺寸和特效强度均非零；高亮不重复降低 alpha。 |
| 贴图透明度 | 新图创建及立牌路径使用 Image 工具的 Opacity 参数；替换图片保持原外观。 |

通用 `CanvasPresetParameters.GridColor` 默认值保持原样，避免改动旧个人预设省略该字段时的行为。

## 工具名称与新建个人预设名称

- L 工具统一显示“直线 / Line”，O 工具统一显示“圆形 / Circle”。快捷键仍为 L、O。
- `ToolDisplayName` 为不含快捷键的共享名称入口，覆盖工具条/提示/辅助技术名称、工具菜单、状态、参数窗标题和新建预设默认名。保留兼容资源入口的相同名称。
- 所有工具新建个人预设统一为“{本地化工具显示名}预设 / {localized tool display name} preset”，例如“直线预设 / Line preset”“圆形预设 / Circle preset”“画布预设 / Canvas preset”“贴图预设 / Image preset”。不附快捷键字母。
- 箭头、双箭头、圆角矩形、旧三角形别名使用当前工具族名称。用户已有预设名称不变。
- README 和中英使用指南同步工具入口名称；具体几何对象仍可称为“椭圆 / Ellipse”，截图圈选入口则统一称为“圆形 / Circle”。

## 交互契约

### 截图创建与图层编辑

- 截图配置不提供持久“等比缩放”开关。矩形和圆形截图默认自由比例；只在按住 Shift 时临时约束为 1:1，释放立即恢复，无须额外移动鼠标。
- 平面和透视贴面的比例约束在画布平面中计算；立牌截图在屏幕选区中计算。套索拉直和多边形八方向约束保持。
- 旧个人预设或工具状态中的 `ConstrainAspect=true` 在应用到截图工具时归一为 false，截图圈选本身也只读取 Shift。新工作快照与个人保存入口输出 false；全部官方截图项显式为 false。不修改旧个人预设文件的原始值，通用字段仍服务于其他工具。
- 圈选按钮、提示、辅助技术名称及官方预设名称统一为“圆形 / Circle”；内部 `CaptureShape.Ellipse` 不变。名称不强制正圆，自由比例仍可圈选椭圆。
- 创建好的截图仍是图片图层，属性中的等比开关和宽高联动保留；裁剪、模糊、马赛克区域以及其他图形的等比能力保持。

### 符号样式与几何

符号工具提供实心和描边两种样式。五项官方预设分别用于提醒、注释、确认、标错和定位。点按以预设长边创建，尺寸按图案紧贴轮廓的包围盒计算。普通拖动保持原比例，按住 Shift 可自由拉伸。图案选择器包含 18 项内置图案，外加一个自定义槽。提取预览可调整不透明度阈值和轮廓细节，确认的矢量轮廓可随个人预设保存，并在创建图层时留下独立的轮廓快照。

| 类别 | ID | 名称 | 参数 |
| --- | --- | --- | --- |
| 标准范式 | `official.triangle` | 标准符号 / Standard symbol | 72 px 五角星，红色 4 px 实线描边，透明填充 |
| 常用预设 | `official.symbol-soft` | 对话注释 / Callout | 160 px 对话框，蓝色 3 px 实线描边，60% 不透明度的浅蓝填充 |
| 常用预设 | `official.symbol-filled` | 完成标记 / Completion mark | 48 px 对勾，绿色实心 |
| 常用预设 | `official.symbol-error` | 错误标记 / Error mark | 48 px 叉号，红色实心 |
| 常用预设 | `official.symbol-dashed` | 位置标记 / Location marker | 64 px 定位针，深灰实心，中心圆孔透明 |

三角形、五角星、爱心、对勾、叉号、菱形、五边形、六边形和对话框在选择器中切换，保留当前样式和尺寸，并创建对应的可编辑图层。矩形、圆形等独立工具预设保持独立，个人预设不删除。

### 序号边界

| 调整前状态 | 应用序号预设或改变起始值后的当前序号 |
| --- | --- |
| 起始 100、当前 100，切换起始为 1 | 更新为 1 |
| 起始 100、当前 101，切换起始为 1 | 保持 101 |
| 已有图层但当前仍等于旧起始值 | 仍跟随新起始值 |
| 没有图层但当前不等于旧起始值 | 仍保留当前值 |
| 步长 0，已插入且当前仍等于旧起始值 | 仍按相等关系跟随 |

官方和个人预设、手填起始值、滑块和图标拖动使用同一规则。一次连续手势按开始时的相等关系决定，拖动途中经过当前值不会突然改变联动策略；取消恢复原起始值，已推进的计数保持。手势中切换画布、工具或在同一会话内撤销／替换文档后，旧回调不写入新上下文，同时核对会话与实际文档身份。

独立保留真正的序号起始基准，其他工具完整快照中的隐藏起始字段不会意外移动当前计数；切回序号工具仍按实际旧起始值判断。现有序号图层数值和步进规则不回写，当前序号仍随各自画布保存。自动同步当前序号仍标记文档变化供保存／恢复使用，但不会意外显示隐藏的画布；实际新增图形后仍按原规则显现。

## 验证入口

生产参数以 `ToolPresetLibrary`、`CanvasPresetLibrary` 为准。`FloatCanvas.AppTests` 提供以下专项，完整应用测试同时覆盖这些契约：

- `--official-preset-design-only <输出目录>`：官方清单、首项顺序、双语名称、完整应用及独立快照。
- `--complete-presets-only`、`--presets-only`、`--canvas-presets-only`、`--tool-state-only`：参数替换、兼容默认值及工作状态。
- `--symbol-style-presets-only`：切换符号几何时保留样式和尺寸。
- `--capture-aspect-policy-only <输出目录>`：截图比例与 Shift 约束。
- `--number-start-link-only`：起始值与当前序号的联动、取消及上下文隔离。

输出使用忽略目录，例如 `.artifacts/preset-validation/`；涉及窗口的检查可使用 `--isolated-ui-desktop`。
