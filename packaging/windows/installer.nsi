; ProcessKeeper 程式守護管家 — Windows 安裝程式（NSIS）
; 編譯：makensis -INPUTCHARSET UTF8 [-DLITE] -DVERSION=1.1.0 -DSRC_EXE=ProcessKeeper.exe -DOUT_FILE=xxx.exe installer.nsi
; 安裝到使用者自己的資料夾（不需要系統管理員權限），資料存在 %APPDATA%\ProcessKeeper。

Unicode true
SetCompressor /SOLID lzma
RequestExecutionLevel user

!ifndef VERSION
  !define VERSION "1.1.0"
!endif
!ifndef SRC_EXE
  !define SRC_EXE "ProcessKeeper.exe"
!endif
!ifndef OUT_FILE
  !define OUT_FILE "ProcessKeeper_Setup_${VERSION}.exe"
!endif

!define APP      "ProcessKeeper"
!define APPNAME  "ProcessKeeper 程式守護管家"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ProcessKeeper"

Name "${APPNAME}"
OutFile "${OUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\ProcessKeeper"
InstallDirRegKey HKCU "Software\ProcessKeeper" "InstallDir"
BrandingText "${APPNAME} ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1028 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=1028 "FileDescription" "${APPNAME} 安裝程式"
VIAddVersionKey /LANG=1028 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1028 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1028 "CompanyName" "ProcessKeeper"
VIAddVersionKey /LANG=1028 "LegalCopyright" "ProcessKeeper"

!include "MUI2.nsh"
!include "LogicLib.nsh"

!define MUI_ICON "..\..\src\ProcessKeeper.App\app.ico"
!define MUI_UNICON "..\..\src\ProcessKeeper.App\app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TEXT "這會把 ${APPNAME} ${VERSION} 安裝到你的電腦。$\r$\n$\r$\n它可以幫你一鍵啟動、監控、自動重啟你的程式與腳本，也能用瀏覽器（網頁管理介面，預設 http://127.0.0.1:5763）管理。$\r$\n$\r$\n安裝不需要系統管理員權限。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\ProcessKeeper.exe"
!define MUI_FINISHPAGE_RUN_TEXT "立即開啟 ProcessKeeper"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "TradChinese"

!ifdef LITE
; 精簡版需要先安裝 .NET 8 桌面執行環境 + ASP.NET Core 執行環境（網頁介面用）
Function CheckFramework
  StrCpy $1 ""
  FindFirst $0 $2 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\8.*"
  FindClose $0
  ${If} $2 == ""
    StrCpy $1 "$1$\r$\n  • .NET 8 桌面執行環境（.NET Desktop Runtime 8）"
  ${EndIf}
  FindFirst $0 $2 "$PROGRAMFILES64\dotnet\shared\Microsoft.AspNetCore.App\8.*"
  FindClose $0
  ${If} $2 == ""
    StrCpy $1 "$1$\r$\n  • ASP.NET Core 8 執行環境（ASP.NET Core Runtime 8）"
  ${EndIf}
  ${If} $1 != ""
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "ProcessKeeper 需要先安裝微軟的免費元件：$1$\r$\n$\r$\n要開啟微軟的下載頁面嗎？（請下載「Windows x64」版本，安裝完成後再執行一次這個安裝程式）" IDNO +2
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/8.0"
    Abort
  ${EndIf}
FunctionEnd
!endif

Function .onInit
!ifdef LITE
  Call CheckFramework
!endif
FunctionEnd

Section "ProcessKeeper（必要）" SecMain
  SectionIn RO
  ; 舊版正在執行就先請它結束（程式會依設定保留或停止被管理的程式）
  IfFileExists "$INSTDIR\ProcessKeeper.exe" 0 +3
    ExecWait '"$INSTDIR\ProcessKeeper.exe" --quit'
    Sleep 500

  SetOutPath "$INSTDIR"
  File "/oname=ProcessKeeper.exe" "${SRC_EXE}"
  FileOpen $0 "$INSTDIR\installed.marker" w
  FileWrite $0 "ProcessKeeper installed edition. Data: %APPDATA%\ProcessKeeper"
  FileClose $0

  CreateDirectory "$SMPROGRAMS\ProcessKeeper"
  CreateShortcut "$SMPROGRAMS\ProcessKeeper\ProcessKeeper 程式守護管家.lnk" "$INSTDIR\ProcessKeeper.exe"
  CreateShortcut "$SMPROGRAMS\ProcessKeeper\解除安裝 ProcessKeeper.lnk" "$INSTDIR\uninstall.exe"

  WriteUninstaller "$INSTDIR\uninstall.exe"
  WriteRegStr HKCU "Software\ProcessKeeper" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "ProcessKeeper"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\ProcessKeeper.exe"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
SectionEnd

Section "桌面捷徑" SecDesktop
  CreateShortcut "$DESKTOP\ProcessKeeper 程式守護管家.lnk" "$INSTDIR\ProcessKeeper.exe"
SectionEnd

Section /o "Windows 登入時自動啟動" SecBoot
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ProcessKeeper" '"$INSTDIR\ProcessKeeper.exe" --autostart'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "主程式。"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "在桌面建立捷徑。"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecBoot} "登入 Windows 時自動開啟管理器（縮小在右下角）。之後也可以在程式的「設定」中修改。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  ExecWait '"$INSTDIR\ProcessKeeper.exe" --quit'
  ExecWait '"$INSTDIR\ProcessKeeper.exe" --cleanup-startup'
  Sleep 500
  Delete "$INSTDIR\ProcessKeeper.exe"
  Delete "$INSTDIR\installed.marker"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$DESKTOP\ProcessKeeper 程式守護管家.lnk"
  RMDir /r "$SMPROGRAMS\ProcessKeeper"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ProcessKeeper"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\ProcessKeeper"
  IfFileExists "$APPDATA\ProcessKeeper\*.*" 0 done
    IfSilent done
    MessageBox MB_YESNO|MB_ICONQUESTION "要一併刪除設定與記錄嗎？$\r$\n（$APPDATA\ProcessKeeper）$\r$\n$\r$\n選「否」會保留，之後重新安裝可以繼續使用。" IDNO done
      RMDir /r "$APPDATA\ProcessKeeper"
  done:
SectionEnd
