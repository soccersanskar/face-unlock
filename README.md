<p align="center"><img src="docs/images/icon.png" width="96" alt=""></p>
<h1 align="center">FaceNotch <sup>beta</sup></h1>
<p align="center">Unlock your computer by looking at its ordinary webcam,<br>and get a notch full of useful things at the top of the screen.<br>For Windows and Mac. Free, open source and built by one person.</p>
<p align="center"><b>Beta</b> · FaceNotch isn't fully developed yet, on Windows and on the Mac. Things may break or change from one version to the next.<br>If something goes wrong, please <a href="https://github.com/soccersanskar/face-unlock/issues">report it</a>.</p>
<p align="center"><a href="https://soccersanskar.github.io/face-unlock/"><b>Website</b></a></p>

## Download

| | Windows | Mac |
| --- | --- | --- |
| **Full** | **[FaceUnlockSetup.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceUnlockSetup.exe)** | **[FaceNotch-Mac.dmg](https://github.com/soccersanskar/face-unlock/releases/download/mac-v3.4/FaceNotch-Mac.dmg)** |
| **Full, no AI features** | [FaceUnlockSetup-NoAI.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceUnlockSetup-NoAI.exe) | [FaceNotch-Mac-NoAI.dmg](https://github.com/soccersanskar/face-unlock/releases/download/mac-v3.4/FaceNotch-Mac-NoAI.dmg) |
| **Only notch** | [FaceNotchSetup-NotchOnly.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceNotchSetup-NotchOnly.exe) | [FaceNotch-Mac-NotchOnly.dmg](https://github.com/soccersanskar/face-unlock/releases/download/mac-v3.4/FaceNotch-Mac-NotchOnly.dmg) |
| **Only notch, no AI features** | [FaceNotchSetup-NotchOnly-NoAI.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceNotchSetup-NotchOnly-NoAI.exe) | [FaceNotch-Mac-NotchOnly-NoAI.dmg](https://github.com/soccersanskar/face-unlock/releases/download/mac-v3.4/FaceNotch-Mac-NotchOnly-NoAI.dmg) |
| **Only face unlock** | [FaceNotchSetup-FaceOnly.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceNotchSetup-FaceOnly.exe) | [FaceNotch-Mac-FaceOnly.dmg](https://github.com/soccersanskar/face-unlock/releases/download/mac-v3.4/FaceNotch-Mac-FaceOnly.dmg) |
| Needs | Windows 10 or 11, 64-bit (Intel or AMD) | macOS 14 or newer, Apple silicon |

- **Not sure?** Take **Full**. The AI parts do nothing until you connect them.
- **Full, no AI features** leaves out everything for Claude and Codex. Recognizing your face still uses small models that run only on your computer.
- **Only notch** has no face unlock and never asks for your password. Its AI parts are there, but switched off. **Only notch, no AI features** leaves them out completely.
- **Only face unlock** has no notch and no AI parts. It unlocks your computer and stays out of the way.

Installing one replaces the other. Your saved faces and password stay when you switch, except when you switch to *Only notch* or *Only notch, no AI features*, which remove them.

The app was called Face Unlock before, so two of the Windows files still have that name. [All versions](https://github.com/soccersanskar/face-unlock/releases)

## What it looks like

<p align="center"><img src="docs/images/desktop-clock.jpg" width="820" alt="The day, the date and the time in large letters on a desktop with mountains above the clouds"></p>

| Windows | Mac |
| --- | --- |
| <img src="docs/images/windows-home.png" alt="The open notch on Windows with the time, the weather and a music player"> | <img src="docs/images/mac-home.png" alt="The open notch on a Mac with the time, the date and a music player"> |
| <img src="docs/images/windows-controls.png" alt="The controls page on Windows"> | <img src="docs/images/mac-controls.png" alt="The controls page on a Mac"> |
| <img src="docs/images/windows-look.png" alt="Settings for the size, color and shape of the notch on Windows"> | <img src="docs/images/mac-look.png" alt="The settings inside the notch on a Mac, with a live preview"> |
| <img src="docs/images/windows-setup.png" width="300" alt="The face setup on Windows, with a drawn person in front of the camera"> | <img src="docs/images/mac-setup.png" width="300" alt="The face setup on a Mac, with a drawn person in front of the camera"> |

## What it does

| | Windows | Mac |
| --- | :---: | :---: |
| Face unlock at the lock screen (not in *Only notch*) | ✓ | ✓ |
| Pictures of who tried to get in (not in *Only notch*) | ✓ | ✓ |
| Looks for new versions by itself | ✓ | ✓ |
| A walkthrough after the setup, and "See what's new" after updates | ✓ | ✓ |
| **The notch** (not in *Only face unlock*) | | |
| Music, copied items, files, timer, battery | ✓ | ✓ |
| Volume per app, screen recording, copy text, color picker | ✓ | ✓ |
| More than one screen, and a dot while an app uses the microphone or camera | ✓ | ✓ |
| A clock on the desktop, on the monitors you choose | ✓ | ✓ |
| 36 wallpapers in four kinds, or your own picture | ✓ | ✓ |
| Heads-ups before sunrise, sunset and your events | ✓ | ✓ |
| Send a file to your phone over your own Wi-Fi | ✓ | ✓ |
| Discord: mute and deafen right there during a call, and see your call if you connect it | ✓ | ✓ |
| A slim strip while a window fills the screen | ✓ | ✓ |
| Weather, fonts, own colors, size and see-through | ✓ | ✓ |
| Search, calendar, notes, reminders, lyrics | ✓ | ✓ |
| Sign in with Google for the calendar | ✓ | ✓ |
| Claude Code status and requests, Claude limits, Codex, Ask Claude (not in the two *no AI features* downloads) | ✓ | ✓ |

On a Mac, the volume of each app needs macOS 14.4. Ask Claude needs your own API key, which is paid per question.

## Install it

<details>
<summary><b>Windows</b></summary>

1. Check that you can sign in with your PIN **and** that you know your Windows password. Setup asks for the password once.
2. Open the installer. It isn't signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**, if you trust this page.
3. Follow the setup, then choose **Lock now and try it** and look at the camera.

If the lock screen ever misbehaves, sign in with your PIN or password, then turn face unlock off in the app or uninstall it. [Everything about the Windows app](windows/README.md)
</details>

<details>
<summary><b>Mac</b></summary>

1. Open the .dmg and drag **FaceNotch** into **Applications**. If you tried an older version and nothing opened, restart your Mac before you open the new one. Then open it from there. macOS blocks it the first time, because it isn't notarized by Apple. Click **Done**.
2. If you trust this page, go to **System Settings > Privacy & Security** and choose **Open Anyway**.
3. Follow the setup: allow the camera, let it learn your face and type your Mac password once.
4. Let it type at the lock screen when it asks. On macOS 27.3 or newer this step is called **Override System Protections**. It gives the app a lot of control over your Mac, which it uses to type your password at the lock screen.

After a restart, macOS always wants your password first.
After each update, macOS asks once for your Mac password before the app can read your saved face. That is because the app isn't signed through Apple.

*Only notch* skips steps 3 and 4.
If you connected Claude Code, switch that off in FaceNotch before you delete the app.
</details>

## How safe is face unlock?

**Treat it as a convenience.** It is clearly weaker than Windows Hello or Apple's Face ID.

- A normal webcam can't sense depth, so a good photo or video of you can fool it. In the developer's own hands-on test with photos, a phone screen and videos, 5 of 56 fakes got in. In a recorded test of the Windows version, with 34 clips of photos and screens held up to a camera, 6 got in. The check was tuned on those same clips, so expect it to do worse on others. The Mac version uses the same models, but hasn't been measured on a Mac.
- **A life-size paper print or mask of your face gets in almost every time.**
- Your face is kept as numbers on your computer only.
- The app keeps an encrypted copy of your password, because it needs it to unlock. On Windows, an administrator of the PC could recover it.
- When a stranger is turned down, it keeps an encrypted picture on your computer for up to 30 days. You can switch that off.
- Your PIN and password keep working as before.

You don't have to take our word for it: the code is in [`windows/`](windows) and [`mac/`](mac).

## License

The code is under the [MIT license](LICENSE). The face models, fonts and libraries it uses keep their own licenses: see the credits for [Windows](windows/README.md#credits) and [Mac](mac/Resources/Credits.txt). One of the models that check for photos was probably trained on pictures for non-commercial research only, so check that before you sell anything built on it. By using the app you agree to the [terms of use](https://soccersanskar.github.io/face-unlock/terms.html): it is free, comes without a warranty, and you use it at your own risk.
