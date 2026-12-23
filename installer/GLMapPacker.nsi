; GL Map Packer installer. Build from the repository root: makensis installer/GLMapPacker.nsi
; Installs for the current user only, so it never asks for admin rights.
Unicode true
!include "MUI2.nsh"

!define NAME "GL Map Packer"
!define VERSION "2.0"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\GLMapPacker"

Name "${NAME}"
OutFile "../releases/GLMapPacker-${VERSION}-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\GL Map Packer"
InstallDirRegKey HKCU "${UNINST}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}"

VIProductVersion "2.0.0.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} Setup"
VIAddVersionKey "FileVersion" "2.0.0.0"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "${NAME}"

!define MUI_ICON "../Source/app.ico"
!define MUI_UNICON "../Source/app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\GLMapPacker.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ; .NET Framework 4.8 reports release 528040 or higher.
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_OKCANCEL|MB_ICONEXCLAMATION "${NAME} needs .NET Framework 4.8, which was not found on this PC.$\n$\nPress OK to install anyway, then get it from Microsoft (search for .NET Framework 4.8)." /SD IDOK IDOK +2
    Abort
  ${EndIf}
FunctionEnd

Section "${NAME} (required)" SecApp
  SectionIn RO
  SetOutPath "$INSTDIR"
  File "../GLMapPacker.exe"
  File "../Injector.py"
  File "../Injector_Blender.py"
  File "README.txt"
  SetOutPath "$INSTDIR\mcp"
  File "../tools/mcp/glmap-mcp.js"
  File "../tools/mcp/README.md"
  SetOutPath "$INSTDIR"

  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\GLMapPacker.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${UNINST}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNINST}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST}" "DisplayIcon" "$INSTDIR\GLMapPacker.exe"
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINST}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
  SectionGetSize ${SecApp} $0
  WriteRegDWORD HKCU "${UNINST}" "EstimatedSize" $0
SectionEnd

Section "Desktop shortcut" SecDesktop
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$INSTDIR\GLMapPacker.exe"
SectionEnd

; Removes only what was installed. Settings in %APPDATA%\GLMapPacker are kept.
Section "Uninstall"
  Delete "$INSTDIR\GLMapPacker.exe"
  Delete "$INSTDIR\Injector.py"
  Delete "$INSTDIR\Injector_Blender.py"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\mcp\glmap-mcp.js"
  Delete "$INSTDIR\mcp\README.md"
  RMDir "$INSTDIR\mcp"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${UNINST}"
SectionEnd
