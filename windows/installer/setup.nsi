Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
; makensis -DNOAI builds the edition without AI, and -DNOTCHONLY only the notch, without face unlock. All go to the same
; place, so one takes over from the other.
!ifdef NOTCHONLY
  !define OUT "..\out-notch"
  !define FILE "FaceNotchSetup-NotchOnly.exe"
  !define TITLE "FaceNotch (notch only)"
  !define MAIN "$INSTDIR\Notch\FaceUnlockNotch.exe"
!else ifdef NOAI
  !define OUT "..\out-noai"
  !define FILE "FaceUnlockSetup-NoAI.exe"
  !define TITLE "FaceNotch (no AI)"
  !define MAIN "$INSTDIR\FaceUnlock.exe"
!else
  !define OUT "..\out"
  !define FILE "FaceUnlockSetup.exe"
  !define TITLE "FaceNotch"
  !define MAIN "$INSTDIR\FaceUnlock.exe"
!endif
Name "FaceNotch"
OutFile "${OUT}\${FILE}"
InstallDir "$PROGRAMFILES64\FaceUnlock"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 64
!define MUI_ICON "..\app\app.ico"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\FaceUnlock"
; Windows has already asked for permission, so there is nothing to click here: one short black window with a
; bar, and then the app opens and does the welcoming.
BrandingText " "
Caption "FaceNotch"
ShowInstDetails nevershow
XPStyle off
InstProgressFlags smooth colored
InstallColors FFFFFF 2C2C2E
AutoCloseWindow true
!define MUI_BGCOLOR 000000
!define MUI_TEXTCOLOR FFFFFF
!define MUI_PAGE_HEADER_TEXT "Installing FaceNotch"
!define MUI_PAGE_HEADER_SUBTEXT "It opens by itself in a moment."
!define MUI_PAGE_CUSTOMFUNCTION_SHOW Dark
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
VIProductVersion "1.10.2.0"
VIAddVersionKey "ProductName" "${TITLE}"
VIAddVersionKey "FileDescription" "${TITLE} setup"
VIAddVersionKey "FileVersion" "1.10.2"
VIAddVersionKey "LegalCopyright" ""

Function .onInit
  ${IfNot} ${IsNativeAMD64}
    MessageBox MB_ICONSTOP "FaceNotch needs 64-bit Windows on an Intel or AMD processor." /SD IDOK
    Abort
  ${EndIf}
!ifdef NOTCHONLY
  ${If} ${FileExists} "$INSTDIR\FaceUnlock.exe"
    MessageBox MB_OKCANCEL|MB_ICONINFORMATION "This is only the notch, without face unlock.$\r$\n$\r$\nInstalling it takes face unlock off this PC and deletes the saved faces and the saved Windows password. You then sign in with your PIN or password, as before.$\r$\n$\r$\nThe notch keeps its settings." /SD IDOK IDOK go
    Abort
    go:
  ${EndIf}
!endif
FunctionEnd

Function Dark
  SetCtlColors $HWNDPARENT FFFFFF 000000
  FindWindow $0 "#32770" "" $HWNDPARENT
  SetCtlColors $0 FFFFFF 000000
  GetDlgItem $1 $0 1004 ; a white bar on dark grey
  System::Call 'uxtheme::SetWindowTheme(p $1, w " ", w " ")'
  SendMessage $1 0x409 0 0xFFFFFF
  SendMessage $1 0x2001 0 0x2E2C2C
  GetDlgItem $1 $0 1006 ; the names of the files
  ShowWindow $1 0
  ; The lines and the buttons have no use here.
  GetDlgItem $3 $HWNDPARENT 1028
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 1256
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 1035
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 1036
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 1
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 2
  ShowWindow $3 0
  GetDlgItem $3 $HWNDPARENT 3
  ShowWindow $3 0
FunctionEnd

Function .onInstSuccess
  ${IfNot} ${Silent}
    !ifdef NOTCHONLY
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\Notch\FaceUnlockNotch.exe"'
    !else
      ; The app starts the notch when it is closed or locks the PC, so that they don't introduce themselves at once.
      Exec '"$INSTDIR\FaceUnlock.exe" --installed'
    !endif
  ${EndIf}
FunctionEnd

; Takes face unlock off the lock screen, and with it everything it kept. Also done without the program, in case that is broken.
!macro NoFace
  ${If} ${FileExists} "$INSTDIR\FaceUnlock.exe"
    ExecWait '"$INSTDIR\FaceUnlock.exe" --uninstall' $0
  ${EndIf}
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}"
  DeleteRegKey HKLM "Software\Classes\CLSID\{7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}"
  DeleteRegKey HKLM "Software\FaceUnlock"
!macroend

; One file in two folders. Where Windows can't link them, it is copied.
!macro Share NAME
  System::Call 'kernel32::CreateHardLinkW(w "$INSTDIR\Notch\${NAME}", w "$INSTDIR\${NAME}", p 0) i .r0'
  ${If} $0 = 0
    CopyFiles /SILENT "$INSTDIR\${NAME}" "$INSTDIR\Notch\${NAME}"
  ${EndIf}
!macroend

Section
  SetRegView 64
  ; Close a running copy and clear the old version's program files. The data folder stays.
  nsExec::Exec 'taskkill /F /IM FaceUnlock.exe'
  ; It is asked first, so that it can finish a recording and put Windows' own sounds back.
  nsExec::Exec 'taskkill /IM FaceUnlockNotch.exe'
  Sleep 1500
  nsExec::Exec 'taskkill /F /IM FaceUnlockNotch.exe'
  Sleep 300
!ifdef NOTCHONLY
  !insertmacro NoFace
  ; Everything goes, not just the add-on. The lock screen may still hold on to that, and then it goes at the next restart.
  RMDir /r "$INSTDIR"
  Delete /REBOOTOK "$INSTDIR\FaceUnlockProvider.dll"
!endif
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\*.json"
  Delete "$INSTDIR\FaceUnlockNotch.exe" ; version 0.7 kept the notch in here
  RMDir /r "$INSTDIR\Notch"
  SetOutPath "$INSTDIR"
  File /r "${OUT}\app\*"
!ifndef NOTCHONLY
  !include "${OUT}\shared.nsh"
  ExecWait '"$INSTDIR\FaceUnlock.exe" --prepare' $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "Could not create the protected data folder. Setup will stop." /SD IDOK
    ${If} ${Silent}
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\Notch\FaceUnlockNotch.exe"' ; an update leaves nobody without it
    ${EndIf}
    Abort
  ${EndIf}
!endif
  ; The notch opens at every sign-in, and now. Through Explorer, so that it doesn't run as administrator.
  ExecWait '"$INSTDIR\Notch\FaceUnlockNotch.exe" --install' $0
  ${If} $0 != 0
    MessageBox MB_ICONEXCLAMATION "The notch could not be set to start with Windows. You can still open it from the Start menu." /SD IDOK
  ${EndIf}
  ; Its name until 1.8.1.
  Delete "$SMPROGRAMS\Face Unlock Notch.lnk"
  Delete "$SMPROGRAMS\Face Unlock.lnk"
!ifdef NOTCHONLY
  Delete "$SMPROGRAMS\FaceNotch - Open the notch.lnk"
  CreateShortcut "$SMPROGRAMS\FaceNotch.lnk" "${MAIN}" "--show"
!else
  CreateShortcut "$SMPROGRAMS\FaceNotch - Open the notch.lnk" "$INSTDIR\Notch\FaceUnlockNotch.exe" "--show"
  CreateShortcut "$SMPROGRAMS\FaceNotch.lnk" "${MAIN}"
!endif
  ${If} ${Silent}
    Exec '"$WINDIR\explorer.exe" "$INSTDIR\Notch\FaceUnlockNotch.exe"'
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  ; Makes Windows show the current icon instead of the one it remembers from an older version.
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  WriteRegStr HKLM "${UNINST}" "DisplayName" "${TITLE}"
  WriteRegStr HKLM "${UNINST}" "DisplayVersion" "1.10.2"
  WriteRegStr HKLM "${UNINST}" "DisplayIcon" "${MAIN}"
  WriteRegStr HKLM "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd

Section "Uninstall"
  SetRegView 64
  nsExec::Exec 'taskkill /F /IM FaceUnlock.exe'
  ; It is asked first, so that it can finish a recording and put Windows' own sounds back.
  nsExec::Exec 'taskkill /IM FaceUnlockNotch.exe'
  Sleep 1500
  nsExec::Exec 'taskkill /F /IM FaceUnlockNotch.exe'
  ExecWait '"$INSTDIR\Notch\FaceUnlockNotch.exe" --uninstall' $0
  !insertmacro NoFace
  DeleteRegKey HKLM "${UNINST}"
  Delete "$SMPROGRAMS\FaceNotch.lnk"
  Delete "$SMPROGRAMS\FaceNotch - Open the notch.lnk"
  ; The notch's settings and pinned copies.
  Delete "$APPDATA\FaceUnlock\notch.json"
  Delete "$APPDATA\FaceUnlock\pinned.dat"
  Delete "$APPDATA\FaceUnlock\note.txt"
  RMDir "$APPDATA\FaceUnlock"
  RMDir /r /REBOOTOK "$INSTDIR"
SectionEnd
