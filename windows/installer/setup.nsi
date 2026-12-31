Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "nsDialogs.nsh"
!include "FileFunc.nsh"
Var Stuck
!define VERSION "4.3.5"
; Where a setup that was fetched is kept until it's installed. Only administrators can write there.
!define FETCHED "$PROGRAMFILES64\FaceNotch Setup"
; Remembers the setup file the person downloaded, so that uninstalling can take it too.
!define SETUPKEY "Software\FaceNotchSetup"
; makensis -DNOAI builds the edition without AI, -DNOTCHONLY only the notch, without face unlock, both of them that one without AI, and
; -DFACEONLY only face unlock, without the notch. All go to the same place, so one takes over from the other.
!ifdef NOTCHONLY
  !ifdef NOAI
    !define OUT "..\out-notch-noai"
    !define FILE "FaceNotchSetup-NotchOnly-NoAI.exe"
    !define TITLE "FaceNotch (Only notch, no AI features)"
  !else
    !define OUT "..\out-notch"
    !define FILE "FaceNotchSetup-NotchOnly.exe"
    !define TITLE "FaceNotch (Only notch)"
  !endif
  !define MAIN "$INSTDIR\Notch\FaceUnlockNotch.exe"
!else ifdef FACEONLY
  !define OUT "..\out-face"
  !define FILE "FaceNotchSetup-FaceOnly.exe"
  !define TITLE "FaceNotch (Only face unlock)"
  !define MAIN "$INSTDIR\FaceUnlock.exe"
!else ifdef NOAI
  !define OUT "..\out-noai"
  !define FILE "FaceUnlockSetup-NoAI.exe"
  !define TITLE "FaceNotch (Full, no AI features)"
  !define MAIN "$INSTDIR\FaceUnlock.exe"
!else
  !define OUT "..\out"
  !define FILE "FaceUnlockSetup.exe"
  !define TITLE "FaceNotch"
  !define MAIN "$INSTDIR\FaceUnlock.exe"
  !define CHOOSER
!endif
Name "FaceNotch"
OutFile "${OUT}\${FILE}"
InstallDir "$PROGRAMFILES64\FaceUnlock"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 64
!define MUI_ICON "..\app\app.ico"
!define MUI_UNICON "..\app\app.ico"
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
VIProductVersion "${VERSION}.0.0"
VIAddVersionKey "ProductName" "${TITLE}"
VIAddVersionKey "FileDescription" "${TITLE} setup"
VIAddVersionKey "FileVersion" "${VERSION}"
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
!ifdef FACEONLY
  ${If} ${FileExists} "$INSTDIR\Notch\FaceUnlockNotch.exe"
    MessageBox MB_OKCANCEL|MB_ICONINFORMATION "This is only face unlock, without the notch.$\r$\n$\r$\nInstalling it takes the notch off this PC. Your saved faces stay, and the notch's settings are kept in case you want it back." /SD IDOK IDOK go
    Abort
    go:
  ${EndIf}
!endif
!ifdef CHOOSER
  Call Choose
!endif
FunctionEnd

!ifdef CHOOSER
  !include "chooser.nsh"
!endif

; The setup's own look: the black panel in place of the small window. It goes when this setup ends.
Function Panel
  ${IfNot} ${Silent}
    InitPluginsDir
    File "/oname=$PLUGINSDIR\FaceNotchSetupUI.exe" "${UI}"
    Exec '"$PLUGINSDIR\FaceNotchSetupUI.exe" /progress'
  ${EndIf}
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
  ; Setup's own panel stands in for this window. Hiding it doesn't last, so it goes off the screen.
  System::Call 'user32::SetWindowPos(p $HWNDPARENT, p 0, i -32000, i -32000, i 0, i 0, i 0x15)'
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
  nsExec::Exec 'schtasks /delete /tn "FaceUnlock reset after sign-in" /f'
  ReadRegDWORD $0 HKLM "Software\FaceUnlock" "SkipClock"
  ${If} $0 = 1 ; the clock screen was skipped by our doing
    DeleteRegValue HKLM "SOFTWARE\Policies\Microsoft\Windows\Personalization" "NoLockScreen"
  ${EndIf}
  DeleteRegKey HKLM "Software\FaceUnlock"
  DeleteRegKey HKLM "Software\FaceNotch" ; what the notch's settings were told about face unlock
  !ifdef FACEONLY
  DeleteRegValue HKCU "Software\FaceUnlock" "Offered"
  DeleteRegValue HKCU "Software\FaceUnlock" "Looked"
  DeleteRegValue HKCU "Software\FaceUnlock" "PermissionsSeen"
  !endif
!macroend

; Without the notch, nothing else would look for new versions.
!define NEWS "FaceNotch updates"
!macro NoNews
  nsExec::Exec 'schtasks /delete /tn "${NEWS}" /f'
!macroend
!macro NoPower
  nsExec::Exec 'schtasks /delete /tn "FaceNotch power 1" /f'
  nsExec::Exec 'schtasks /delete /tn "FaceNotch power 2" /f'
  nsExec::Exec 'schtasks /delete /tn "FaceNotch power 3" /f'
!macroend
!macro PowerTask MODE
  FileOpen $1 "$INSTDIR\power-task.xml" w
  FileWriteWord $1 0xFEFF
  !insertmacro Line '<?xml version="1.0" encoding="UTF-16"?>'
  !insertmacro Line '<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">'
  !insertmacro Line '<RegistrationInfo><SecurityDescriptor>D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;IU)</SecurityDescriptor></RegistrationInfo>'
  !insertmacro Line '<Principals><Principal id="A"><UserId>S-1-5-18</UserId></Principal></Principals>'
  !insertmacro Line '<Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><ExecutionTimeLimit>PT1M</ExecutionTimeLimit></Settings>'
  !insertmacro Line `<Actions Context="A"><Exec><Command>"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe"</Command><Arguments>-NoProfile -NonInteractive -Command "try { $$z = Get-CimInstance -Namespace root/WMI -ClassName LENOVO_GAMEZONE_DATA -EA Stop; if ((Invoke-CimMethod -InputObject $$z -MethodName IsSupportSmartFan -EA Stop).Data -eq 0) { exit 2 }; $$was = (Invoke-CimMethod -InputObject $$z -MethodName GetSmartFanMode -EA Stop).Data; $$null = Invoke-CimMethod -InputObject $$z -MethodName SetSmartFanMode -Arguments @{Data=[uint32]${MODE}} -EA Stop; Start-Sleep -Milliseconds 300; if ((Invoke-CimMethod -InputObject $$z -MethodName GetSmartFanMode -EA Stop).Data -ne ${MODE}) { exit 3 }; exit (10 + $$was) } catch { exit 1 }"</Arguments></Exec></Actions>`
  !insertmacro Line '</Task>'
  FileClose $1
  nsExec::Exec 'schtasks /create /tn "FaceNotch power ${MODE}" /xml "$INSTDIR\power-task.xml" /f'
  Pop $1
  Delete "$INSTDIR\power-task.xml"
!macroend
!macro Line TEXT
  FileWriteUTF16LE $1 `${TEXT}$\r$\n`
!macroend

; One file in two folders. Where Windows can't link them, it is copied.
!macro Share NAME
  System::Call 'kernel32::CreateHardLinkW(w "$INSTDIR\Notch\${NAME}", w "$INSTDIR\${NAME}", p 0) i .r0'
  ${If} $0 = 0
    CopyFiles /SILENT "$INSTDIR\${NAME}" "$INSTDIR\Notch\${NAME}"
  ${EndIf}
!macroend

!define PHONE "FaceNotch, send to phone"

; While the dock is on, a watcher brings Windows' taskbar back when the notch ends. This waits for that, or does it itself.
!macro Taskbar
  ${If} ${FileExists} "$INSTDIR\Notch\FaceNotchBar.exe"
    ExecWait '"$INSTDIR\Notch\FaceNotchBar.exe" --restore' $0
    nsExec::Exec 'taskkill /F /IM FaceNotchBar.exe'
    Sleep 200
  ${EndIf}
!macroend

Section
  SetRegView 64
  Call Panel
!ifdef CHOOSER
  Call Fetch ; ends here when another version was picked
!endif
  ; The new files are written beside the old ones first. If that fails, say on a full disk, what is there stays and runs.
  RMDir /r "$INSTDIR.new"
  SetOutPath "$INSTDIR.new"
  SetOverwrite try ; a file that can't be written is noted, instead of asking whether to leave it out
  ClearErrors
  File /r "${OUT}\app\*"
  ${If} ${Errors}
    SetOutPath "$TEMP" ; a folder that is being worked in can't be removed
    RMDir /r "$INSTDIR.new"
    MessageBox MB_ICONSTOP "Could not write the new files. Check that the disk isn't full. Nothing was changed." /SD IDOK
    Abort
  ${EndIf}
  SetOverwrite on
  SetOutPath "$TEMP"
  ; Close a running copy and clear the old version's program files. The data folder stays.
  nsExec::Exec 'taskkill /F /IM FaceUnlock.exe'
  ; It is asked first, so that it can finish a recording and put Windows' own sounds back.
  nsExec::Exec 'taskkill /F /IM FaceNotchStart.exe'
  nsExec::Exec 'taskkill /IM FaceUnlockNotch.exe'
  Sleep 1500
  nsExec::Exec 'taskkill /F /IM FaceUnlockNotch.exe'
  Sleep 300
  !insertmacro Taskbar
!ifdef FACEONLY
  ${If} ${FileExists} "$INSTDIR\Notch\FaceUnlockNotch.exe"
    ExecWait '"$INSTDIR\Notch\FaceUnlockNotch.exe" --uninstall' $0 ; its task, and what it added to Claude Code
    nsExec::Exec 'netsh advfirewall firewall delete rule name="${PHONE}"'
  ${EndIf}
!else
  !insertmacro NoNews
!endif
!ifdef NOTCHONLY
  !insertmacro NoFace
  ; Everything goes, not just the add-on. The lock screen may still hold on to that, and then it goes at the next restart.
  RMDir /r "$INSTDIR"
  Delete /REBOOTOK "$INSTDIR\FaceUnlockProvider.dll"
!endif
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\*.json"
  Delete "$INSTDIR\FaceUnlockNotch.exe" ; version 0.7 kept the notch in here
  ; Something can start from the old folder while it's cleared: Claude Code runs the notch's program at every step it
  ; takes. Then the folder stays, and the new one can't take its place. So it is ended again and tried again.
  StrCpy $R1 0
  ${Do}
    RMDir /r "$INSTDIR\Notch"
    ${IfNot} ${FileExists} "$INSTDIR\Notch\*.*"
      ${Break}
    ${EndIf}
    IntOp $R1 $R1 + 1
    ${If} $R1 > 8
      ${Break}
    ${EndIf}
    nsExec::Exec 'taskkill /F /IM FaceUnlockNotch.exe'
    Pop $R2
    Sleep 500
  ${Loop}
  CreateDirectory "$INSTDIR"
  StrCpy $Stuck 0
  Call MoveIn
  ${If} $Stuck == 1
    ; Still held after all that: the new files are written straight into place, around whatever is held.
    SetOutPath "$INSTDIR"
    SetOverwrite try
    File /r "${OUT}\app\*"
    SetOverwrite on
  ${EndIf}
  SetOutPath "$TEMP"
  RMDir /r "$INSTDIR.new"
  SetOutPath "$INSTDIR"
  ; Right away, so that a setup that stops further down leaves something that Windows can take off again.
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKLM "${UNINST}" "DisplayName" "${TITLE}"
  WriteRegStr HKLM "${UNINST}" "DisplayVersion" "${VERSION}"
  ; Windows keeps the icon it first saw for a file. A file of a new name is one it hasn't seen.
  File "/oname=FaceNotch-fn.ico" "..\app\app.ico"
  WriteRegStr HKLM "${UNINST}" "DisplayIcon" "$INSTDIR\FaceNotch-fn.ico"
  WriteRegStr HKLM "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
!ifndef NOTCHONLY
!ifndef FACEONLY
  !include "${OUT}\shared.nsh"
!endif
  ExecWait '"$INSTDIR\FaceUnlock.exe" --prepare' $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "Could not create the protected data folder. Setup will stop." /SD IDOK
    !ifndef FACEONLY
    ${If} ${Silent}
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\Notch\FaceUnlockNotch.exe"' ; an update leaves nobody without it
    ${EndIf}
    !endif
    Abort
  ${EndIf}
!endif
!ifdef FACEONLY
  ; Looks for a new version a minute after signing in, half a minute after an unlock and every 3 hours, also on battery. As a file, because that can't be said in the command.
  FileOpen $1 "$INSTDIR\news-task.xml" w
  FileWriteWord $1 0xFEFF
  !insertmacro Line '<?xml version="1.0" encoding="UTF-16"?>'
  !insertmacro Line '<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">'
  !insertmacro Line '<Triggers><LogonTrigger><Repetition><Interval>PT3H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><Delay>PT1M</Delay></LogonTrigger><SessionStateChangeTrigger><Delay>PT30S</Delay><StateChange>SessionUnlock</StateChange></SessionStateChangeTrigger></Triggers>'
  !insertmacro Line '<Principals><Principal id="A"><GroupId>S-1-5-32-544</GroupId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>'
  !insertmacro Line '<Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>'
  !insertmacro Line '<Actions Context="A"><Exec><Command>"$INSTDIR\FaceUnlock.exe"</Command><Arguments>--updates</Arguments></Exec></Actions>'
  !insertmacro Line '</Task>'
  FileClose $1
  nsExec::Exec 'schtasks /create /tn "${NEWS}" /xml "$INSTDIR\news-task.xml" /f'
  Pop $1
  ${If} $1 != 0 ; better only after signing in than never
    nsExec::Exec 'schtasks /create /tn "${NEWS}" /sc onlogon /rl highest /tr "\"$INSTDIR\FaceUnlock.exe\" --updates" /f'
    Pop $1
  ${EndIf}
  Delete "$INSTDIR\news-task.xml"
!else
  ; The notch opens at every sign-in, and now. Through Explorer, so that it doesn't run as administrator.
  ExecWait '"$INSTDIR\Notch\FaceUnlockNotch.exe" --install' $0
  ${If} $0 != 0
    MessageBox MB_ICONEXCLAMATION "The notch could not be set to start with Windows. You can still open it from the Start menu." /SD IDOK
  ${EndIf}
  !insertmacro NoPower
  ; A Lenovo laptop's own power mode can only be switched with administrator rights. One task for each mode does just that
  ; and nothing else, as Windows itself (so no window shows and nothing of the user's is loaded into it), through the interface Lenovo put into Windows, see notch/Lenovo.Shell.cs.
  ReadRegStr $0 HKLM "HARDWARE\DESCRIPTION\System\BIOS" "SystemManufacturer"
  ${If} $0 == "LENOVO"
    !insertmacro PowerTask 1
    !insertmacro PowerTask 2
    !insertmacro PowerTask 3
  ${EndIf}
  ; Lets phones on the same network fetch a file while it's being sent. Without this Windows would ask.
  nsExec::Exec 'netsh advfirewall firewall delete rule name="${PHONE}"'
  nsExec::Exec 'netsh advfirewall firewall add rule name="${PHONE}" dir=in action=allow program="$INSTDIR\Notch\FaceUnlockNotch.exe" protocol=TCP localport=47820-47829 remoteip=LocalSubnet'
!endif
  ; Its name until 1.8.1.
  Delete "$SMPROGRAMS\Face Unlock Notch.lnk"
  Delete "$SMPROGRAMS\Face Unlock.lnk"
!ifdef NOTCHONLY
  Delete "$SMPROGRAMS\FaceNotch - Open the notch.lnk"
  CreateShortcut "$SMPROGRAMS\FaceNotch.lnk" "${MAIN}" "--show" "$INSTDIR\FaceNotch-fn.ico"
!else ifdef FACEONLY
  Delete "$SMPROGRAMS\FaceNotch - Open the notch.lnk"
  CreateShortcut "$SMPROGRAMS\FaceNotch.lnk" "${MAIN}" "" "$INSTDIR\FaceNotch-fn.ico"
!else
  CreateShortcut "$SMPROGRAMS\FaceNotch - Open the notch.lnk" "$INSTDIR\Notch\FaceUnlockNotch.exe" "--show" "$INSTDIR\FaceNotch-fn.ico"
  ; The app opens this one through Explorer, so that the page with the permissions belongs to the person and not to the administrator.
  CreateShortcut "$INSTDIR\Notch\Permissions.lnk" "$INSTDIR\Notch\FaceUnlockNotch.exe" "--permissions" "$INSTDIR\FaceNotch-fn.ico"
  CreateShortcut "$SMPROGRAMS\FaceNotch.lnk" "${MAIN}" "" "$INSTDIR\FaceNotch-fn.ico"
!endif
  ; Has the desktop, the Start menu and the taskbar look at their icons again.
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  nsExec::Exec '"$SYSDIR\ie4uinit.exe" -show'
!ifndef FACEONLY
  ; Never half an app without a word, also after an update.
  ${IfNot} ${FileExists} "$INSTDIR\Notch\FaceUnlockNotch.exe"
    MessageBox MB_ICONSTOP "Not all files could be put in place. Restart the PC, then run the setup again."
    Abort
  ${EndIf}
!endif
  ${If} ${Silent}
    !ifdef FACEONLY
      Exec '"$INSTDIR\FaceUnlock.exe" --updated' ; says so, and ends
    !else
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\Notch\FaceUnlockNotch.exe"'
    !endif
  ${EndIf}
  Call Remember
  RMDir /r /REBOOTOK "${FETCHED}"
  ; Makes Windows show the current icon instead of the one it remembers from an older version.
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

; Puts what was written beside the old files in their place. Renaming takes no room on the disk. $Stuck is set when something
; couldn't be put there.
Function MoveIn
  FindFirst $1 $2 "$INSTDIR.new\*.*"
  ${DoWhile} $2 != ""
    ${If} $2 != "."
    ${AndIf} $2 != ".."
      Delete "$INSTDIR\$2"
      ${If} ${FileExists} "$INSTDIR\$2\*.*"
        RMDir /r "$INSTDIR\$2"
      ${EndIf}
      ClearErrors
      Rename "$INSTDIR.new\$2" "$INSTDIR\$2"
      ${If} ${Errors}
        StrCpy $Stuck 1
      ${EndIf}
    ${EndIf}
    FindNext $1 $2
  ${Loop}
  FindClose $1
FunctionEnd

; The file the person ran, unless it is one that another setup fetched or an update's.
Function Remember
  ${If} ${Silent}
  ${OrIf} $EXEDIR == "${FETCHED}"
    Return
  ${EndIf}
  WriteRegStr HKLM "${SETUPKEY}" "File" "$EXEPATH"
FunctionEnd

Section "Uninstall"
  SetRegView 64
  nsExec::Exec 'taskkill /F /IM FaceUnlock.exe'
  ; It is asked first, so that it can finish a recording and put Windows' own sounds back.
  nsExec::Exec 'taskkill /F /IM FaceNotchStart.exe'
  nsExec::Exec 'taskkill /IM FaceUnlockNotch.exe'
  Sleep 1500
  nsExec::Exec 'taskkill /F /IM FaceUnlockNotch.exe'
  !insertmacro Taskbar
  ExecWait '"$INSTDIR\Notch\FaceUnlockNotch.exe" --uninstall' $0
  !insertmacro NoNews
  !insertmacro NoFace
  ; In case the notch is broken and couldn't do this itself.
  nsExec::Exec 'schtasks /delete /tn "FaceUnlock notch" /f'
  !insertmacro NoPower
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "FaceNotch"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" "FaceNotch"
  nsExec::Exec 'netsh advfirewall firewall delete rule name="${PHONE}"'
  DeleteRegKey HKLM "${UNINST}"
  Delete "$SMPROGRAMS\FaceNotch.lnk"
  Delete "$SMPROGRAMS\FaceNotch - Open the notch.lnk"
  ; The notch's settings, pinned copies and pictures. Windows keeps its own copy of the wallpaper that is on.
  RMDir /r "$APPDATA\FaceUnlock"
  DeleteRegKey HKCU "Software\FaceUnlock"
  ; The setup file they downloaded, also a second or third download of it.
  ReadRegStr $1 HKLM "${SETUPKEY}" "File"
  ${If} $1 != ""
    ${GetFileName} "$1" $2
    StrCpy $3 $2 15 ; FaceUnlockSetup
    StrCpy $4 $2 14 ; FaceNotchSetup
    ${If} $3 == "FaceUnlockSetup"
    ${OrIf} $4 == "FaceNotchSetup"
      Delete "$1"
    ${EndIf}
  ${EndIf}
  DeleteRegKey HKLM "${SETUPKEY}"
  Delete "$PROFILE\Downloads\FaceUnlockSetup*.exe"
  Delete "$PROFILE\Downloads\FaceNotchSetup*.exe"
  RMDir /r /REBOOTOK "${FETCHED}"
  RMDir /r /REBOOTOK "$INSTDIR"
  RMDir /r /REBOOTOK "$INSTDIR.new"
SectionEnd
