# 性能回归检查

常规 Windows CI 的 performance 作业单独构建并运行 Release 门槛。默认入口如下。

```powershell
./scripts/Test-Performance.ps1
```

检查会在输出目录生成并回读四个可编辑的 `.floatcanvas` 工程，覆盖多组旋转、密集 Emoji、画布纹理、带局部模糊的图片。矢量基准另测 1080p 和 4K。目标组选择器和印章库在进程自己的 Windows 桌面上通过真实 WPF 布局测量。任何像素、资源或者时间预算失败，脚本返回非零。

|检查|通过条件|
|---|---|
|组旋转|5,120 个元素的工程移动一个组，工作线程 P95 ≤ 160 ms，每帧中位托管分配 < 6 MiB。|
|Emoji 与纹理|热绘中位耗时小于同一进程直接绘制的 85%，像素逐字节一致，并核对实际缓存命中或构建次数。改变底色、描边及位置后重新校验。|
|改名与撤销|正式编辑命令的分配小于通用事务的 65%，中位时间小于 85%，撤销后回读原值。|
|PNG|含渲染的快速无损编码中位时间小于同机参考压缩的 85%。|
|局部滤镜|更改连续半径，至少 10 次复用底图，CPU 与 GPU 优先两组分别和本后端的完整绘制逐像素比较；耗时低于同机参考的 95% 或 15 ms 绝对容差。修改下层后再验一次像素。结果文件记录实际使用的后端。|
|图层与印章|2,000 组选择器第一次打开及后续打开至布局完成 P95 均 ≤ 100 ms，5 万行可视容器 ≤ 60；100/1,000 印章刷新 P95 ≤ 25 ms，含防抖搜索 P95 ≤ 350 ms，可视容器 ≤ 40。|
|混合矢量|两个分辨率都要完成，完整光栅 P95 ≤ 220 ms；基准自身也校验像素与缓存生命周期。|

**真实作品。** 在参考 Windows x64 工作站传入作品目录。严格模式按 SHA-256 核对三份固定 v22 工程，缺少或替换了任何一份都将失败。各作品分别检查 4K 组旋转、4K 完整光栅及 8K 透明 PNG 的 P95。未启用严格模式时，也可以传入含可编辑组的其他工程进行旋转测量。

```powershell
./scripts/Test-Performance.ps1 -ArtworkDirectory $env:FLOATCANVAS_PERF_ARTWORK_DIRECTORY -RequireReferenceArtworks -OutputDirectory ./artifacts/reference-performance
```

|参考工程|旋转 P95|完整 4K P95|8K PNG P95|
|---|---:|---:|---:|
|冰箱歌剧院|65 ms|130 ms|1,200 ms|
|鲸背灯塔|100 ms|180 ms|3,400 ms|
|散场以后，她摘下了月亮|140 ms|180 ms|1,800 ms|

GitHub 托管 runner 运行随代码生成的工程门槛。若要让受信任的 push 在有上述作品的参考机上执行同一作业，设置仓库变量 `FLOATCANVAS_PERF_RUNNER` 为专用 runner 的标签，`FLOATCANVAS_PERF_ARTWORK_DIRECTORY` 为该机的目录。PR 在托管 runner 运行。无需将个人作品提交到仓库。

默认输出在 `artifacts/performance`。`projects.json` 记录每次测量、分配、同机对照及失败项；`lists.json` 区分第一次打开与后续打开；`ui-budgets.json` 和 `vectors.json` 保存 UI 与渲染结果。核心工作线程测量丢弃三次预热，分位数取排序后的最近秩；PNG 的参考机 P95 是三个样本中的最大值。进行发布决策前应在相同 DPI、字体、GPU 驱动和电源设置下串行复测。改变阈值或作品版本时，保留对照数据并说明原因。
