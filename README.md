<p align="center"><img src="assets/brand/RightKit.png" width="84" alt="RightKit"></p>

# RightKit

[English](README.en.md) · **简体中文** · [繁體中文](README.zh-Hant.md) · [日本語](README.ja.md)

RightKit 是一款用 C# 和 WinUI 3 开发的 Windows 右键菜单管理器。你可以把 Git Bash 和 Git GUI 收进「开发工具」分组，给常用命令改名、换图标，或者只在特定文件类型的菜单中添加程序。

**[下载已发布版本](https://github.com/AlwaysApricity/RightKit/releases)** · Windows 11 x64 · WinUI 3 · .NET 10 · [AGPL-3.0-only](LICENSE)

本分支正在开发 **RightKit 0.3**。发布页中的旧版可能尚未包含下述功能。

[便携版使用说明](docs/portable.md) · [管理器](src/RightKit) · [核心库](src/RightKit.Core) · [测试](tests/RightKit.Tests)

## 先试着整理一个分组

本分支的预览构建未签名。下载 `RightKit-win-x64.zip` 后，请先用同一发布页的 `.sha256` 文件核对压缩包的 SHA-256 校验值。确认一致后，将压缩包完整解压到固定目录，运行 `RightKit.exe`。也可以按下方步骤从源码构建。应用界面支持简体中文、繁體中文和 English，可跟随系统语言。

1. 选择「选中文件夹」→「RightKit 菜单」。点「整理软件」复制可识别的命令，或用「添加软件」选择本机程序。这两种操作都保留原菜单入口。
2. 点「新建分组」，输入「开发工具」。将命令拖到分组中央即可移入，拖到菜单项的上半部或下半部可调整顺序。选中命令后可按 `F2` 改名。
3. 在「查看更改」中核对名称、顺序和影响范围，确认后点「应用更改」。只想试用时，点「放弃更改」即可。默认先预览，开启「即时生效」后每次确认都会写入。
4. 在「菜单外观」→「右键菜单来源」选择「RightKit 独立布局」。进入「设置」→「直接右键弹出」→「本次启用」，再右键单击本地文件夹。单击菜单外的文件会关闭菜单并选中该文件。按住 **Shift 再右键** 可打开原菜单。

![编辑器设计稿，展示如何整理开发工具分组](docs/design/01-editor.png)

*上图为设计稿。实际可见条目取决于所选对象、系统和已安装的扩展。*

## 选择右键菜单来源和外观

「菜单外观」→「右键菜单来源」中的选择**立即保存**。开启「直接右键弹出」后，右键使用选定的来源。

- **RightKit 独立布局**　显示已应用的命令和分组。只有此来源支持 「Windows 11」和「Windows 经典」两种仿 Windows 样式，以及「自定义」样式，三者均可跟随系统或选用浅色、深色。
- **资源管理器原菜单**　由资源管理器显示原菜单和动态子菜单。是否显示 Windows 11 原生首层菜单取决于系统和 StartAllBack 设置。
- **Windows 经典菜单**（实验性）　独立进程通过 Windows Shell 和 `IContextMenu2/3` 显示经典菜单及动态子菜单。支持单个本地文件、文件夹或驱动器，以及同一目录内的多文件选择、文件与文件夹混选。其他情况回退到原菜单。命令和外观可能与资源管理器不同。

独立布局的样式更改默认先预览，再点「应用更改」。切回「自定义」会保留圆角、间距、强调色和透明度。切换样式不会导入系统命令或修改 StartAllBack。

## 登录后自动使用选定的菜单

初次使用时，右键仍由 Windows 或 StartAllBack 处理。要在登录后自动使用选定的菜单，请在「设置」中开启下列前两项。三项设置可分别调整。

- **默认使用 RightKit 菜单**　立即启用选定的菜单来源，以后每次启动 RightKit 都自动启用。「本次启用」和「切回系统菜单」只影响本次运行。
- **登录时启动**　当前用户登录 Windows 后，RightKit 自动在系统托盘运行，主窗口保持隐藏。开启后，点「重启到托盘」可以试用同一条启动命令。这个按钮只重启 RightKit。
- **最小化到托盘**　最小化或关闭主窗口都会将它隐藏，RightKit 继续在后台运行。

单击托盘图标或再次运行 `RightKit.exe` 可恢复主窗口。右键单击托盘图标可临时切换菜单或完全退出。退出后，系统原菜单立即恢复。

## 哪些菜单可以改

| 位置 | 可用操作与影响范围 |
| --- | --- |
| Win 11 首层 | 查看能识别的扩展。部分扩展只能整体停用或恢复，会同时影响共用该扩展的多个入口。 |
| 经典菜单 | 可将仅作用于当前位置的静态命令转为可排序的副本并隐藏原项。跨位置共享的命令在整理时保留原项。系统项和动态命令的顺序仍由 Windows 和扩展决定。 |
| RightKit 菜单 | 独立调整顺序、分组、圆角、间距、配色和透明度。默认沿用系统或 StartAllBack 的弹出方式。直接弹出仅处理可识别的本地对象，无法确认选区时回退到原菜单。 |
| 新建、发送到、打开方式 | 可隐藏或恢复部分模板、快捷方式和候选程序。隐藏「打开方式」中的程序可能影响多种文件类型，默认应用保持不变。 |

**移除与恢复**　从菜单移除程序不会卸载软件。原始静态入口可以通过「显示已隐藏项」找回。已应用的改动可在「历史记录」中撤销。遇到其他软件改写同一项时，先核对冲突。

**命令参数**　仅选择可信程序。独立菜单用 `{path}` 传单个对象或当前目录，用 `{paths}` 传完整选区。可将多个文件，或文件与文件夹的混合选区，拖到 `RightKit.exe` 上。纯文件夹多选和网络路径暂不支持直接弹出。

**移动便携目录前**　先关闭「登录时启动」。如果添加过经典菜单中的 RightKit 入口，在「设置」里移除入口并应用。完全退出 RightKit 后再移动目录。如需自动启动，请从新位置运行程序后重新开启。请保留 `%LOCALAPPDATA%\RightKit` 中的配置和历史，以及 `SendTo` 同级的 `RightKit.SendTo.Backup`，以便恢复已隐藏的快捷方式。

## 从源码构建与测试

在 Windows x64 上准备 .NET 10 SDK、Windows SDK 和 WinUI 3 构建工具。在仓库根目录通过 PowerShell 运行以下命令。

```powershell
.\build.ps1
```

脚本还原依赖、构建 Release 并运行 7 组测试，然后在 `artifacts` 下生成自包含目录、ZIP 和 SHA-256 校验文件。依赖已缓存时可加 `-Offline`。加 `-Scan` 可只读扫描本机 13 个场景，统计的是注册项数量。

可选的实机测试命令 `dotnet run --project tests/RightKit.Tests -c Release -- --live-test` 会在当前用户注册表中为随机扩展名创建临时关联，通过 Windows Shell 核对菜单并清理测试数据。

## 设计与开发资料

以下中文资料记录设计目标和参考依据。部分功能仍在开发中。

[需求与验收](docs/requirements.md) · [界面与交互](docs/interaction.md) · [技术方案](docs/architecture.md) · [本地化](docs/localization.md) · [参考项目](docs/references.md) · [设计评审 PDF](output/pdf/RightKit-Review.pdf)

[编辑器](docs/design/01-editor.png) · [Win 11 首层](docs/design/02-system.png) · [经典菜单](docs/design/03-classic.png) · [菜单外观](docs/design/04-appearance.png) · [查看更改](docs/design/05-review.png) · [历史记录](docs/design/06-history.png) · [设置](docs/design/07-settings.png)

[图标说明](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)

## 开源许可

RightKit 采用 [GNU Affero 通用公共许可证第 3 版](LICENSE)（仅限第 3 版）。

- **分发代码或程序**　如果把 RightKit 代码整合进自己的软件并分发，且两者构成受本许可约束的衍生作品，须将整个作品按同一许可授权。分发可执行文件时，须按第 6 条向接收者提供完整的对应源码。
- **通过网络提供修改版**　如果用户通过网络远程使用你修改的版本，须按第 13 条在显著位置向所有这些用户提供免费获取该版本对应源码的途径。

单纯运行原版，或只在本地私下修改和使用，无须公开源码。仅与 RightKit 一起打包的独立程序也不会自动受本许可约束。第三方组件遵循各自的许可。完整条款见 [LICENSE](LICENSE)。

`SPDX-License-Identifier: AGPL-3.0-only`
