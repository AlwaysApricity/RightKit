# RightKit 0.3.0 Preview 1 · Windows 11 x64

[English](#english) · [简体中文](#简体中文) · [繁體中文](#繁體中文) · [日本語](#日本語)

[Source / 源码 / 原始碼 / ソース](https://github.com/AlwaysApricity/RightKit) · GNU Affero General Public License v3.0 only (`AGPL-3.0-only`) · `LICENSE`

## English

This preview is unsigned. Extract the entire ZIP to a stable folder and run `RightKit.exe` as your normal user. In **Settings → Display language**, follow Windows or choose Simplified Chinese, Traditional Chinese, English, Japanese, Vietnamese, or Korean.

1. Choose **Selected folder → RightKit menu**. Use **Organize apps** or **Add app**, then drag commands into a group. In **Classic**, making a command sortable can hide its original. Disabling a shared extension affects all its entries.
2. **Review changes** shows the affected locations before you apply. **Apply immediately** writes each confirmed edit. Use **History** to undo changes. Check for conflicts if a program has updated its entries.
3. Windows or StartAllBack handles right-clicks by default. **Shift + right-click** always opens the original menu.
4. Use trusted apps only. For RightKit commands, `{path}` passes one item or the current directory and `{paths}` passes the whole selection. You can drop files and folders onto `RightKit.exe`.

Under **Settings → Interface and backup → App theme**, choose **System**, **Light**, or **Dark**. RightKit applies and saves the choice immediately. The dark background uses `RGB(24, 24, 24)`. To change the independent context menu theme, use **Appearance**.

**Choose the menu source and appearance**

**Appearance → Right-click menu source** saves your choice immediately. Enable **Open on right-click** to use the selected source.

- **RightKit layout** displays your applied commands and groups. Only this source offers three visual styles. **Windows 11** and **Windows Classic** mimic the corresponding Windows menus. Choose **Custom** to adjust individual settings. All three styles support **System**, **Light**, and **Dark** themes.
- **File Explorer menu** lets Explorer show its own menu and dynamic submenus. Windows and StartAllBack settings determine whether the native Windows 11 top-level menu appears.
- **Classic Windows menu** (experimental) uses Windows Shell and `IContextMenu2/3` in a separate process to display the classic menu and dynamic submenus. Choose one local file, folder, or drive, or select several files or a mix of files and folders in the same directory. Other selections fall back to the original menu. Commands and appearance may differ from Explorer.

By default, you can preview style changes before choosing **Apply changes**. Switching back to **Custom** restores your corner radius, spacing, accent color, and transparency. Styles leave StartAllBack unchanged and never import Windows commands automatically.

**Use your chosen menu at sign-in**

To use your chosen menu automatically, turn on **Use RightKit menu by default** and **Start at sign-in** in **Settings**.

- **Use RightKit menu by default** activates the selected source now and whenever RightKit starts. **Enable for session** and **Use system menu** are temporary.
- **Start at sign-in** launches RightKit in the tray with the main window hidden for the current Windows user.
- With **Minimize to tray** on, minimizing or closing the window hides it. Click the tray icon or run `RightKit.exe` again to reopen it. Right-click the icon to switch menus temporarily or quit.

Before moving or removing the program, turn off **Start at sign-in**. In **Settings**, remove any RightKit shortcut from the Classic menu and apply the change. Then quit RightKit. Keep `%LOCALAPPDATA%\RightKit` and `RightKit.SendTo.Backup` next to `SendTo` for recovery. Hiding a supported shortcut moves only the shortcut.

## 简体中文

此预览版未签名。请将 ZIP 完整解压到固定目录，以普通用户身份运行 `RightKit.exe`。在「设置 → 界面语言」中可选择跟随系统、简体中文、繁體中文、English、日本語、Tiếng Việt 或 한국어。

1. 选择「选中文件夹」→「RightKit 菜单」，用「整理软件」或「添加软件」加入命令，再拖入分组。在「经典菜单」中转为可排序命令时，原入口可能会隐藏。整体停用共享扩展会影响它的所有入口。
2. 在「查看更改」里核对影响范围后应用。开启「即时生效」后，每次确认都会写入。可在「历史记录」撤销更改。遇到其他程序修改了相同入口时，请先核对冲突。
3. 默认保留 Windows 或 StartAllBack 菜单。按住 **Shift 再右键** 可随时打开原菜单。
4. 仅选择可信程序。独立菜单用 `{path}` 传单个对象或当前目录，用 `{paths}` 传完整选区。也可把文件、文件夹拖到 `RightKit.exe` 上。

在「设置 → 界面与备份 → 界面主题」中选择「跟随系统」「浅色」或「深色」。管理器立即切换并记住选择。深色主背景为 `RGB(24, 24, 24)`。独立右键菜单的明暗模式在「菜单外观」中单独设置。

**选择右键菜单来源和外观**

「菜单外观」→「右键菜单来源」中的选择**立即保存**。开启「直接右键弹出」后，右键使用选定的来源。

- **RightKit 独立布局**　显示已应用的命令和分组。只有此来源支持 「Windows 11」和「Windows 经典」两种仿 Windows 样式，以及「自定义」样式，三者均可跟随系统或选用浅色、深色。
- **资源管理器原菜单**　由资源管理器显示原菜单和动态子菜单。是否显示 Windows 11 原生首层菜单取决于系统和 StartAllBack 设置。
- **Windows 经典菜单**（实验性）　独立进程通过 Windows Shell 和 `IContextMenu2/3` 显示经典菜单及动态子菜单。支持单个本地文件、文件夹或驱动器，以及同一目录内的多文件选择、文件与文件夹混选。其他情况回退到原菜单。命令和外观可能与资源管理器不同。

独立布局的样式更改默认先预览，再点「应用更改」。切回「自定义」会保留圆角、间距、强调色和透明度。切换样式不会导入系统命令或修改 StartAllBack。

**登录后自动使用选定的菜单**

要在登录后直接使用选定的菜单，请在「设置」中开启「默认使用 RightKit 菜单」和「开机自启动」。

- 「默认使用 RightKit 菜单」会立即启用选定的来源，以后每次启动都生效。「本次启用」和「切回系统菜单」仅临时切换。
- 「开机自启动」仅适用于当前用户。登录 Windows 后，RightKit 自动在托盘运行，不弹出主窗口。
- 开启「最小化到托盘」后，最小化或关闭主窗口都会将它隐藏。单击托盘图标或再次运行 `RightKit.exe` 可恢复窗口。右键单击图标可临时切换菜单或完全退出。

移动或移除程序前，请关闭「开机自启动」。若添加过经典菜单里的 RightKit 入口，请在「设置」移除入口并应用。最后请完全退出 RightKit。请保留 `%LOCALAPPDATA%\RightKit` 和与 `SendTo` 同级的 `RightKit.SendTo.Backup` 以便恢复。隐藏受支持的「发送到」快捷方式时只移动快捷方式本身。

## 繁體中文

此預覽版未簽署。請將 ZIP 完整解壓縮至固定資料夾，以一般使用者身分執行 `RightKit.exe`。在「設定 → 介面語言」可選擇跟隨系統、简体中文、繁體中文、English、日本語、Tiếng Việt 或 한국어。

1. 選擇「選取的資料夾」→「RightKit 選單」，用「整理軟體」或「新增軟體」加入命令，再拖曳至群組。在「傳統選單」中轉為可排序的命令時，原項目可能會隱藏。停用整個共用擴充功能會影響它的所有項目。
2. 在「檢視變更」中確認影響範圍後套用。啟用「立即套用」後，每次確認都會寫入。可在「歷程記錄」復原變更。若其他程式修改了相同項目，請先確認衝突內容。
3. 預設保留 Windows 或 StartAllBack 選單。按住 **Shift 再按右鍵** 可隨時開啟原選單。
4. 僅選擇信任的程式。獨立選單以 `{path}` 傳入單一物件或目前目錄，以 `{paths}` 傳入完整選取範圍。也可以把檔案、資料夾拖曳至 `RightKit.exe`。

在「設定 → 介面與備份 → 介面主題」中選擇「跟隨系統」、「淺色」或「深色」。管理員會立即切換並記住選擇。深色主背景為 `RGB(24, 24, 24)`。獨立右鍵選單的明暗模式可在「選單外觀」中另行設定。

**選擇右鍵選單來源與外觀**

「選單外觀」→「右鍵選單來源」中的選擇會**立即儲存**。啟用「直接按右鍵開啟」後，按右鍵會使用所選來源。

- **RightKit 獨立配置**　顯示已套用的命令和群組。只有這個來源提供「Windows 11」和「Windows 經典」兩種仿 Windows 樣式，以及「自訂」樣式，三者皆可跟隨系統或選用淺色、深色。
- **檔案總管原始選單**　由檔案總管顯示原始選單和動態子選單。是否顯示 Windows 11 原生第一層選單取決於系統與 StartAllBack 設定。
- **Windows 傳統選單**（實驗性）　獨立處理程序透過 Windows Shell 和 `IContextMenu2/3` 顯示傳統選單與動態子選單。支援單一本機檔案、資料夾或磁碟機，以及同一資料夾內的多個檔案或檔案與資料夾混合選取。其他情況會使用原始選單。命令與外觀可能和檔案總管不同。

獨立配置的樣式變更預設會先預覽，再按「套用變更」。切回「自訂」會保留圓角、間距、輔色和透明度。切換樣式不會匯入系統命令或修改 StartAllBack。

**登入後自動使用所選選單**

若要在登入後直接使用所選選單，請在「設定」開啟「預設使用 RightKit 選單」和「開機自動啟動」。

- 「預設使用 RightKit 選單」會立即啟用所選來源，之後每次啟動都會生效。「本次啟用」和「切回系統選單」只會暫時切換。
- 「開機自動啟動」僅適用於目前的使用者。登入 Windows 後，RightKit 會自動在系統匣執行，主視窗保持隱藏。
- 開啟「最小化至系統匣」後，將主視窗最小化或關閉時，視窗都會隱藏。按一下系統匣圖示或再次執行 `RightKit.exe` 即可顯示主視窗。在圖示上按右鍵可暫時切換選單或完全結束程式。

移動或移除程式前，請先關閉「開機自動啟動」。若曾在傳統選單加入 RightKit 項目，請在「設定」移除該項目並套用變更。最後請完全結束 RightKit。請保留 `%LOCALAPPDATA%\RightKit` 和與 `SendTo` 同層的 `RightKit.SendTo.Backup` 以便復原。隱藏支援的「傳送到」捷徑時只會移動捷徑本身。

## 日本語

このプレビュー版は未署名です。ZIP をすべて展開し、フォルダーの保存場所を決めてから、通常のユーザー権限で `RightKit.exe` を実行します。

このブランチでは日本語、簡体字中国語、繁体字中国語、英語、ベトナム語、韓国語の 6 言語に対応しています。**設定 → 表示とバックアップ → 表示言語** で **日本語** を選べます。**システムの言語を使用** を選ぶと Windows の表示言語に合わせ、未対応の言語では英語で表示します。旧版では選べる言語が異なる場合があります。

1. **選択したフォルダー → RightKit メニュー** を選び、**アプリの整理** または **アプリを追加** でコマンドを追加してグループにドラッグします。**クラシック** では、コマンドを並べ替え可能にすると元の項目が非表示になる場合があります。共有の拡張機能を無効にすると、そのすべての項目に影響します。
2. **変更を確認** で影響範囲を確認し、**変更を適用** を選びます。**すぐに適用** を有効にすると、編集を確定するたびに反映されます。変更は **履歴** から元に戻せます。ほかのプログラムが同じ項目を変更した場合は、競合の内容を確認してください。
3. 既定では Windows または StartAllBack のメニューが開きます。**Shift キーを押しながら右クリック** すると元のメニューを開けます。
4. 信頼できるプログラムだけを指定してください。独自メニューでは `{path}` で単一の項目または現在のディレクトリを、`{paths}` で選択項目すべてを渡します。ファイルやフォルダーを `RightKit.exe` にドロップすることもできます。

**設定 → 表示とバックアップ → アプリのテーマ** で「システム」「ライト」「ダーク」から選べます。選択はすぐに反映され、次回の起動時も保持されます。ダークの背景色は `RGB(24, 24, 24)` です。独立メニューの配色は「メニューの外観」で個別に設定できます。

**右クリックメニューの種類と外観を選ぶ**

**メニューの外観 → 右クリックメニューの種類** での選択はすぐに保存されます。**右クリックで開く** を有効にすると、選んだメニューが開きます。

- **RightKit レイアウト** は適用済みのコマンドとグループを表示します。スタイルを選べるのはこのモードだけです。Windows の外観を模した **Windows 11** と **クラシック** のほか、**カスタム** で個別に調整できます。どのスタイルも **システム**、**ライト**、**ダーク** に対応します。
- **Windows 11 · システム既定** はエクスプローラーのメニューと動的なサブメニューを表示します。Windows 11 標準の最上位メニューが開くかどうかは、Windows と StartAllBack の設定によります。
- **クラシック · エクスプローラー** はエクスプローラーのクラシックメニューを開きます。Windows 11 の最上位メニューが先に開く場合は「その他のオプションを確認」の自動展開を試みます。
- **クラシック · 別プロセス**（試験機能）は、そのウィンドウで最近確認できたクラシックメニューを優先します。それ以外では、別プロセスで Windows Shell と `IContextMenu2/3` を使い、従来のメニューと動的なサブメニューを表示します。ローカルのファイル、フォルダー、ドライブの単独選択のほか、同じフォルダー内の複数ファイルやファイルとフォルダーの混在選択に対応します。それ以外は元のメニューに戻ります。項目や外観はエクスプローラーと異なる場合があります。

既定ではスタイルの変更をプレビューしてから **変更を適用** で反映します。**カスタム** に戻すと角の丸み、間隔、アクセントカラー、透明度が復元されます。スタイルを変更しても Windows コマンドの自動取り込みや StartAllBack の設定変更は行いません。

**サインイン時から選んだメニューを使う**

サインイン後に選んだメニューを使うには、**設定** で **既定で RightKit メニューを使う** と **サインイン時に起動** をオンにします。

- **既定で RightKit メニューを使う** で選択したメニューがすぐに有効になり、次回以降も反映されます。**今回のみ有効** と **システムメニューに戻す** では一時的に切り替えられます。
- **サインイン時に起動** をオンにすると、現在のユーザーのサインイン時にメイン画面を表示せずに RightKit が起動します。
- **通知領域に最小化** をオンにすると、画面を最小化しても閉じても通知領域に常駐します。アイコンをクリックするか `RightKit.exe` を再実行すると、メイン画面が開きます。アイコンの右クリックでメニューの一時的な切り替えやアプリの終了ができます。

移動や削除の前に、**サインイン時に起動** をオフにします。従来のメニューに追加した RightKit のショートカットがあれば **設定** で削除し、変更を適用します。その後、RightKit を終了してください。復元のため、`%LOCALAPPDATA%\RightKit` と `SendTo` と同じ階層の `RightKit.SendTo.Backup` を残してください。「送る」で対応するショートカットを非表示にすると、ショートカットだけが移動します。
