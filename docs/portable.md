# RightKit 0.1 · Windows 11 x64

## 简体中文

解压完整目录，在固定位置运行 RightKit.exe。默认以当前用户身份工作。查看菜单、搜索或编辑草稿不会改变资源管理器。右上角用于切换编辑对象。首层和经典菜单显示可识别的注册项，实际菜单由系统和第三方扩展按右键对象动态生成。

1. 选择左侧位置，点菜单项查看来源和影响范围。支持独立隐藏的项可单独调整。整体禁用会连带影响同一扩展的其他入口。
2. 在「经典菜单」创建分组，把可复制的静态命令拖进去，核对程序及参数。原项默认保留。只有单一作用范围的命令可以同时隐藏原项。动态扩展不保证可复制。
3. 「查看更改」列出待应用的操作与实际写入。应用前会备份。历史记录支持撤销。部分操作要等资源管理器刷新后才能看到。遇到冲突，请先重新核对。即时模式每次确认后写入。
4. 「设置」可切换三种语言。默认保留 StartAllBack 等工具的外观。独立菜单是可选的二次入口，在经典菜单点 RightKit 打开。也可把一个文件、文件夹、多份文件或文件和文件夹混合拖到 RightKit.exe。只有点击独立菜单中的自定义命令才会运行对应程序。
5. 独立命令参数用 {path} 传一个对象，用 {paths} 传完整选区。请选择信任的程序。独立外观不改变原生右键。此电脑和回收站的独立布局仅供预览。

**移动或移除软件前**，先从设置移除已启用的 RightKit 入口并应用。如果还要还原整理操作，先在历史记录中恢复，再移动或移除程序。配置和恢复记录在 %LOCALAPPDATA%\RightKit。隐藏「发送到」中的受支持快捷方式时，快捷方式本身暂存于 SendTo 同级的 RightKit.SendTo.Backup，目标文件不变。不要手工删除备份。

## 繁體中文

解壓縮整個資料夾，在固定位置執行 RightKit.exe。預設只預覽，按「套用變更」才會寫入。整體停用會影響共用同一擴充功能的項目。可在歷程記錄復原。應用程式只列出可辨識的註冊項目。

在設定中選擇介面語言。預設保留 StartAllBack 外觀。獨立選單從傳統選單的 RightKit 項目開啟，也可將檔案或資料夾拖曳至 RightKit.exe。只使用信任的自訂命令。移動或移除程式前，請先在設定移除已啟用的項目並套用。保留 %LOCALAPPDATA%\RightKit 及 SendTo 旁的 RightKit.SendTo.Backup，以便復原。

## English

Extract the entire folder and run RightKit.exe in a stable location. Select a location, inspect a registration, then review and apply your draft. Disabling a shared extension affects all its entries. Use History to undo applied changes. The preview lists recognized registrations. Actual visibility depends on Explorer and installed extensions.

Settings includes language selection and an optional Classic menu shortcut. StartAllBack keeps its appearance. Open the separate menu via the RightKit shortcut or drop a file, a folder, multiple files or a mixed selection on RightKit.exe. Only add trusted programs. Use {path} for one item or {paths} for the complete selection in the separate menu.

Remove the optional shortcut in Settings and apply before moving or removing the program. Keep the history under %LOCALAPPDATA%\RightKit and the RightKit.SendTo.Backup folder next to SendTo. Hiding a supported shortcut moves the shortcut, leaving its target intact.
