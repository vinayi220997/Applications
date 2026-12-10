; Ledge installer (per-user, no admin rights needed)
; Build: makensis -DVERSION=1.0.0 -DSRCDIR=../publish -DOUTFILE=Ledge-Setup-1.0.0.exe ledge.nsi

Unicode true
SetCompressor /SOLID lzma

!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!ifndef SRCDIR
  !define SRCDIR "..\publish"
!endif
!ifndef OUTFILE
  !define OUTFILE "Ledge-Setup-${VERSION}.exe"
!endif

!define APPNAME "Ledge"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ledge"

Name "${APPNAME} ${VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Ledge"
InstallDirRegKey HKCU "Software\Ledge" "InstallDir"
RequestExecutionLevel user
BrandingText "Ledge ${VERSION}"

!ifndef NUMBER
  !define NUMBER "${VERSION}"
!endif
VIProductVersion "${NUMBER}.0"
VIAddVersionKey "ProductName" "Ledge"
VIAddVersionKey "FileDescription" "Ledge installer"
VIAddVersionKey "FileVersion" "${NUMBER}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Ledge contributors"

!include "MUI2.nsh"
!include "LogicLib.nsh"

!define MUI_ICON "..\src\Ledge.App\Assets\ledge.ico"
!define MUI_UNICON "..\src\Ledge.App\Assets\ledge.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\Ledge.exe"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--first-run"
!define MUI_FINISHPAGE_RUN_TEXT "Start Ledge now"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\README.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Show the read-me"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "license.txt"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function CloseLedge
  ; Close a running copy so its files can be replaced. 3.0: ask it to close properly first (it then releases the
  ; screen strips it reserved); force it only if it is still running after that.
  IfFileExists "$INSTDIR\Ledge.exe" 0 +3
    nsExec::Exec '"$INSTDIR\Ledge.exe" --exit'
    Pop $0
  nsExec::Exec 'taskkill /IM Ledge.exe /F'
  Pop $0
  Sleep 800
FunctionEnd

Function un.CloseLedge
  IfFileExists "$INSTDIR\Ledge.exe" 0 +3
    nsExec::Exec '"$INSTDIR\Ledge.exe" --exit'
    Pop $0
  nsExec::Exec 'taskkill /IM Ledge.exe /F'
  Pop $0
  Sleep 800
FunctionEnd

Section "Ledge (required)" SecMain
  SectionIn RO
  Call CloseLedge
  SetOutPath "$INSTDIR"
  File "${SRCDIR}\Ledge.exe"
  File "README.txt"
  File "license.txt"
!ifdef PKGDIR
  ; Extensions (tools) Ledge unpacks on start. The folder is replaced so a smaller install doesn't keep old packages.
  RMDir /r "$INSTDIR\extensions"
  SetOutPath "$INSTDIR\extensions"
  File "${PKGDIR}\*.ledgeext"
  SetOutPath "$INSTDIR"
!endif
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\Ledge"
  CreateShortcut "$SMPROGRAMS\Ledge\Ledge.lnk" "$INSTDIR\Ledge.exe"
  CreateShortcut "$SMPROGRAMS\Ledge\Uninstall Ledge.lnk" "$INSTDIR\Uninstall.exe"

  WriteRegStr HKCU "Software\Ledge" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "Ledge"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Ledge contributors"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\Ledge.exe"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" 165000
SectionEnd

Section "Desktop shortcut" SecDesktop
  CreateShortcut "$DESKTOP\Ledge.lnk" "$INSTDIR\Ledge.exe"
SectionEnd

Section "Start Ledge when I sign in" SecStartup
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Ledge" '"$INSTDIR\Ledge.exe" --startup'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "The Ledge app."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Put a Ledge shortcut on the desktop."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} "Open the bar automatically after you sign in. You can change this later in Ledge settings."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "un.Ledge" UnSecMain
  SectionIn RO
  Call un.CloseLedge
  Delete "$INSTDIR\Ledge.exe"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\license.txt"
  RMDir /r "$INSTDIR\extensions"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Ledge\Ledge.lnk"
  Delete "$SMPROGRAMS\Ledge\Uninstall Ledge.lnk"
  RMDir "$SMPROGRAMS\Ledge"
  Delete "$DESKTOP\Ledge.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Ledge"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\Ledge"
SectionEnd

Section /o "un.Also delete my Ledge data (clipboard history, settings)" UnSecData
  RMDir /r "$APPDATA\Ledge"
SectionEnd
