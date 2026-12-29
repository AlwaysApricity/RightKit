# RightKit 界面语言

在「设置 → 界面语言」中选择语言即可生效。首次运行跟随系统。设置中的语言名称始终使用各自的文字，选错语言时也可以识别。菜单布局和语言偏好独立保存。

| 菜单中的名称 | 资源标签 | 系统语言示例 | 历史记录日期格式所用区域 |
| --- | --- | --- | --- |
| 简体中文 | `zh-Hans` | `zh-CN`、`zh-SG` | `zh-CN` |
| 繁體中文 | `zh-Hant` | `zh-TW`、`zh-HK`、`zh-MO` | `zh-TW` |
| English | `en` | `en-US`、`en-GB` | `en-US` |
| 日本語 | `ja` | `ja-JP` | `ja-JP` |
| Tiếng Việt | `vi` | `vi-VN` | `vi-VN` |
| 한국어 | `ko` | `ko-KR` | `ko-KR` |

[语言匹配](../src/RightKit.Core/Language.cs)优先采用手动选择。跟随系统时，中文标签中的文字体系优先于地区，其他语言按主语言匹配。未支持的系统语言回退到英语。

## 翻译范围

- [离线资源](../src/RightKit.Core/Strings)覆盖管理器、弹窗、读屏名称、托盘、独立菜单和备份恢复提示。切换时刷新管理器与托盘，下次弹出独立菜单时使用新语言。
- 系统和第三方扩展提供的命令名保留原文。用户自定义名称、路径、图标、参数及命令标识保持原值。切换语言不会修改 StartAllBack、草稿或已应用的菜单配置。
- “右键菜单来源”决定谁提供菜单内容。“菜单样式”仅调整 RightKit 独立布局的外观。资源键 `ProviderExplorerClassic` 与 `ProviderClassic` 分别对应资源管理器和实验性独立宿主。
- 历史记录保留操作标识和原始参数。界面按当前语言显示操作、当地时间和数量。保留编号占位符 `{0}`、`{1}` 等，可按语序调整位置。英文数量为 1 时使用 `OnePending`，其余使用 `Pending`。命令标记 `{path}`、`{paths}` 必须保留原样。

## 常用文案对照

| 资源键 | 简体中文 | 繁體中文 | English |
| --- | --- | --- | --- |
| `Settings` | 设置 | 設定 | Settings |
| `Language` | 界面语言 | 介面語言 | Display language |
| `Follow` | 跟随系统 | 跟隨系統 | Use system language |
| `Files` | 文件与多选 | 檔案與多選 | Files and selections |
| `Mixed` | 文件与文件夹混选 | 同時選取檔案與資料夾 | Files and folders |
| `Folder` | 选中文件夹 | 選取的資料夾 | Selected folder |
| `Appearance` | 菜单外观 | 選單外觀 | Appearance |
| `MenuProvider` | 右键菜单来源 | 右鍵選單來源 | Right-click menu source |
| `ProviderLayout` | RightKit 独立布局 | RightKit 獨立配置 | RightKit layout |
| `ProviderExplorer` | Windows 11 · 跟随系统 | Windows 11 · 跟隨系統 | Windows 11 · System default |
| `ProviderExplorerClassic` | 经典菜单 · 资源管理器 | 傳統選單 · 檔案總管 | Classic · File Explorer |
| `ProviderClassic` | 经典菜单 · 独立宿主 | 傳統選單 · 獨立主機 | Classic · Separate host |
| `LookClassic` | Windows 经典 | Windows 經典 | Windows Classic |
| `DefaultDirect` | 默认使用 RightKit 菜单 | 預設使用 RightKit 選單 | Use RightKit menu by default |
| `Login` | 登录时启动 | 登入時啟動 | Start at sign-in |
| `Tray` | 最小化到托盘 | 最小化至系統匣 | Minimize to tray |
| `TrayOpen` | 打开 RightKit | 開啟 RightKit | Open RightKit |
| `TrayExit` | 完全退出 | 完全結束 | Exit RightKit |
| `History` | 历史记录 | 歷程記錄 | History |
| `ShowHidden` | 显示已隐藏项 | 顯示隱藏的項目 | Show hidden |
| `NewGroup` | 新建分组 | 新增群組 | New group |
| `AddCommand` | 添加命令 | 新增命令 | Add command |
| `ViewOnly` | 只读 | 唯讀 | Read-only |
| `Block` | 整体禁用 | 停用整個擴充功能 | Disable entire extension |
| `Staged` | 预览后应用 | 預覽後套用 | Review first |
| `Instant` | 即时生效 | 立即套用 | Apply immediately |
| `Discard` | 放弃更改 | 捨棄變更 | Discard |
| `Apply` | 应用更改 | 套用變更 | Apply changes |
| `PortableTitle` | 独立菜单备份 | 獨立選單備份 | RightKit menu backup |
| `OpenEditor` | 打开菜单编辑器 | 開啟選單編輯器 | Open editor |
| `CopyAddress` | 复制文件地址 | 複製檔案位址 | Copy as path |
| `OnePending` | 有 {0} 项待应用 | 有 {0} 項待套用 | {0} change pending |
| `Pending` | 有 {0} 项待应用 | 有 {0} 項待套用 | {0} changes pending |

| 资源键 | 日本語 | Tiếng Việt | 한국어 |
| --- | --- | --- | --- |
| `Settings` | 設定 | Cài đặt | 설정 |
| `Language` | 表示言語 | Ngôn ngữ hiển thị | 표시 언어 |
| `Follow` | システムの言語を使用 | Dùng ngôn ngữ hệ thống | 시스템 언어 사용 |
| `Files` | ファイルと複数選択 | Tệp và vùng chọn | 파일 및 다중 선택 |
| `Mixed` | ファイルとフォルダー | Tệp và thư mục | 파일과 폴더 함께 선택 |
| `Folder` | 選択したフォルダー | Thư mục đã chọn | 선택한 폴더 |
| `Appearance` | メニューの外観 | Giao diện | 메뉴 모양 |
| `MenuProvider` | 右クリックメニューの種類 | Nguồn menu chuột phải | 오른쪽 클릭 메뉴 출처 |
| `ProviderLayout` | RightKit レイアウト | Bố cục RightKit | RightKit 레이아웃 |
| `ProviderExplorer` | Windows 11 · システム既定 | Windows 11 · Theo hệ thống | Windows 11 · 시스템 기본값 |
| `ProviderExplorerClassic` | クラシック · エクスプローラー | Cổ điển · File Explorer | 클래식 · 파일 탐색기 |
| `ProviderClassic` | クラシック · 別プロセス | Cổ điển · Tiến trình riêng | 클래식 · 별도 호스트 |
| `LookClassic` | クラシック | Windows cổ điển | Windows 클래식 |
| `DefaultDirect` | 既定で RightKit メニューを使う | Mặc định dùng menu RightKit | RightKit 메뉴를 기본값으로 사용 |
| `Login` | サインイン時に起動 | Khởi động khi đăng nhập | 로그인할 때 시작 |
| `Tray` | 通知領域に最小化 | Thu nhỏ xuống khay hệ thống | 트레이로 최소화 |
| `TrayOpen` | RightKit を開く | Mở RightKit | RightKit 열기 |
| `TrayExit` | RightKit を終了 | Thoát RightKit | RightKit 종료 |
| `History` | 履歴 | Lịch sử | 변경 기록 |
| `ShowHidden` | 非表示項目を表示 | Hiện mục ẩn | 숨긴 항목 표시 |
| `NewGroup` | 新しいグループ | Nhóm mới | 새 그룹 |
| `AddCommand` | コマンドを追加 | Thêm lệnh | 명령 추가 |
| `ViewOnly` | 読み取り専用 | Chỉ đọc | 읽기 전용 |
| `Block` | 拡張機能全体を無効にする | Tắt toàn bộ tiện ích | 확장 기능 전체 끄기 |
| `Staged` | 確認してから適用 | Xem lại trước | 검토 후 적용 |
| `Instant` | すぐに適用 | Áp dụng ngay | 즉시 적용 |
| `Discard` | 破棄 | Bỏ thay đổi | 변경 취소 |
| `Apply` | 変更を適用 | Áp dụng thay đổi | 변경 내용 적용 |
| `PortableTitle` | RightKit メニューのバックアップ | Sao lưu menu RightKit | RightKit 메뉴 백업 |
| `OpenEditor` | エディターを開く | Mở trình chỉnh sửa | 메뉴 편집기 열기 |
| `CopyAddress` | パスのコピー | Sao chép dưới dạng đường dẫn | 경로로 복사 |
| `OnePending` | 未適用の変更が {0} 件あります | {0} thay đổi chờ áp dụng | 적용 대기 중인 변경 사항 {0}개 |
| `Pending` | 未適用の変更が {0} 件あります | {0} thay đổi chờ áp dụng | 적용 대기 중인 변경 사항 {0}개 |

## 回归检查

1. 运行 `dotnet run --project tests/RightKit.Tests -c Release` 检查语言匹配、资源键、空值、格式化占位符、数量 0、1、2、100、语言保存和未应用的草稿。
2. 参考[实机回归检查](interaction.md#winui-管理器实机回归检查)，在最小窗口和展开布局切换语言，检查长标签、下拉项、日文汉字、越南语声调和韩文音节。另在 100%、150%、200% 缩放下检查键盘操作、读屏名称、权限错误和恢复冲突。
3. 用包含空格、非拉丁文字和引号的参数及自定义分组名往返切换六种语言，核对对象数量、顺序、路径和命令参数。确认切换过程不会执行命令。
