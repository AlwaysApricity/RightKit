# 附录 · 五个本地参考项目

扩展到 43 个本地目录后的源码依据、功能取舍和实机测试见[集成记录](integration.md)。

**建议保留独立的 RightKit 菜单模型。** 五个项目分别展示了菜单发现、命令注册、显示规则和扩展管理。没有一个项目的现有示例能单独证明 Windows 11 首层与经典菜单都能任意重排并完整恢复。

本次仅查阅 `D:\RightKit\开源项目` 下的本地文件，未运行项目、安装扩展或引入源码。下表记录各仓库当前提交与根目录许可证，后文路径均相对于对应仓库。

| 仓库 | 提交 | 根目录许可证 | 主要参考范围 |
| --- | --- | --- | --- |
| ContextMenuManager | `55507155dd` | GPL v3 · `LICENSE` | 经典菜单与特殊子菜单 |
| windows-11-context-menu-manager | `cbe55b5195` | MIT · `LICENSE.txt` | 新菜单扩展的发现与整体禁用 |
| IExplorerCommand-Examples | `90b32307db` | MIT · `LICENSE` | 自有命令与多选传参 |
| nilesoft-shell | `bf5e884080` | MIT · `LICENSE` | 自定义显示、条件匹配与分组 |
| Open-Shell-Menu | `729c3686d0` | MIT · `LICENSE` | 扩展注册、失败清理和卸载 |

## 经典菜单按位置和来源拆分

ContextMenuManager 的 `ContextMenuManager/Controls/ShellList.cs` 第 18–30 行区分了桌面空白处、目录背景、选中目录等位置。同目录的 `ShellNewList.cs`、`SendToList.cs`、`OpenWithList.cs` 分别处理新建类型、发送目标和应用命令。RightKit 应为三类子菜单分别定义读写与撤销行为。

该项目 `README.md` 第 40–44 行说明，配置已启用的项目仍可能不出现。设计稿应区分配置状态和对当前选择的预期显示效果。

## 同一个扩展可能对应多个入口

windows-11-context-menu-manager 的 `src/Windows11ContextMenuManager/Core/Packages.cs` 第 90–105 行按 COM 类标识符（CLSID）合并应用包中的命令。同目录的 `Blocks.cs` 第 7–22、80–112 行区分当前用户和整机的禁用记录。RightKit 应保留原始作用范围，从某个场景触发整体禁用时列出已知受影响位置，撤销时恢复原状态，避免误开原本已禁用的扩展。

## 自有命令与选中对象

IExplorerCommand-Examples 的 `Demo/Packaging/Package.appxmanifest` 第 46–59 行为文件和目录声明同一个命令。`IExplorerCommand_CppWinRT/dllmain.cpp` 第 107–155 行遍历选中对象，仅将成功取得的文件系统路径传给应用，未实现子命令枚举。

可据此设计多选传参测试。对文件与文件夹混选、此电脑和回收站要单独验证，不能静默遗漏没有普通路径的对象。示例也没有演示移动其他软件的命令。

## Nilesoft Shell 的接入边界

| 本地证据 | 对 RightKit 的意义 |
| --- | --- |
| `docs/configuration/index.html` 及同目录 `modify-items.html` | 主配置支持导入规则。按标题和父菜单匹配现有项时，重名、软件改名或系统语言变化都可能造成歧义。 |
| `docs/configuration/properties.html` 第 194–226 行及同目录 `themes.html` | 可参考选择条件、间距和透明度的设计。即使满足显示条件，也要验证命令能否处理整组选中对象。 |
| `src/dll/src/Main.cpp` 第 991–1048 行及同目录 `Shell.def` | 该版本在宿主进程内介入菜单显示。导出表列出 COM 生命周期入口，未见供外部直接编辑菜单树的接口。 |
| `docs/installation.html` 的 Portable 章节 | 文档中的便携版仍要求管理员注册及注销，并安排资源管理器重启。管理器解压运行和扩展安装应分别说明。 |

**接入建议**　先把 Nilesoft Shell 作为可选适配候选。若后续评估配置对接，使用独立规则文件，保留已有用户配置，并验证首层和经典菜单的实际表现、重名项、混选调用、切回系统模式及卸载恢复。验证前不将其列为必装组件，也不把规则写入成功视为菜单已生效。

## 扩展安装与恢复

Open-Shell-Menu 的 `Src/ClassicExplorer/ClassicExplorer.cpp` 第 30–88 行区分注册和注销，并在安装失败后尝试清理。可据此设计 RightKit 扩展安装中断和独立卸载的测试。该项目 `README.md` 的主要功能是开始菜单和资源管理器工具栏，未提供 RightKit 所需的双菜单编辑流程。上述源文件头部另有保密提示，本次仅参考行为。
