<p align="center"><img src="docs/images/icon.png" width="96" alt=""></p>
<h1 align="center">FaceNotch <sup>beta</sup></h1>
<p align="center">Unlock your computer by looking at its ordinary webcam,<br>and get a notch full of useful things at the top of the screen.<br>For Windows and Mac. Free, open source and built by one person.</p>
<p align="center"><b>Beta</b> · FaceNotch isn't fully developed yet, on Windows and on the Mac. Things may break or change from one version to the next.<br>If something goes wrong, please <a href="https://github.com/soccersanskar/face-unlock/issues">report it</a>.</p>
<p align="center"><a href="https://soccersanskar.github.io/face-unlock/"><b>Website</b></a></p>

## Download

| Windows | Mac |
| :---: | :---: |
| **[Download for Windows](https://github.com/soccersanskar/face-unlock/releases/latest/download/FaceUnlockSetup.exe)** | **[Download for Mac](https://github.com/soccersanskar/face-unlock/releases/download/mac-v4.4/FaceNotch-Mac.dmg)** |
| Version 4.4. Windows 10 or 11, 64-bit (Intel or AMD) | Version 4.4. macOS 14 or newer, Apple silicon |

One download for each. Setup first asks which version you want:

- **Full:** face unlock, the notch and the AI parts, which do nothing until you connect them. Take this one if you're not sure.
- **Full, no AI features:** leaves out everything for Claude and Codex. Recognizing your face still uses small models that run only on your computer.
- **Only notch:** no face unlock, and never asks for your password. Its AI parts are there, but switched off.
- **Only notch, no AI features:** the same, with the AI parts left out completely.
- **Only face unlock:** no notch and no AI parts.

Installing one replaces the other. Your saved faces and password stay when you switch, except when you switch to *Only notch* or *Only notch, no AI features*, which remove them.

## New in 4.3

- **Locked apps:** pick apps that only open for your face, or on Windows your Windows password. It's a privacy lock, not encryption. On Windows your account has to be an administrator.
- **Stocks widget** with your own free [Twelve Data](https://twelvedata.com) key. The currency rates widget is gone.
- **Your own colors** for surfaces, and widgets snap into even rows.
- **New wallpapers**, including two moving race cars.
- Search shows your apps sorted into sections and no longer gets stuck open.

The new parts haven't been tried on a real PC or Mac. What's untested, and everything that changed, is in the notes for [Windows](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3) and [Mac](https://github.com/soccersanskar/face-unlock/releases/tag/mac-v4.3). Older versions are on the [releases page](https://github.com/soccersanskar/face-unlock/releases).

**New in 4.3.1:** clearer glass, Music shows when you open the notch while a song plays, and fixes for face unlock on computers with several accounts. Notes for [Windows](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.1) and [Mac](https://github.com/soccersanskar/face-unlock/releases/tag/mac-v4.3.1).

**New in 4.3.2:** Clear glass is now a color of the liquid glass, the Oatmeal gradient has its three colors again, and the dock stays out of other apps' way. Notes for [Windows](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.2) and [Mac](https://github.com/soccersanskar/face-unlock/releases/tag/mac-v4.3.2).

**New in 4.3.3 (Windows):** fixed an update that could leave the notch and dock missing. If 4.3.2 left your notch missing, download the setup above and run it over what you have. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.3).

**New in 4.3.4 (Windows):** fixed the setup window closing by itself when you picked a camera. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.4).

**New in 4.3.5 (Windows):** a dock set to Always stays on top without shrinking your windows, the settings window is always black with clearer descriptions, and mail cards are no longer lost. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.5).

**New in 4.3.6 (Windows):** fixed the notch or dock not opening when you pointed at it, after another program put a window over it. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.6).

**New in 4.3.7 (Windows):** the dock opens reliably and shows on every screen, its icons grow under the pointer, liquid glass is lighter, and widgets keep their own color. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/v4.3.7).

**New in 4.3.5 (Mac):** a dock set to Always show stays on top of windows, the Wi-Fi switch moves at once, and new mail isn't lost. [Notes](https://github.com/soccersanskar/face-unlock/releases/tag/mac-v4.3.5).

**New in 4.4:** Settings > Cursor, with seven pointer styles, any color, four sizes or your own picture, and an optional ring or burst where you click. Notes for [Windows](https://github.com/soccersanskar/face-unlock/releases/tag/v4.4) and [Mac](https://github.com/soccersanskar/face-unlock/releases/tag/mac-v4.4).

## What it asks you for

Setup says why before each permission, and each one can be skipped. If your computer has more than one camera, you choose which one to use, and you can change it in Settings.

### Windows

| It asks for | What it's for | Good to know |
| --- | --- | --- |
| Admin approval | Installing | Windows asks when you open the setup. |
| Camera | Face unlock and the mirror | Pictures are checked on your PC and never uploaded. A stranger's picture is kept there for up to 30 days; you can switch that off. |
| Your Windows password (not your PIN) | Signing you in with your face | Kept encrypted on your PC and sent nowhere. |
| Notifications (optional) | Showing other apps' messages in the notch | Read as they arrive, never saved or sent. |
| Microphone (optional) | Voice commands | Listens only when you ask. Your voice is turned into text on your PC and not kept. |
| Email app password (optional) | Email cards from your inbox | Read only, and kept encrypted on your PC. |
| Location (optional) | Weather | Rounded to about 1 km and sent to Open-Meteo or MET Norway. If Windows can't find you, ipwho.is or geojs.io guess from your internet address. You can type a town instead. |
| Google Calendar (optional) | Showing your events | Read only. |

### Mac

| It asks for | What it's for | Good to know |
| --- | --- | --- |
| Camera | Face unlock and the mirror | Never records video or sends pictures anywhere. |
| Your Mac password | Signing you in with your face | Kept encrypted on your Mac. |
| Accessibility | Typing your password at the lock screen | It never records what you type. |
| Microphone and Speech Recognition (optional) | Voice notes and voice commands | Listens only when you ask. Your voice is turned into text on your Mac. |
| Email app password (optional) | Email cards from your inbox | Read only, and kept encrypted on your Mac. |
| Screen Recording, System audio, Calendar, Bluetooth and others | One feature each | Each is only needed for that feature, and you can leave it off. |

*Only notch* needs no password and no face, and *Only face unlock* skips the notch's permissions.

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
| Still and animated wallpapers, or your own picture or video | ✓ | ✓ |
| Heads-ups before sunrise, sunset and your events | ✓ | ✓ |
| Send a file to your phone over your own Wi-Fi | ✓ | ✓ |
| Discord: mute and deafen right there during a call, and see your call if you connect it | ✓ | ✓ |
| A slim strip while a window fills the screen | ✓ | ✓ |
| Weather, fonts, own colors, size and see-through | ✓ | ✓ |
| Search, calendar, notes, reminders, lyrics | ✓ | ✓ |
| Voice commands (English) | ✓ | ✓ |
| Email cards | ✓ | ✓ |
| Locked apps (not in *Only notch*) | ✓ | ✓ |
| Stocks widget, with your own Twelve Data key | ✓ | ✓ |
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
