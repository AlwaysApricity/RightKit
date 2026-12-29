<p align="center"><img src="assets/brand/RightKit.png" width="84" alt="RightKit"></p>

# RightKit

[English](README.en.md) · [简体中文](README.md) · [繁體中文](README.zh-Hant.md) · **日本語**

RightKit は C# と WinUI 3 で開発した Windows 用の右クリックメニュー管理ツールです。Git Bash と Git GUI を「開発ツール」にまとめたり、コマンドの名前やアイコンを変えたり、特定の拡張子のときだけアプリを表示したりできます。

**[公開版をダウンロード](https://github.com/AlwaysApricity/RightKit/releases)** · Windows 11 x64 · WinUI 3 · .NET 10 · [AGPL-3.0-only](LICENSE)

このブランチでは **RightKit 0.3** を開発中です。公開済みの旧版では、以下の機能の一部を利用できない場合があります。

[ポータブル版ガイド](docs/portable.md) · [アプリ本体](src/RightKit) · [コアライブラリ](src/RightKit.Core) · [テスト](tests/RightKit.Tests)

## グループを作ってみる

このブランチのプレビュービルドは未署名です。`RightKit-win-x64.zip` をダウンロードし、SHA-256 ハッシュ値が同じリリースページの `.sha256` ファイルに記載された値と一致することを確認してください。保存先を決めて ZIP ファイルをすべて展開し、`RightKit.exe` を実行します。下記の手順でソースからビルドすることもできます。

現在のアプリの表示言語は英語、簡体字中国語、繁体字中国語です。システムの言語に合わせることもできます。ここでは英語の画面に沿って説明します。

1. **Selected folder → RightKit menu** を選びます。**Organize apps** で既存のコマンドをコピーするか、**Add app** でインストール済みのアプリを選びます。どちらの操作でも元のメニュー項目は残ります。
2. **New group** をクリックし、「開発ツール」と入力します。コマンドをグループの中央にドロップすると、そのグループに入ります。項目の上半分または下半分にドロップすると順序が変わります。名前を変えるには、コマンドを選んで `F2` を押します。
3. **Review changes** で名前、順序、変更の影響範囲を確認します。保存するには **Apply changes**、試すだけなら **Discard** を選びます。既定では適用前に確認できます。**Apply immediately** を選ぶと、編集を確定するたびに変更が反映されます。
4. **Appearance → Right-click menu source** で **RightKit layout** を選びます。**Settings → Open on right-click → Enable for session** を選んで、ローカルフォルダーを右クリックします。メニューの外のファイルをクリックすると、メニューが閉じてそのファイルが選択されます。元のメニューを開くには **Shift キーを押しながら右クリック** します。

![開発ツールをグループ化した編集画面のデザイン案](docs/design/01-editor.png)

*画像はデザイン案です。実際の項目は選択内容、Windows、インストール済みの拡張機能によって変わります。*

## 右クリックメニューの種類と外観を選ぶ

**Appearance → Right-click menu source** での選択はすぐに保存されます。**Open on right-click** を有効にすると、選んだメニューが開きます。

- **RightKit layout** は適用済みのコマンドとグループを表示します。スタイルを選べるのはこのモードだけです。Windows の外観を模した **Windows 11** と **Windows Classic** のほか、**Custom** で個別に調整できます。どのスタイルも **System**（システムに合わせる）、**Light**、**Dark** に対応します。
- **File Explorer menu** はエクスプローラーのメニューと動的なサブメニューを表示します。Windows 11 標準の最上位メニューが開くかどうかは、Windows と StartAllBack の設定によります。
- **Classic Windows menu**（試験機能）は別プロセスで Windows Shell と `IContextMenu2/3` を使い、従来のメニューと動的なサブメニューを表示します。ローカルのファイル、フォルダー、ドライブの単独選択のほか、同じフォルダー内の複数ファイルやファイルとフォルダーの混在選択に対応します。それ以外は元のメニューに戻ります。項目や外観はエクスプローラーと異なる場合があります。

既定ではスタイルの変更をプレビューしてから **Apply changes** で反映します。**Custom** に戻すと角の丸み、間隔、アクセントカラー、透明度が復元されます。スタイルを変更しても Windows コマンドの自動取り込みや StartAllBack の設定変更は行いません。

## サインイン時から選んだメニューを使う

初期設定では Windows または StartAllBack のメニューが開きます。**Settings** で次の 3 項目を個別に設定できます。最初の 2 項目をオンにすると、サインイン後に選んだメニューをすぐに使えます。

- **Use RightKit menu by default** をオンにすると、すぐに選んだメニューに切り替わり、次回以降も RightKit の起動時に有効になります。**Enable for session** と **Use system menu** は今回の起動中だけ有効です。
- **Start at sign-in** をオンにすると、現在のユーザーが Windows にサインインしたときに、メイン画面を表示せずに通知領域で RightKit が起動します。**Restart in tray** を選ぶと、同じ起動コマンドで RightKit だけを再起動して動作を確認できます。
- **Minimize to tray** をオンにすると、メイン画面を最小化したり閉じたりしても、RightKit は通知領域に常駐します。

通知領域のアイコンをクリックするか、もう一度 `RightKit.exe` を実行すると、メイン画面が開きます。アイコンを右クリックすると、メニューの一時的な切り替えやアプリの終了ができます。終了すると、すぐに元のメニューに戻ります。

## 編集できる範囲

| メニュー | 操作と制限 |
| --- | --- |
| Win 11 top level | 検出できた拡張機能を表示します。拡張機能全体の無効化と復元に限られる場合、同じ拡張機能を使うほかの項目にも影響します。 |
| Classic | 特定の場所でのみ有効な静的コマンドは、並べ替え可能なコピーに置き換え、元の項目を非表示にできます。複数の場所で共有されるコマンドは整理しても元の項目が残ります。システム項目や動的コマンドの順序は Windows と拡張機能が決めます。 |
| RightKit menu | 順序、グループ、角の丸み、間隔、配色、透明度を調整できます。既定では Windows または StartAllBack が右クリックを処理します。直接表示は識別可能なローカル項目が対象です。選択内容を特定できない場合は元のメニューに戻ります。 |
| New、Send to、Open with | 対応するテンプレート、ショートカット、アプリの候補を非表示にしたり、元に戻したりできます。**Open with** でアプリを非表示にすると複数のファイル形式に影響することがあります。既定のアプリは変わりません。 |

**削除と復元**　メニューから削除してもアプリはアンインストールされません。非表示にした静的コマンドは **Show hidden** で確認できます。適用した変更は **History** から元に戻せます。ほかのアプリが同じ項目を変更していた場合は、競合の内容を確認してください。

**引数**　信頼できるプログラムだけを指定してください。独自メニューでは `{path}` で単一の項目または現在のディレクトリを、`{paths}` で選択項目すべてを渡します。複数のファイルや、ファイルとフォルダーをまとめて `RightKit.exe` にドロップすることもできます。ネットワークパスと、フォルダーだけを複数選んだ場合は直接表示の対象外です。

**ポータブル版のフォルダーを移動する前に**　まず **Start at sign-in** をオフにします。従来のメニューに RightKit のショートカットを追加した場合は、**Settings** で削除して変更を適用してください。RightKit を終了してからフォルダーを移動し、必要に応じて移動先から起動して自動起動を再設定します。設定と履歴を保存する `%LOCALAPPDATA%\RightKit` と、`SendTo` と同じ階層にある `RightKit.SendTo.Backup` は復元に必要です。

## ビルドとテスト

Windows x64 に .NET 10 SDK、Windows SDK、WinUI 3 のビルドツールを用意します。リポジトリのルートで PowerShell を開き、次のコマンドを実行します。

```powershell
.\build.ps1
```

依存関係を復元し、Release ビルドと 7 組のテストを実行した後、`artifacts` にランタイムを含むフォルダー、ZIP、SHA-256 チェックサムが出力されます。依存関係がキャッシュ済みであれば `-Offline` を指定できます。`-Scan` を追加すると、13 種類の状況ごとに登録項目を読み取り専用で集計します。

任意の実機テスト `dotnet run --project tests/RightKit.Tests -c Release -- --live-test` は、現在のユーザーのレジストリにランダムな拡張子の関連付けを一時的に作成します。Windows Shell を通じてメニューを確認した後、テストデータを削除します。

## 設計・開発資料

以下の資料は簡体字中国語で書かれています。開発中の機能についての設計案も含まれます。

[要件と受け入れテスト](docs/requirements.md) · [画面設計](docs/interaction.md) · [アーキテクチャ](docs/architecture.md) · [ローカライズ](docs/localization.md) · [参考プロジェクト](docs/references.md) · [設計レビュー PDF](output/pdf/RightKit-Review.pdf)

[エディター](docs/design/01-editor.png) · [Windows 11 の最上位メニュー](docs/design/02-system.png) · [従来のメニュー](docs/design/03-classic.png) · [外観](docs/design/04-appearance.png) · [変更の確認](docs/design/05-review.png) · [履歴](docs/design/06-history.png) · [設定](docs/design/07-settings.png)

[アイコンについて](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)

## ライセンス

RightKit には [GNU Affero General Public License バージョン 3](LICENSE)（バージョン 3 のみ）が適用されます。

- **配布する場合**　RightKit のコードを組み込んだプログラムが本ライセンスの対象となる派生著作物に該当する場合、その配布には著作物全体に同じライセンスを適用する必要があります。バイナリを配布する際は、第 6 条に従い、受領者に対応する完全なソースコードを提供してください。
- **改変版をネットワーク経由で提供する場合**　改変版をネットワーク経由で遠隔利用するすべてのユーザーに対し、第 13 条に従い、その版に対応するソースコードを無償で取得する方法を目立つ形で提示する必要があります。

元のプログラムを実行するだけの場合や、手元で私的に改変して使用する場合は、ソースコードの公開は不要です。独立した別のプログラムに、RightKit と同梱しただけで本ライセンスが適用されることもありません。第三者のコンポーネントにはそれぞれのライセンスが適用されます。詳細は [LICENSE](LICENSE) をご覧ください。

`SPDX-License-Identifier: AGPL-3.0-only`
