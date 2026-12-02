Unicode True
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!ifndef ARCH
  !error "Specify ARCH=x64 or ARCH=arm64"
!endif
!ifndef APP_EXE
  !error "Specify APP_EXE as the path to the single-file OpenNotch.exe"
!endif
!ifndef OUTPUT_EXE
  !error "Specify OUTPUT_EXE as the path for the installer"
!endif
!ifndef PRODUCT_VERSION
  !define PRODUCT_VERSION "0.1.0"
!endif
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenNotch"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "OpenNotch ${PRODUCT_VERSION} (${ARCH})"
Caption "OpenNotch Setup"
OutFile "${OUTPUT_EXE}"
InstallDir "$LOCALAPPDATA\Programs\OpenNotch"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompress off ; The application bundle is already compressed.
VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey "ProductName" "OpenNotch"
VIAddVersionKey "FileDescription" "OpenNotch Setup for Windows ${ARCH}"
VIAddVersionKey "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "ProductVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "LegalCopyright" "OpenNotch contributors"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\OpenNotch.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Launch OpenNotch"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  SetShellVarContext current
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "OpenNotch requires Windows 10 version 2004 or newer." /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}
  !if "${ARCH}" == "arm64"
    ${IfNot} ${IsNativeARM64}
      MessageBox MB_OK|MB_ICONSTOP "Use the OpenNotch x64 installer on this computer." /SD IDOK
      SetErrorLevel 1
      Quit
    ${EndIf}
  !else if "${ARCH}" == "x64"
    ${IfNot} ${IsNativeAMD64}
    ${AndIfNot} ${IsNativeARM64}
      MessageBox MB_OK|MB_ICONSTOP "OpenNotch needs 64-bit Windows." /SD IDOK
      SetErrorLevel 1
      Quit
    ${EndIf}
  !else
    !error "Unsupported ARCH"
  !endif
FunctionEnd

Section "OpenNotch"
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File /oname=OpenNotch.exe "${APP_EXE}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\OpenNotch.lnk" "$INSTDIR\OpenNotch.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "OpenNotch"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "OpenNotch contributors"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\OpenNotch.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "https://github.com/xinjiav2/OpenNotch"
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ClearErrors
  Delete "$INSTDIR\OpenNotch.exe"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONSTOP "Exit OpenNotch from the system tray before uninstalling." /SD IDOK
    Abort
  ReadRegStr $0 HKCU "${RUN_KEY}" "OpenNotch"
  StrCmp $0 '"$INSTDIR\OpenNotch.exe"' 0 +2
    DeleteRegValue HKCU "${RUN_KEY}" "OpenNotch"
  ReadRegStr $0 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $0 "$INSTDIR" 0 +3
    Delete "$SMPROGRAMS\OpenNotch.lnk"
    DeleteRegKey HKCU "${UNINSTALL_KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  ; User preferences and reminders are intentionally kept in LocalAppData.
SectionEnd