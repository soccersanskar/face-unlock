; The one download from the website and GitHub. Before anything is installed it asks which of the five versions is wanted.
; The full one is inside. The others are fetched from this version's release and only run when their fingerprint is right.
; An update runs without a window, so it never sees this and never fetches anything.
!ifndef SUM_NOAI
  !error "build the other four editions first: build.sh passes their fingerprints in"
!endif
Var Pick ; 0 full, 1 full without AI, 2 only notch, 3 only notch without AI, 4 only face unlock

; The question, in the setup's own panel. Whoever has one already starts with that one marked.
Function Choose
  ${If} ${Silent}
    Return
  ${EndIf}
  StrCpy $1 0
  SetRegView 64
  ReadRegStr $0 HKLM "${UNINST}" "DisplayName"
  ${If} $0 == "FaceNotch (Full, no AI features)"
    StrCpy $1 1
  ${ElseIf} $0 == "FaceNotch (Only notch)"
    StrCpy $1 2
  ${ElseIf} $0 == "FaceNotch (Only notch, no AI features)"
    StrCpy $1 3
  ${ElseIf} $0 == "FaceNotch (Only face unlock)"
    StrCpy $1 4
  ${EndIf}
  InitPluginsDir
  File "/oname=$PLUGINSDIR\FaceNotchSetupUI.exe" "${UI}"
  ClearErrors
  ExecWait '"$PLUGINSDIR\FaceNotchSetupUI.exe" /current:$1' $0
  ${If} ${Errors}
    StrCpy $Pick 0 ; the panel couldn't start, so the full one
  ${ElseIf} $0 < 10
  ${OrIf} $0 > 14
    Quit
  ${Else}
    IntOp $Pick $0 - 10
  ${EndIf}
FunctionEnd

!macro Which NR FILE SUM
  ${If} $Pick == ${NR}
    StrCpy $2 "${FILE}"
    StrCpy $3 "${SUM}"
  ${EndIf}
!macroend

; Returns to install the full one, which is inside. For another one it fetches and starts that setup, and ends this one.
Function Fetch
  ${If} ${Silent}
  ${OrIf} $Pick == ""
  ${OrIf} $Pick == 0
    Return
  ${EndIf}
  !insertmacro Which 1 "FaceUnlockSetup-NoAI.exe" "${SUM_NOAI}"
  !insertmacro Which 2 "FaceNotchSetup-NotchOnly.exe" "${SUM_NOTCH}"
  !insertmacro Which 3 "FaceNotchSetup-NotchOnly-NoAI.exe" "${SUM_NOTCH_NOAI}"
  !insertmacro Which 4 "FaceNotchSetup-FaceOnly.exe" "${SUM_FACE}"
again:
  RMDir /r "${FETCHED}"
  CreateDirectory "${FETCHED}"
  ${DisableX64FSRedirection} ; so that these are Windows' own 64-bit tools
  nsExec::Exec '"$SYSDIR\curl.exe" --fail --location --silent --proto =https --connect-timeout 30 --speed-limit 1000 --speed-time 60 -o "${FETCHED}\$2" "https://github.com/soccersanskar/face-unlock/releases/download/v${VERSION}/$2"'
  Pop $0
  ${If} $0 == 0
    nsExec::Exec '"$SYSDIR\cmd.exe" /d /c ""$SYSDIR\certutil.exe" -hashfile "${FETCHED}\$2" SHA256 | "$SYSDIR\findstr.exe" /i /x $3"'
    Pop $0
  ${EndIf}
  ${EnableX64FSRedirection}
  ${If} $0 != 0
    RMDir /r "${FETCHED}"
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "The download didn't come through. Check that you're online and try again.$\r$\n$\r$\nCancel closes the setup. Nothing has changed on this PC." IDRETRY again
    Quit
  ${EndIf}
  SetRegView 64
  Call Remember
  Exec '"${FETCHED}\$2"'
  Quit
FunctionEnd
