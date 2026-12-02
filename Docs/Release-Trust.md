# 发布包与完整性检查 / Packages and integrity checks

浮绘以无签名 Windows ZIP 和 EXE 安装包发布，不要求代码签名证书、发布签名密钥或独立签名清单。两种包使用相同的程序文件，`PACKAGE-INFO.json` 将正式包标记为 `Unsigned`。下载、解压和应用内更新仍进行完整性与包结构检查。双格式发布从 0.3.1 开始，已发布的 0.3.0 ZIP 及历史资产不变。

FloatCanvas ships unsigned Windows ZIP and EXE installer packages containing the same application files. Publishing and updating do not require a code-signing certificate, publisher signing key or detached signature manifest. Release packages declare `Unsigned` in `PACKAGE-INFO.json`; download, archive and update integrity checks remain enabled. Dual-format publication starts with 0.3.1; the published 0.3.0 ZIP and historical assets remain unchanged.

## 工程格式版本

工程、预制体、自动恢复包共用 `SceneDocument.CurrentVersion`。只有为新发布版本定稿时才调整这个数。一次发布周期内的功能和提交共用当前格式号。兼容转换集中在读取入口，只为已发布格式维护迁移路径。0.4.1 对应工程格式 v20，0.4.2 对应 v21，0.4.3 至 0.4.5 共用 v22。包含超出旧版图片尺寸上限的截图时，请用 0.4.5 或更新版本打开工程。

## 更新日志写作 / Release-note style

从 0.4.0 起，`CHANGELOG.md` 是更新说明的唯一维护源。每个版本的正文使用 `<!-- floatcanvas-notes:1 -->`，分别放置且关闭 `<!-- lang:zh-CN -->`、`<!-- lang:en -->` 区块（结束标记 `<!-- /lang -->`）。区块内以 `<!-- category:feature -->`、`improvement`、`fix`、`compatibility` 标记新功能、改进、修复、兼容性提示；可读标题不参与解析。每条使用单行 `- ` 列表，可含行内 Markdown；中英文分类顺序与条数对应，没有内容的分类省略。不要手工维护第二份 JSON 或 Release 正文。

每条描述一个用户可辨认的能力或问题，用1–3句交代适用场景和最终行为；同一功能的开发迭代合并，不把整个模块全部改动塞进一条。兼容限制单列。例如“修复从 Photoshop 复制的图片粘贴后不可见”比“修复图片问题”明确，也无需附上 DIB 解码细节。普通标签或措辞调整无需单独列出。

发布时把 `[Unreleased]` 改为 `[版本] - YYYY-MM-DD`，保留正文的标记，并在顶部保留空的 `[Unreleased]`。`Test-Changelog.ps1` 检查格式、重复版本、语言/分类和对应条数；`Test-ReleaseNotes.ps1` 验证抽取与错误拒绝。CI、打包和发布都执行相关校验，`Get-ReleaseNotes.ps1` 抽取指定日期段并保留语言标记。已经发布的历史段落及远端 Release 不追溯重写。

客户端按语义版本聚合 `(当前版本, 目标版本]`，排除草稿，预览版是否纳入跟随更新频道；同类别内按版本倒序，每条注明来源版本。没有新版本时显示当前版日志。仅选择软件当前语言，缺少对应译文或遇到未知格式时显示缺失提示，不影响安装。旧正文按既有中英文段落做最低限度筛选，归入“历史更新”，不猜测类别。

历史读取最多10页、每页100条，每页4 MiB；网络中断或到达上限必须提示不完整。显示最多2000条且正文总量不超过500,000字符，超过时显示提示并提供完整日志入口。此上限用于防止异常正文卡住界面；不静默丢弃内容，也不把已读取区间称为全部历史。

手动下载入口常驻更新窗口，已知目标时打开对应官方 Release，检查失败时打开官方发布列表。缺清单、无权限、缺安装资产、下载或安装失败都保留入口与操作说明；重启后收到失败结果也可打开发布页。用户保存并退出后运行 Setup，或将完整 ZIP 解压到新目录，保留个人资料与作品。新日志格式不更改包命名、SHA256、PACKAGE-INFO、启动器或升级事务协议，因此历史客户端不依赖新日志解析即可升级。

Since 0.4.0, `CHANGELOG.md` is the sole release-note source. A `floatcanvas-notes:1` marker introduces closed `lang:zh-CN` and `lang:en` blocks; `category:feature`, `improvement`, `fix` and `compatibility` markers classify single-line Markdown bullets. Translations must have matching category order and entry counts. CI, packaging and release extraction validate this contract; published history remains unchanged.

Describe recognizable capabilities and concrete failure scenarios in 1–3 sentences per entry. Aggregate releases in `(installed, target]`, selecting the application's language and update channel, with each entry's source version visible. Legacy bilingual paragraphs receive minimal filtering under Earlier changes. Missing or invalid notes never block installation. Pagination and display limits disclose incomplete results. Manual download remains available for directory, network, package or installation failures, with explicit Setup/ZIP instructions. The package and update transaction protocols remain unchanged.

从 0.3.2 开始，更新日志和 GitHub Release 说明以让用户快速看清本版主要变化为目标。按用户影响归纳主要功能、重要修复及必要兼容性说明，合并同类变化，使用简短、直接的条目。无需逐项列出提示气泡、控件反馈、细小交互分支、实现细节、测试数量或开发过程；详细用法留在用户指南。涉及数据兼容、升级操作或其他重要使用限制的信息仍需明确说明。

此规则用于本次及后续版本；已经发布的历史更新日志保持原样，不追溯重写。中英文说明保持相同范围和重点。

Starting with 0.3.2, changelog entries and GitHub Release notes should make the release's main changes clear at a glance. Group major features, important fixes and necessary compatibility information by user impact, using short, direct bullets. Leave minor UI feedback, small interaction branches, implementation details, test counts and development history out of release notes; keep detailed usage in the user guides. Retain essential information about data compatibility, required upgrade steps and significant limitations.

Apply this rule to the current and future releases. Preserve previously published changelog sections without rewriting them. Keep Chinese and English notes aligned in scope and emphasis.

## 发布内容 / Release assets

- `FloatCanvas-<version>-win-x64.zip`：完整应用、用户文档、许可证、依赖清单与 `PACKAGE-INFO.json`。
- `FloatCanvas-<version>-win-x64.zip.sha256`：ZIP 的 SHA-256 和准确文件名。
- `FloatCanvas-<version>-win-x64-Setup.exe`：从同一 ZIP 构建的安装程序，支持当前用户／所有用户范围、运行时下载引导、快捷方式及卸载。
- `FloatCanvas-<version>-win-x64-Setup.exe.sha256`：EXE 安装包的 SHA-256 和准确文件名。
- ZIP 内的 `DEPENDENCIES.cdx.json`：基于锁定依赖生成的 CycloneDX SBOM。

Each release contains the complete ZIP, an EXE installer built from that ZIP, and a `.sha256` companion for each format. The ZIP includes application files, user documentation, licenses, a CycloneDX dependency inventory and an exact owned-file manifest. Setup supports current-user or all-users installation, runtime download/install, shortcuts and uninstall. Both formats require a compatible .NET 10 Windows Desktop Runtime x64; it is downloaded on demand by Setup and is not embedded in either package.

## 校验范围 / What is checked

发布流程从已有版本标签构建，核对标签、应用版本与提交一致；测试和发布使用锁定依赖。安装包只使用已验证的 ZIP 内容，编译器固定为 Inno Setup 6.7.4，下载时校验固定 SHA-256。构建产物以不可覆写的 workflow artifact 传递给发布阶段。上传前再次校验 ZIP 与 EXE 各自的 SHA-256，以及 ZIP 的文件名、内部版本、程序集版本、唯一根目录和完整文件清单，并确认远端标签仍指向同一提交。流程拒绝覆盖已有 GitHub Release 或资产。

The release workflow verifies the existing tag, application version and commit and uses locked dependencies. The installer uses only the verified ZIP payload and a pinned Inno Setup 6.7.4 compiler whose download is checked against a fixed SHA-256. A unique build artifact passes the packages to the publication job. Before publication it checks both checksums, validates the ZIP's identity, structure and file inventory, and rechecks the remote tag. Existing GitHub releases and assets are not overwritten.

安装器构建时从微软 .NET 10 官方发布元数据选择稳定的 Windows x64 Desktop Runtime，核对下载文件的官方 SHA-512，再将确定的版本、HTTPS URL 和 SHA-256 固化到 Setup。用户点击运行时安装后，下载完成后和执行前均检查 SHA-256；命令行不能替换下载地址、校验值或可执行文件。运行时安装允许 Windows 请求管理员确认，检测成功才继续，不自动重启；静默安装必须显式传入 `/INSTALLRUNTIME` 才会安装共享运行时。这些完整性检查不改变浮绘自身无签名发行的规则。

During packaging, Setup selects a stable Windows x64 Desktop Runtime from Microsoft's official .NET 10 release metadata, verifies the download against its published SHA-512, and embeds that version, HTTPS URL and SHA-256. The runtime download is checked again before execution; command-line arguments cannot replace the pinned URL, hash or executable. Windows may request administrator approval. Setup continues only after runtime detection succeeds, never automatically restarts Windows, and requires explicit `/INSTALLRUNTIME` consent for silent runtime installation. These integrity checks do not change FloatCanvas's unsigned distribution policy.

客户端保留项目 GitHub 来源、HTTPS 下载地址、版本、架构、字节数与 SHA-256 检查；解压检查拒绝越界路径和非法包内容。当前用户／ZIP 更新保留事务备份与失败回滚，不将应用旁的无关文件当作包内文件删除，并为当前用户安装刷新卸载文件清单。`UnsignedValidation` 本地 ZIP 验证包不能通过自动更新安装。

The updater retains the project's GitHub source checks, HTTPS download rules, version, architecture, byte-count and SHA-256 checks. Archive validation rejects unsafe paths and invalid package contents. Current-user/ZIP updates keep transactional backups and rollback, preserve unrelated files alongside the application and refresh the current-user uninstall file inventory. Local `UnsignedValidation` ZIPs are not accepted for automatic installation.

所有用户安装通过同一项目发布中的 Setup 更新，单独验证其资产名称、版本、大小和 SHA-256，执行前再次校验并锁定文件。普通应用和 ZIP 更新助手不提权；Setup 自行请求管理员确认并发送就绪信号后，浮绘才退出，完成后可用原用户身份恢复画布。安装登记、系统集成和个人资料清理按明确范围处理；卸载器根据当前清单删除程序文件，个人资料默认保留，选择删除时逐目录确认，清理失败明确报告。

All-users installations update through Setup from the same project release, with separate asset-name, version, size and SHA-256 checks and a locked recheck before execution. Neither the normal app nor its ZIP worker is elevated. Setup requests administrator approval and signals readiness before FloatCanvas exits, then can resume the canvas as the original user. Registration, shell integration and personal-data cleanup respect their scopes. The uninstaller uses the current file inventory, retains personal data by default, confirms selected data directories and reports cleanup failures.

SHA-256 用于发现下载内容损坏或与发行元数据不一致，不能单独证明发布者身份。来自同一来源的 ZIP、hash 或 GitHub digest 不是独立的发布者认证；当前发行包没有 Authenticode 或发布者签名验证。

SHA-256 detects corruption or a mismatch with release metadata. A ZIP and checksum from the same source, including a GitHub asset digest, do not independently authenticate the publisher. These releases have no Authenticode or publisher-signature verification.

## 本地构建与核对 / Local packaging and verification

使用 PowerShell 7.2+，在装有项目要求的 .NET SDK、MSVC 和 Windows SDK 的 Windows 环境执行：

```powershell
[xml]$project = Get-Content ./src/FloatCanvas.App/FloatCanvas.App.csproj -Raw
$version = [string]$project.Project.PropertyGroup.Version
$zip = "./dist/FloatCanvas-$version-win-x64.zip"
$setup = "./dist/FloatCanvas-$version-win-x64-Setup.exe"
./scripts/Publish.ps1 -Configuration Release
./scripts/Smoke-Package.ps1 -ZipPath $zip -StaticOnly -RequireRelease
./scripts/Publish-Installer.ps1 -ZipPath $zip
./scripts/Test-InstallerRuntime.ps1
./scripts/Test-InstallerBootstrap.ps1
./scripts/Test-InstallerLifecycle.ps1
Get-FileHash $zip -Algorithm SHA256
Get-Content "$zip.sha256"
Get-FileHash $setup -Algorithm SHA256
Get-Content "$setup.sha256"
```

将计算结果分别与各自 `.sha256` 中的 hash 比较，示例版本号应与本次构建一致。`-StaticOnly` 仅验证包内容，不启动应用；省略该参数可运行独立配置的启动 smoke。生成安装包不会安装或启动浮绘。

Compare each computed hash with its own `.sha256` file, and adjust the example version to match your build. Static smoke checks do not launch the application; omitting `-StaticOnly` also checks startup with a separate profile. Building the installer does not install or launch FloatCanvas.

`-ValidationOnly` 保留本地验证用途，默认输出到 `dist-validation` 并标记 `UnsignedValidation`。正常发布默认输出到 `dist`，标记 `Unsigned`。两种模式均不签名；`-RequireRelease` 确保发布阶段不会误用本地验证包。

`-ValidationOnly` writes local test packages to `dist-validation` and marks them `UnsignedValidation`. Normal publication defaults to `dist` and marks packages `Unsigned`. Neither mode signs files; `-RequireRelease` prevents local validation packages from being published as releases.

## README 预览图 / README preview image

README 预览图作为 PNG 附件保存于对应的 GitHub Release，不提交图片到 Git；中英文 README 使用同一条固定版本地址：`https://github.com/yowynn/FloatCanvas/releases/download/v<version>/FloatCanvas-<version>-preview.png`。不使用 `latest` 地址，以免旧版本说明随新版本换图。删除工作树中的旧图片不会清除 Git 历史。

发布前将审核过的原图复制到 Git 忽略目录 `.local/release-assets/<version>/`，命名为 `FloatCanvas-<version>-preview.png`。托管 CI 无法读取本地文件：在 CI 成功创建该版本 Release 后，从持有图片的本机上传附件，再完成发布验收；不要提前创建同名 Release，否则现有工作流会拒绝发布。上传不使用 `--clobber`，不得覆盖已有附件。

```powershell
$releaseVersion = '0.4.1'
gh release upload "v$releaseVersion" ".local/release-assets/$releaseVersion/FloatCanvas-$releaseVersion-preview.png" --repo yowynn/FloatCanvas
```

上传后核对远端文件名、PNG 类型及下载内容的 SHA256 与本地一致，并打开中英文 README 确认图片显示。附件上传之前，新地址尚不可用；不得把仅修改引用当作发布完成。预览图是文档附件，不加入应用 ZIP 或安装包。

README previews are version-pinned PNG release assets, not Git-tracked images. Stage the reviewed image under the ignored `.local/release-assets/<version>/` directory. After CI creates the release, upload it from the local machine without overwriting existing assets, verify the downloaded bytes against the local SHA256, and check both rendered READMEs before declaring publication complete. Do not pre-create the release or include the image in application packages.

## 表情字体附件 / Emoji font assets

0.4.2 的可选字体在同一 GitHub Release 中单独发布，文件名为 `Noto-COLRv1.ttf`、`OpenMoji-COLRv0.ttf` 和 `Blobmoji-COLRv1.ttf`。软件使用固定的 `releases/download/v0.4.2/` 地址，并按字体框配置中记录的 SHA-256 校验。发布前将字体放入 Git 忽略目录 `.local/release-assets/0.4.2/`。CI 创建 Release 后再上传这三份附件。上传后在空字体配置中验证下载和工程字形刷新。字体文件独立于应用 ZIP 和安装包。

The three optional fonts for 0.4.2 are separate assets on the same GitHub Release, named `Noto-COLRv1.ttf`, `OpenMoji-COLRv0.ttf` and `Blobmoji-COLRv1.ttf`. The app uses version-pinned URLs under `releases/download/v0.4.2/` and checks the SHA-256 values in the font frame profile. Stage the files under the ignored `.local/release-assets/0.4.2/` directory and upload them after CI creates the release. Verify downloads and project glyph refresh with a font-free profile before closing out publication. The fonts are separate from the app ZIP and installer.
