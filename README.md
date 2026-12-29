# RightKit

RightKit 是用 C# 和 WinUI 3 开发的 Windows 11 x64 右键菜单管理器。点击仿真菜单里的命令，可以查看命令来源和影响范围，再决定如何整理。默认使用草稿，统一预览后应用。

**0.1.0 开发预览版** · [三语使用说明](docs/portable.md) · [管理器](src/RightKit) · [核心库](src/RightKit.Core) · [测试](tests/RightKit.Tests)

## 运行与试用

完整解压 RightKit-win-x64.zip，运行目录内的 RightKit.exe。建议先在「选中文件夹」的「经典菜单」中创建「开发工具」分组，拖入一条可复制的程序命令，检查路径、参数和是否保留原项。在「查看更改」里核对实际写入，也可以直接放弃草稿。

| 功能 | 预览版范围 |
| --- | --- |
| Windows 11 首层 | 按场景列出可识别的扩展注册，符合条件时可整体禁用或恢复。系统内置项和动态生成的命令可能无法列出。 |
| 经典菜单 | 支持对符合条件的静态项隐藏、更名、换图标，创建和排序自定义项、分组与分隔线。可把可识别的单对象命令复制进分组。共享命令保留原项。 |
| 子菜单 | 支持部分「新建」模板和「发送到」目标的隐藏与恢复。「打开方式」的隐藏可能影响该应用关联的多种文件类型，保留默认应用设置。 |
| 独立菜单 | 自定义命令、圆角、间距、颜色和透明度。可选的经典菜单入口需要再点击一次。多文件和混合选择可拖到 RightKit.exe。此电脑和回收站的独立布局仅供预览。 |
| 兼容与语言 | 默认沿用系统或 StartAllBack 的右键外观和弹出方式。识别常见外壳工具，保护相关注册项。界面可跟随系统，或选择简体中文、繁體中文、English。 |
| 应用与恢复 | 默认预览，也可开启即时模式。支持草稿撤销、重做、应用前备份、历史恢复及冲突检查。 |

管理器以当前用户身份运行。已启用经典菜单中的 RightKit 入口时，移动或删除目录前请先从设置移除入口并应用。请保留本地配置、历史记录和「发送到」备份，详见[使用说明](docs/portable.md)。

## 从源码构建

在 Windows x64 上准备 .NET 10 SDK、Windows SDK 和 WinUI 3 构建工具，从仓库根目录运行以下 PowerShell 命令。

~~~powershell
.\build.ps1
~~~

脚本依次还原依赖、构建 Release、运行测试并发布自包含目录。输出在 artifacts 下，包含可执行目录、ZIP 与 SHA-256 校验文件。依赖已缓存时可加 -Offline。加 -Scan 可对本机的 13 个场景做只读盘点，文件类型示例使用 .md。计数表示发现的注册项，实际菜单可见性由系统和扩展按选区决定。

测试覆盖编辑器、三语资源、经典和首层菜单的解析与变更计划、应用与回滚、模拟中断和「发送到」文件冲突。注册表写入使用隔离替身，「发送到」文件测试使用临时目录。本机已完成管理器启动、菜单读取和 StartAllBack 3.9.29 识别检查。真实修改后的弹出效果、撤销后外观以及其他外壳工具的共存仍需实测。

## 已确认的设计目标

以下材料记录完整目标。资源管理器直接唤起独立菜单、任意重排第三方动态命令等能力仍在规划中。

[阅读 29 页合订版](output/pdf/RightKit-Review.pdf) · [首版需求与 14 条验收用例](docs/requirements.md) · [界面与交互](docs/interaction.md) · [技术方案](docs/architecture.md)

![直接在菜单中整理开发工具](docs/design/01-editor.png)

## 设计稿

| 位置 | 关注点 |
| --- | --- |
| [01 选中文件夹](docs/design/01-editor.png) | 分组、拖动、命令属性 |
| [02 Windows 11 首层](docs/design/02-system.png) | 多选与混选、共享扩展 |
| [03 经典菜单](docs/design/03-classic.png) | 桌面与文件夹分别隐藏 |
| [04 独立菜单](docs/design/04-appearance.png) | 显示模式、圆角、间距、配色与透明度 |
| [05 查看更改](docs/design/05-review.png) | 统一应用前检查影响范围 |
| [06 历史记录](docs/design/06-history.png) | 撤销与恢复冲突 |
| [07 设置](docs/design/07-settings.png) | StartAllBack 共存和简体中文、繁體中文、English |

## 评审材料

- [三语文案与验收](docs/localization.md)
- [五个本地参考项目与源码依据](docs/references.md)
- [黑底 R 图标及生成说明](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)
