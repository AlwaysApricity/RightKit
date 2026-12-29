# RightKit 0.3.0 Preview 1 · Windows 11 x64

[English](#english) · [简体中文](#简体中文) · [繁體中文](#繁體中文) · [日本語](#日本語)

[RightKit on GitHub](https://github.com/AlwaysApricity/RightKit) · [Source / 源码 / 原始碼 / ソース](https://github.com/AlwaysApricity/RightKit/tree/v0.3.0-preview.1) · GNU Affero General Public License v3.0 only (`AGPL-3.0-only`) · `LICENSE`

## English

This preview is unsigned. Extract the entire ZIP to a stable folder and run `RightKit.exe` as your normal user. In **Settings**, choose English, Simplified Chinese, Traditional Chinese, or the system language.

1. Choose **Selected folder → RightKit menu**. Use **Organize apps** or **Add app**, then drag commands into a group. In **Classic**, making a command sortable can hide its original. Disabling a shared extension affects all its entries.
2. **Review changes** shows the affected locations before you apply. **Apply immediately** writes each confirmed edit. Use **History** to undo changes. Check for conflicts if a program has updated its entries.
3. Windows or StartAllBack handles right-clicks by default. **Shift + right-click** always opens the original menu.
4. Use trusted apps only. For RightKit commands, `{path}` passes one item or the current directory and `{paths}` passes the whole selection. You can drop files and folders onto `RightKit.exe`.

**Choose a look for the RightKit menu**

In **Appearance**, choose **Windows 11**, **Windows Classic**, or **Custom**. Each style supports the **System**, **Light**, and **Dark** themes. Switch back to **Custom** to restore your corner radius, item spacing, accent color, and background transparency. By default, you can preview the result before choosing **Apply changes**.

Styles affect only the RightKit menu. They leave StartAllBack unchanged and never import Windows commands automatically.

**Use the RightKit menu every time you sign in**

To use the RightKit menu automatically, turn on **Use RightKit menu by default** and **Start at sign-in** in **Settings**.

- **Use RightKit menu by default** takes effect immediately and persists across launches. **Enable for session** and **Use system menu** are temporary.
- **Start at sign-in** launches RightKit in the tray with the main window hidden for the current Windows user.
- With **Minimize to tray** on, minimizing or closing the window hides it. Click the tray icon or run `RightKit.exe` again to reopen it. Right-click the icon to switch menus temporarily or quit.

Before moving or removing the program, turn off **Start at sign-in**. In **Settings**, remove any RightKit shortcut from the Classic menu and apply the change. Then quit RightKit. Keep `%LOCALAPPDATA%\RightKit` and `RightKit.SendTo.Backup` next to `SendTo` for recovery. Hiding a supported shortcut moves only the shortcut.

## 简体中文

此预览版未签名。请将 ZIP 完整解压到固定目录，以普通用户身份运行 `RightKit.exe`。在「设置」里可选择跟随系统、简体中文、繁體中文或 English。

1. 选择「选中文件夹」→「RightKit 菜单」，用「整理软件」或「添加软件」加入命令，再拖入分组。在「经典菜单」中转为可排序命令时，原入口可能会隐藏。整体停用共享扩展会影响它的所有入口。
2. 在「查看更改」里核对影响范围后应用。开启「即时生效」后，每次确认都会写入。可在「历史记录」撤销更改。遇到其他程序修改了相同入口时，请先核对冲突。
3. 默认保留 Windows 或 StartAllBack 菜单。按住 **Shift 再右键** 可随时打开原菜单。
4. 仅选择可信程序。独立菜单用 `{path}` 传单个对象或当前目录，用 `{paths}` 传完整选区。也可把文件、文件夹拖到 `RightKit.exe` 上。

**选择独立菜单的外观**

在「菜单外观」中选择「Windows 11」「Windows 经典」或「自定义」。三种样式均可跟随系统，或固定为浅色、深色。切回「自定义」时，之前设置的圆角、菜单项间距、强调色和背景透明度都会保留。默认先预览，确认后点「应用更改」。

样式只改变 RightKit 菜单的外观，不会自动导入系统命令，也不会修改 StartAllBack。

**登录后自动使用独立菜单**

要在登录后直接使用独立菜单，请在「设置」中开启「默认使用 RightKit 菜单」和「登录时启动」。

- 「默认使用 RightKit 菜单」立即生效，RightKit 下次启动时会记住选择。「本次启用」和「切回系统菜单」仅临时切换。
- 「登录时启动」仅适用于当前用户。登录 Windows 后，RightKit 自动在托盘运行，不弹出主窗口。
- 开启「最小化到托盘」后，最小化或关闭主窗口都会将它隐藏。单击托盘图标或再次运行 `RightKit.exe` 可恢复窗口。右键单击图标可临时切换菜单或完全退出。

移动或移除程序前，请关闭「登录时启动」。若添加过经典菜单里的 RightKit 入口，请在「设置」移除入口并应用。最后请完全退出 RightKit。请保留 `%LOCALAPPDATA%\RightKit` 和与 `SendTo` 同级的 `RightKit.SendTo.Backup` 以便恢复。隐藏受支持的「发送到」快捷方式时只移动快捷方式本身。

## 繁體中文

此預覽版未簽署。請將 ZIP 完整解壓縮至固定資料夾，以一般使用者身分執行 `RightKit.exe`。在「設定」可選擇跟隨系統、繁體中文、简体中文或 English。

1. 選擇「選取的資料夾」→「RightKit 選單」，用「整理軟體」或「新增軟體」加入命令，再拖曳至群組。在「傳統選單」中轉為可排序的命令時，原項目可能會隱藏。停用整個共用擴充功能會影響它的所有項目。
2. 在「檢視變更」中確認影響範圍後套用。啟用「立即套用」後，每次確認都會寫入。可在「歷程記錄」復原變更。若其他程式修改了相同項目，請先確認衝突內容。
3. 預設保留 Windows 或 StartAllBack 選單。按住 **Shift 再按右鍵** 可隨時開啟原選單。
4. 僅選擇信任的程式。獨立選單以 `{path}` 傳入單一物件或目前目錄，以 `{paths}` 傳入完整選取範圍。也可以把檔案、資料夾拖曳至 `RightKit.exe`。

**選擇獨立選單的外觀**

在「選單外觀」中選擇「Windows 11」、「Windows 經典」或「自訂」。三種樣式都能跟隨系統，或固定使用淺色、深色。切回「自訂」時，先前設定的圓角、項目間距、輔色和背景透明度都會保留。預設會先預覽，確認後按「套用變更」。

樣式只會改變 RightKit 選單的外觀，不會自動匯入系統命令，也不會修改 StartAllBack。

**登入後自動使用獨立選單**

若要在登入後直接使用獨立選單，請在「設定」開啟「預設使用 RightKit 選單」和「登入時啟動」。

- 「預設使用 RightKit 選單」立即生效，RightKit 下次啟動時會記住選擇。「本次啟用」和「切回系統選單」只會暫時切換。
- 「登入時啟動」僅適用於目前的使用者。登入 Windows 後，RightKit 會自動在系統匣執行，主視窗保持隱藏。
- 開啟「最小化至系統匣」後，將主視窗最小化或關閉時，視窗都會隱藏。按一下系統匣圖示或再次執行 `RightKit.exe` 即可顯示主視窗。在圖示上按右鍵可暫時切換選單或完全結束程式。

移動或移除程式前，請先關閉「登入時啟動」。若曾在傳統選單加入 RightKit 項目，請在「設定」移除該項目並套用變更。最後請完全結束 RightKit。請保留 `%LOCALAPPDATA%\RightKit` 和與 `SendTo` 同層的 `RightKit.SendTo.Backup` 以便復原。隱藏支援的「傳送到」捷徑時只會移動捷徑本身。

## 日本語

このプレビュー版は未署名です。ZIP をすべて展開し、フォルダーの保存場所を決めてから、通常のユーザー権限で `RightKit.exe` を実行します。表示言語は英語、簡体字中国語、繁体字中国語です。以下は英語の画面に沿った手順です。

1. **Selected folder → RightKit menu** を選び、**Organize apps** または **Add app** でコマンドを追加してグループにドラッグします。**Classic** では、コマンドを並べ替え可能にすると元の項目が非表示になる場合があります。共有の拡張機能を無効にすると、そのすべての項目に影響します。
2. **Review changes** で影響範囲を確認してから適用します。**Apply immediately** を有効にすると、編集を確定するたびに反映されます。変更は **History** から元に戻せます。ほかのプログラムが同じ項目を変更した場合は、競合の内容を確認してください。
3. 既定では Windows または StartAllBack のメニューが開きます。**Shift キーを押しながら右クリック** すると元のメニューを開けます。
4. 信頼できるプログラムだけを指定してください。独自メニューでは `{path}` で単一の項目または現在のディレクトリを、`{paths}` で選択項目すべてを渡します。ファイルやフォルダーを `RightKit.exe` にドロップすることもできます。

**独自メニューの外観を選ぶ**

**Appearance** で **Windows 11**、**Windows Classic**、**Custom** からスタイルを選びます。どのスタイルでも **System**（システムに合わせる）、**Light**、**Dark** を選択できます。**Custom** に戻すと、角の丸み、項目の間隔、アクセントカラー、背景の透明度が以前の設定に戻ります。既定ではプレビューを確認してから **Apply changes** で反映します。

スタイルの変更は RightKit メニューの外観だけに反映されます。Windows のコマンドが自動で取り込まれたり、StartAllBack の設定が変わったりすることはありません。

**サインイン時から独自メニューを使う**

サインイン後に独自メニューを使うには、**Settings** で **Use RightKit menu by default** と **Start at sign-in** をオンにします。

- **Use RightKit menu by default** はすぐに反映され、次回以降も有効です。**Enable for session** と **Use system menu** では一時的に切り替えられます。
- **Start at sign-in** をオンにすると、現在のユーザーのサインイン時にメイン画面を表示せずに RightKit が起動します。
- **Minimize to tray** をオンにすると、画面を最小化しても閉じても通知領域に常駐します。アイコンをクリックするか `RightKit.exe` を再実行すると、メイン画面が開きます。アイコンの右クリックでメニューの一時的な切り替えやアプリの終了ができます。

移動や削除の前に、**Start at sign-in** をオフにします。従来のメニューに追加した RightKit のショートカットがあれば **Settings** で削除し、変更を適用します。その後、RightKit を終了してください。復元のため、`%LOCALAPPDATA%\RightKit` と `SendTo` と同じ階層の `RightKit.SendTo.Backup` を残してください。「送る」で対応するショートカットを非表示にすると、ショートカットだけが移動します。
