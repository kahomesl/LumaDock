Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "Win\COM.nsh"
!include "FileFunc.nsh"
!include "WordFunc.nsh"

!ifndef INPUT
!define INPUT "bin"
!endif
!getdllversion "${INPUT}\LumaDock.exe" VER_
!define Version "${VER_1}.${VER_2}.${VER_3}.${VER_4}"
!define RegKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\LumaDock"
Name "LumaDock"
OutFile "LumaDock-Setup-Win11-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\LumaDock"
Icon "src\LumaDock.ico"
UninstallIcon "src\LumaDock.ico"
VIProductVersion "${Version}"
VIAddVersionKey "ProductName" "LumaDock"
VIAddVersionKey "ProductVersion" "${Version}"
VIAddVersionKey "FileDescription" "LumaDock Setup"
VIAddVersionKey "FileVersion" "${Version}"
VIAddVersionKey "LegalCopyright" "LumaDock"

!define MUI_ICON "src\LumaDock.ico"
!define MUI_UNICON "src\LumaDock.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\LumaDock.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "TradChinese"

LangString InUse ${LANG_ENGLISH} "Quit LumaDock from the top-left menu, then select Retry."
LangString InUse ${LANG_SIMPCHINESE} "请从顶栏左上角菜单退出 LumaDock，然后点击重试。"
LangString InUse ${LANG_TRADCHINESE} "請從頂端選單列左上角結束 LumaDock，然後按重試。"
LangString Newer ${LANG_ENGLISH} "A newer version is already installed."
LangString Newer ${LANG_SIMPCHINESE} "已安装更高版本。"
LangString Newer ${LANG_TRADCHINESE} "已安裝較新版本。"

!macro RequireClosed
  check:
    IfFileExists "$INSTDIR\LumaDock.exe" 0 free
    ClearErrors
    FileOpen $0 "$INSTDIR\LumaDock.exe" a
    IfErrors busy
    FileClose $0
    Goto free
  busy:
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(InUse)" /SD IDCANCEL IDRETRY check
    SetErrorLevel 2
    Abort
  free:
!macroend

Function .onInit
  SetRegView 64
  SetShellVarContext current
  ${If} ${FileExists} "$INSTDIR\LumaDock.exe"
    ${GetFileVersion} "$INSTDIR\LumaDock.exe" $0
    ${VersionCompare} "$0" "${Version}" $1
    ${If} $1 == 1
      MessageBox MB_OK|MB_ICONINFORMATION "$(Newer)" /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "LumaDock"
  !insertmacro RequireClosed
  SetOutPath "$INSTDIR"
  File "${INPUT}\LumaDock.exe"
  File "${INPUT}\LumaDock.Recovery.exe"
  File "使用说明.txt"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\LumaDock.lnk" "$INSTDIR\LumaDock.exe"
  WriteRegStr HKCU "${RegKey}" "DisplayName" "LumaDock"
  WriteRegStr HKCU "${RegKey}" "DisplayIcon" "$INSTDIR\LumaDock.exe"
  WriteRegStr HKCU "${RegKey}" "DisplayVersion" "${Version}"
  WriteRegStr HKCU "${RegKey}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${RegKey}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${RegKey}" "NoModify" 1
  WriteRegDWORD HKCU "${RegKey}" "NoRepair" 1
SectionEnd

; Leave shortcuts from portable copies alone.
Function un.RemoveLink
  Pop $4
  IfFileExists "$4" 0 done
  !insertmacro ComHlpr_CreateInProcInstance ${CLSID_ShellLink} ${IID_IShellLink} r0 ""
  ${If} $0 P<> 0
    ${IUnknown::QueryInterface} $0 '("${IID_IPersistFile}",.r1)'
    ${If} $1 P<> 0
      ${IPersistFile::Load} $1 '("$4",0).r2'
      ${If} $2 = 0
        ${IShellLink::GetPath} $0 '(.r3,${NSIS_MAX_STRLEN},0,4).r2'
        ${If} $2 = 0
        ${AndIf} $3 == "$INSTDIR\LumaDock.exe"
          Delete "$4"
        ${EndIf}
      ${EndIf}
      ${IUnknown::Release} $1 ""
    ${EndIf}
    ${IUnknown::Release} $0 ""
  ${EndIf}
  done:
FunctionEnd

Section "Uninstall"
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $0 HKCU "${RegKey}" "InstallLocation"
  StrCmp "$0" "$INSTDIR" +2
  Abort
  !insertmacro RequireClosed
  Push "$SMPROGRAMS\LumaDock.lnk"
  Call un.RemoveLink
  Push "$SMSTARTUP\LumaDock.lnk"
  Call un.RemoveLink
  Delete "$INSTDIR\LumaDock.exe"
  Delete "$INSTDIR\LumaDock.Recovery.exe"
  Delete "$INSTDIR\使用说明.txt"
  Delete "$INSTDIR\Uninstall.exe"
  DeleteRegKey HKCU "${RegKey}"
  RMDir "$INSTDIR"
SectionEnd
