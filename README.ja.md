# RightKit · Windows 11 右クリックメニュー管理ツール

[English](README.en.md) · [简体中文](README.md) · [繁體中文](README.zh-Hant.md) · **日本語** · **[x64 プレビュー版をダウンロード](https://github.com/AlwaysApricity/RightKit/releases)** · [ユーザーガイド](docs/guide.ja.md)

<p align="center">
  <img src="docs/images/menu-comparison.png" width="560" alt="同じ Markdown ファイルで撮影した Windows 11 のクラシックメニュー。左は整理前の 24 項目、右は整理後の 20 項目で、TRAE が Code の上に移動。">
</p>

**24 項目 → 20 項目**。同じ `.md` ファイルで TRAE を Code の上に移動し、使用頻度の低い 4 項目を非表示にしました。[この実例](docs/guide.ja.md#classic-example)は `main` ブランチで撮影したもので、Preview 3 ではまだ同じ操作はできません。

RightKit は既定で Windows 標準のメニューを使います。デスクトップ、ファイル、フォルダーのメニューをアプリ名で検索し、対応する項目の名前や順序を変えたり、グループにまとめたりできます。変更は適用前にプレビューでき、適用後は「履歴」から元に戻せます。

## 3 ステップで項目を非表示にする

1. [Releases](https://github.com/AlwaysApricity/RightKit/releases) から RightKit をインストールするか、ポータブル版を展開して `RightKit.exe` を起動します。
2. **Ctrl+F** でアプリ名を検索し、場所を選んで「非表示にする」が使える項目を選択します。
3. 「非表示にする」を選び、影響範囲を確認して「変更を適用」を押します。同じ場所を右クリックして確認します。

WinUI 3 · C# · [AGPL-3.0-only](LICENSE)
