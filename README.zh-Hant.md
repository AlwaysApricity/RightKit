# RightKit · Windows 11 右鍵選單管理器

[English](README.en.md) · [简体中文](README.md) · **繁體中文** · [日本語](README.ja.md) · **[下載 x64 預覽版](https://github.com/AlwaysApricity/RightKit/releases)** · [使用指南](docs/guide.zh-Hant.md)

<p align="center">
  <img src="docs/images/menu-comparison.png" width="560" alt="Windows 11 傳統右鍵選單實機對照。左側為整理前的 24 項，右側為整理後的 20 項，TRAE 已移至 Code 上方。">
</p>

**24 項 → 20 項**。同一份 `.md` 檔案，TRAE 已移到 Code 上方，4 個不常用的項目已隱藏。[實機範例](docs/guide.zh-Hant.md#classic-example) 使用 `main` 分支，Preview 3 尚未支援這組操作。

RightKit 預設沿用 Windows 原生選單。依應用程式尋找桌面、檔案和資料夾中的右鍵選單項目，替支援的命令重新命名、排序或分組。變更可先預覽，套用後也能從「歷程記錄」復原。

## 三步隱藏一個選單項目

1. 從 [Releases](https://github.com/AlwaysApricity/RightKit/releases) 下載並安裝 RightKit，或解壓縮可攜版後執行 `RightKit.exe`。
2. 按 **Ctrl+F** 搜尋應用程式名稱，選擇要整理的位置，再選取支援「隱藏」的選單項目。
3. 按「隱藏」，檢查影響範圍後按「確認套用」。回到相同位置按右鍵查看結果。

WinUI 3 · C# · [AGPL-3.0-only](LICENSE)
