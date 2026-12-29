# MenuPixels

Windows 上的只读 PNG 逐像素比对工具。需要 .NET 10 SDK 和 Windows 桌面运行时，无第三方依赖。以下命令从仓库根目录运行。

```powershell
dotnet run --project tests/MenuPixels -c Release -- --self-test
dotnet run --project tests/MenuPixels -c Release --no-build -- original.png rightkit.png
if ($LASTEXITCODE -ne 0) { throw '菜单像素比对未通过' }
```

**比对条件**　请在同一显示器、分辨率、DPI、缩放比例、主题、透明效果、背景和菜单位置下获取原菜单与 RightKit 的无损静态 PNG。菜单内容、图标、顺序、选中状态、悬浮项和鼠标位置必须一致。等待弹出动画结束，保留圆角、边框和阴影。不要用缩放、模糊、容差、遮罩或自动对齐掩盖差异。

默认要求两张图尺寸相同，逐个比较全部像素的 RGBA 四通道，包括完全透明像素的 RGB。仅接受每通道至多 8 位的 PNG，拒绝降低 16 位精度。工具不读取屏幕，不修改图片。

若截图外围留白不同，可显式指定两图各自的左上角坐标和共用的宽、高。参数顺序为 `--crop AX AY BX BY WIDTH HEIGHT`，坐标从零开始，单位为实际像素。应预先确定覆盖完整菜单的区域，禁止裁去有差异的部分。裁剪通过仅表示该区域相同。

```powershell
dotnet run --project tests/MenuPixels -c Release --no-build -- original.png rightkit.png --crop 120 80 140 90 400 600
if ($LASTEXITCODE -ne 0) { throw '菜单区域像素比对未通过' }
```

输出 JSON。每个不同像素只计一次。`DifferentPixels` 为不同像素总数，`MaxChannelDelta` 为任一通道最大绝对差（0–255）。`BoundsA`、`BoundsB` 分别为两张原图中的差异包围框，包含左上角坐标及宽高，无差异时为 `null`。

| 退出码 | 结果 |
| --- | --- |
| 0 | 比对区域逐像素一致，或自测通过 |
| 1 | 存在不同像素，或全图尺寸不同（`SizeMismatch`） |
| 2 | 参数错误、裁剪越界、文件或解码错误、自测失败 |

## 两种菜单的发布验收

两次独立采集分别放入基准和候选目录。各目录都需要 `windows11.png` 和 `classic.png`，各自对应同一电脑、同一选区和相同显示条件下的 Windows 11 首层及经典菜单。保留完整边框与阴影，不接受从 JPEG 转存的 PNG。截图应放在被 Git 忽略的本地目录。

```powershell
./tests/MenuPixels/VerifyBoth.ps1 -ReferenceDirectory tmp/reference -CandidateDirectory tmp/candidate
```

脚本先执行自检，再对两组完整画面按字节比较解码后的 RGBA。缺任意图、尺寸不同、任意像素不一致都会失败。脚本不上传或发布文件。执行成功后仍需核对两套来源是否真正独立切换、第三方动态菜单能否展开，以及外部点击能否关闭菜单。

## 核验 MenuCapture 采样记录

要确认资源管理器绘制的两种菜单在同一位置得到相同结果，可用 `VerifyCaptures.ps1` 同时检查原始记录和像素。该脚本只在本机读取四组已有的 PNG 和同名 JSON，不操作桌面。

1. 按 [MenuCapture](../MenuCapture/README.md) 的要求准备测试窗口。从资源管理器直接采集两张基准图，然后通过 RightKit 分别调用两种菜单，独立采集两张候选图。每次使用新文件名，保留原始 JSON 输出。以下示例采集 Windows 11 基准图。

```powershell
$capture = './tests/MenuCapture/bin/Release/net10.0-windows/MenuCapture.exe'
& $capture --delay-ms 5000 --output tmp/original-modern.png --stable-ms 300 --expect-parts 2 |
    Set-Content -LiteralPath tmp/original-modern.json -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw '未取得稳定的 Windows 11 基准图' }
```

2. 同样采集另外三组。Windows 11 使用 `--expect-parts 2`，经典菜单使用 `--expect-parts 1`。四次的 `--stable-ms` 都至少为 300。每次 JSON 文件名与 PNG 仅扩展名不同。按如下方式传入四个 PNG 路径。

```powershell
./tests/MenuPixels/VerifyCaptures.ps1 `
    -OriginalModern tmp/original-modern.png -OriginalClassic tmp/original-classic.png `
    -CandidateModern tmp/candidate-modern.png -CandidateClassic tmp/candidate-classic.png
```

3. 核对两组报告。脚本拒绝重复打开同一文件、采样时间重叠、文件名或 SHA-256 不符、稳定帧数量不足及来源不符。Windows 11 样本必须含两个相互重叠的 `ExplorerXaml` 窗口，经典样本必须只含一个 `ExplorerClassic` 窗口。PNG 编码须为 24 位 RGB，图像尺寸、DPI 与采样记录须一致。同一对样本的留白、屏幕原点、完整区域、菜单各部分位置和尺寸须一致。随后逐像素检查完整画面，不允许裁剪。

摘要用于核对图片与采样记录的对应关系。独立采样的 PNG 可以有相同摘要。屏幕原点和采样时间来自本地 JSON，无法凭图片验证，仍需现场确认调用路径、主题、背景、选区和动态子菜单行为。

## 检查重复性

同一台电脑的原菜单也可能在多次打开时出现差异。使用相同条件独立采集两张系统基准和一张 RightKit 候选，每张都要有同名 JSON。以下示例检查 Windows 11 首层。经典菜单将 `modern` 改成 `classic`。

```powershell
dotnet run --project tests/MenuPixels -c Release -- --repeatability modern tmp/system-a.png tmp/system-b.png tmp/rightkit.png
```

最后一行的 `ReferenceDifferences` 是两张系统图间的差异像素数，`CandidateDifferences` 是第一张系统图与候选图间的差异像素数。`CandidateChangesOnStablePixels` 统计两张系统图片相同、候选图片不同的位置。它仅帮助定位差异，不排除任何像素，也不能证明差异来自哪个程序。三张完整图全部相同才返回 0。
