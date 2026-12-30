; NSIS 3.13 Unicode. Compiled by build.ps1 from a fresh, tested publish tree.
Unicode true
RequestExecutionLevel user
ManifestDPIAware true
ManifestSupportedOS all
SetCompressor /SOLID lzma
SetCompressorDictSize 32
CRCCheck force
AllowSkipFiles off

!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\RightKit"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define HOME "https://github.com/AlwaysApricity/RightKit"
!define Payload "${ReleaseDir}\RightKit-win-x64"
!define MUI_ICON "${Payload}\Assets\RightKit.ico"
!define MUI_UNICON "${MUI_ICON}"

Name "RightKit ${Version}"
OutFile "${ReleaseDir}\RightKit-Setup-win-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\RightKit"
VIProductVersion "${FileVersion}"
VIAddVersionKey "ProductName" "RightKit"
VIAddVersionKey "FileDescription" "RightKit Setup (Windows 11 x64)"
VIAddVersionKey "FileVersion" "${Version}"
VIAddVersionKey "ProductVersion" "${Version}"
VIAddVersionKey "LegalCopyright" "RightKit contributors · AGPL-3.0-only"
BrandingText "RightKit · Windows 11 x64"
ShowInstDetails nevershow
ShowUninstDetails nevershow

!define MUI_WELCOMEPAGE_TEXT "$(Intro)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\RightKit.exe"
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "$(Removal)"
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "TradChinese"
!insertmacro MUI_LANGUAGE "Japanese"
!insertmacro MUI_LANGUAGE "Korean"
!insertmacro MUI_LANGUAGE "Vietnamese"

!macro Messages lang install uninstall running conflict
  LangString Intro ${LANG_${lang}} "${install}$\r$\n$\r$\n$INSTDIR"
  LangString Removal ${LANG_${lang}} "${uninstall}"
  LangString InUse ${LANG_${lang}} "${running}"
  LangString Conflict ${LANG_${lang}} "${conflict}"
!macroend

!insertmacro Messages ENGLISH \
  "Set up RightKit for your Windows account and add a Start menu shortcut. Your menus, preferences and sign-in settings will stay unchanged." \
  "Remove RightKit? Your settings, history and menu edits will remain. To remove the optional menu shortcut, do so in RightKit first." \
  "RightKit is running. Exit it completely from the system tray, then try again." \
  "The destination contains another installation or unrelated files. Nothing was overwritten."
!insertmacro Messages SIMPCHINESE \
  "为当前用户安装 RightKit，并添加开始菜单快捷方式。保留已有的右键菜单、偏好设置和登录启动项。" \
  "卸载 RightKit？将保留设置、历史记录和菜单修改。如需移除右键菜单中的 RightKit 入口，请先在应用中移除并应用。" \
  "RightKit 正在运行。请在系统托盘中右键单击 RightKit 并选择「完全退出」，然后重试。" \
  "目标位置已有其他版本或文件，未覆盖任何内容。"
!insertmacro Messages TRADCHINESE \
  "為目前使用者安裝 RightKit 並加入開始功能表捷徑。保留既有的右鍵選單、偏好設定和登入啟動項目。" \
  "解除安裝 RightKit？將保留設定、歷程記錄和選單變更。請先在應用程式中移除不需要的右鍵選單捷徑並套用。" \
  "RightKit 正在執行。請在系統匣中完全結束 RightKit，然後重試。" \
  "目標位置已有其他版本或檔案，未覆寫任何內容。"
!insertmacro Messages JAPANESE \
  "現在のユーザーに RightKit をインストールし、スタートメニューにショートカットを追加します。メニュー、設定、サインイン時の起動設定は保持されます。" \
  "RightKit を削除しますか？設定、履歴、メニューの変更は残ります。右クリックのショートカットは先にアプリで削除してください。" \
  "RightKit が実行中です。システムトレイから完全に終了し、もう一度お試しください。" \
  "インストール先に別のバージョンまたはファイルがあります。上書きしていません。"
!insertmacro Messages KOREAN \
  "현재 사용자 계정에 RightKit을 설치하고 시작 메뉴에 바로 가기를 추가합니다. 기존 메뉴, 기본 설정 및 로그인 시 시작 설정은 유지됩니다." \
  "RightKit을 제거하시겠습니까? 설정, 기록 및 메뉴 변경 사항은 유지됩니다. 우클릭 메뉴 바로 가기는 먼저 앱에서 제거하세요." \
  "RightKit이 실행 중입니다. 시스템 트레이에서 완전히 종료한 다음 다시 시도하세요." \
  "대상 위치에 다른 버전 또는 파일이 있어 덮어쓰지 않았습니다."
!insertmacro Messages VIETNAMESE \
  "Cài RightKit cho tài khoản hiện tại và thêm lối tắt vào menu Bắt đầu. Menu, tùy chọn và cài đặt khởi động khi đăng nhập sẽ được giữ nguyên." \
  "Gỡ RightKit? Cài đặt, lịch sử và các thay đổi menu vẫn được giữ. Hãy xóa lối tắt menu chuột phải trong ứng dụng trước nếu cần." \
  "RightKit đang chạy. Hãy thoát hoàn toàn từ khay hệ thống rồi thử lại." \
  "Thư mục đích đã có phiên bản khác hoặc tệp khác. Không có tệp nào bị ghi đè."

!macro CheckManager
  ; Match ManagerInstance.Acquire without consuming its auto-reset signal.
  System::Call 'kernel32::OpenEventW(i 0x100000, i 0, w "Local\RightKit.Manager.v1") p.r0'
  ${If} $0 != 0
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_ICONEXCLAMATION|MB_OK "$(InUse)" /SD IDOK
    SetErrorLevel 32
    Quit
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${IsNativeAMD64}
  ${OrIfNot} ${AtLeastWin11}
    MessageBox MB_ICONSTOP|MB_OK "RightKit · Windows 11 x64" /SD IDOK
    SetErrorLevel 1633
    Quit
  ${EndIf}
  SetRegView 64
  SetShellVarContext current
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\RightKit"
  !insertmacro CheckManager
FunctionEnd

Section "RightKit"
  !insertmacro CheckManager
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $0 == ""
    IfFileExists "$INSTDIR\*.*" occupied
    IfFileExists "$SMPROGRAMS\RightKit.lnk" occupied
  ${ElseIf} $0 != "$INSTDIR"
    Goto occupied
  ${Else}
    IfFileExists "$INSTDIR\Uninstall.exe" +2
    Goto occupied
  ${EndIf}
  SetOutPath "$INSTDIR"
  File /r "${Payload}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\RightKit.lnk" "$INSTDIR\RightKit.exe"
  WriteRegStr HKCU "${ARP}" "DisplayName" "RightKit"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${Version}"
  WriteRegStr HKCU "${ARP}" "Publisher" "AlwaysApricity"
  WriteRegStr HKCU "${ARP}" "URLInfoAbout" "${HOME}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\RightKit.exe,0"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${ARP}" "EstimatedSize" ${SizeKiB}
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  Goto done
occupied:
  MessageBox MB_ICONSTOP|MB_OK "$(Conflict)" /SD IDOK
  SetErrorLevel 183
  Quit
done:
SectionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $0 != "$INSTDIR"
  ${OrIf} $INSTDIR != "$LOCALAPPDATA\Programs\RightKit"
    MessageBox MB_ICONSTOP|MB_OK "$(Conflict)" /SD IDOK
    SetErrorLevel 183
    Quit
  ${EndIf}
  !insertmacro CheckManager
FunctionEnd

Section "Uninstall"
  !insertmacro CheckManager
  ; Do not touch a portable version's startup command or any Explorer settings.
  ReadRegStr $0 HKCU "${RUNKEY}" "RightKit"
  ${If} $0 == '"$INSTDIR\RightKit.exe" --startup'
    DeleteRegValue HKCU "${RUNKEY}" "RightKit"
  ${EndIf}
  SetOutPath "$TEMP"
  !include "${ReleaseDir}\uninstall-files.nsh"
  Delete "$SMPROGRAMS\RightKit.lnk"
  DeleteRegKey HKCU "${ARP}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
