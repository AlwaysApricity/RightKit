<p align="center"><img src="assets/brand/RightKit.png" width="84" alt="RightKit"></p>

# RightKit

**English** · [简体中文](README.md) · [繁體中文](README.zh-Hant.md) · [日本語](README.ja.md)

RightKit is a Windows context menu manager built with C# and WinUI 3. Group Git Bash and Git GUI under **Developer tools**, rename a command, change its icon, or add an app for a single file type.

**[Download v0.3.0-preview.1](https://github.com/AlwaysApricity/RightKit/releases/tag/v0.3.0-preview.1)** · Windows 11 x64 · WinUI 3 · .NET 10 · [AGPL-3.0-only](LICENSE)

[Portable guide](docs/portable.md) · [WinUI app](src/RightKit) · [Core library](src/RightKit.Core) · [Tests](tests/RightKit.Tests)

## Try a group without changing the original menu

This preview is unsigned. Download `RightKit-win-x64.zip` and check its SHA-256 hash against the `.sha256` file on the same release page. If the hashes match, extract the entire archive to a permanent folder and run `RightKit.exe`. You can also build it from source below. The app can follow the system language or use English, Simplified Chinese, or Traditional Chinese.

1. Choose **Selected folder → RightKit menu**. Use **Organize apps** to copy recognized commands or **Add app** to choose an installed program. Both options keep the original entries.
2. Choose **New group** and name it **Developer tools**. Drag a command onto the center of the group to put it inside. Drop on the upper or lower half of a row to change the order. Select a command and press `F2` to rename it.
3. Open **Review changes** to check names, order, and affected locations. Choose **Apply changes** to save or **Discard** to abandon the draft. Review is the default. **Apply immediately** writes each confirmed edit.
4. To try the layout in Explorer, choose **Settings → Open on right-click → Enable for session** and right-click a local folder. Clicking another file closes the menu and selects the file. **Shift + right-click** opens the original menu.

![Design mockup of the editor with a Developer tools group](docs/design/01-editor.png)

*Design mockup. The entries you see depend on the selection, Windows, and installed extensions.*

## Choose a look for the RightKit menu

In **Appearance**, choose **Windows 11**, **Windows Classic**, or **Custom**. Each style supports the **System**, **Light**, and **Dark** themes. Switch back to **Custom** to restore your corner radius, item spacing, accent color, and background transparency. By default, you can preview the result before choosing **Apply changes**.

Styles affect only the RightKit menu. They leave StartAllBack unchanged and never import Windows commands automatically.

## Use the RightKit menu every time you sign in

By default, Windows or StartAllBack handles right-clicks. To use the RightKit menu automatically when you sign in, turn on the first two options below in **Settings**. You can change each option independently.

- **Use RightKit menu by default** turns on the menu immediately and whenever RightKit starts. **Enable for session** and **Use system menu** affect only the current session.
- **Start at sign-in** launches RightKit in the system tray with the main window hidden when the current user signs in to Windows. Once enabled, choose **Restart in tray** to try the same startup command. This restarts only RightKit.
- **Minimize to tray** keeps RightKit running in the background when you minimize or close the main window.

Click the tray icon or run `RightKit.exe` again to reopen the main window. Right-click the icon to switch menus for this session or quit RightKit. Quitting restores the original menu immediately.

## What you can change

| Menu | Controls and limitations |
| --- | --- |
| Win 11 top level | Inspect recognized extensions. Some can only be disabled or restored as a whole, affecting every entry they share. |
| Classic | Replace eligible static commands specific to one location with sortable copies and hide the originals. Organizing shared commands keeps their originals. Windows and extensions control the order of system and dynamic entries. |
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

The script restores dependencies, builds Release, runs seven test suites, and writes a self-contained folder, ZIP, and SHA-256 checksum to `artifacts`. Use `-Offline` with cached dependencies. Add `-Scan` for a read-only count of registrations across 13 local contexts.

The optional integration test `dotnet run --project tests/RightKit.Tests -c Release -- --live-test` creates temporary associations for a random file extension in the current user's registry, checks menu contents through the Windows Shell, and cleans up its test data.

## Design and development resources

These documents are in Simplified Chinese. They include design goals that are still in development.

[Requirements and acceptance tests](docs/requirements.md) · [Interaction design](docs/interaction.md) · [Architecture](docs/architecture.md) · [Localization](docs/localization.md) · [References](docs/references.md) · [Design review PDF](output/pdf/RightKit-Review.pdf)

[Editor](docs/design/01-editor.png) · [Win 11 top level](docs/design/02-system.png) · [Classic menu](docs/design/03-classic.png) · [Appearance](docs/design/04-appearance.png) · [Review](docs/design/05-review.png) · [History](docs/design/06-history.png) · [Settings](docs/design/07-settings.png)

[App icon](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)

## License

RightKit is licensed under the [GNU Affero General Public License, version 3 only](LICENSE).

- **Distribution.** If you distribute a work that incorporates RightKit code and forms a covered derivative, license the entire covered work under the same license. When distributing binaries, provide recipients with the complete corresponding source as required by section 6.
- **Network use.** If you modify RightKit and users interact with your version remotely over a network, section 13 requires a prominent offer for all those users to obtain the corresponding source of that version at no charge.

You can run the original program or modify it for private local use without publishing source code. Simply bundling an independent program alongside RightKit does not extend the license to that program. Third-party components retain their own licenses. See [LICENSE](LICENSE) for the full terms.

`SPDX-License-Identifier: AGPL-3.0-only`
