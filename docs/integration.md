# 右键菜单项目调研与集成记录

从 43 个本地 Git 目录清点文件，在与 RightKit 有关的模块查阅源码、清单或配置。部分项目是分支或同源实现，目录数不代表独立方案数。参考时没有运行这些仓库中的程序、安装组件或复制实现。RightKit 沿用 WinUI 3 和现有事务存储，构建和测试都不依赖旁边的参考目录。

## 怎样核对资源管理器的经典菜单

**先看预览下方的提示。**「示例」使用程序自带的文件或目录，例如普通文件默认用 `README.md`。按 **Ctrl+O** 或把对象拖到预览区，可以换成自己的文件或文件夹。即使选了同一对象，Windows Shell 返回的预览也可能缺少只在资源管理器窗口中加载的命令。

1. 选择下表中的位置，切到「经典菜单」。如果正在查看「全部注册项」，先切回「文件预览」「菜单预览」或选定盘符。
2. 点「同步实况」，在 **45 秒内**按下表操作。若先弹出 Windows 11 首层菜单，选「显示更多选项」。让经典菜单保持打开片刻，无需执行任何命令。
3. 看到「资源管理器实况」后按 **Esc** 关闭菜单，核对首层命令、排列和分隔线。取消或超时会保留原预览。

| RightKit 位置 | 到哪里右键 |
| --- | --- |
| 文件与多选 | 在桌面或资源管理器中右键同一文件或同一选区。只指定了扩展名时，选该类型的文件。支持同一目录里的多选文件、文件与文件夹混选。 |
| 选中文件夹 | 在父目录或桌面右键单个文件夹图标。 |
| 文件夹空白处 | 进入目标目录，取消选中所有项目，右键文件列表的空白处。 |
| 桌面空白处 | 取消选中桌面图标，在桌面空白处右键。在资源管理器中打开「桌面」目录属于文件夹空白处。 |
| 磁盘驱动器 | 在工具栏选择本地盘符，默认是系统盘。到「此电脑」右键该盘符的图标。 |

**实况是一次快照。** 切换页面再返回时可以继续查看。换样本或盘符、按 **F5** 重新扫描、应用更改后，请再次同步。扩展加载时机、菜单语言和已选对象都会影响结果。同步只读取经典菜单首层，部分图标可能缺失。

在「全部注册项」可查看条件命令、共享开关和扩展来源。打开「显示已隐藏项」可找回隐藏的入口。样本只决定预览内容，修改共享注册项会影响所有使用它的位置。

[同步实况](../src/RightKit/ClassicPopupSession.cs) 只在等待期间观察弹出菜单，核对前台窗口、活动标签页、选区和菜单特征。预览路径和快照仅保存在当前会话的内存中，不写入布局或历史记录。网络路径、脱机文件、重解析点和纯文件夹多选不支持同步。无法确认来源的命令只读显示。

「Win 11 首层」按当前选区查询可用的应用扩展。系统命令和最终排列由资源管理器决定。

## 怎样分别调整百度网盘和火绒的五个命令

在「文件与多选」选择「经典菜单」，用「按文件定位」选择实际样本。预览中出现的「上传到百度网盘」「整理网盘快捷入口」和火绒的杀毒、解锁占用、粉碎文件命令可以逐项拖动。例如，把「整理网盘快捷入口」拖到「上传到百度网盘」的上半部，它就会排在上传之前。拖到下半部则排在之后。点「确认应用」，再右键同一样本核对。

这五项可以互相换位，也可以排到 TRAE、Code 等受支持的应用命令以及 7-Zip、WPS 云盘子菜单之前或之后。能可靠识别的「打开」「打开方式」「复制」「属性」等系统命令也可作为参照，系统命令本身不能拖走。拖动只改变顺序，不会将命令移入子菜单或执行命令。

**名称和可见性**适用于所有能匹配该命令的经典菜单。选中命令后可「隐藏」或「重命名」。粉碎文件始终保留原命令名称，别名显示在其后。打开「显示已隐藏项」可找回隐藏的命令。「还原名称与可见性」会清除别名和隐藏设置，保留排序。要单独取消位置调整，在原来排序的范围内选中被移动的命令，点「还原原生顺序」并确认应用。

RightKit 需保持运行，可最小化到托盘。退出后新弹出的菜单恢复原样。无需开启独立菜单，不更改百度网盘、火绒的设置或共享扩展注册，也不影响 Windows 11 首层菜单。扩展未启用、命令重名或无法可靠识别时会跳过该项。

## 如何把「通过 TRAE 打开」放到「通过 Code 打开」前面

进入「文件与多选 → 普通文件 → 经典菜单」，选择一个同时显示这两个命令的文件。把 TRAE 拖到 Code 的上半部，松开后检查预览，点击「确认应用」。也可以选中 TRAE，在「调整原生顺序」中指定命令和前后位置。要撤销这条规则，在同一范围选中 TRAE，点击「还原原生顺序」并确认应用。

**排序按位置保存。**「普通文件」的顺序适用于同时出现两个命令的单个文件。「指定扩展名」下为同一命令设置的顺序优先。「多选文件」「文件与文件夹混选」和「磁盘驱动器」各自独立。百度网盘和火绒的五个命令也遵循这些规则，重命名后原有排序继续生效。要核对结果，点击「同步实况」，再到资源管理器右键单击同一选区。实况显示实际读到的顺序。

排序只保存在 RightKit 布局中，运行期间由资源管理器和 StartAllBack 继续显示经典菜单。无需开启独立菜单，也不会改写应用的注册命令。仅支持可识别的应用命令，部分子菜单可作为定位目标。名称重复、无法确认选区、鼠标已高亮某项或检查超时都会跳过本次移动。Windows 拒绝跨进程重新插入位图时，被移动项在本次菜单中可能缺少图标。退出 RightKit 后，新打开的菜单使用原顺序。

### 如何检查排序对响应速度的影响

独立菜单关闭时，混合排序不会安装鼠标钩子。没有原生规则且未主动同步实况时，RightKit 不监听菜单。启用规则后，进程外的 WinEvent 通知只触发一次延后检查，窗口已可见才读取菜单。没有匹配、名称重复、已经排好或用户已高亮命令时，跳过选区查询。只有匹配的多选规则才允许读取多项。查询在独立后台线程上执行，等待上限为 120 毫秒，收到弹出事件超过 200 毫秒后不再开始下一项排序。超时不会中断正在执行的系统调用。

在仓库根目录运行 `dotnet run --project tests/RightKit.Tests -c Release -- --menu-perf`，可对 32 项临时菜单分别测量关闭、未命中、已就位和移动后还原的开销。该测试仅反映进程内的菜单操作。核对资源管理器时，应对同一文件交替开关排序，分别记录右键输入到菜单弹出事件，以及该事件到排序完成的时间，保持 StartAllBack 和其他扩展设置不变。

## 独立菜单怎样继承系统命令

RightKit 默认向 Windows Shell 请求本次选区的经典菜单，并尝试补充[可用的 Windows 11 首层命令](../src/RightKit/ClassicShellMenu.Modern.cs)。选中对象和文件夹空白处使用不同的上下文，避免将文件夹本身的删除命令显示在空白处。管理器的示例只使用程序目录内的文件和已知的系统位置。按 **Ctrl+O** 指定对象或从右键打开编辑器，可以核对实际选区。

每次弹出时，[NativeSession](../src/RightKit/NativeSession.cs) 使用单独的 STA 进程持有同一个上下文。展开时再通知扩展填充子菜单。调用前，[Shell 会话](../src/RightKit/ClassicShellMenu.Session.cs) 再次检查命令和父菜单是否有效。读取超时会放弃该会话。已由用户启动的命令可以继续显示属性等对话框。

[NativeLayout](../src/RightKit.Core/NativeLayout.cs) 按位置、文件类型和所在的原生子菜单分别保存顺序、分组、别名和可见性。每层子项的标识都包含父菜单的标识，同名命令可以在不同层分别整理。缺少稳定标识的第三方命令会按文字匹配，升级软件或更换系统语言后可能需要重新整理。窗口句柄、命令编号和预览路径都不作为布局规则保存。

在[编辑器](../src/RightKit/MainWindow.Native.cs)中选中可展开的命令，点「编辑子菜单」或按 **→** 可逐层进入。直接右键时也可从已展开的子菜单底部进入编辑。扩展为选区提供实际命令，[独立菜单](../src/RightKit/PopupWindow.Native.cs)只对本次返回的子项应用布局。每层可以增加分组和分隔线，不能在原生子菜单内添加程序，也不能跨原生层级移动命令。「还原此子菜单」只清除当前层的调整和该层新增的分组、分隔线。主菜单上的「还原原生项」同时重置当前位置的所有子菜单，保留主菜单的自定义命令和分组。

Windows 11 首层专属命令、仅在特定资源管理器视图中出现的命令和扩展自行绘制的内容可能缺失。直接右键时选择「打开系统原菜单」，或按住 **Shift** 再右键，可让资源管理器和 StartAllBack 显示原菜单。

## 从实际操作看改动

拿到一个文件时，按 **Ctrl+O** 粘贴完整路径，或者把它拖到预览区。先选菜单位置，再确认进入编辑器。工具栏只显示已确认的类型，避免输入了新扩展名却把命令添加到旧位置。文件夹本身和空白处分开选择。仅拖入多个文件夹时不跳转，因为独立菜单没有对应的多文件夹场景。

对已有独立规则的 `archive.tar.gz`，从文件定位可进入 RightKit 的 `.tar.gz` 布局，系统菜单和「打开方式」按 `.gz` 查询。手动输入扩展名时使用指定值。右键弹出时只在内存中匹配文件名，先显示更具体的后缀，再显示通用文件命令。编辑器主动定位可以找回隐藏的规则，从独立菜单进入编辑器则优先定位实际可见的命令。

以整理 Git 为例。按 **Ctrl+F** 输入 `git`，选择「经典菜单」后检查右侧各个入口。两个不同的注册项可能同名，同一注册项也可能同时作用于桌面和文件夹背景。「批量隐藏或恢复」逐项显示来源和已知位置，默认不勾选。选择两条命令后可先查看两处实际写入，撤销一次就能放弃整个批次。要调整名称、图标或分组，点结果右侧的位置进入编辑器。全局查找保留本次会话内的查询与筛选。

| 模块 | 更新方式 | 验证重点 |
| --- | --- | --- |
| [MenuInventory](../src/RightKit.Core/MenuInventory.cs) | 每个窗口共用未叠加草稿的扫描结果。同一范围只启动一个工作任务，最多并行 3 个，保留至多 48 份已完成快照，每份 5 秒。F5、应用和历史恢复使快照及包清单失效。 | 一个页面离开时取消自身等待。新一轮扫描完成后，迟到的旧结果不能覆盖它。包清单单独缓存，装卸软件后按 F5。 |
| [MenuSearch](../src/RightKit.Core/MenuSearch.cs) 和 [查找页](../src/RightKit/MainWindow.Search.cs) | 对 13 个经典场景、8 个适用的现代场景及当前本地布局进行查询。文件类型和打开方式使用指定扩展名。按空白分词，所有词需命中同一个入口。列表虚拟化，输入停止 125 毫秒后筛选。 | 先筛选位置再按写入身份合并，保留各入口自己的权限。草稿叠加在读取结果上。部分位置无法访问时保留其他结果。 |
| [Editor](../src/RightKit.Core/Editor.cs) | 批量隐藏和恢复只接受有隐藏权限的经典静态命令。相同注册路径只产生一次变更，保留之前草拟的名称和图标。整批只占一个撤销步骤。 | 排除扩展、特殊子菜单、只读项及独立布局。写入前后复核实际命令。导入或批量操作存在时暂停自动应用。 |
| [ModernMenus](../src/RightKit.Core/ModernMenus.cs) | 按 CLSID 关联声明、COM 类和安装包索引。多个包共用同一 CLSID 时合并来源并锁定开关。批量读取整机和当前用户的禁用状态。 | 包归属缺失、有歧义、受保护或不可访问时保留只读状态。计划禁用及提交前均核对归属。多选和混选显示可能适用的声明，实际显示还取决于具体选区和扩展。 |
| [PortableLayout](../src/RightKit.Core/PortableLayout.cs) | 设置页导出当前草稿的独立菜单、分组、顺序、分隔线、图标、命令和外观。导入前可逐项查看程序、参数与工作目录，导入后进入审核。 | 导入替换所有位置的独立布局。经典菜单、已有注册表写入计划、登录启动、托盘、语言及菜单来源保持原样。空备份会清空独立菜单。 |

### 备份边界

`RightKit.Menu` 第 1 版使用 UTF-8 JSON，最多 1 MiB、256 项。只读取已定义的字段，拒绝额外或重复的属性、跨位置分组和不支持的参数。导入和导出都要求程序是本机固定盘上现存的 EXE，工作目录也需可用。路径不允许指向网络共享或通过重解析点跳转。跨电脑使用前请核对这些路径。文件含明文参数，分享前应移除敏感内容。

导入时重新分配内部标识与权限，不携带来源绑定、脚本引擎、注册表快照或历史记录。文件中的命令不会在预览期间运行。只导入可信备份，应用后点击菜单项仍会运行它指定的程序。恢复系统菜单修改请使用历史记录。

本机 WinUI 检查覆盖导出、回读空布局提示、含分组样本的路径和参数预览、零注册表写入的审核页，以及一步撤销。导入后的实际保存和历史还原另用临时目录测试。

## 参考依据

以下路径相对于对应仓库。表中分开记录本轮采用的做法、已有实现的验证依据及未引入的机制。原先五个项目的提交与文件索引见[早期调研](references.md)。

| 本地项目与查阅入口 | 在 RightKit 中的取舍 |
| --- | --- |
| ContextMenuManager 的 `Controls/ShellList.cs`，ContextMenuMgr 的 `FileTypeMenuAnalysisPageViewModel.cs` 和 `FileTypeSceneMenuService.cs` | 用真实文件或目录定位编辑位置。只检查本地路径元数据，不保存选中的对象，不执行目标或扩展命令。 |
| ContextMenuMgr 的 `ContextMenuSearchMatcher.cs`，ModernContextMenuManager 的 `MainWindowViewModel.cs` | 标题命中优先，输入 `7zip` 能找到 7-Zip。支持带引号路径和不同格式的 CLSID。位置名只在全局查找中参与匹配，当前菜单的筛选不会误选整页。 |
| ContextMenuManager 的 `ShellList.cs`、`ShellNewList.cs`，OpenShellMenu 的 `src/scanner.rs`，ContextMenuManager-win11 的 `src/app.rs` | 保持菜单位置分开扫描。打开方式的缓存键包含扩展名，特殊子菜单沿用专用读写规则。 |
| RCConfigurator 的 `MenuMerge.cs` 和 `Services.cs`，context-menu-manager 的 `MenuQueryService.cs`，medallyon-ContextMenuManager 的 `ContextMenuRegistry.cs` | 保留合并前的各个来源和位置。在快照上筛选，查找列表不逐行加载图标。 |
| ContextMenuMgr 的 `BackendRequestDispatcher.cs`，SmartRename 的 `SmartRenameManager.cpp`，OpenHashTab 的 `MainDialog.cpp` | 将耗时扫描与窗口分开，取消过期等待，合并连续输入的更新。 |
| windows-11-context-menu-manager 和 zetaloop-windows-11-context-menu-manager 的 `Packages.cs`，ModernContextMenuManager 的 `PackagedAppModel.cs` | CLSID 决定整体开关，保留跨位置的影响范围。额外验证已安装类的唯一归属。 |
| IExplorerCommand-Examples、IExplorerCommand-Template、GenericShellEx、7zipExplorerExtension 的包清单 | 覆盖共享类、同名命令不同类、缺少 COM 注册和混合 XML 命名空间。 |
| ContextMenu-mklink、refresh-unbound、RunOnce 的包清单 | 目录背景与选中目录分开匹配。没有把目录背景注册自动推断成 Windows 11 桌面首层命令。 |
| ShellMenu 的 `menu.default.json`，peazip-modern-shell-extension 的 `PeaZipMenuConfig.cpp`，ContextMenuForWindows11 的 `menuSample` | 独立备份有明确版本、体积限制、程序与参数字段，整份校验通过后才进入草稿。 |
| ContextBackup 的 `Util.cpp`，Windows-ContextMenuManager 的 `Resource/context-menu-items.json` | 可分享的布局文件与专用于还原本机改动的事务历史分开存储。 |
| Shell、nilesoft-shell、ContextShell 的 `src/bin/shell.nss`，breeze-shell 的 `src/shell/config.h`，LynxMenu 的 `src/config.rs` | 菜单层级、外观和语言分别处理。读取已知安装名称，保护菜单提供程序。未引入第三方脚本解释器或装载其 DLL。 |
| shell-x 的 `Program.cs`，OpenWithPlusPlus 的 `OpenWithPPShellExtension/Main.cpp`，ShellExtensions 的 `FolderOperation/ContextMenu.cs` | 混选、单选与特定类型的适用性分开判断。静态分析结果用于查找，真实可见性仍需由 Shell 验证。 |
| sharpshell 的 `SharpContextMenu.cs`，ShellExtension 的 `ContextMenuExt.cpp`，ShellExtensionCopyFilePath 的 `CM.pas`，Open-Shell-Menu 的扩展注册代码 | 沿用发现、显示、调用分离的边界。查找时不激活 COM 命令，动态子菜单由独立的经典菜单探针验证。 |
| SmartContextMenu 的 `Forms/MainForm.cs`，WSL-Context-Menu-Manager 的 `add_builder.cpp`，windowsterminal-shell 的安装与卸载脚本 | 参考进程范围、文件与背景参数及用户级安装的区别。保留现有启动器的参数限制，不对任意窗口接管右键。 |
| Windows-11-Context-Menu-Switch、Windows-11-Context-Menu-Debloat-Registry-file 的正向与撤销配置，RemoveThatShittyContextMenu 的 `RTSCM.cpp` | 避免为单项整理切换全局菜单或重启 Explorer。恢复时使用事务记录保存的原值。 |
| Files2Folder | 本地清单仅有可执行文件和说明，无源码可核对，未运行或集成二进制。 |

## 验证方式

```powershell
dotnet build RightKit.sln -c Release
dotnet run --project tests/RightKit.Tests -c Release --no-build -- --scan
dotnet run --project tests/RightKit.Tests -c Release --no-build -- --live-test
dotnet run --project tests/ClassicProbe -c Release -- code terminal chatgpt git trae idea huorong
```

`--scan` 只读扫描，计时不含 WinUI 渲染。一次本机 Release 运行中，以 `.md` 为文件类型取得 359 条入口、168 组结果，首次读取约 703 毫秒，紧接着复用快照约 0.37 毫秒。该数据仅适用于这次运行。受控并发测试还验证了重复读取、主动失效、失败重试和取消。

`--live-test` 在当前用户的随机测试扩展名下创建临时注册，核对 Windows Shell 的实际结果，最后清理。新增用例通过查找取得两个测试命令，验证批量隐藏、恢复、逐批撤销、完整原值及 StartAllBack 设置和用户扩展禁用列表不变。探针枚举经典菜单和 7-Zip 动态子菜单，不执行命令。

识别安装记录不等于验证了每个工具与 RightKit 同时运行。原生外观和独立调用仍按[菜单实测记录](menu-validation.md)单独验收。
