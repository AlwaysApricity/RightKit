# RightKit 三语界面设计

**首版要求**　管理器、RightKit 自有菜单、扩展提示及备份恢复流程支持简体中文、繁體中文和 English。下表是供[界面评审](interaction.md)使用的关键文案样例。

**评审建议**　语言选项用各自语言书写，首次启动默认「跟随系统」，找不到匹配语言时回退到英文。繁体中文暂用台湾常用术语。默认语言、回退顺序和地区用词均可调整。

| 简体中文 | 繁體中文 | English |
| --- | --- | --- |
| 界面语言 | 介面語言 | Display language |
| 跟随系统 | 跟隨系統 | Use system language |
| 菜单显示方式 | 選單顯示方式 | Menu display mode |
| 右键菜单来源 | 右鍵選單來源 | Right-click menu source |
| RightKit 独立布局 | RightKit 獨立配置 | RightKit layout |
| Windows 11 · 跟随系统 | Windows 11 · 跟隨系統 | Windows 11 · System default |
| 经典菜单 · 资源管理器 | 傳統選單 · 檔案總管 | Classic · File Explorer |
| 经典菜单 · 独立宿主 | 傳統選單 · 獨立主機 | Classic · Separate host |
| 启动与托盘 | 啟動與系統匣 | Startup and tray |
| 默认使用 RightKit 菜单 | 預設使用 RightKit 選單 | Use RightKit menu by default |
| 登录时启动 | 登入時啟動 | Start at sign-in |
| 重启到托盘 | 重新啟動至系統匣 | Restart in tray |
| 最小化到托盘 | 最小化至系統匣 | Minimize to tray |
| 打开 RightKit | 開啟 RightKit | Open RightKit |
| 完全退出 | 完全結束 | Exit RightKit |
| 保留现有菜单外观 | 保留現有選單外觀 | Keep current menu appearance |
| 兼容性 | 相容性 | Compatibility |
| Windows 11 首层菜单 | Windows 11 第一層選單 | Windows 11 top-level menu |
| 经典菜单 | 傳統選單 | Classic menu |
| RightKit 菜单 | RightKit 選單 | RightKit menu |
| 桌面空白处 | 桌面空白處 | Desktop background |
| 选中文件夹 | 選取的資料夾 | Selected folder |
| 文件与文件夹混选 | 同時選取檔案與資料夾 | Files and folders selected together |
| 新建分组 | 新增群組 | New group |
| 移入分组 | 移至群組 | Move to group |
| 添加命令 | 新增命令 | Add command |
| 显示已隐藏项 | 顯示隱藏的項目 | Show hidden items |
| 整体禁用 | 停用整個擴充功能 | Disable entire extension |
| 预览后应用 | 預覽後套用 | Preview before applying |
| 即时生效 | 立即套用 | Apply immediately |
| 查看更改 | 檢視變更 | Review changes |
| 放弃更改 | 捨棄變更 | Discard changes |
| 撤销该次更改 | 復原這次變更 | Undo this change |
| 重新扫描 | 重新掃描 | Scan again |

## 资源与动态文案

- RightKit 提供导航、操作、对话框、错误提示、读屏名称和历史记录的三语资源。历史记录保存操作类型和原始参数，查看时按当前语言显示。语言设置中的「跟随系统」与外观设置分别翻译。
- Windows 和第三方提供的名称按来源显示。用户自定义名称、路径、图标位置、程序参数及命令标识保持原值。切换语言不改写系统菜单、StartAllBack 设置、草稿或已应用配置。
- 「右键菜单来源」决定由谁提供菜单内容，「菜单样式」只调整 RightKit 独立布局的外观。切换来源立即保存，启用「直接右键弹出」后生效。三种语言均区分系统首层、资源管理器自动展开和实验性独立宿主。显示的尺寸是上次检测到的菜单窗口物理宽高，不含额外的采样留白。
- 每条提示使用完整句子。译者可以调整具名占位符的位置，不把数量与翻译片段拼接。下例中的 `{count}` 表示待应用的更改数。英文在数量为 1 时使用第一句，其余使用第二句。

| 简体中文 | 繁體中文 | English |
| --- | --- | --- |
| 有 {count} 项更改待应用。 | 有 {count} 項變更待套用。 | {count} change is pending. <br> {count} changes are pending. |

## 待验收

1. 三种语言逐页检查正常、空白、权限失败和恢复冲突状态。缺译时显示回退文案并记录缺项，不出现空按钮或资源键。数量取 0、1、2、100，核对英文单复数、数字与占位符。
2. 在 100%、150%、200% 缩放和窄窗口下检查长标签、级联菜单和读屏名称。只用键盘完成移入分组、改名、应用和撤销，验证焦点顺序及快捷键无冲突。
3. 用含空格、中文和引号的命令参数及自定义分组名往返切换三语。逐项对比原值，确认多选对象数量和顺序不变，界面语言切换不会触发命令。
