; GL Map Packer installer. Build from the repository root: makensis installer/GLMapPacker.nsi
; Installs for the current user only, so it never asks for admin rights.
Unicode true
!include "MUI2.nsh"
!include "WinMessages.nsh"

!define NAME "GL Map Packer"
!define VERSION "2.0.5"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\GLMapPacker"

Name "${NAME}"
OutFile "../releases/GLMapPacker-${VERSION}-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\GL Map Packer"
InstallDirRegKey HKCU "${UNINST}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true
BrandingText "${NAME} ${VERSION}"

VIProductVersion "2.0.5.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} Setup"
VIAddVersionKey "FileVersion" "2.0.5.0"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "${NAME}"

!define MUI_ICON "../Source/app.ico"
!define MUI_UNICON "../Source/app.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_WELCOMEFINISHPAGE_BITMAP "art/side.bmp"
; The image control is widened to the full header by the Banner macro below.
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_BITMAP "art/banner_100.bmp"
!define MUI_CUSTOMFUNCTION_GUIINIT ShowBanner
!define MUI_CUSTOMFUNCTION_UNGUIINIT un.ShowBanner
!define MUI_FINISHPAGE_RUN "$INSTDIR\GLMapPacker.exe"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Stretches the header image over the whole top bar, using the artwork closest to the screen's scaling,
; and hides the page title that would sit on top of it.
!macro Banner un
Function ${un}ShowBanner
  InitPluginsDir
  GetDlgItem $0 $HWNDPARENT 1034
  System::Call "*(i,i,i,i)p.r1"
  System::Call "user32::GetClientRect(p$0,p$1)"
  System::Call "*$1(i,i,i.r2,i.r3)"
  System::Free $1
  ${If} $3 <= 64
    File "/oname=$PLUGINSDIR\banner.bmp" "art/banner_100.bmp"
  ${ElseIf} $3 <= 92
    File "/oname=$PLUGINSDIR\banner.bmp" "art/banner_150.bmp"
  ${Else}
    File "/oname=$PLUGINSDIR\banner.bmp" "art/banner_200.bmp"
  ${EndIf}
  GetDlgItem $0 $HWNDPARENT 1046
  System::Call "user32::SetWindowPos(p$0,p0,i0,i0,ir2,ir3,i0x14)"
  System::Call "user32::LoadImage(p0,t'$PLUGINSDIR\banner.bmp',i0,ir2,ir3,i0x10)p.r1"
  SendMessage $0 ${STM_SETIMAGE} 0 $1
  GetDlgItem $0 $HWNDPARENT 1037
  System::Call "user32::SetWindowPos(p$0,p0,i0,i0,i0,i0,i0x14)"
  GetDlgItem $0 $HWNDPARENT 1038
  System::Call "user32::SetWindowPos(p$0,p0,i0,i0,i0,i0,i0x14)"
FunctionEnd
!macroend
!insertmacro Banner ""
!insertmacro Banner "un."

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
  SetOutPath "$INSTDIR\studio-example"
  File "../tools/studio-example/glmap-studio.json"
  File "../tools/studio-example/import_material.py"
  File "../docs/STUDIO.md"
  SetOutPath "$INSTDIR\studio-example\stacks"
  File "../tools/studio-example/stacks/Export game mask.glbatch"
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
  Delete "$INSTDIR\studio-example\glmap-studio.json"
  Delete "$INSTDIR\studio-example\import_material.py"
  Delete "$INSTDIR\studio-example\STUDIO.md"
  Delete "$INSTDIR\studio-example\stacks\Export game mask.glbatch"
  RMDir "$INSTDIR\studio-example\stacks"
  RMDir "$INSTDIR\studio-example"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${UNINST}"
SectionEnd
