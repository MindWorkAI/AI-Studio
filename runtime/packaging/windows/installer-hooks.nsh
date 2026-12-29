; Hooks for the setup which Tauri builds for Windows, see "The setup for Windows waits for files in use"
; in runtime/AGENTS.md.
;
; NSIS tries to replace a file only once. When the file is still in use, the setup stops with a message, which
; an automatic update often shows behind all other windows. Tauri's setup closes only the main program, and
; Windows may keep a program file locked for a moment after its process has ended, above all on slow computers.
;
; Checking the files beforehand does not suffice for those which the setup copies late: on a slow computer, they
; may be in use again by then. The check does not notice every case, either: a file which is still mapped into
; memory can be opened, but not overwritten. Therefore, the hook moves these files aside, and the setup creates
; them anew. Windows allows that even for the file of a running program.

!define AI_STUDIO_SERVER "mindworkAIStudioServer.exe"
!define AI_STUDIO_PDFIUM "resources\libraries\pdfium.dll"

; How long the setup waits for all files together: 120 times 500 ms, i.e., one minute.
!define AI_STUDIO_WAIT_PAUSE 500
!define AI_STUDIO_WAIT_MAX_PAUSES 120

; Sets $0 to 1 when the setup cannot replace the file because it is in use, and to 0 otherwise, also when the
; file does not exist. Opens the file with the access and the sharing which NSIS uses to replace it:
; GENERIC_WRITE (0x40000000), FILE_SHARE_READ (1), and OPEN_EXISTING (3), which never creates a file.
; Only ERROR_SHARING_VIOLATION (32) counts: waiting does not help against any other error.
!macro AI_STUDIO_CHECK_IN_USE path
  StrCpy $3 "${path}"
  System::Call 'kernel32::CreateFile(t r3, i 0x40000000, i 1, p 0, i 3, i 0, p 0) p.r0 ?e'
  Pop $1
  ${If} $0 <> -1
    System::Call 'kernel32::CloseHandle(p r0)'
    StrCpy $0 0
  ${ElseIf} $1 = 32
    StrCpy $0 1
  ${Else}
    StrCpy $0 0
  ${EndIf}
!macroend

; $2 counts the pauses of all files together.
!macro AI_STUDIO_PAUSE
  ${If} $2 = 0
    DetailPrint "Waiting until the files of ${PRODUCTNAME} are no longer in use..."
  ${EndIf}

  Sleep ${AI_STUDIO_WAIT_PAUSE}
  IntOp $2 $2 + 1
!macroend

; Waits until the setup can replace the file, or until the time is up.
!macro AI_STUDIO_WAIT_WHILE_IN_USE path
  ${Do}
    !insertmacro AI_STUDIO_CHECK_IN_USE "${path}"
    ${If} $0 = 0
    ${OrIf} $2 >= ${AI_STUDIO_WAIT_MAX_PAUSES}
      ${ExitDo}
    ${EndIf}

    !insertmacro AI_STUDIO_PAUSE
  ${Loop}
!macroend

; Deletes the file which was moved aside, or moves it back when the setup did not create a new one.
!macro AI_STUDIO_FINISH_MOVE path
  ${If} ${FileExists} "${path}"
    Delete "${path}.old"
  ${Else}
    Rename "${path}.old" "${path}"
  ${EndIf}
!macroend

; Waits as well, and then moves the file aside. When that fails, the file stays where it is, and the setup tries
; to replace it as usual.
!macro AI_STUDIO_MOVE_ASIDE path
  ; An earlier setup may have been ended before it finished:
  !insertmacro AI_STUDIO_FINISH_MOVE "${path}"

  ${Do}
    !insertmacro AI_STUDIO_WAIT_WHILE_IN_USE "${path}"
    ${IfNot} ${FileExists} "${path}"
      ${ExitDo}
    ${EndIf}

    ClearErrors
    Rename "${path}" "${path}.old"
    ${IfNot} ${Errors}
      ${ExitDo}
    ${EndIf}

    ; Go on waiting only when somebody has opened the file since the last check:
    !insertmacro AI_STUDIO_CHECK_IN_USE "${path}"
    ${If} $0 = 0
    ${OrIf} $2 >= ${AI_STUDIO_WAIT_MAX_PAUSES}
      ${ExitDo}
    ${EndIf}

    !insertmacro AI_STUDIO_PAUSE
  ${Loop}
!macroend

; Runs before the setup copies any file. It may change $0 to $3 and $R0 to $R3: Tauri's own check for a running
; app follows right after this hook and overwrites them as well.
!macro NSIS_HOOK_PREINSTALL
  ; The same check as Tauri's. It comes first, so that the runtime can still end its server by itself:
  !insertmacro CheckIfAppIsRunning "$INSTDIR\${MAINBINARYNAME}.exe" "${PRODUCTNAME}"

  ; A server without its runtime, e.g., after a crash, goes on for a while. End it only when it keeps us from
  ; replacing its file, since it may belong to an installation in another folder. The result does not matter,
  ; because we wait for the file anyway:
  !insertmacro AI_STUDIO_CHECK_IN_USE "$INSTDIR\${AI_STUDIO_SERVER}"
  ${If} $0 = 1
    nsis_tauri_utils::KillProcessCurrentUser "${AI_STUDIO_SERVER}"
    Pop $0
  ${EndIf}

  ; The main program stays in its place: the setup copies it right after this hook, and shortcuts point to it.
  StrCpy $2 0
  !insertmacro AI_STUDIO_WAIT_WHILE_IN_USE "$INSTDIR\${MAINBINARYNAME}.exe"
  !insertmacro AI_STUDIO_MOVE_ASIDE "$INSTDIR\${AI_STUDIO_PDFIUM}"
  !insertmacro AI_STUDIO_MOVE_ASIDE "$INSTDIR\${AI_STUDIO_SERVER}"

  ; When the time is up, NSIS may show its message, so the window of the setup comes to the front beforehand:
  ${If} $2 >= ${AI_STUDIO_WAIT_MAX_PAUSES}
    BringToFront
  ${EndIf}

  ClearErrors
!macroend

; Runs after the setup has copied all files.
!macro NSIS_HOOK_POSTINSTALL
  !insertmacro AI_STUDIO_FINISH_MOVE "$INSTDIR\${AI_STUDIO_PDFIUM}"
  !insertmacro AI_STUDIO_FINISH_MOVE "$INSTDIR\${AI_STUDIO_SERVER}"
  ClearErrors
!macroend

; Runs when the setup was aborted, e.g., in the message about a file in use. AI Studio needs its files back then.
Function .onInstFailed
  !insertmacro AI_STUDIO_FINISH_MOVE "$INSTDIR\${AI_STUDIO_PDFIUM}"
  !insertmacro AI_STUDIO_FINISH_MOVE "$INSTDIR\${AI_STUDIO_SERVER}"
FunctionEnd

; The uninstaller deletes only the files which it knows, and a file left behind would keep the folder.
!macro NSIS_HOOK_PREUNINSTALL
  Delete "$INSTDIR\${AI_STUDIO_PDFIUM}.old"
  Delete "$INSTDIR\${AI_STUDIO_SERVER}.old"
!macroend