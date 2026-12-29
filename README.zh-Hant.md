<p align="center"><img src="assets/brand/RightKit.png" width="84" alt="RightKit"></p>

# RightKit

[English](README.en.md) · [简体中文](README.md) · **繁體中文** · [日本語](README.ja.md)

RightKit 是以 C# 和 WinUI 3 開發的 Windows 右鍵選單管理器。你可以把 Git Bash 和 Git GUI 收進「開發工具」群組，為常用命令重新命名、更換圖示，或只在特定檔案類型的選單中加入應用程式。

**[下載已發行的版本](https://github.com/AlwaysApricity/RightKit/releases)** · Windows 11 x64 · WinUI 3 · .NET 10 · [AGPL-3.0-only](LICENSE)

此分支正在開發 **RightKit 0.3**。發行頁面上的舊版可能尚未包含下列功能。

[免安裝版說明](docs/portable.md) · [管理器](src/RightKit) · [核心程式庫](src/RightKit.Core) · [測試](tests/RightKit.Tests)

## 試著建立一個群組

此分支的預覽組建未簽署。下載 `RightKit-win-x64.zip` 後，請先用同一發行頁面上的 `.sha256` 檔案核對壓縮檔的 SHA-256 雜湊值。確認相符後，完整解壓縮至固定的資料夾，再執行 `RightKit.exe`。也可以依照下方步驟從原始碼建置。介面可跟隨系統語言，或選擇繁體中文、简体中文、English。

1. 選擇「選取的資料夾」→「RightKit 選單」。按「整理軟體」複製可辨識的命令，或按「新增軟體」選擇本機程式。這兩種方式都會保留原選單項目。
2. 按「新增群組」，輸入「開發工具」。將命令拖曳至群組中央即可移入，拖曳至選單項目的上半部或下半部可調整順序。選取命令後按 `F2` 即可重新命名。
3. 在「檢視變更」中確認名稱、順序與影響範圍，再按「套用變更」。如果只想試用，請按「捨棄變更」。預設會先預覽，啟用「立即套用」後，每次確認都會寫入變更。
4. 在「選單外觀」→「右鍵選單來源」選擇「RightKit 獨立配置」。前往「設定」→「直接按右鍵開啟」→「本次啟用」，再於本機資料夾上按右鍵。按一下選單外的檔案可關閉選單並選取該檔案。按住 **Shift 再按右鍵** 可開啟原選單。

![編輯器設計稿，展示開發工具群組的排列方式](docs/design/01-editor.png)

*上圖為設計稿。實際顯示的項目取決於選取的物件、系統和已安裝的擴充功能。*

## 選擇右鍵選單來源與外觀

「選單外觀」→「右鍵選單來源」中的選擇會**立即儲存**。啟用「直接按右鍵開啟」後，按右鍵會使用所選來源。

- **RightKit 獨立配置**　顯示已套用的命令和群組。只有這個來源提供「Windows 11」和「Windows 經典」兩種仿 Windows 樣式，以及「自訂」樣式，三者皆可跟隨系統或選用淺色、深色。
- **檔案總管原始選單**　由檔案總管顯示原始選單和動態子選單。是否顯示 Windows 11 原生第一層選單取決於系統與 StartAllBack 設定。
- **Windows 傳統選單**（實驗性）　獨立處理程序透過 Windows Shell 和 `IContextMenu2/3` 顯示傳統選單與動態子選單。支援單一本機檔案、資料夾或磁碟機，以及同一資料夾內的多個檔案或檔案與資料夾混合選取。其他情況會使用原始選單。命令與外觀可能和檔案總管不同。

獨立配置的樣式變更預設會先預覽，再按「套用變更」。切回「自訂」會保留圓角、間距、輔色和透明度。切換樣式不會匯入系統命令或修改 StartAllBack。

## 登入後自動使用所選選單

初次使用時，按右鍵仍會開啟 Windows 或 StartAllBack 的選單。若要在登入後自動使用所選選單，請在「設定」中開啟下列前兩項。三項設定可分別調整。

- **預設使用 RightKit 選單**　立即啟用所選的選單來源，之後每次啟動 RightKit 都會自動啟用。「本次啟用」和「切回系統選單」只影響這次執行。
- **登入時啟動**　目前的使用者登入 Windows 後，RightKit 會自動在系統匣執行，主視窗保持隱藏。開啟後，按「重新啟動至系統匣」可測試相同的啟動命令。這個按鈕只會重新啟動 RightKit。
- **最小化至系統匣**　將主視窗最小化或關閉時，視窗會隱藏，RightKit 會繼續在背景執行。

按一下系統匣圖示或再次執行 `RightKit.exe` 即可顯示主視窗。在圖示上按右鍵可暫時切換選單或完全結束程式。結束後，原選單會立即恢復。

## 可調整的選單

| 位置 | 操作與影響範圍 |
| --- | --- |
| Win 11 第一層 | 檢視可辨識的擴充功能。部分擴充功能只能整體停用或還原，會同時影響共用該擴充功能的多個項目。 |
| 傳統選單 | 僅適用於目前位置的靜態命令，可轉為能排序的副本並隱藏原項目。整理多個位置共用的命令時會保留原項目。系統項目與動態命令的順序仍由 Windows 和擴充功能決定。 |
| RightKit 選單 | 可獨立調整順序、群組、圓角、間距、配色與透明度。預設沿用系統或 StartAllBack 的右鍵行為。直接開啟模式僅處理可辨識的本機物件，無法確認選取範圍時會使用原選單。 |
| 新增、傳送到、開啟檔案 | 可隱藏或還原部分範本、捷徑和建議的程式。在「開啟檔案」中隱藏程式可能影響多種檔案類型，預設應用程式維持不變。 |

**移除與復原**　從選單移除項目會保留已安裝的軟體。可透過「顯示隱藏的項目」找回隱藏的靜態命令，或在「歷程記錄」中復原已套用的變更。若其他軟體修改了相同項目，請先確認衝突內容。

**命令參數**　請只選擇信任的程式。獨立選單以 `{path}` 傳入單一物件或目前的目錄，以 `{paths}` 傳入完整選取範圍。也能將多個檔案，或同時選取的檔案與資料夾，拖曳至 `RightKit.exe`。直接開啟模式暫不支援網路路徑或僅選取多個資料夾的情況。

**移動免安裝版資料夾前**　請先關閉「登入時啟動」。若曾在傳統選單中加入 RightKit 項目，請在「設定」移除該項目並套用變更。完全結束 RightKit 後再移動資料夾。如需自動啟動，請從新位置執行程式後重新開啟此選項。請保留 `%LOCALAPPDATA%\RightKit` 中的設定和歷程記錄，以及與 `SendTo` 同層的 `RightKit.SendTo.Backup`，以便還原隱藏的捷徑。

## 從原始碼建置與測試

在 Windows x64 上安裝 .NET 10 SDK、Windows SDK 和 WinUI 3 建置工具。從存放庫根目錄開啟 PowerShell，執行以下命令。

```powershell
.\build.ps1
```

指令碼會還原相依套件、建置 Release、執行 7 組測試，並在 `artifacts` 下產生包含執行階段的資料夾、ZIP 和 SHA-256 校驗檔。若已有相依套件快取，可加上 `-Offline`。加上 `-Scan` 可唯讀掃描本機 13 種情境，統計已註冊的項目數。

選用的實機測試命令 `dotnet run --project tests/RightKit.Tests -c Release -- --live-test` 會在目前使用者的登錄中為隨機副檔名建立暫時的關聯，透過 Windows Shell 核對選單後清除測試資料。

## 設計與開發資料

以下簡體中文資料記錄設計目標與參考依據。部分功能仍在開發中。

[需求與驗收](docs/requirements.md) · [介面與互動](docs/interaction.md) · [技術架構](docs/architecture.md) · [在地化](docs/localization.md) · [參考專案](docs/references.md) · [設計審查 PDF](output/pdf/RightKit-Review.pdf)

[編輯器](docs/design/01-editor.png) · [Win 11 第一層](docs/design/02-system.png) · [傳統選單](docs/design/03-classic.png) · [選單外觀](docs/design/04-appearance.png) · [檢視變更](docs/design/05-review.png) · [歷程記錄](docs/design/06-history.png) · [設定](docs/design/07-settings.png)

[圖示說明](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)

## 開放原始碼授權

RightKit 採用 [GNU Affero 通用公眾授權條款第 3 版](LICENSE)（僅限第 3 版）。

- **散布程式或原始碼**　若將 RightKit 程式碼整合至自己的軟體並散布，且兩者構成受本授權約束的衍生著作，須以相同條款授權整部著作。散布執行檔時，須依第 6 條向接收者提供完整的對應原始碼。
- **透過網路提供修改版**　若使用者透過網路遠端操作你修改的版本，須依第 13 條在顯著位置向所有這些使用者提供免費取得該版本對應原始碼的方式。

單純執行原版，或僅在本機私下修改和使用，無須公開原始碼。獨立程式也不會只因與 RightKit 一同封裝而受本授權約束。第三方元件適用各自的授權條款。完整條款請見 [LICENSE](LICENSE)。

`SPDX-License-Identifier: AGPL-3.0-only`
