<p align="center"><img src="docs/images/icon.png" width="96" alt=""></p>
<h1 align="center">Face Unlock</h1>
<p align="center">Unlock your computer by looking at its ordinary webcam,<br>and get a notch full of useful things at the top of the screen.</p>

## Download

| For | Download | Needs |
| --- | --- | --- |
| **Windows** | **[FaceUnlockSetup.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceUnlockSetup.exe)** | Windows 10 or 11, 64-bit |
| **Windows, without AI** | **[FaceUnlockSetup-NoAI.exe](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceUnlockSetup-NoAI.exe)** | Windows 10 or 11, 64-bit |
| **Mac** (without AI) | **[FaceUnlock-Mac.zip](https://github.com/soccersanskar/face-unlock/releases/download/mac-v1.1.0/FaceUnlock-Mac.zip)** | macOS 14 or newer, Apple silicon |

The Mac app needs macOS 14.4 for the volume of each app.

**Without AI** means no Ask Claude, Claude Code, Codex or Claude limits. Recognizing your face still uses small models that run only on your computer.
You can switch between the two Windows versions at any time: installing one replaces the other and keeps your face and settings.

Older versions are on the [releases page](https://github.com/soccersanskar/face-unlock/releases).

## What it looks like

| Windows | Mac |
| --- | --- |
| <img src="docs/images/windows-home.png" alt="The open notch on Windows with the time, the date and a music player"> | <img src="docs/images/mac-home.png" alt="The open notch on a Mac with the time, the date and a music player"> |
| <img src="docs/images/windows-controls.png" alt="The controls page on Windows"> | <img src="docs/images/mac-controls.png" alt="The controls page on a Mac"> |

## What's in each one

| | Windows | Windows, without AI | Mac |
| --- | :---: | :---: | :---: |
| Face unlock at the lock screen | ✓ | ✓ | ✓ |
| Music, copied items, file shelf, timer, battery | ✓ | ✓ | ✓ |
| Volume per app, screen recording, copy text, color picker, profiles | ✓ | ✓ | ✓ |
| Pictures of who tried to get in | ✓ | ✓ | ✓ |
| Search, calendar, weather, notes, reminders, lyrics | ✓ | ✓ | |
| Looks for new versions by itself | ✓ | ✓ | |
| Ask Claude, Claude Code and Codex status, Claude limits | ✓ | | |

## Install it

<details>
<summary><b>Windows</b></summary>

1. Check that you can sign in with your PIN **and** that you know your Windows password. Setup asks for the password once.
2. Open the installer. It isn't signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**, if you trust this page.
3. Follow the setup, then choose **Lock now and try it** and look at the camera.

If the lock screen ever misbehaves, sign in with your PIN or password, then turn Face Unlock off in the app or uninstall it.
</details>

<details>
<summary><b>Mac</b></summary>

1. Open the zip, then open **Face Unlock**. macOS blocks it the first time, because it isn't notarized by Apple.
2. If you trust this page, go to **System Settings > Privacy & Security** and choose **Open Anyway**.
3. Follow the setup: allow the camera, let it learn your face and type your Mac password once.
4. Let it type at the lock screen when it asks. On macOS 27.3 or newer this step is called **Override System Protections**. It gives the app a lot of control over your Mac, which it uses to type your password at the lock screen.

After a restart, macOS always wants your password first.
</details>

## How safe is it?

**Treat it as a convenience.** It is clearly weaker than Windows Hello or Apple's Face ID.

- A normal webcam can't sense depth, so a good photo or video of you can fool it. In a test of the Windows version with 34 clips of photos and screens held up to a camera, 15 got in.
- Your face is kept as numbers on your computer only.
- The app keeps an encrypted copy of your password, because it needs it to unlock. On Windows, an administrator of the PC could recover it.
- When a stranger is turned down, it keeps an encrypted picture on your computer for up to 30 days. You can switch that off.
- Your PIN and password keep working as before.
