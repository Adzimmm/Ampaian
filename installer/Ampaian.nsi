; Ampaian installer (NSIS 3). Build: makensis -DVERSION=3.0.0 installer/Ampaian.nsi
; Per-user install: no administrator rights needed.

Unicode true
ManifestDPIAware true
ManifestSupportedOS all
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 64

!ifndef VERSION
  !define VERSION "3.0.0"
!endif
!define APP        "Ampaian"
!define PUBLISHER  "Adzim"
!define EXE        "Ampaian.exe"
!define UNINST_EXE "Uninstall Ampaian.exe"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Ampaian"
!define APP_KEY    "Software\Ampaian"
!define RUN_KEY    "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${APP}"
Caption "${APP} ${VERSION} Setup"
UninstallCaption "Uninstall ${APP}"
OutFile "..\dist\Ampaian-Setup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\Ampaian"
InstallDirRegKey HKCU "${APP_KEY}" "InstallDir"
BrandingText "${APP} ${VERSION}  ·  Developed by Adzim"
ShowInstDetails nevershow
ShowUninstDetails nevershow

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "${APP}"
VIAddVersionKey /LANG=1033 "CompanyName" "${PUBLISHER}"
VIAddVersionKey /LANG=1033 "FileDescription" "${APP} Setup"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "© 2026 Adzim"

!include "MUI2.nsh"
!include "nsDialogs.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "WinMessages.nsh"

; ---------- Look ----------
!define MUI_ICON   "..\Assets\ampaian.ico"
!define MUI_UNICON "..\Assets\ampaian.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP   "wizard.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "wizard.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP   "header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "header.bmp"
!define MUI_ABORTWARNING
!define MUI_ABORTWARNING_TEXT "Stop installing Ampaian?"

Var SaveDir
Var SaveDirField
Var CbDesktop
Var CbLogin
Var WantDesktop
Var WantLogin
Var CbRemoveSettings
Var RemoveSettings

; ---------- Install pages ----------
!define MUI_WELCOMEPAGE_TITLE "Welcome to Ampaian"
!define MUI_WELCOMEPAGE_TEXT "Every screenshot, and every image you copy, hangs on a line at the top of your screen until you want it. Drag it anywhere, keep it, or toss it.$\r$\n$\r$\nThis installs Ampaian ${VERSION} for your account only. No administrator rights are needed.$\r$\n$\r$\nDeveloped by Adzim."
!insertmacro MUI_PAGE_WELCOME

!define MUI_PAGE_HEADER_TEXT "App location"
!define MUI_PAGE_HEADER_SUBTEXT "Choose the folder where the Ampaian app is installed."
!define MUI_DIRECTORYPAGE_TEXT_TOP "Ampaian will be installed in the folder below. To pick another one, click Browse. A folder named Ampaian is created inside the folder you choose."
!define MUI_DIRECTORYPAGE_TEXT_DESTINATION "App folder"
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE DirLeave
!insertmacro MUI_PAGE_DIRECTORY

Page custom SavePageCreate SavePageLeave
Page custom OptionsPageCreate OptionsPageLeave

!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Ampaian is installed"
!define MUI_FINISHPAGE_TEXT "Look for the Ampaian icon next to the clock.$\r$\n$\r$\nTake a screenshot with Win+Shift+S, or copy any image, and watch it hang on the line. Press Ctrl+Alt+P to show the line any time.$\r$\n$\r$\nDouble-click the tray icon to open Settings."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Start Ampaian now"
!insertmacro MUI_PAGE_FINISH

; ---------- Uninstall pages ----------
!define MUI_WELCOMEPAGE_TITLE "Uninstall Ampaian"
!define MUI_WELCOMEPAGE_TEXT "This removes Ampaian from your computer.$\r$\n$\r$\nYour saved images are not touched: they stay in your image folder."
!insertmacro MUI_UNPAGE_WELCOME
UninstPage custom un.CleanPageCreate un.CleanPageLeave
!insertmacro MUI_UNPAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Ampaian has been removed"
!define MUI_FINISHPAGE_TEXT "Thanks for using Ampaian.$\r$\n$\r$\nDeveloped by Adzim."
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "English"

; ---------- Helpers ----------
!macro StopAmpaian
  nsExec::Exec 'taskkill /IM "${EXE}" /F'
  Pop $0
  Sleep 600
!macroend

Function .onInit
  StrCpy $SaveDir "$PICTURES\Ampaian"
  ReadRegStr $0 HKCU "${APP_KEY}" "SaveFolder"
  ${If} $0 != ""
    StrCpy $SaveDir $0
  ${EndIf}
  StrCpy $WantDesktop 1
  StrCpy $WantLogin 1
FunctionEnd

; Always install into a folder of our own, so uninstalling never removes anything else.
Function DirLeave
  ${GetFileName} "$INSTDIR" $0
  ${If} $0 != "Ampaian"
    StrCpy $1 "$INSTDIR" "" -1
    ${If} $1 == "\"
      StrCpy $INSTDIR "$INSTDIRAmpaian"
    ${Else}
      StrCpy $INSTDIR "$INSTDIR\Ampaian"
    ${EndIf}
  ${EndIf}
  ; Can we write here without admin rights?
  ClearErrors
  CreateDirectory "$INSTDIR"
  FileOpen $2 "$INSTDIR\.ampaian-write-test" w
  ${If} ${Errors}
    MessageBox MB_ICONEXCLAMATION|MB_OK "Ampaian can't install in$\r$\n$INSTDIR$\r$\n$\r$\nThat folder needs administrator rights. Pick a folder in your user profile or on another drive (for example D:\Apps)."
    Abort
  ${EndIf}
  FileClose $2
  Delete "$INSTDIR\.ampaian-write-test"
FunctionEnd

; ---------- Image folder page ----------
Function SavePageCreate
  !insertmacro MUI_HEADER_TEXT "Image folder" "Choose where screenshots and copied images are saved."
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}

  ${NSD_CreateLabel} 0 0 100% 30u "Images you copy, and screenshots Ampaian moves for you, are saved in this folder. You can change it later in Ampaian Settings."
  Pop $0

  ${NSD_CreateGroupBox} 0 38u 100% 44u "Save images to"
  Pop $0
  ${NSD_CreateDirRequest} 10u 56u 214u 13u "$SaveDir"
  Pop $SaveDirField
  ${NSD_CreateBrowseButton} 230u 55u 64u 15u "Browse..."
  Pop $0
  ${NSD_OnClick} $0 OnBrowseSave

  ${NSD_CreateLabel} 0 92u 100% 30u "Tip: pick a folder that syncs (OneDrive, Google Drive) to keep your captures on all your devices."
  Pop $0
  SetCtlColors $0 0x6B6B78 transparent

  nsDialogs::Show
FunctionEnd

Function OnBrowseSave
  ${NSD_GetText} $SaveDirField $0
  nsDialogs::SelectFolderDialog "Choose where Ampaian saves images" "$0"
  Pop $0
  ${If} $0 != error
    ${NSD_SetText} $SaveDirField "$0"
  ${EndIf}
FunctionEnd

Function SavePageLeave
  ${NSD_GetText} $SaveDirField $SaveDir
  ${If} $SaveDir == ""
    MessageBox MB_ICONEXCLAMATION|MB_OK "Please choose a folder for your images."
    Abort
  ${EndIf}
  ClearErrors
  CreateDirectory "$SaveDir"
  ${If} ${Errors}
    MessageBox MB_ICONEXCLAMATION|MB_OK "Ampaian can't create$\r$\n$SaveDir$\r$\n$\r$\nPlease choose another folder."
    Abort
  ${EndIf}
FunctionEnd

; ---------- Options page ----------
Function OptionsPageCreate
  !insertmacro MUI_HEADER_TEXT "Options" "A couple of choices before installing."
  nsDialogs::Create 1018
  Pop $0

  ${NSD_CreateCheckbox} 0 6u 100% 14u "Create a desktop shortcut"
  Pop $CbDesktop
  ${If} $WantDesktop == 1
    ${NSD_Check} $CbDesktop
  ${EndIf}

  ${NSD_CreateCheckbox} 0 26u 100% 14u "Open Ampaian when I sign in to Windows (recommended)"
  Pop $CbLogin
  ${If} $WantLogin == 1
    ${NSD_Check} $CbLogin
  ${EndIf}

  ${NSD_CreateLabel} 0 56u 100% 40u "A Start menu shortcut is always created. You can uninstall Ampaian any time from Settings > Apps, or from the Uninstall button in Ampaian Settings."
  Pop $0
  SetCtlColors $0 0x6B6B78 transparent

  nsDialogs::Show
FunctionEnd

Function OptionsPageLeave
  ${NSD_GetState} $CbDesktop $WantDesktop
  ${NSD_GetState} $CbLogin $WantLogin
FunctionEnd

; ---------- Install ----------
Section "Ampaian" SecMain
  SectionIn RO
  !insertmacro StopAmpaian

  ; Clean an older copy (only our own folder, and only if it really is Ampaian).
  ${GetFileName} "$INSTDIR" $0
  ${If} $0 == "Ampaian"
  ${AndIf} ${FileExists} "$INSTDIR\${EXE}"
    RMDir /r "$INSTDIR"
  ${EndIf}

  SetOutPath "$INSTDIR"
  File /r "..\build\out\app\*.*"
  File "..\Assets\ampaian.ico"

  CreateDirectory "$SaveDir"
  WriteRegStr HKCU "${APP_KEY}" "SaveFolder" "$SaveDir"
  WriteRegStr HKCU "${APP_KEY}" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${APP_KEY}" "Version" "${VERSION}"

  WriteUninstaller "$INSTDIR\${UNINST_EXE}"

  CreateShortCut "$SMPROGRAMS\Ampaian.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\ampaian.ico" 0 SW_SHOWNORMAL "" "Screenshots and copied images, hung on a line"
  ; Right-click a file > Send to > Hang on Ampaian
  CreateShortCut "$SENDTO\Hang on Ampaian.lnk" "$INSTDIR\${EXE}" "--hang" "$INSTDIR\ampaian.ico" 0 SW_SHOWNORMAL "" "Hang this on the Ampaian line"
  ${If} $WantDesktop == ${BST_CHECKED}
    CreateShortCut "$DESKTOP\Ampaian.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\ampaian.ico" 0 SW_SHOWNORMAL "" "Screenshots and copied images, hung on a line"
  ${Else}
    Delete "$DESKTOP\Ampaian.lnk"
  ${EndIf}
  ${If} $WantLogin == ${BST_CHECKED}
    WriteRegStr HKCU "${RUN_KEY}" "Ampaian" '"$INSTDIR\${EXE}"'
  ${Else}
    DeleteRegValue HKCU "${RUN_KEY}" "Ampaian"
  ${EndIf}

  ; Settings > Apps entry
  WriteRegStr   HKCU "${UNINST_KEY}" "DisplayName" "Ampaian"
  WriteRegStr   HKCU "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr   HKCU "${UNINST_KEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr   HKCU "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\ampaian.ico"
  WriteRegStr   HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\${UNINST_EXE}"'
  WriteRegStr   HKCU "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\${UNINST_EXE}" /S'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST_KEY}" "EstimatedSize" "$0"
SectionEnd

; ---------- Uninstall ----------
Function un.onInit
  StrCpy $RemoveSettings 0
FunctionEnd

Function un.CleanPageCreate
  !insertmacro MUI_HEADER_TEXT "Your data" "Choose what to remove along with the app."
  nsDialogs::Create 1018
  Pop $0
  ReadRegStr $1 HKCU "${APP_KEY}" "SaveFolder"
  ${If} $1 == ""
    StrCpy $1 "$PICTURES\Ampaian"
  ${EndIf}
  ${NSD_CreateLabel} 0 0 100% 36u "Your images are kept in:$\r$\n$1"
  Pop $0
  ${NSD_CreateCheckbox} 0 46u 100% 14u "Also remove my Ampaian settings and what's on the line"
  Pop $CbRemoveSettings
  ${NSD_CreateLabel} 12u 62u 100% 24u "Leave this unticked if you plan to install Ampaian again."
  Pop $0
  SetCtlColors $0 0x6B6B78 transparent
  nsDialogs::Show
FunctionEnd

Function un.CleanPageLeave
  ${NSD_GetState} $CbRemoveSettings $RemoveSettings
FunctionEnd

Section "Uninstall"
  !insertmacro StopAmpaian

  Delete "$SMPROGRAMS\Ampaian.lnk"
  Delete "$DESKTOP\Ampaian.lnk"
  Delete "$SENDTO\Hang on Ampaian.lnk"
  DeleteRegValue HKCU "${RUN_KEY}" "Ampaian"
  DeleteRegKey HKCU "${UNINST_KEY}"

  ${If} $RemoveSettings == ${BST_CHECKED}
    RMDir /r "$APPDATA\Ampaian"
    DeleteRegKey HKCU "${APP_KEY}"
  ${Else}
    DeleteRegValue HKCU "${APP_KEY}" "InstallDir"
    DeleteRegValue HKCU "${APP_KEY}" "Version"
  ${EndIf}

  ; Remove the app folder: only ever our own "Ampaian" folder.
  ${GetFileName} "$INSTDIR" $0
  ${If} $0 == "Ampaian"
    RMDir /r /REBOOTOK "$INSTDIR"
  ${Else}
    Delete "$INSTDIR\${UNINST_EXE}"
    Delete "$INSTDIR\${EXE}"
    RMDir "$INSTDIR"
  ${EndIf}
SectionEnd
