# RightKit user guide

[Back to RightKit](../README.en.md) · **English** · [简体中文](guide.md) · [繁體中文](guide.zh-Hant.md) · [日本語](guide.ja.md)

RightKit is a Windows context menu manager built with C# and WinUI 3. Group Git Bash and Git GUI under **Developer tools**, rename a command, change its icon, or add an app for a single file type.

Windows 11 x64 · WinUI 3 · .NET 10 · [AGPL-3.0-only](../LICENSE)

> This guide covers the `main` branch. Some features may be newer than the preview builds linked below.

## Download and install · [v0.3.0-preview.3](https://github.com/AlwaysApricity/RightKit/releases/tag/v0.3.0-preview.3)

| Version | Download | Checksum | How to use it |
| --- | --- | --- | --- |
| Installer (recommended) | [RightKit-Setup-win-x64.exe](https://github.com/AlwaysApricity/RightKit/releases/download/v0.3.0-preview.3/RightKit-Setup-win-x64.exe) | [SHA-256](https://github.com/AlwaysApricity/RightKit/releases/download/v0.3.0-preview.3/RightKit-Setup-win-x64.exe.sha256) | Run the installer for your Windows account. No administrator rights are required. |
| Portable ZIP | [RightKit-win-x64.zip](https://github.com/AlwaysApricity/RightKit/releases/download/v0.3.0-preview.3/RightKit-win-x64.zip) | [SHA-256](https://github.com/AlwaysApricity/RightKit/releases/download/v0.3.0-preview.3/RightKit-win-x64.zip.sha256) | Extract the entire archive to a permanent folder and run `RightKit.exe`. |

Both versions include the required runtimes and share settings, layouts, and history in `%LOCALAPPDATA%\RightKit`.

This preview is unsigned. Before running it, open PowerShell in the download folder, run `Get-FileHash .\RightKit-Setup-win-x64.exe`, and compare the result with the matching SHA-256 checksum above. For the portable version, replace the filename in the command with `RightKit-win-x64.zip`.

If RightKit is running, resolve any pending changes before installing, updating, or switching versions. Right-click the RightKit icon in the system tray and choose **Exit RightKit**.

- **First install** Keep `%LOCALAPPDATA%\Programs\RightKit` or choose a new or empty folder on a local fixed drive, such as `C:\APP\RightKit`. Your account needs write access to that folder.
- **Update an installed copy** Run the new installer without uninstalling the previous version. Setup automatically uses the folder registered for your account. You can’t change it during an update. Your saved settings, menu layouts, history, and **Start at sign-in** preference carry over.

[Installation and usage guide](portable.md) · [WinUI app](../src/RightKit) · [Core library](../src/RightKit.Core) · [Tests](../tests/RightKit.Tests)

<a name="classic-example"></a>

## Live example

An isolated build from `main` reduced the classic menu for the same `Sample.md` file from **24 items to 20** on Windows 11 with StartAllBack 3.9.29. Preview 3 does not yet include these features.

1. In **Files and selections**, press **Ctrl+O** to pick the file. Select **All files** → **View menu**, then switch to **Classic**.
2. Drag the TRAE command onto the upper half of the Code row. Use **Hide** on each Baidu Netdisk command (upload and organize shortcuts) and on Huorong’s unlock and shred commands. Keep the scan command and use **Rename** to label it “火绒扫描” (Huorong scan).
3. Click **Apply changes**. Keep RightKit running and right-click the same file again. The TRAE icon may disappear after the move.

These changes only affect menu appearance. Order is saved per location. Hiding and renaming apply to all classic menus containing the command.

## Try a group without changing the original menu

In **Settings → Display language**, follow Windows or choose Simplified Chinese, Traditional Chinese, English, Japanese, Vietnamese, or Korean. Changes take effect immediately.

On a new installation, **Settings → Enable RightKit menu** is off. You can manage **Win 11 top level** and **Classic** directly. RightKit hides the **RightKit menu** tab, **Appearance**, and right-click controls. It installs no mouse hook, so Windows or StartAllBack handles right-clicks. If you previously turned on **Use RightKit menu by default**, the upgrade keeps that choice.

1. To try the optional menu, turn on **Settings → Enable RightKit menu**. Choose **Selected folder → RightKit menu** to see available Windows and third-party commands. Press **Ctrl+O** and choose a local folder to see its actual menu. Use **Add app** for additional programs.
2. Choose **New group** and name it **Developer tools**. Drag a command onto the center of the group to put it inside. Drop on the upper or lower half of a row to change the order. Select a command and press `F2` to rename it.
3. By default, RightKit previews your edits. If you only changed the RightKit menu or its appearance, choose **Apply changes** in the bottom bar to save all pending changes. You can choose **Review changes** first to check names, order, and affected locations. Choose **Discard** to abandon the draft. **Apply immediately** saves each confirmed edit.
4. Select **RightKit layout** under **Appearance → Right-click menu source**. Choose **Settings → Open on right-click → Enable for session** and right-click a local folder. Clicking another file closes the menu and selects the file. **Shift + right-click** opens the original menu.

Under **Settings → App theme**, choose **System**, **Light**, or **Dark**. RightKit applies and saves the choice immediately. The dark background uses `RGB(24, 24, 24)`. To change the independent context menu theme, use **Appearance**.

## Choose the menu source and appearance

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

## Organize inherited commands

**Appearance → Inherit system menu** is on by default. RightKit reads the classic Windows menu for your selection and adds available Windows 11 top-level commands. Extensions supply dynamic entries as you open each submenu. Some commands require a specific Explorer view or custom drawing and may be missing. Choose **Show original menu** when available, or use **Shift + right-click**.

1. Choose **Open editor** in the RightKit menu. If the preview uses a sample, press **Ctrl+O**, select a file or folder and switch to **RightKit menu**. The **Properties** pane follows the preview’s theme and accent color. The rest of the app keeps its own theme.

   Drag the divider beside **Properties** to resize the pane, or focus the divider and press **←** or **→**. Double-click the divider to restore the default width.
2. Select an expandable item and choose **Edit submenu** in Properties or press **Right Arrow**. Repeat to go deeper, for example into **7-Zip → CRC SHA** if available. You can also right-click in Explorer, open a RightKit submenu and choose **Edit submenu** at the bottom to start at that level.
3. On the main menu or within a submenu, drag commands to reorder or group them. Press **F2** to change a display name or choose **Hide**. Inside a native submenu you can add groups and separators, but you can’t add programs or move commands between native levels. Choose **Back to parent menu** to go up one level.
4. By default, choose **Apply changes** to save. Registry changes, layout imports, and bulk visibility changes require review first. **Review and apply…** opens the list of changes. RightKit shows how many changes it applied. You can undo them in **History**.

Edits affect only the RightKit layout for this location. For example, hiding Git Bash under **Selected folder** leaves **Folder background** unchanged. File type rules take precedence over all-file rules. A saved rule applies only when the extension supplies that command. Commands identified by name alone may need to be edited again after an app update or a system language change.

**Reset submenu** restores names, visibility, order and grouping at the current level only. It also removes groups and separators created at that level. **Reset native items** on the main menu resets this location and all its submenus, keeping your custom main-menu commands and groups. Turn off inheritance to use just your custom layout.

## Use your chosen menu at sign-in

To use your chosen menu at sign-in, turn on **Settings → Enable RightKit menu**, then enable the first two options below.

- **Use RightKit menu by default** enables the selected source immediately and whenever RightKit starts. **Enable for session** and **Use system menu** affect only the current session.
- **Start at sign-in** launches RightKit in the system tray with the main window hidden when the current user signs in to Windows. Once enabled, choose **Restart in tray** to try the same startup command. This restarts only RightKit.
- **Minimize to tray** keeps RightKit running in the background when you minimize or close the main window.

Click the tray icon or run `RightKit.exe` again to reopen the main window. Right-click the icon to quit RightKit. If the independent menu is enabled, you can also switch menus for this session. Quitting restores the original menu immediately.

## Find the menu for a file or folder

In the editor, press **Ctrl+O** or choose **Locate menu**. Enter an extension, paste a local path, or select a file or folder. You can also drop items onto the menu preview. Choose a location and select **View menu**.

- For a file with an extension, choose **File type**, **All files**, or **Open with**. For example, changes to **File type .pdf** affect other PDFs too.
- For a folder, choose **Selected folder** or **Folder background**. To inspect a multi-selection menu, drop several files or a mix of files and folders together.

Locating a menu leaves the file unopened and the menu unchanged. RightKit skips network paths and symbolic links.

## Find an app across menus

Press **Ctrl+F** and enter an app name, an executable path, or a CLSID. Add a location in the current display language to narrow the results, such as `Git desktop` in English. Searching for `7zip` also finds titles containing `7-Zip`. In **Add app**, you can search the suggestions by executable name, such as `Code.exe`.

Filter by menu, visibility, or editability. Select a location on the right to inspect the entry in its editor. The extension at the top right applies to **File type** and **Open with**. Press **F5** after installing an app.

Choose **Hide or restore in bulk** and check the classic static commands you want to change. A single command can affect both the desktop and folder backgrounds. Review every listed location. Bulk edits and imports require review and confirmation even with **Apply immediately** enabled.

Use **Settings → RightKit menu backup** to export or import JSON. Import replaces the RightKit menu in all locations and its appearance. It preserves system menus, sign-in preferences and history. Backups support up to 256 custom items and 1 MiB. Programs and working directories must exist on a local fixed drive. Only import trusted files. Check paths and arguments before sharing.

RightKit menu backups include the inheritance setting and per-location rules. RightKit queries native commands again for each selection. Backups omit selected paths and temporary command IDs.

## Using RightKit alongside Huorong

When RightKit detects Huorong, open **Settings → Menu compatibility → Disabled elsewhere**. This read-only list includes classic extensions, Windows 11 commands and New templates. The same filter is available in global search. Windows registrations do not identify which tool disabled each item.

After changing a switch in Huorong, return to RightKit to recheck the current list or press F5 to rescan. Restore externally disabled entries in the original tool. RightKit rechecks extension registrations when you apply changes. If a conflict appears, undo the conflicting draft edits and rescan before editing again.

## What you can change

### Organize native dynamic submenus (experimental)

You can leave the independent RightKit menu off. File Explorer still displays the classic menu, and the extension supplies the commands inside the submenu. The rule applies to the submenu as a whole and leaves the Windows 11 top level unchanged. Coodesker 2.2.2.7 rules apply only to the desktop background. 7-Zip and WPS Cloud each have their own rule. Each rule applies to **all matching classic submenus** for that app in File Explorer.

1. In **Classic**, select a visible Coodesker, 7-Zip or WPS Cloud entry. Press **F2** or select **Organize dynamic submenu**. Edit the display name and choose the original, first or last position.
2. To place the submenu before or after a top-level static command, drag it onto the upper or lower half of that command. To create a group around the submenu, drop it on the group area at the bottom of the preview and enter a name. Clear the group name to ungroup.
3. In preview mode, select **Save**, then **Apply changes**. Keep RightKit running, even in the tray, and right-click again to check. To remove a rule, select **Reset dynamic submenu** and apply. Quitting RightKit pauses these rules until you reopen it.

**Compatibility**　RightKit listens for menu events from outside the Explorer process only when a rule is active. It waits briefly after the top level of the classic menu opens. If an item is already highlighted, RightKit leaves the menu unchanged for that opening. It also skips changes if the menu uses unsupported custom drawing, the target or reference command is missing or ambiguous, or the edit cannot be applied safely.

StartAllBack compatibility is still under evaluation. Windows limits how processes share bitmaps, so a moved or grouped entry may lose its original icon. Long names may be cut off. Check the last match in the properties pane. If Explorer restarts, press **F5** to rescan.

### Hide the Coodesker entry

With Coodesker 2.2.2.7 running, select **Desktop background → Classic → Coodesker**, choose **Hide**, review and apply. Use **Show hidden** to bring the entry back or undo the change in **History**. Right-click without Shift to verify, since Shift forces the entry to appear. Reopen Coodesker’s settings if the checkbox is stale. Changing visibility affects only the current user’s `menuEntry` preference and leaves the native menu setting alone. Other versions get manual instructions.

### Oink’s Paste as File

With a recognized classic menu registration, you can rename or hide this command on desktop and folder backgrounds, selected folders and files. To drag it into position or into a group, choose **Make sortable** when available or **Copy into a Classic group**. Copying a shared entry keeps the original. Check the affected locations before applying. Oink still determines when the command is available. The program and arguments are fixed. Changes persist after you quit RightKit and can be undone in **History**.

### Native Visual Studio and VS Code entries

**Visual Studio** For supported `VSLauncher` registrations, **Classic** shows the localized name and access key that Explorer uses for `AnyCode`.

**VS Code** After verifying the packaged `OpenWithCode` command and its title for your account, RightKit shows the same native entry in **Classic** and **Win 11 top level**. It adds no new command. Check the listed locations before you rename or disable the entry. The change applies to all of them.

### Other menus

| Menu | Controls and limitations |
| --- | --- |
| Win 11 top level | Inspect recognized extensions. Some can only be disabled or restored as a whole, affecting every entry they share. If RightKit detects that another tool disabled an entry such as QQ or Adobe Acrobat, the entry is read-only. Restore it in the original tool. |
| Classic | Replace eligible static commands specific to one location with sortable copies and hide the originals. Organizing shared commands keeps their originals. Windows and extensions control the order of other system entries and unsupported dynamic commands. You can disable or restore an entire NVIDIA extension only when RightKit can verify its registration and driver file. |
| RightKit menu | Set the order, groups, corner radius, spacing, colors, and transparency. By default, Windows or StartAllBack handles right-clicks. Direct mode works with recognized local items and falls back to the original menu if it cannot determine the selection. |
| New, Send to, Open with | Hide or restore supported templates, shortcuts, and app suggestions. Hiding an app in **Open with** can affect multiple file types. Default apps stay unchanged. |

**Removal and recovery.** Removing a menu entry leaves the app installed. Use **Show hidden** to find hidden static commands. Use **History** to undo applied changes. Review conflicts if another program has modified the same entry.

**Arguments.** Choose only programs you trust. In the RightKit menu, use `{path}` for one item or the current directory and `{paths}` for the entire selection. You can also drop multiple files or a mix of files and folders onto `RightKit.exe`. Direct mode skips network paths and selections consisting of multiple folders only.

**Before moving the portable folder**, turn off **Start at sign-in**. In **Settings**, remove any RightKit shortcut you added to the Classic menu and apply the change. Quit RightKit, move the folder, then launch it from the new location to re-enable startup if desired. Keep the settings and history in `%LOCALAPPDATA%\RightKit` and the `RightKit.SendTo.Backup` folder next to `SendTo` to restore hidden shortcuts.

## Build and test

On Windows x64, install the .NET 10 SDK, Windows SDK, and WinUI 3 build tools. Run the following in PowerShell at the repository root.

```powershell
.\build.ps1
```

The script restores dependencies, builds Release, runs 18 test suites, and writes a self-contained folder, ZIP, and SHA-256 checksum to `artifacts`. Use `-Offline` with cached dependencies. Add `-Scan` for a read-only count of registrations across 13 local contexts.

To build the installer and its SHA-256 checksum, install NSIS 3.13 and run `.\build.ps1 -Installer -Output .\artifacts\release-0.3.0-preview.3`. Use `-MakeNSIS` to specify the full path to `makensis.exe` if needed.

The optional integration test `dotnet run --project tests/RightKit.Tests -c Release -- --live-test` creates temporary associations for a random file extension in the current user's registry, checks menu contents through the Windows Shell, and cleans up its test data.

## Design and development resources

These documents are in Simplified Chinese. They include design goals that are still in development.

[Requirements and acceptance tests](requirements.md) · [Interaction design](interaction.md) · [Architecture](architecture.md) · [Localization](localization.md) · [References](references.md) · [Design review PDF](../output/pdf/RightKit-Review.pdf)

### Interface mockups

![Design mockup of the editor with a Developer tools group](design/01-editor.png)

*Design mockup. The entries you see depend on the selection, Windows, and installed extensions.*

[Editor](design/01-editor.png) · [Win 11 top level](design/02-system.png) · [Classic menu](design/03-classic.png) · [Appearance](design/04-appearance.png) · [Review](design/05-review.png) · [History](design/06-history.png) · [Settings](design/07-settings.png)

[App icon](../assets/brand/README.md) · [PNG](../assets/brand/RightKit.png) · [ICO](../assets/brand/RightKit.ico)

## License

RightKit is licensed under the [GNU Affero General Public License, version 3 only](../LICENSE).

- **Distribution.** If you distribute a work that incorporates RightKit code and forms a covered derivative, license the entire covered work under the same license. When distributing binaries, provide recipients with the complete corresponding source as required by section 6.
- **Network use.** If you modify RightKit and users interact with your version remotely over a network, section 13 requires a prominent offer for all those users to obtain the corresponding source of that version at no charge.

You can run the original program or modify it for private local use without publishing source code. Simply bundling an independent program alongside RightKit does not extend the license to that program. Third-party components retain their own licenses. See [LICENSE](../LICENSE) for the full terms.

`SPDX-License-Identifier: AGPL-3.0-only`
