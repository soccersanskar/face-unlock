# The dock and Windows' taskbar

While the dock is on, Windows' own taskbar is hidden. That is the most delicate thing this app does, so this page says how,
what happens in every case, and what has to be tried on a real PC before anyone gets it. The dock is off by default.

## What is done, and nothing else

1. `SHAppBarMessage(ABM_GETSTATE)` tells how the taskbar is: always on top, hiding by itself, or both.
2. That is written to `%APPDATA%\FaceUnlock\taskbar.txt`, before anything is touched: `FNB1 state shown`, and the windows of the dock.
3. `FaceNotchBar.exe` is started, a program of 120 KB that only waits for the notch to end. Until it says it is ready, nothing is hidden. If it is missing or blocked, the taskbar stays and the dock sits beside it.
4. `SHAppBarMessage(ABM_SETSTATE, ABS_AUTOHIDE)`, so that windows get the room, and `ShowWindowAsync(SW_HIDE)` on `Shell_TrayWnd` and every `Shell_SecondaryTrayWnd`.
5. The dock keeps its own room with `ABM_NEW`, `ABM_QUERYPOS`, `ABM_SETPOS`, unless it hides by itself.

Giving it back is the same in reverse: the old state, the windows shown, a look whether it worked, and only then the file is deleted.
There is no injected code, no system file, no administrator rights, and the app writes nothing to the registry for this.
Explorer itself remembers its "hide automatically" setting there. It gets the old value back through the same call.

All calls to Explorer are on a thread of their own, after a question that gives up after 0.4 s, so a stuck Explorer can't stop the notch.

## What happens when

"Tried" means with the real watcher under Wine, and a pretended taskbar where Wine has none (`tests/bar/run.sh`).

| Case | What happens | Tried |
|---|---|---|
| The dock is switched off (settings, its menu, Ctrl+Alt+D) | The notch gives it back and tells the watcher, which looks again and ends | yes, 69 ms |
| The notch quits, restarts or updates | The same, within 1.5 s at most, else the watcher does it | yes |
| The notch crashes or is ended in Task Manager | The watcher sees the process end | yes, 73 ms |
| The notch crashes by itself | The watcher also starts it again, once in five minutes at most. What went wrong is in `%APPDATA%\FaceUnlock\crash.txt` | yes, with a program that pretends |
| The dock runs into an error | It is made anew; after three within a minute the taskbar comes back and the notch goes on | no |
| "End process tree", `taskkill /T`, a job object | The watcher isn't a child of the notch and leaves its job | job yes, the rest no |
| The notch is stuck | After 10 s of `IsHungAppWindow` the taskbar comes. The file stays, so it is put right again later | yes, 10.0 s |
| The watcher is ended | The notch sees it within 2 s and starts another. After three of them it gives the taskbar back and says so | no |
| Both are ended at the same moment | The taskbar stays hidden until the notch starts again or the setup or uninstaller runs. The file has the old state. Until then: see "By hand" | the file yes |
| Power fails, blue screen | Explorer starts with its window shown, but may hide by itself. The next start of the notch puts it right from the file, or keeps the dock on | no |
| Signing out, shutting down | `WM_ENDSESSION`: the notch gives it back before it answers. The watcher does as well, and is told before Explorer (`SetProcessShutdownParameters(0x3FF)`) | message yes, a real one no |
| Signing out is called off | Nothing changes | yes |
| Explorer crashes or restarts | It says `TaskbarCreated`. The dock asks for its room again and hides the new taskbar. The first state is kept, not the one in between | no |
| Explorer is gone while the notch ends | The watcher tries every 0.2 s, for a minute. After that the file stays for the next start | yes |
| Explorer is stuck for a while | It comes right after | yes, 3 s stuck |
| Windows shows the taskbar by itself (Start menu, a flashing app) | A `EVENT_OBJECT_SHOW` hook for that one thread, and a look every 2 s | no |
| A taskbar is still away from before, and the notch starts with the dock off, can't start the watcher, or the dock is switched off | It is put back from the file | no |
| The file is broken | The usual state of Windows: always on top, shown | yes |
| The file can't be written | Nothing is hidden | no |
| The dock can't show (no window, or the open windows can't be read) | Nothing is hidden | seen under Wine |
| Setup and uninstaller | They end the notch, run `FaceNotchBar.exe --restore`, then end the watcher. The uninstaller deletes the file | script compiled, not run |
| Switching users | Every session has its own notch, watcher (`Local\` names) and file | no |
| A film or a game fills the screen | The dock goes away on that screen. The taskbar stays hidden | no |
| Another screen comes or goes | The dock moves within a moment, and new taskbars are hidden in the next look | no |

## Reaching what only Windows has

- The little arrow in the dock, and its menu, bring the real taskbar with the icons by the clock (`Windows+B`). It goes again a second after the pointer has left it and no menu or flyout of it is open.
- The time opens Windows' notifications (`Windows+N`, on Windows 10 `Windows+A`). The start button and the search press Windows' own keys, and a right click on the start button has `Windows+X`.
- Ctrl+Alt+D switches the dock off. Where AltGr+D writes a letter it is Ctrl+Alt+Shift+D, and the dock's menu says so.

## By hand

If the taskbar should ever be gone: start FaceNotch from the Start menu and press Ctrl+Alt+D, or run
`"C:\Program Files\FaceUnlock\Notch\FaceNotchBar.exe" --restore`. Restarting Explorer in Task Manager (Ctrl+Shift+Esc) shows it in any case.
"Automatically hide the taskbar" is in Windows' settings under Personalisation, Taskbar.

## What it can't do

- While the dock is on, "hide automatically" in Windows' settings reads as on, and changing it there doesn't last: how it was before comes back.
- Windows of programs that run as administrator can be brought to the front, but not always minimised or closed from the dock.
- Badges and progress on icons, and jump lists, aren't there. Windows gives them only to its own taskbar.
- Under Windows 11 the order of the pinned apps comes from a value without a description. If that changes, they are in alphabetical order.
- A file held at the edge doesn't bring out a dock that hides.

## Has to be tried on a real PC, before anyone gets it

Windows 10 and Windows 11, each with the taskbar normal and hiding by itself. After each one: is the taskbar exactly as before,
also in Windows' settings, and is `taskbar.txt` gone?

1. Dock on and off ten times. Then on, and end the notch in Task Manager. Then "End process tree".
2. End `FaceNotchBar.exe`: a new one within 2 s. Then both with `taskkill /F /IM FaceNotchBar.exe /IM FaceUnlockNotch.exe`, and start the notch again.
3. Restart Explorer with the dock on. End Explorer, then the notch, then start Explorer.
4. Sign out, restart and shut down with the dock on. Look at the taskbar after signing in, before the notch starts (switch off "Start with Windows").
5. Switch off the power (or reset a virtual machine) with the dock on.
6. Install over it, and uninstall it, with the dock on, also as an ordinary user with another administrator's password.
7. The Start menu, search, notifications and quick settings with the dock on: do they open, in the right place, without the taskbar flashing up?
8. The arrow: icons by the clock, their menus, and the hidden ones. Does it go again afterwards, and not too early?
9. The previews: do the real windows show through the cards (`DwmRegisterThumbnail` on a window behind the dock), sharp, in place while sliding, with 100% and 150%?
10. Two screens with different sizes, "All", the dock at the left between them, unplugging one, and waking from sleep.
11. A maximised window ends at the dock. A video in full screen, and a game in exclusive full screen: the dock is away and comes back.
12. Apps from the Store, two Chrome profiles, a web app, a minimised app, another virtual desktop, a program as administrator: the right app, the right number of windows.
13. The pinned apps of the taskbar and their order at the first start.
14. Files dropped on a program, on a Store app, and on the bin (they must be in the bin afterwards).
15. A German and a Polish keyboard: Ctrl+Alt+D, or with Shift.
16. Whether an antivirus or Smart App Control minds `FaceNotchBar.exe`. It isn't signed any more than the rest.
17. How much the watcher and the dock take at rest, in Task Manager.
