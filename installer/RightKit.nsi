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
!include FileFunc.nsh
!include "${ReleaseDir}\check-files.nsh"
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

Var Registered
Var Problem
Var ExistingParent

!define MUI_LANGDLL_REGISTRY_ROOT HKCU
!define MUI_LANGDLL_REGISTRY_KEY "${ARP}"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_WINDOWTITLE "RightKit"
!define MUI_LANGDLL_INFO "$(LanguagePrompt)"
!define MUI_WELCOMEPAGE_TEXT "$(Intro)"
!insertmacro MUI_PAGE_WELCOME
!define MUI_DIRECTORYPAGE_TEXT_TOP "$(ChooseFolder)"
!define MUI_PAGE_CUSTOMFUNCTION_SHOW ShowDirectory
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE LeaveDirectory
!insertmacro MUI_PAGE_DIRECTORY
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
!insertmacro MUI_RESERVEFILE_LANGDLL

LangString LanguagePrompt ${LANG_ENGLISH} "Choose the setup language."
LangString LanguagePrompt ${LANG_SIMPCHINESE} "请选择安装向导的语言。"
LangString LanguagePrompt ${LANG_TRADCHINESE} "請選擇安裝精靈的語言。"
LangString LanguagePrompt ${LANG_JAPANESE} "セットアップで使用する言語を選択してください。"
LangString LanguagePrompt ${LANG_KOREAN} "설치에 사용할 언어를 선택하세요."
LangString LanguagePrompt ${LANG_VIETNAMESE} "Chọn ngôn ngữ cài đặt."

!macro Messages lang install uninstall running conflict
  LangString Intro ${LANG_${lang}} "${install}"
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


!macro DirectoryMessages lang choose title subtitle reuse invalid stale failed
  LangString ChooseFolder ${LANG_${lang}} "${choose}"
  LangString UpdateTitle ${LANG_${lang}} "${title}"
  LangString UpdateSubtitle ${LANG_${lang}} "${subtitle}"
  LangString ReuseFolder ${LANG_${lang}} "${reuse}"
  LangString InvalidFolder ${LANG_${lang}} "${invalid}"
  LangString StaleInstall ${LANG_${lang}} "${stale}"
  LangString InstallFailed ${LANG_${lang}} "${failed}"
!macroend

!insertmacro DirectoryMessages ENGLISH \
  "Choose a new or empty folder on a local drive. You must have permission to write to it." \
  "Update RightKit" "Check the existing installation folder." \
  "Setup will update RightKit in this folder. Your preferences, history and sign-in settings will stay unchanged." \
  "Choose a shorter, writable folder on a local drive. Avoid system folders, links and the RightKit data folder." \
  "The registered RightKit installation could not be verified. Check that its drive and original files are available." \
  "Setup could not write all files or registration details. Check permissions and free space, close RightKit and try again."

!insertmacro DirectoryMessages SIMPCHINESE \
  "请选择本地磁盘上新建的或空的文件夹。请确保当前用户有写入权限。" \
  "更新 RightKit" "请确认原安装目录。" \
  "将直接更新此目录中的 RightKit，保留个人设置、历史记录和开机自启动设置。" \
  "请选择路径较短且可写入的本地文件夹。请避开系统目录、链接和 RightKit 数据目录。" \
  "无法验证已登记的 RightKit 安装。请检查原磁盘是否可用，安装文件是否完整。" \
  "未能写入全部文件或安装信息。请检查权限和剩余磁盘空间，完全退出 RightKit 后重试。"

!insertmacro DirectoryMessages TRADCHINESE \
  "請選擇本機磁碟上新建或空白的資料夾，並確認目前使用者有寫入權限。" \
  "更新 RightKit" "請確認原安裝資料夾。" \
  "將直接更新此資料夾中的 RightKit，保留個人設定、歷程記錄與開機自動啟動設定。" \
  "請選擇路徑較短且可寫入的本機資料夾。請避開系統資料夾、連結與 RightKit 資料目錄。" \
  "無法驗證已登錄的 RightKit 安裝。請檢查原磁碟是否可用，以及安裝檔案是否完整。" \
  "無法寫入所有檔案或安裝資訊。請檢查權限與磁碟可用空間，完全結束 RightKit 後再試。"

!insertmacro DirectoryMessages JAPANESE \
  "ローカルドライブ上に新しいフォルダーを作成するか、書き込み可能な空のフォルダーを選択してください。" \
  "RightKit の更新" "現在のインストール先を確認してください。" \
  "このフォルダーの RightKit を更新します。個人設定、履歴、サインイン時の起動設定は保持されます。" \
  "書き込み可能でパスの短いローカルフォルダーを選んでください。システムフォルダー、リンク、RightKit のデータフォルダーは使用できません。" \
  "登録済みの RightKit を確認できません。元のドライブとインストール済みのファイルを確認してください。" \
  "一部のファイルまたは登録情報を書き込めません。権限と空き容量を確認し、RightKit を完全に終了して再試行してください。"

!insertmacro DirectoryMessages KOREAN \
  "로컬 드라이브에서 쓰기 권한이 있는 새 폴더 또는 빈 폴더를 선택하세요." \
  "RightKit 업데이트" "기존 설치 폴더를 확인하세요." \
  "이 폴더에 설치된 RightKit을 업데이트합니다. 개인 설정, 기록 및 로그인 시 자동 시작 설정이 유지됩니다." \
  "경로가 짧고 쓰기 가능한 로컬 폴더를 선택하세요. 시스템 폴더, 링크 및 RightKit 데이터 폴더는 사용할 수 없습니다." \
  "등록된 RightKit 설치를 확인할 수 없습니다. 기존 드라이브와 설치 파일을 확인하세요." \
  "일부 파일 또는 설치 정보를 쓸 수 없습니다. 권한과 디스크 여유 공간을 확인하고 RightKit을 완전히 종료한 뒤 다시 시도하세요."

!insertmacro DirectoryMessages VIETNAMESE \
  "Chọn thư mục mới hoặc trống trên ổ đĩa cục bộ. Bạn cần có quyền ghi vào thư mục này." \
  "Cập nhật RightKit" "Kiểm tra thư mục cài đặt hiện tại." \
  "RightKit sẽ được cập nhật trong thư mục này. Tùy chọn, lịch sử và cài đặt khởi động khi đăng nhập sẽ được giữ nguyên." \
  "Chọn thư mục cục bộ có đường dẫn ngắn và cho phép ghi. Tránh thư mục hệ thống, liên kết và thư mục dữ liệu RightKit." \
  "Không thể xác minh bản cài đặt RightKit đã đăng ký. Hãy kiểm tra ổ đĩa và các tệp đã cài đặt ban đầu." \
  "Không thể ghi đầy đủ các tệp hoặc thông tin cài đặt. Hãy kiểm tra quyền ghi và dung lượng trống, thoát hẳn RightKit rồi thử lại."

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


!macro StopSetup code message
  MessageBox MB_ICONSTOP|MB_OK "${message}" /SD IDOK
  SetErrorLevel ${code}
  Quit
!macroend

; A registered copy always wins over a supplied /D= path. An incomplete
; registration must not be mistaken for a first install.
!macro SharedChecks prefix
Function ${prefix}CheckRegistration
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $Registered == ""
    System::Call 'advapi32::RegOpenKeyExW(p 0x80000001, w "${ARP}", i 0, i 0x20119, *p .r1) i.r2'
    ${If} $2 == 0
      System::Call 'advapi32::RegCloseKey(p r1)'
    ${EndIf}
    ${If} $2 != 2
      !insertmacro StopSetup 183 "$(StaleInstall)"
    ${EndIf}
    Return
  ${EndIf}
  ReadRegStr $1 HKCU "${ARP}" "UninstallString"
  ReadRegStr $2 HKCU "${ARP}" "DisplayName"
  ReadRegStr $3 HKCU "${ARP}" "Publisher"
  ${If} $0 != $Registered
  ${OrIf} $INSTDIR != $Registered
  ${OrIf} $1 != '"$INSTDIR\Uninstall.exe"'
  ${OrIf} $2 != "RightKit"
  ${OrIf} $3 != "AlwaysApricity"
  ${OrIfNot} ${FileExists} "$INSTDIR\RightKit.exe"
  ${OrIfNot} ${FileExists} "$INSTDIR\Uninstall.exe"
    !insertmacro StopSetup 183 "$(StaleInstall)"
  ${EndIf}
FunctionEnd

; Inspect the entire path, including existing ancestors. Do not install into
; the user data tree, follow links or allow a volume root as the application.
Function ${prefix}CheckPath
  StrCpy $Problem "$(InvalidFolder)"
  StrLen $0 $INSTDIR
  StrCpy $1 $INSTDIR 2 1
  ${If} $0 <= 3
  ${OrIf} $0 > ${MaxInstallPath}
  ${OrIf} $1 != ":\"
  ${OrIf} "$INSTDIR\" ${StartsWith} "$WINDIR\"
  ${OrIf} "$INSTDIR\" ${StartsWith} "$LOCALAPPDATA\RightKit\"
    Return
  ${EndIf}
  StrCpy $0 $INSTDIR 3
  System::Call 'kernel32::GetDriveTypeW(w r0) i.r1'
  ${If} $1 != 3
    Return
  ${EndIf}
  ; NSIS GetFullPathName requires an existing directory. A new destination
  ; must be canonical too, even when none of its parents exist yet.
  StrCpy $0 $INSTDIR
  System::Call 'kernel32::GetFullPathNameW(w r0, i ${NSIS_MAX_STRLEN}, w .r1, p 0) i.r2'
  ${If} $2 == 0
  ${OrIf} $2 >= ${NSIS_MAX_STRLEN}
  ${OrIf} $1 != $INSTDIR
    Return
  ${EndIf}
  StrCpy $ExistingParent ""
  ${Do}
    System::Call 'kernel32::GetFileAttributesW(w r0) i.r1 ?e'
    Pop $2
    ${If} $1 == -1
      ${If} $2 != 2
      ${AndIf} $2 != 3
        Return
      ${EndIf}
    ${Else}
      IntOp $1 $1 & 0x410
      ${If} $1 <> 0x10
        Return
      ${EndIf}
      ${If} $ExistingParent == ""
        StrCpy $ExistingParent $0
      ${EndIf}
    ${EndIf}
    ${GetParent} "$0" $0
    StrLen $1 $0
  ${LoopWhile} $1 > 3
  ${If} $ExistingParent == ""
    StrCpy $ExistingParent $INSTDIR 3
  ${EndIf}
  StrCpy $Problem ""
FunctionEnd

; The generated list checks parents before children, including links beneath
; a valid installation. Fail before writing any payload if a file is locked.
Function ${prefix}GetAttributes
  System::Call 'kernel32::GetFileAttributesW(w R0) i.r0 ?e'
  Pop $1
  ${If} $0 == -1
  ${AndIf} $1 != 2
  ${AndIf} $1 != 3
    !insertmacro StopSetup 5 "$(InvalidFolder)"
  ${EndIf}
FunctionEnd

Function ${prefix}CheckDirectory
  Call ${prefix}GetAttributes
  ${If} $0 != -1
    IntOp $0 $0 & 0x410
    ${If} $0 <> 0x10
      !insertmacro StopSetup 183 "$(Conflict)"
    ${EndIf}
  ${EndIf}
FunctionEnd

Function ${prefix}CheckFile
  Call ${prefix}GetAttributes
  ${If} $0 != -1
    IntOp $0 $0 & 0x411
    ${If} $0 != 0
      !insertmacro StopSetup 183 "$(Conflict)"
    ${EndIf}
    System::Call 'kernel32::CreateFileW(w R0, i 0x40000000, i 0, p 0, i 3, i 0, p 0) p.r0'
    ${If} $0 == -1
      !insertmacro StopSetup 32 "$(InUse)"
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
FunctionEnd
!macroend

!insertmacro SharedChecks ""
!insertmacro SharedChecks "un."

Function .onInit
  ${IfNot} ${IsNativeAMD64}
  ${OrIfNot} ${AtLeastWin11}
    !insertmacro StopSetup 1633 "RightKit · Windows 11 x64"
  ${EndIf}
  SetRegView 64
  SetShellVarContext current
  !insertmacro CheckManager
  !insertmacro MUI_LANGDLL_DISPLAY
  ReadRegStr $Registered HKCU "${ARP}" "InstallLocation"
  ${If} $Registered != ""
    StrCpy $INSTDIR $Registered
    Call CheckPath
    ${If} $Problem != ""
      !insertmacro StopSetup 183 "$(StaleInstall)"
    ${EndIf}
  ${EndIf}
  Call CheckRegistration
FunctionEnd

Function ShowDirectory
  ${If} $Registered != ""
    !insertmacro MUI_HEADER_TEXT "$(UpdateTitle)" "$(UpdateSubtitle)"
    ${NSD_SetText} $mui.DirectoryPage.Text "$(ReuseFolder)"
    SendMessage $mui.DirectoryPage.Directory ${EM_SETREADONLY} 1 0
    EnableWindow $mui.DirectoryPage.BrowseButton 0
  ${EndIf}
FunctionEnd

Function ValidateDestination
  Call CheckRegistration
  Call CheckPath
  ${If} $Problem != ""
    Return
  ${EndIf}
  ${If} $Registered == ""
    ${DirState} "$INSTDIR" $0
    ${If} $0 == -1
    ${AndIf} $ExistingParent == $INSTDIR
      StrCpy $Problem "$(InvalidFolder)"
      Return
    ${EndIf}
    ${If} $0 == 1
    ${OrIf} ${FileExists} "$SMPROGRAMS\RightKit.lnk"
      StrCpy $Problem "$(Conflict)"
      Return
    ${EndIf}
  ${EndIf}
  ; Check write permission at the nearest existing ancestor without leaving
  ; an empty directory behind when the user navigates back or cancels.
  ClearErrors
  GetTempFileName $0 "$ExistingParent"
  ${If} ${Errors}
    StrCpy $Problem "$(InvalidFolder)"
  ${Else}
    Delete "$0"
  ${EndIf}
FunctionEnd

Function LeaveDirectory
  Call ValidateDestination
  ${If} $Problem != ""
    MessageBox MB_ICONEXCLAMATION|MB_OK "$Problem"
    Abort
  ${EndIf}
FunctionEnd

Section "RightKit"
  !insertmacro CheckManager
  Call ValidateDestination
  ${If} $Problem != ""
    !insertmacro StopSetup 183 "$Problem"
  ${EndIf}
  ${If} $Registered != ""
    !insertmacro CheckPayload ""
  ${EndIf}
  ClearErrors
  SetOutPath "$INSTDIR"
  IfErrors failed
  File /r "${Payload}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\RightKit.lnk" "$INSTDIR\RightKit.exe"
  IfErrors failed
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
  IfErrors failed
  Goto done
failed:
  !insertmacro StopSetup 5 "$(InstallFailed)"
done:
SectionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext current
  !insertmacro MUI_UNGETLANGUAGE
  StrCpy $Registered $INSTDIR
  Call un.CheckPath
  ${If} $Problem != ""
    !insertmacro StopSetup 183 "$(StaleInstall)"
  ${EndIf}
  Call un.CheckRegistration
  !insertmacro CheckManager
FunctionEnd

Section "Uninstall"
  !insertmacro CheckManager
  Call un.CheckPath
  ${If} $Problem != ""
    !insertmacro StopSetup 183 "$(StaleInstall)"
  ${EndIf}
  Call un.CheckRegistration
  !insertmacro CheckPayload "un."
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
