# RightKit · Windows 11 x64

[English](#english) · [简体中文](#简体中文) · [繁體中文](#繁體中文) · [日本語](#日本語) · [Tiếng Việt](#tiếng-việt) · [한국어](#한국어)

[Source / 源码 / 原始碼 / ソース](https://github.com/AlwaysApricity/RightKit) · GNU Affero General Public License v3.0 only (`AGPL-3.0-only`) · `LICENSE`

## English

This preview is unsigned. If RightKit is running, resolve any pending changes before installing, updating, or switching versions. Right-click the RightKit icon in the system tray and choose **Exit RightKit**.

- **First install** Run `RightKit-Setup-win-x64.exe`. Keep `%LOCALAPPDATA%\Programs\RightKit` or choose a new or empty folder on a local fixed drive, such as `C:\APP\RightKit`. Your account needs write access to that folder.
- **Update an installed copy** Run the new installer without uninstalling the previous version. Setup automatically uses the folder registered for your account. You can’t change it during an update. Your saved settings, menu layouts, history, and **Start at sign-in** preference carry over.
- **Portable ZIP** Extract the entire archive to a permanent folder and run `RightKit.exe`. Both versions share user data in `%LOCALAPPDATA%\RightKit`. If a portable copy already starts at sign-in, the installer keeps that path.

For silent installation, run `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit`. Put `/D=` last. It applies only to a first install.

Uninstalling leaves your menu edits and user data intact. In **Settings → Display language**, follow Windows or choose Simplified Chinese, Traditional Chinese, English, Japanese, Vietnamese, or Korean.

**Native submenus (experimental)**. In Classic, select Coodesker on the desktop, 7-Zip or WPS Cloud. Drag it next to a command or press F2 to rename it, put it in a group or choose a position. Save and apply, then keep RightKit running. Explorer still draws the menu. A selected row or ambiguous match prevents changes. Moved icons may be missing. Reset the submenu and apply to remove its rule. Hiding an extension is a separate setting.

On a new installation, **Settings → Enable RightKit menu** is off. You can manage **Win 11 top level** and **Classic** directly. RightKit hides the **RightKit menu** tab, **Appearance**, and right-click controls. It installs no mouse hook, so Windows or StartAllBack handles right-clicks. If you previously turned on **Use RightKit menu by default**, the upgrade keeps that choice.

1. To try the optional menu, turn on **Settings → Enable RightKit menu**. Choose **Selected folder → RightKit menu** to see available Windows and third-party commands. Press **Ctrl+O** and choose a local folder to see its actual menu. Use **Add app** for additional programs. In **Classic**, making a command sortable can hide its original. Disabling a shared extension affects all its entries.
2. By default, RightKit previews your edits. If you only changed the RightKit menu or its appearance, choose **Apply changes** in the bottom bar to save all pending changes. You can choose **Review changes** first to check names, order, and affected locations. **Apply immediately** saves each confirmed edit. Check for conflicts if another program has updated the same entries.
3. Choose **Settings → Open on right-click → Enable for session** to try your chosen menu. **Shift + right-click** opens the original menu.
4. Use trusted apps only. For RightKit commands, `{path}` passes one item or the current directory and `{paths}` passes the whole selection. You can drop files and folders onto `RightKit.exe`.

Under **Settings → App theme**, choose **System**, **Light**, or **Dark**. RightKit applies and saves the choice immediately. The dark background uses `RGB(24, 24, 24)`. To change the independent context menu theme, use **Appearance**.

**Choose the menu source and appearance**

**Appearance → Right-click menu source** saves your choice immediately. Enable **Open on right-click** to use the selected source.

Apply or discard pending changes before turning off the RightKit menu. This also turns off **Use RightKit menu by default**. Your saved layout and any shortcut you added to the Classic menu stay in place. To remove the shortcut, choose **Settings → Remove RightKit shortcut** and apply the change.

- **RightKit layout** combines Windows commands with your commands and groups. Only this source lets you choose a menu style. **Windows 11** and **Windows Classic** approximate the look of the corresponding Windows menus. You can also choose **Liquid Glass**, **Minimal**, **Aurora**, or **Custom**. All six styles support **System**, **Light**, and **Dark** themes.
- **Windows 11 · System default** lets Explorer show its own menu and dynamic submenus. Windows and StartAllBack settings determine whether the native Windows 11 top-level menu appears.
- **Classic · File Explorer** uses Explorer’s classic menu. If the Windows 11 top-level menu appears first, RightKit tries to expand **Show more options** automatically.
- **Classic · Separate host** (experimental) uses Explorer’s menu if RightKit recently confirmed that this window shows the classic menu. Otherwise, a separate process uses Windows Shell and `IContextMenu2/3` to display the menu and dynamic submenus. Choose one local file, folder, or drive, or select several files or a mix of files and folders in the same directory. Other selections fall back to the original menu. Commands and appearance may differ from Explorer.

Choose **Try style** to open a sample menu in the actual popup. You can explore groups safely. Choosing a command closes the preview without running it. By default, **Apply changes** in the bottom bar saves the style and all other pending edits. StartAllBack settings stay unchanged.

- Switching presets preserves your **Custom** settings. Choose **Customize this preset** to copy the current preset over those settings. Undo before applying, or restore the previous settings from History afterward.
- In **Custom**, use the WinUI color picker for the accent color and background tint. Adjust the padding, corners, border, and transparency. You can also change text size and weight, resize or hide icons, and show or hide dividers.
- Set **Menu width** and **Max height** independently. **Auto** (far left) uses the available screen space. To set your own limit, choose 160–1200 device-independent pixels (DIPs). **Row padding** adds space inside each row. **Item spacing** adds space between commands.
- **Liquid Glass** combines Windows acrylic, a translucent gradient, and a highlighted edge. Background blur depends on the Windows transparency settings.

**Organize inherited commands**

**Appearance → Inherit system menu** is on by default. RightKit reads the classic Windows menu for your selection and adds available Windows 11 top-level commands. Extensions supply dynamic entries as you open each submenu. Some commands require a specific Explorer view or custom drawing and may be missing. Choose **Show original menu** when available, or use **Shift + right-click**.

1. Choose **Open editor** in the RightKit menu. If the preview uses a sample, press **Ctrl+O**, select a file or folder and switch to **RightKit menu**. The **Properties** pane follows the preview’s theme and accent color. The rest of the app keeps its own theme.

   Drag the divider beside **Properties** to resize the pane, or focus the divider and press **←** or **→**. Double-click the divider to restore the default width.
2. Select an expandable item and choose **Edit submenu** in Properties or press **Right Arrow**. Repeat to go deeper, for example into **7-Zip → CRC SHA** if available. You can also right-click in Explorer, open a RightKit submenu and choose **Edit submenu** at the bottom to start at that level.
3. On the main menu or within a submenu, drag commands to reorder or group them. Press **F2** to change a display name or choose **Hide**. Inside a native submenu you can add groups and separators, but you can’t add programs or move commands between native levels. Choose **Back to parent menu** to go up one level.
4. By default, choose **Apply changes** to save. Registry changes, layout imports, and bulk visibility changes require review first. **Review and apply…** opens the list of changes. RightKit shows how many changes it applied. You can undo them in **History**.

Edits affect only the RightKit layout for this location. For example, hiding Git Bash under **Selected folder** leaves **Folder background** unchanged. File type rules take precedence over all-file rules. A saved rule applies only when the extension supplies that command. Commands identified by name alone may need to be edited again after an app update or a system language change.

**Reset submenu** restores names, visibility, order and grouping at the current level only. It also removes groups and separators created at that level. **Reset native items** on the main menu resets this location and all its submenus, keeping your custom main-menu commands and groups. Turn off inheritance to use just your custom layout.

RightKit menu backups include the inheritance setting and per-location rules. RightKit queries native commands again for each selection. Backups omit selected paths and temporary command IDs.

**Use your chosen menu at sign-in**

To use your chosen menu automatically, turn on **Enable RightKit menu**, **Use RightKit menu by default**, and **Start at sign-in** in **Settings**.

- **Use RightKit menu by default** activates the selected source now and whenever RightKit starts. **Enable for session** and **Use system menu** are temporary.
- **Start at sign-in** launches RightKit in the tray with the main window hidden for the current Windows user.
- With **Minimize to tray** on, minimizing or closing the window hides it. Click the tray icon or run `RightKit.exe` again to reopen it. Right-click the icon to quit. When the independent menu is enabled, you can also switch menus for this session.

Before moving or removing the program, turn off **Start at sign-in**. In **Settings**, remove any RightKit shortcut from the Classic menu and apply the change. Then quit RightKit. Keep `%LOCALAPPDATA%\RightKit` and `RightKit.SendTo.Backup` next to `SendTo` for recovery. Hiding a supported shortcut moves only the shortcut.

## 简体中文

此预览版未签名。安装、更新或切换版本前，若 RightKit 正在运行，请先处理待应用的更改，再右键单击托盘中的 RightKit 图标，选择「完全退出」。

- **首次安装**　运行 `RightKit-Setup-win-x64.exe`，可保留默认目录 `%LOCALAPPDATA%\Programs\RightKit`，或在本机固定磁盘上选择当前用户可写的新目录或空目录，例如 `C:\APP\RightKit`。
- **更新安装版**　直接运行新版安装程序，无需卸载旧版。安装程序会自动识别并沿用当前用户原来的安装目录，更新时不能更改路径。已保存的设置、菜单布局、历史记录和「开机自启动」状态都会保留。
- **便携版**　将 ZIP 完整解压到固定目录后运行 `RightKit.exe`。两种版本共用 `%LOCALAPPDATA%\RightKit` 中的用户数据。如果已设置登录时启动便携版，安装程序会保留原来的启动路径。

静默安装可用 `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit`。将 `/D=` 放在最后，仅首次安装时生效。

卸载会保留菜单修改和用户数据。在「设置 → 界面语言」中可选择跟随系统、简体中文、繁體中文、English、日本語、Tiếng Việt 或 한국어。

**原生子菜单整理（实验性）**　在经典菜单中选择桌面上的酷呆桌面、7-Zip 或 WPS 云盘，拖到目标命令旁边，或按 F2 设置名称、分组和位置。保存并确认应用后保持 RightKit 运行，菜单仍由资源管理器显示。已有选中项或无法唯一匹配时会跳过调整。移动后原图标可能不显示。选择「还原动态子菜单」并应用可删除规则。扩展显隐需单独设置。

首次使用时，「设置 → 启用 RightKit 独立菜单」默认关闭。你可以直接管理「Win 11 首层」和「经典菜单」。RightKit 隐藏独立菜单页签、「菜单外观」和右键接管选项，不安装鼠标钩子，右键由 Windows 或 StartAllBack 处理。升级时，已开启的「默认使用 RightKit 菜单」会保留。

1. 要试用独立菜单，先在「设置」中打开「启用 RightKit 独立菜单」。选择「选中文件夹」→「RightKit 菜单」。默认会显示该位置可用的系统和第三方命令。按 **Ctrl+O** 选择本机文件夹，查看它的实际菜单。也可用「添加软件」加入其他程序。在「经典菜单」中转为可排序命令时，原入口可能会隐藏。整体停用共享扩展会影响它的所有入口。
2. 默认先预览。只调整 RightKit 菜单或外观时，点底栏「确认应用」即可保存全部待应用的更改。也可以先点「查看更改」核对名称、顺序和影响范围。开启「即时生效」后，每次确认编辑都会保存。若其他程序修改了相同入口，请先核对冲突。
3. 在「设置 → 直接右键弹出」点「本次启用」即可试用所选菜单。按住 **Shift 再右键** 可打开原菜单。
4. 仅选择可信程序。独立菜单用 `{path}` 传单个对象或当前目录，用 `{paths}` 传完整选区。也可把文件、文件夹拖到 `RightKit.exe` 上。

在「设置 → 界面主题」中选择「跟随系统」「浅色」或「深色」。管理器立即切换并记住选择。深色主背景为 `RGB(24, 24, 24)`。独立右键菜单的明暗模式在「菜单外观」中单独设置。

**选择右键菜单来源和外观**

「菜单外观」→「右键菜单来源」中的选择**立即保存**。开启「直接右键弹出」后，右键使用选定的来源。

关闭独立菜单前，请先应用或放弃待处理的更改。关闭时会一并关闭「默认使用 RightKit 菜单」，保留已保存的布局和之前添加的经典菜单入口。要删除该入口，请在「设置」中点「移除 RightKit 入口」并应用更改。

- **RightKit 独立布局**　将可用的系统命令与自定义命令、分组一起显示。只有此来源可选菜单样式。「Windows 11」和「Windows 经典」模仿相应的系统菜单，另有「液态玻璃」「极简」「极光」和「自定义」。六种样式均可跟随系统或选用浅色、深色。
- **Windows 11 · 跟随系统**　由资源管理器显示原菜单和动态子菜单。是否显示 Windows 11 原生首层菜单取决于系统和 StartAllBack 设置。
- **经典菜单 · 资源管理器**　沿用资源管理器的经典菜单。如果先出现 Windows 11 首层菜单，RightKit 会尝试自动展开「显示更多选项」。
- **经典菜单 · 独立宿主**（实验性）　若最近已确认当前窗口使用经典菜单，RightKit 会优先沿用。否则由独立进程通过 Windows Shell 和 `IContextMenu2/3` 显示菜单及动态子菜单。支持单个本地文件、文件夹或驱动器，以及同一目录内的多文件选择、文件与文件夹混选。其他情况回退到原菜单。命令和外观可能与资源管理器不同。

点击「试用样式」，用示例命令查看菜单的实际弹出效果。可以展开分组，点击命令只会关闭预览，不会执行操作。默认模式下，点底栏「确认应用」会保存样式及其他待应用的更改。切换样式不会修改 StartAllBack 的设置。

- 切换预设会保留「自定义」设置。点击「基于此预设自定义」会将当前预设复制到「自定义」并覆盖原有设置。应用前可以撤销，应用后可在「历史记录」中恢复。
- 在「自定义」中，可用 WinUI 颜色选择器设置强调色和背景色调，调整内边距、圆角、边框和透明度。还可调整字号、加粗文字、改变图标大小，以及显示或隐藏图标和分隔线。
- 「菜单宽度」和「最大高度」可分别设置。最大高度选「自动」（滑块最左端）时，菜单按屏幕可用空间限制高度，也可手动设为 160–1200 个逻辑像素（DIP）。「行内留白」增加每行文字上下的空白，「菜单项间距」增加相邻命令之间的空隙。
- 「液态玻璃」将 Windows 亚克力效果与半透明渐变、高光描边结合。背景模糊效果取决于 Windows 的透明效果设置。

**在原有菜单上整理命令**

「菜单外观」中的「继承系统菜单」默认开启。RightKit 会查询当前选区的 Windows 经典菜单，补充可用的 Windows 11 首层命令。展开子菜单时，扩展会根据选区生成子项。部分命令需要特定的资源管理器视图，或由扩展自行绘制，可能不会显示。此时可选「打开系统原菜单」或按住 **Shift 再右键**。

1. 在独立菜单中点「打开菜单编辑器」。如果预览显示的是示例，按 **Ctrl+O** 选择实际文件或文件夹，切到「RightKit 菜单」。右侧「命令属性」跟随菜单预览的明暗和强调色，管理器其他区域保留原主题。

   拖动「命令属性」旁的分隔条可调整属性栏宽度，也可将焦点移到分隔条后按 **←** 或 **→**。双击分隔条恢复默认宽度。
2. 选中可展开的项，在属性栏点「编辑子菜单」或按 **→**，逐层进入。例如，若 7-Zip 提供「CRC SHA」，可依次进入这两层。也可以在直接右键弹出的子菜单底部点「编辑子菜单」，从该层开始。
3. 在主菜单或当前子菜单内拖动命令排序、移入分组，按 **F2** 改显示名，或点「隐藏」。子菜单内可新建分组和分隔线，不能添加程序或把命令移到其他原生层级。点「返回上一级」回到父菜单。
4. 默认点「确认应用」保存。若涉及注册表写入、布局导入或批量隐藏与恢复命令，需先核对影响范围。底栏的「核对并应用…」可打开更改清单。成功后会显示已应用的更改数，可在「历史记录」中撤销。

这些调整只影响当前位置的 RightKit 布局。例如，在「选中文件夹」隐藏 Git Bash 不会影响「文件夹空白处」。文件类型有专属规则时优先使用。扩展为当前选区提供对应命令时，已保存的规则才会生效。仅能按名称识别的命令在软件升级或切换系统语言后可能需要重新整理。

「还原此子菜单」只还原当前层的名称、可见性、顺序和分组，并移除本层新建的分组和分隔线。主菜单的「还原原生项」会同时还原当前位置的所有子菜单，保留主菜单的自定义命令和分组。关闭继承可只显示自定义布局。

独立菜单备份包含继承开关和各位置的整理规则。原生命令随当前选区重新查询，备份中不含选区路径和临时命令编号。

**登录后自动使用选定的菜单**

要在登录后直接使用选定的菜单，请在「设置」中开启「启用 RightKit 独立菜单」「默认使用 RightKit 菜单」和「开机自启动」。

- 「默认使用 RightKit 菜单」会立即启用选定的来源，以后每次启动都生效。「本次启用」和「切回系统菜单」仅临时切换。
- 「开机自启动」仅适用于当前用户。登录 Windows 后，RightKit 自动在托盘运行，不弹出主窗口。
- 开启「最小化到托盘」后，最小化或关闭主窗口都会将它隐藏。单击托盘图标或再次运行 `RightKit.exe` 可恢复窗口。右键单击图标可完全退出。启用独立菜单后，还可以从托盘临时切换菜单。

移动或移除程序前，请关闭「开机自启动」。若添加过经典菜单里的 RightKit 入口，请在「设置」移除入口并应用。最后请完全退出 RightKit。请保留 `%LOCALAPPDATA%\RightKit` 和与 `SendTo` 同级的 `RightKit.SendTo.Backup` 以便恢复。隐藏受支持的「发送到」快捷方式时只移动快捷方式本身。

## 繁體中文

此預覽版未經數位簽署。安裝、更新或切換版本前，若 RightKit 正在執行，請先處理尚未套用的變更，再以滑鼠右鍵按一下系統匣中的 RightKit 圖示，選擇「完全結束」。

- **首次安裝**　執行 `RightKit-Setup-win-x64.exe`，可保留預設資料夾 `%LOCALAPPDATA%\Programs\RightKit`，或在本機固定磁碟上選擇目前使用者可寫入的新資料夾或空資料夾，例如 `C:\APP\RightKit`。
- **更新安裝版**　直接執行新版安裝程式，無須先解除安裝。安裝程式會自動偵測並沿用目前使用者原有的安裝資料夾，更新時無法變更路徑。已儲存的設定、選單配置、歷程記錄和「開機自動啟動」狀態都會保留。
- **免安裝版**　將 ZIP 完整解壓縮到固定資料夾，然後執行 `RightKit.exe`。兩種版本共用 `%LOCALAPPDATA%\RightKit` 中的使用者資料。若已設定登入時啟動免安裝版，安裝程式會保留原本的啟動路徑。

無訊息安裝可使用 `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit`。請將 `/D=` 放在最後，只有首次安裝時才會生效。

解除安裝會保留選單變更和使用者資料。在「設定 → 介面語言」可選擇跟隨系統、简体中文、繁體中文、English、日本語、Tiếng Việt 或 한국어。

**原生子選單整理（實驗性）**　在傳統選單中選取桌面上的酷呆桌面、7-Zip 或 WPS 雲端硬碟，拖曳到目標命令旁，或按 F2 設定名稱、群組和位置。儲存並套用後保持 RightKit 執行，選單仍由檔案總管顯示。已有選取項目或無法唯一比對時會略過調整。移動後可能不會顯示原圖示。還原動態子選單並套用即可移除規則。擴充功能的顯示狀態需另外設定。

首次使用時，「設定 → 啟用 RightKit 獨立選單」預設為關閉。你可以直接管理「Win 11 第一層」和「傳統選單」。RightKit 會隱藏獨立選單索引標籤、「選單外觀」與接管右鍵的選項，不安裝滑鼠攔截程序，按右鍵時由 Windows 或 StartAllBack 顯示選單。升級時，已開啟的「預設使用 RightKit 選單」會保留。

1. 若要試用獨立選單，請先在「設定」開啟「啟用 RightKit 獨立選單」。選擇「選取的資料夾」→「RightKit 選單」。預設會顯示該位置可用的系統和第三方命令。按 **Ctrl+O** 選取本機資料夾，查看它的實際選單。也可按「新增軟體」加入其他程式。在「傳統選單」中轉為可排序的命令時，原項目可能會隱藏。停用整個共用擴充功能會影響它的所有項目。
2. 預設會先預覽。若只調整 RightKit 選單或外觀，按底部的「確認套用」即可儲存所有待套用的變更。也可先按「檢視變更」核對名稱、順序與影響範圍。啟用「立即套用」後，每次確認編輯都會儲存。若其他程式修改了相同項目，請先確認衝突內容。
3. 在「設定 → 直接按右鍵開啟」按「本次啟用」即可試用所選選單。按住 **Shift 再按右鍵** 可開啟原選單。
4. 僅選擇信任的程式。獨立選單以 `{path}` 傳入單一物件或目前目錄，以 `{paths}` 傳入完整選取範圍。也可以把檔案、資料夾拖曳至 `RightKit.exe`。

在「設定 → 介面主題」中選擇「跟隨系統」、「淺色」或「深色」。管理員會立即切換並記住選擇。深色主背景為 `RGB(24, 24, 24)`。獨立右鍵選單的明暗模式可在「選單外觀」中另行設定。

**選擇右鍵選單來源與外觀**

「選單外觀」→「右鍵選單來源」中的選擇會**立即儲存**。啟用「直接按右鍵開啟」後，按右鍵會使用所選來源。

關閉獨立選單前，請先套用或捨棄待處理的變更。關閉時會一併關閉「預設使用 RightKit 選單」，保留已儲存的配置與先前新增的傳統選單項目。若要刪除該項目，請在「設定」按「移除 RightKit 項目」並套用變更。

- **RightKit 獨立配置**　同時顯示可用的系統命令、自訂命令和群組。只有這個來源可選擇選單樣式。「Windows 11」和「Windows 經典」模仿對應的系統選單，另有「液態玻璃」、「極簡」、「極光」和「自訂」。六種樣式皆可跟隨系統或選用淺色、深色。
- **Windows 11 · 跟隨系統**　由檔案總管顯示原始選單和動態子選單。是否顯示 Windows 11 原生第一層選單取決於系統與 StartAllBack 設定。
- **傳統選單 · 檔案總管**　沿用檔案總管的傳統選單。若先出現 Windows 11 第一層選單，RightKit 會嘗試自動展開「顯示其他選項」。
- **傳統選單 · 獨立主機**（實驗性）　若最近已確認目前視窗使用傳統選單，RightKit 會優先沿用。否則由獨立處理程序透過 Windows Shell 和 `IContextMenu2/3` 顯示選單與動態子選單。支援單一本機檔案、資料夾或磁碟機，以及同一資料夾內的多個檔案或檔案與資料夾混合選取。其他情況會使用原始選單。命令與外觀可能和檔案總管不同。

按一下「試用樣式」，用範例命令查看選單實際彈出的效果。您可以展開群組，按一下命令只會關閉預覽，不會執行操作。在預設模式下，按底部的「確認套用」即可儲存樣式及其他待套用的變更。切換樣式不會修改 StartAllBack 的設定。

- 切換預設樣式會保留「自訂」設定。按一下「以此樣式自訂」會將目前的樣式複製到「自訂」並覆寫原有設定。套用前可以復原，套用後可在「歷程記錄」中還原。
- 在「自訂」中，可使用 WinUI 色彩選擇器設定輔色與背景色調，調整內距、圓角、框線與透明度。也可調整字型大小、套用粗體、變更圖示大小，以及顯示或隱藏圖示和分隔線。
- 「選單寬度」與「最大高度」可分別設定。最大高度選擇「自動」（滑桿最左側）時，選單會依螢幕可用空間限制高度，也可手動設為 160–1200 個邏輯像素（DIP）。「列內留白」增加每列文字上下的空白，「選單項目間距」增加相鄰命令之間的空隙。
- 「液態玻璃」結合 Windows 壓克力效果、半透明漸層與亮色邊線。背景模糊程度取決於 Windows 的透明效果設定。

**在原有選單上整理命令**

「選單外觀」中的「繼承系統選單」預設開啟。RightKit 會查詢目前選取項目的 Windows 傳統選單，並補上可用的 Windows 11 第一層命令。展開子選單時，擴充功能會根據選取的項目產生子項目。部分命令需要特定的檔案總管檢視，或由擴充功能自行繪製，可能不會顯示。此時可選擇「開啟系統原始選單」或按住 **Shift 再按右鍵**。

1. 在獨立選單中按「開啟選單編輯器」。如果預覽顯示的是範例，按 **Ctrl+O** 選取實際檔案或資料夾，切換到「RightKit 選單」。右側「命令屬性」會配合選單預覽的明暗和輔色，管理器其他區域保留原本的佈景主題。

   拖曳「命令屬性」旁的分隔線可調整屬性窗格寬度，也可將焦點移到分隔線後按 **←** 或 **→**。按兩下分隔線可還原預設寬度。
2. 選取可展開的項目，在屬性欄按「編輯子選單」或按 **→**，逐層進入。例如，若 7-Zip 提供「CRC SHA」，可依序進入這兩層。也可以在按右鍵叫出的子選單底部按「編輯子選單」，從該層開始。
3. 在主選單或目前的子選單內拖曳命令來排序或移入群組，按 **F2** 變更顯示名稱，或按「隱藏」。子選單內可以新增群組和分隔線，無法加入程式或將命令移到其他原生層級。按「返回上一層」回到父選單。
4. 預設按「確認套用」儲存。若涉及寫入登錄、匯入配置或批次隱藏與還原命令，需先確認影響範圍。底部的「檢查並套用…」可開啟變更清單。成功後會顯示已套用的變更數量，您可在「歷程記錄」中復原。

這些調整只影響目前位置的 RightKit 配置。例如，在「選取的資料夾」隱藏 Git Bash 不會影響「資料夾空白處」。檔案類型有專屬規則時會優先使用。只有擴充功能為目前選取的項目提供對應命令時，儲存的規則才會生效。只能靠名稱識別的命令在軟體升級或切換系統語言後可能需要重新整理。

「還原子選單」只還原目前這一層的名稱、顯示狀態、順序和分組，並移除這一層新增的群組和分隔線。主選單的「還原原生項目」會同時還原目前位置的所有子選單，保留主選單的自訂命令和群組。關閉繼承可只顯示自訂配置。

獨立選單備份包含繼承設定和各位置的整理規則。原生命令會依目前選取的項目重新查詢，備份中不含所選項目的路徑和暫時命令編號。

**登入後自動使用所選選單**

若要在登入後直接使用所選選單，請在「設定」開啟「啟用 RightKit 獨立選單」「預設使用 RightKit 選單」和「開機自動啟動」。

- 「預設使用 RightKit 選單」會立即啟用所選來源，之後每次啟動都會生效。「本次啟用」和「切回系統選單」只會暫時切換。
- 「開機自動啟動」僅適用於目前的使用者。登入 Windows 後，RightKit 會自動在系統匣執行，主視窗保持隱藏。
- 開啟「最小化至系統匣」後，將主視窗最小化或關閉時，視窗都會隱藏。按一下系統匣圖示或再次執行 `RightKit.exe` 即可顯示主視窗。在圖示上按右鍵可結束程式。啟用獨立選單後，還能從系統匣暫時切換選單。

移動或移除程式前，請先關閉「開機自動啟動」。若曾在傳統選單加入 RightKit 項目，請在「設定」移除該項目並套用變更。最後請完全結束 RightKit。請保留 `%LOCALAPPDATA%\RightKit` 和與 `SendTo` 同層的 `RightKit.SendTo.Backup` 以便復原。隱藏支援的「傳送到」捷徑時只會移動捷徑本身。

## 日本語

このプレビュー版は未署名です。インストールや更新、別の版への切り替えの前に、起動中の RightKit で未適用の変更を確認してください。通知領域の RightKit アイコンを右クリックし、**RightKit を終了** を選びます。

- **初回インストール**　`RightKit-Setup-win-x64.exe` を実行し、既定の `%LOCALAPPDATA%\Programs\RightKit` を使うか、ローカルの固定ドライブに新規または空のフォルダー（例 `C:\APP\RightKit`）を指定します。現在のユーザーに書き込み権限が必要です。
- **インストーラー版の更新**　旧版をアンインストールせずに、新しいインストーラーを実行します。インストーラーは、現在のユーザーに登録されたインストール先を自動で検出して使います。更新中にインストール先は変更できません。保存済みの設定、メニューのレイアウト、履歴、**サインイン時に起動** の設定は引き継がれます。
- **ポータブル版**　ZIP ファイルを固定のフォルダーにすべて展開し、`RightKit.exe` を実行します。どちらの版も `%LOCALAPPDATA%\RightKit` のユーザーデータを共有します。サインイン時にポータブル版を起動する設定は、インストール後もそのままです。

サイレントインストールには `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit` を使います。`/D=` は最後に指定してください。初回インストール時のみ有効です。

アンインストール後もメニューの変更とユーザーデータは残ります。**設定 → 表示言語** で日本語、簡体字中国語、繁体字中国語、英語、ベトナム語、韓国語を選べます。**システムの言語を使用** を選ぶと Windows の表示言語に合わせ、未対応の言語では英語で表示します。

**標準サブメニューの整理（試験機能）**　クラシックメニューでデスクトップの Coodesker、7-Zip、WPS Cloud を選択します。移動先のコマンドの横にドラッグするか、F2 キーで名前、グループ、位置を指定します。保存して適用した後も RightKit を起動しておいてください。表示はエクスプローラーが担当します。項目が選択済みの場合や対象を特定できない場合は変更しません。移動後に元のアイコンが表示されないことがあります。サブメニューを元に戻して適用するとルールが削除されます。拡張機能の表示と非表示は別に設定します。

初回起動時は **設定 → RightKit メニューを有効にする** がオフです。**Win 11 最上位** と **クラシック** はそのまま管理できます。**RightKit メニュー** タブ、**メニューの外観**、右クリックの切り替え設定は表示されません。RightKit はマウスフックを登録せず、Windows または StartAllBack が右クリックメニューを表示します。旧版で **既定で RightKit メニューを使う** をオンにしていた場合、更新後もその設定が引き継がれます。

1. 独自のメニューを試すには、**設定 → RightKit メニューを有効にする** をオンにします。**選択したフォルダー → RightKit メニュー** を選ぶと、利用可能な Windows とサードパーティのコマンドが表示されます。**Ctrl+O** でローカルフォルダーを選んで実際のメニューを確認します。他のプログラムは **アプリを追加** で登録できます。**クラシック** では、コマンドを並べ替え可能にすると元の項目が非表示になる場合があります。共有の拡張機能を無効にすると、そのすべての項目に影響します。
2. 既定では編集内容がプレビューに反映されます。RightKit メニューやその外観だけを編集した場合は、画面下部の **変更を適用** で未適用の変更をすべて保存できます。先に **変更を確認** を選ぶと、名前、順序、影響範囲を確認できます。**すぐに適用** を選ぶと、編集を確定するたびに保存されます。ほかのプログラムが同じ項目を変更した場合は、競合の内容を確認してください。
3. **設定 → 右クリックで開く → 今回のみ有効** で選んだメニューを試せます。**Shift キーを押しながら右クリック** すると元のメニューを開けます。
4. 信頼できるプログラムだけを指定してください。独自メニューでは `{path}` で単一の項目または現在のディレクトリを、`{paths}` で選択項目すべてを渡します。ファイルやフォルダーを `RightKit.exe` にドロップすることもできます。

**設定 → アプリのテーマ** で「システム」「ライト」「ダーク」から選べます。選択はすぐに反映され、次回の起動時も保持されます。ダークの背景色は `RGB(24, 24, 24)` です。独立メニューの配色は「メニューの外観」で個別に設定できます。

**右クリックメニューの種類と外観を選ぶ**

**メニューの外観 → 右クリックメニューの種類** での選択はすぐに保存されます。**右クリックで開く** を有効にすると、選んだメニューが開きます。

オフにする前に、保留中の変更を適用または破棄してください。**既定で RightKit メニューを使う** もオフになります。保存済みのレイアウトとクラシックメニューに追加したショートカットは残ります。ショートカットを削除するには、**設定 → RightKit のショートカットを削除** を選び、変更を適用します。

- **RightKit レイアウト** は利用可能な Windows のコマンドと、独自のコマンドやグループをまとめて表示します。スタイルを選べるのはこのモードだけです。Windows の外観を模した **Windows 11** と **クラシック** のほか、**リキッドガラス**、**ミニマル**、**オーロラ**、**カスタム** から選べます。どのスタイルも **システム**、**ライト**、**ダーク** に対応します。
- **Windows 11 · システム既定** はエクスプローラーのメニューと動的なサブメニューを表示します。Windows 11 標準の最上位メニューが開くかどうかは、Windows と StartAllBack の設定によります。
- **クラシック · エクスプローラー** はエクスプローラーのクラシックメニューを開きます。Windows 11 の最上位メニューが先に開く場合は「その他のオプションを確認」の自動展開を試みます。
- **クラシック · 別プロセス**（試験機能）は、そのウィンドウで最近確認できたクラシックメニューを優先します。それ以外では、別プロセスで Windows Shell と `IContextMenu2/3` を使い、従来のメニューと動的なサブメニューを表示します。ローカルのファイル、フォルダー、ドライブの単独選択のほか、同じフォルダー内の複数ファイルやファイルとフォルダーの混在選択に対応します。それ以外は元のメニューに戻ります。項目や外観はエクスプローラーと異なる場合があります。

**スタイルを試す** を選ぶと、サンプルのメニューが実際のポップアップで開きます。グループを展開できます。コマンドを選んでも実行されず、プレビューが閉じます。既定では画面下部の **変更を適用** で、スタイルとほかの未適用の変更をまとめて保存します。StartAllBack の設定は変わりません。

- プリセットを切り替えても **カスタム** の設定は残ります。**この設定からカスタマイズ** を選ぶと、現在のプリセットで **カスタム** の設定を上書きします。適用前は取り消せます。適用後は「履歴」から元の設定に戻せます。
- **カスタム** では、WinUI のカラー ピッカーでアクセント カラーと背景の色合いを選べます。内側の余白、角の丸み、枠線、透明度を調整できます。文字の大きさや太さ、アイコンのサイズを変更したり、アイコンや区切り線の表示を切り替えたりすることもできます。
- **メニューの幅** と **最大の高さ** は個別に設定できます。最大の高さを **自動**（スライダーの左端）にすると、画面の作業領域に合わせて高さが制限されます。手動では 160～1200 DIP の範囲で指定できます。**項目内の上下の余白** は各行の文字の上下に、**項目の間隔** は隣り合うコマンドの間に空きを設けます。
- **リキッドガラス** は Windows のアクリル効果に半透明のグラデーションと明るい縁取りを組み合わせたスタイルです。背景のぼかしは Windows の透明効果の設定によって変わります。

**既存のコマンドを整理する**

**メニューの外観 → システムメニューを引き継ぐ** は既定でオンです。RightKit は選択対象の従来の Windows メニューを取得し、利用できる Windows 11 の最上位コマンドを追加します。動的なサブメニューの項目は、開くたびに拡張機能が選択内容に応じて生成します。エクスプローラーの特定のビューが必要な項目や、拡張機能が独自に描画する項目は表示されないことがあります。その場合は **元のメニューを表示** を選ぶか、**Shift キーを押しながら右クリック** します。

1. RightKit メニューで **エディターを開く** を選びます。サンプルが表示された場合は、**Ctrl+O** で実際のファイルやフォルダーを選択し、**RightKit メニュー** に切り替えます。右側の **プロパティ** はプレビューのテーマとアクセントカラーに合わせて表示されます。アプリのほかの部分のテーマは変わりません。

   **プロパティ** の横にある境界線をドラッグすると、ペインの幅を変更できます。境界線にフォーカスを移して **←** または **→** を押すこともできます。境界線をダブルクリックすると既定の幅に戻ります。
2. 展開できる項目を選び、プロパティの **サブメニューを編集** をクリックするか、**→** キーを押します。たとえば 7-Zip に「CRC SHA」があれば、**7-Zip → CRC SHA** と順に開けます。右クリックで開いた RightKit のサブメニューの末尾から **サブメニューを編集** を選ぶと、その階層から編集できます。
3. メインメニューや各サブメニューで、コマンドをドラッグして並べ替えたりグループに移したりできます。表示名は **F2** で変更し、項目を隠すには **非表示にする** を選びます。標準のサブメニュー内にはグループや区切り線を追加できます。プログラムの追加や、標準メニューの階層をまたぐ移動はできません。**上の階層に戻る** で親メニューに戻ります。
4. 既定では **変更を適用** で保存します。レジストリへの書き込み、レイアウトのインポート、コマンドの一括非表示・再表示を含む場合は、先に影響範囲を確認してください。画面下部の **確認して適用…** から変更一覧を開けます。適用後は変更件数が表示されます。変更は **履歴** から元に戻せます。

変更はその場所の RightKit レイアウトだけに反映されます。たとえば、**選択したフォルダー** で Git Bash を隠しても、**フォルダーの背景** には影響しません。ファイルの種類ごとの設定があれば、そちらが優先されます。保存した設定は拡張機能が該当のコマンドを提供するときだけ適用されます。名前だけで識別する項目は、アプリの更新やシステム言語の変更後に再設定が必要になる場合があります。

**サブメニューをリセット** は、今の階層だけを対象に表示名、表示状態、順序、グループ分けを元に戻し、この階層で追加したグループと区切り線を削除します。メインメニューの **標準項目をリセット** は、この場所のすべてのサブメニューも元に戻します。メインメニューに追加したコマンドやグループは残ります。引き継ぎをオフにすると独自のレイアウトだけを使えます。

RightKit メニューのバックアップには引き継ぎ設定と場所ごとの編集内容が含まれます。標準コマンドは選択のたびに取得し、選択対象のパスや一時的なコマンド番号は保存しません。

**サインイン時から選んだメニューを使う**

サインイン後に選んだメニューを使うには、**設定** で **RightKit メニューを有効にする**、**既定で RightKit メニューを使う**、**サインイン時に起動** をオンにします。

- **既定で RightKit メニューを使う** で選択したメニューがすぐに有効になり、次回以降も反映されます。**今回のみ有効** と **システムメニューに戻す** では一時的に切り替えられます。
- **サインイン時に起動** をオンにすると、現在のユーザーのサインイン時にメイン画面を表示せずに RightKit が起動します。
- **通知領域に最小化** をオンにすると、画面を最小化しても閉じても通知領域に常駐します。アイコンをクリックするか `RightKit.exe` を再実行すると、メイン画面が開きます。アイコンを右クリックすると終了できます。独自のメニューが有効な場合は、一時的にメニューを切り替えることもできます。

移動や削除の前に、**サインイン時に起動** をオフにします。従来のメニューに追加した RightKit のショートカットがあれば **設定** で削除し、変更を適用します。その後、RightKit を終了してください。復元のため、`%LOCALAPPDATA%\RightKit` と `SendTo` と同じ階層の `RightKit.SendTo.Backup` を残してください。「送る」で対応するショートカットを非表示にすると、ショートカットだけが移動します。

## Tiếng Việt

Bản xem trước này chưa được ký số. Nếu RightKit đang chạy, hãy xử lý các thay đổi chưa áp dụng, nhấp chuột phải vào biểu tượng RightKit trên khay hệ thống và chọn **Thoát RightKit**.

- **Cài đặt lần đầu** Chạy `RightKit-Setup-win-x64.exe` cho tài khoản hiện tại. Giữ thư mục mặc định `%LOCALAPPDATA%\Programs\RightKit` hoặc chọn thư mục mới hay thư mục trống trên ổ đĩa cố định của máy, chẳng hạn như `C:\APP\RightKit`. Tài khoản của bạn cần có quyền ghi vào thư mục đó.
- **Cập nhật** Chạy trình cài đặt mới mà không cần gỡ bản cũ. Trình cài đặt tự động nhận diện và sử dụng thư mục đã đăng ký cho tài khoản của bạn. Bạn không thể đổi thư mục khi cập nhật. Các cài đặt đã lưu, bố cục menu, lịch sử và tùy chọn **Khởi động khi đăng nhập** đều được giữ nguyên.
- **Bản di động** Giải nén toàn bộ tệp ZIP vào một thư mục cố định rồi chạy `RightKit.exe`. Hai phiên bản dùng chung dữ liệu trong `%LOCALAPPDATA%\RightKit`. Nếu bản di động đã được thiết lập để khởi động khi đăng nhập, trình cài đặt sẽ giữ nguyên đường dẫn đó.

Để cài đặt ở chế độ im lặng, chạy `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit`. Đặt `/D=` ở cuối lệnh. Tham số này chỉ có hiệu lực khi cài đặt lần đầu.

Bạn có thể chọn Tiếng Việt trong **Cài đặt → Ngôn ngữ hiển thị**. Trước khi gỡ cài đặt, hãy xóa lối tắt RightKit khỏi menu chuột phải trong phần **Cài đặt** nếu đã thêm, áp dụng thay đổi và thoát RightKit. Việc gỡ cài đặt vẫn giữ lại các chỉnh sửa menu và dữ liệu người dùng.

## 한국어

이 미리 보기 버전은 디지털 서명이 없습니다. RightKit이 실행 중이면 적용하지 않은 변경 사항을 확인한 후 작업 표시줄 알림 영역에서 RightKit 아이콘을 마우스 오른쪽 단추로 클릭하고 **RightKit 종료**를 선택하세요.

- **처음 설치할 때** 현재 사용자 계정으로 `RightKit-Setup-win-x64.exe`를 실행하세요. 기본 폴더인 `%LOCALAPPDATA%\Programs\RightKit`을 그대로 사용하거나 로컬 고정 드라이브에서 쓰기 권한이 있는 새 폴더 또는 빈 폴더를 지정하세요. 예를 들어 `C:\APP\RightKit`을 사용할 수 있습니다.
- **업데이트할 때** 이전 버전을 제거할 필요 없이 새 설치 프로그램을 실행하세요. 현재 계정에 등록된 설치 폴더를 자동으로 찾아 같은 위치에 업데이트합니다. 업데이트 중에는 설치 폴더를 바꿀 수 없습니다. 저장한 설정, 메뉴 레이아웃, 기록과 **로그인할 때 시작** 설정이 유지됩니다.
- **포터블 버전** ZIP 파일 전체를 고정된 폴더에 풀고 `RightKit.exe`를 실행하세요. 두 버전은 `%LOCALAPPDATA%\RightKit`의 사용자 데이터를 공유합니다. 로그인할 때 포터블 버전이 실행되도록 설정했다면 설치 후에도 해당 경로가 유지됩니다.

자동 설치에는 `RightKit-Setup-win-x64.exe /S /D=C:\APP\RightKit`을 사용하세요. `/D=`는 명령의 맨 끝에 지정하며 처음 설치할 때만 적용됩니다.

**설정 → 표시 언어**에서 한국어를 선택할 수 있습니다. 오른쪽 클릭 메뉴에 RightKit 바로 가기를 추가했다면 제거하기 전에 **설정**에서 바로 가기를 삭제하고 변경 사항을 적용한 후 RightKit을 종료하세요. 프로그램을 제거해도 메뉴 변경 사항과 사용자 데이터는 유지됩니다.
