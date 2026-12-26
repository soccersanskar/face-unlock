# FaceNotch for Windows 3.4

Unlocks the Windows lock screen with an ordinary webcam. Inspired by [Glance](https://github.com/jonnyoo/glance) for Mac.
Needs 64-bit Windows 10 or 11 on an Intel or AMD processor, and an account that has a password.

It was called Face Unlock until 1.8.1. Its folder and its files still have that name, so that updating keeps your face, your password and your settings.

It also puts a **notch** at the top of the screen, with music, a copy bar and more. See *The notch* below.

## Set it up
1. Check that you can sign in with your PIN **and** that you know your Windows password.
2. Run `FaceUnlockSetup.exe`. It isn't signed, so Windows may warn you: choose *More info > Run anyway*.
3. The app opens by itself, and is in the Start menu later. Choose *Start*. Look at the camera, then slowly turn your head to each side until all the small marks under your chin are lit. The app walks you through the rest.
4. Choose **Lock now and try it** and look at the camera. There is nothing to press, pick or click.
5. Then shut down, start the PC and look at the camera.

**Coming from 0.3?** Install over it and open the app: it asks to learn your face once more. Until you do, it uses the older, looser photo check.

## How the lock screen behaves
- On the sign-in screen a small black face at the top shows what it's doing: its eyes are closed while it rests, it looks around for you,
  a light passes over it while it checks your face, it turns red when it doesn't know you, and a white tick means it does.
  It can't be drawn over the clock screen. Switch on **Skip the clock screen** under **More** in the app to see it every time.
  It is a separate small program that only shows things. If it fails, unlocking works as before.
- It works after a full shutdown or restart too, without your PIN first.
- The sign-in screen opens on the face option. PIN and password stay under **Sign-in options**.
- It watches by itself while the PC is locked and the camera light stays on. It rests after 2 hours without anyone near the PC
  (5 minutes on battery), and a key press or mouse move wakes it.
- After you lock the PC it leaves you a second and a half. If you're still looking at it after that, it unlocks again.
  After signing out it waits until you look away, come back or press a key, or it would sign you straight back in.
- Faces further away than about 1.3 metres are ignored, so walking past at a distance doesn't unlock it.
- When it recognises you it lifts the clock screen itself. If that doesn't work on your PC, choose **Skip the clock screen** under **More** in the app.
  That is Windows' own setting for going straight to the sign-in screen, and it can be switched back in the same place.
- **It unlocks whenever you're near and looking that way, even if you didn't mean to.** Lock the PC as you turn away, not before.
- It knows you from the angles you showed it during setup. You never have to turn your head to unlock. In a dark room or with a poor webcam it may look for a second or two.
- It learns as you use it. When a look hardly matched, because of new glasses or other light, it keeps a few numbers from it, never the picture.
- Up to five faces can open the account. Add them under **Faces** in the app, or add yourself again with glasses. Everyone in that list gets into your whole account.
- With several accounts set up on one PC, it watches for the one that signed in last. The others can still pick the face icon.

## The notch
A small black bar at the top of the screen that opens when you point at it. It is there as soon as you sign in: a small starter shows the closed notch while the rest is still loading. It is in Windows' list of startup apps as *FaceNotch*, and you can switch it off there or in its own settings. Face unlock doesn't need it, and it doesn't need face unlock.
- **Setup:** the notch asks what you want in six short steps. You can go through it again from the FaceNotch window, or from the menu of the icon by the clock.
- **Walkthrough:** after the setup the notch shows you around, one short step at a time, and you can skip it. After an update, *See what's new* does the same with only the new things. Both are also under *Settings > General*.
- **Icon by the clock:** click it to open the notch, right-click it for a menu: open, search, tuck the notch away and bring it back, settings, setup, desktop clock and wallpapers, screen, place, start with Windows, updates, restart and quit. Windows keeps new icons behind the little arrow. Drag it next to the clock to always see it.
- **Search:** type the name of an app or a file and press Enter, or type a sum. *Ctrl+Alt+K* opens it. What you open often shows up first.
- **Ask Claude:** type a question in the same box and the answer appears in the notch. You can ask on from there. See *Ask Claude* below, it needs a key.
- **Closed:** only the time while nothing goes on. What happens, such as music, a call or a battery at 20%, shows by itself and leaves again. *When nothing goes on* under *Settings > Closed* adds the date, or the date and the battery. Each of the three spots can also show the weather, your Claude limit, your next meeting or nothing. While something plays, the weather and the battery step aside, and come back a moment after it stops. *Cleaner while something plays* under *Settings > Closed* switches that off. On a PC without a battery, that spot shows the date, or the weather if the date is already there.
- **Never crowded:** the time stays in the middle, and each side has at most two small things. When a call is on, the date steps aside, and a connected device is a small ring that fills with its battery. Open the notch to see everything. *Only a few things at once* under *Settings > Closed* switches this off. If none of your spots had the time, it comes back to the middle once.
- **Music comes first:** while something plays, the closed notch has only its cover and title at the left and the sound bars at the right, in the color of the cover. The time comes back when the music stops, or stays if you switch on *Time while music plays*. A call shows as a small red dot.
- **Check mark:** when a change took effect, a tick shows beside it, and once more with a word when the notch closes. A red cross says that something didn't work.
  If you come from an older version and never changed those spots, they change to only the time once. The buddy of earlier versions is gone, and a spot that had it shows the weather, or nothing until you set a town. You can change them back under *Settings > Closed*.
- **Tabs:** the row of small pictures at the top of the open notch. Home, Controls, Search, Tray, Timer, Calendar, Weather and Desktop, and one for Claude. Point at one and its name slides out beside it. *Settings > Pages* hides the ones you don't use. *Ctrl+Alt+1* to *9* open the pages Home, Controls, Search, Copy bar, Shelf, Timer, Calendar, Note and Claude, and *0* opens Weather, once you switch that on under *Settings > General*.
- **Home:** the time and date, large and side by side, with the weather next to them. Click the weather for its own page, or to set your town. Below that are up to three cards with what matters now, such as rain on its way or the next sunrise or sunset, the battery, a Bluetooth device, a running timer or the files on your shelf. Click a card to go to its page.
- **Weather:** now, the next 24 hours, which you can scroll, and the next 5 days, with the chance of rain, the wind, the humidity and the next sunrise or sunset. Hours are in the time of the town. Click the name of the town to change it. *Weather page* under *Settings > Pages* switches the page off.
- **Music:** while something plays, a player with the cover, title, seek bar and buttons takes the place of the cards. The closed notch shows the cover and title at the left. *Title of what is playing* under *Settings > Closed* switches the title off. It follows Windows' own media controls, so it works with Spotify, browsers and most players. A title that is too long for its place glides by, and rests for a moment each time.
- **Lyrics:** the button at the end of the player's buttons shows the words of the song, line by line, as it plays.
- **Fonts:** nine of them, for the whole notch, and another for the clock or the date if you like: Inter, Rounded, Modern, Serif, Mono, Narrow, Digital, Pixel and Soft. The clock can be thin, normal or bold, with 12 or 24 hours, seconds on the home page or always, and in your color. All under *Settings > Fonts*.
- **Look:** any size from 75 to 150%, corners from square to round, eight colors or one of your own from a rainbow slider or picked off the screen, and a notch that lets up to 60% of what is behind it through. While it's open, half as much shines through, so that it stays easy to read. A small notch above the settings shows every change right away.
- **Tray:** one tab with a switch at the top for the copy bar, your files and the note.
- **Copy bar:** the last 40 things you copied, text and pictures. Click one to paste it into the app you're using. Pin what you need often. **Ctrl+Alt+V** opens it.
- **File shelf:** drop files on the notch to keep them at hand, then click to open them or drag them out as a copy. The files stay where they are. While you hold files over the notch you can also zip them, make pictures smaller or change them to JPG or PNG. The result lands next to the original, which is never changed.
- **Send to your phone:** point at a file on the shelf and click the small phone. Scan the code that appears with your phone's camera, and the file downloads straight from your PC. Both have to be on the same Wi-Fi. The address is a new random one each time, it works for 10 minutes or until you click *Stop*, and only for that one file. It isn't encrypted on the way, so use it on a network you trust.
- **Two things at once:** when music plays while a timer or the stopwatch runs, the time gets a small bubble of its own beside the notch. Point at it to open it. It is at the right, or at the left while Claude's light has the right. *Own bubble for a second thing* under *Settings > Closed* switches that off.
- **Sound bars:** the little bars move with what the PC really plays. The notch listens only to what goes to your speakers, never to a microphone, and only while the bars show. Nothing is kept. If it can't hear an app, the bars move by themselves.
- **Timer:** 5, 15, 25 or 50 minutes, or scroll to any length. The time left shows in the closed notch. With *Focus* on, pop-ups that can wait stay away until the time is up, and the notch then says how many there were.
- **Stopwatch:** on the timer page, with rounds.
- **Reminders:** also on the timer page. Write something like *call home at 5*, *pizza in 20 min* or *gym tomorrow at 7am* and press Enter, or pick a time below. It pops up at that time, stays in the list until you tick it off, and is still there after a restart. If the PC was off or something filled the screen, it comes as soon as it can. It keeps up to 20.
- **Calendar:** the month at a glance, and your next meeting with a *Join* button if you connect Google Calendar, right there on the page. A pop-up comes 30 minutes before and when it starts, and at the times your calendar reminds you.
- **Microphone and camera:** an orange dot in the closed notch while an app uses one of them, and one click to mute every microphone. *Ctrl+Alt+M* can do that too, if you switch it on.
- **Progress line:** a line along the closed notch fills up while a timer runs, and moves while something downloads. Browsers don't tell other programs how large a download is, so it can't show how much is left.
- **Notifications:** messages of other apps slide out of the notch, once you switch that on. You can also let through only those from the Claude app.
- **Sounds:** while the notch runs, notifications have a softer sound of its own instead of Windows' standard one. *Sound of notifications* under *Settings > Pop-ups* has Soft, Glass, Drop, Windows' own or none, and *Volume of notifications* below it makes those of the notch softer than everything else on the PC. A timer or a reminder never gets softer than 40%, so that you don't miss it. When the notch closes, or is uninstalled, Windows' sounds are back. If it was stopped by force, that happens the next time it starts and closes. A sound that you chose yourself in Windows stays, and apps that bring a sound of their own, such as some chat apps, keep it.
- **Note:** a place to jot something down. It's saved as you type, as plain text in `%APPDATA%\FaceUnlock\note.txt`.
- **Desktop clock:** a clock on the desktop, behind your windows, that clicks go through. *Day* has the name of the day in large letters of our own, *Time*, *Stacked* and *Dial* are the other three. Give it one of ten colors, any other from the rainbow slider or picked off the screen, and any size from 50 to 200%, and see right there what it looks like. The part *Place* has a small screen: click a spot on it, or click *Move it* and drag the clock anywhere. It can show the weather and the song below it. With two or more screens, *Its screen* puts it on the main one, another one or all of them, and it comes along when a screen is plugged in or taken away. It only draws once a minute, and screens of the same size share one drawing, so it hardly uses the battery. It is off until you choose one.
- **Wallpapers:** in the last part of the *Desktop* tab, in four kinds: Calm, Anime, Space and Cars, with nine pictures each. Click a card to open it, then a picture to put it on, up to 4K. Only small previews come with the app. The full picture is loaded from the app's GitHub page when you pick it, and kept on your PC. GitHub sees your internet address then, as every website does. The plus at the top is for any picture of your own. *Put my old one back* brings back what you had before.
- **Controls:** the tab right after Home, in three parts. *Main* has volume, brightness, Wi-Fi and Bluetooth on and off, light and dark mode, mute the microphone, stay awake, lock, and your connected Bluetooth devices, and a row for Discord if you have it. *Tools* has screenshot, screen recording, copy text, color picker and the mirror. *PC* shows how busy the processor, the memory, the graphics card and the SSD are, counted like in the Task Manager, and how long the battery lasts. What your PC doesn't have isn't shown. Brightness works on laptops and on monitors that let Windows set it (DDC/CI). With a Bluetooth mouse or keyboard connected, the Bluetooth button opens Windows' own page instead, so that you can't lock yourself out.
- **Disconnect a Bluetooth device:** the button behind its name in Controls. The device stays paired, so you can connect it again in Windows or by switching it on. Windows has no way to disconnect low energy devices, such as many mice, so those have no button.
- **Discord:** in a call there is a small bubble at the left of the closed notch, and one click on it opens the call. The first page has a row with *Mute* and *Deafen* right there, and *Leave* once Discord is connected. *Discord call beside the notch* under *Settings > Pages* switches both off. Outside a call there is a row for it in Controls under *Main*, which can open Discord too. It presses Discord's own shortcuts to mute or deafen you, so there is nothing to set up. *Connect* is optional: with a free Discord application of your own, made in a few steps that the page shows, it also shows the call you're in and who is talking, and can leave the call. You say yes to that in Discord's own window. It reads the call from the Discord on your PC, and goes online only to get and renew that permission at discord.com and to load the pictures of the people in the call from Discord. *Discord in the controls while it runs* under *Settings > Pages* switches it off.
- **Volume of each app:** *Apps* next to the volume in Controls. Each app that has sound gets its own slider, so a game can be quieter than your music. Click an app's picture to mute it. It is the same volume as in Windows' own mixer, so Windows remembers it.
- **Copy text from the screen:** *Copy text* in Controls, or **Ctrl+Alt+T**. The screen freezes, you drag a box over the words, and they are copied, also from pictures, videos and windows that don't let you select. Windows' own text reader does it on your PC, so nothing is sent anywhere and the picture isn't kept. It reads the languages that Windows has text reading for.
- **Record the screen:** *Record* in Controls, or **Ctrl+Alt+R**. While it records, the closed notch shows a red dot and the time. Open it and click *Stop*, or press the keys again. The film goes to your Videos folder as an `.mp4`, with the sound of the PC but never a microphone, and the notch itself isn't in it. It records the screen that the notch is on. Locking the PC, or changing the screen's resolution, ends the recording and keeps it. Turn the sound off under *Settings > General*. It needs Windows 10 version 1903 or newer. Without that, the button isn't there.
- **Pick a color:** *Pick color* in Controls, or **Ctrl+Alt+C**. A magnifying glass follows the pointer, and a click copies the color under it. The arrow keys move it one point at a time. *Settings > General* has HEX, RGB or HSL.
- **Mirror:** your webcam as a mirror, for a quick look before a call. The camera is on only while the mirror is open, and nothing is saved or sent.
- **Claude Code and Codex:** what each session is doing, a word when one is done, and a glow around its bubble. For Claude Code you can also allow or deny its requests and read the whole last answer. You can see how much of your limits is used.
- **Claude light:** a small bubble of its own at the right of the closed notch, always in the same place, while Claude Code or Codex works. Point at it to open its page. It is blue while it works, green when it's done, red when it failed, for instance because your plan's limit was reached, and yellow when it needs you. Green and red go out once you have opened the notch, or after 5 minutes. Pop-ups and the glow use the same colors, and you can change them under *Settings > AI*. For Codex it is only blue or green.
- **Bluetooth:** a pop-up when a device connects or disconnects, with its battery, and its picture in a ring that shows its battery at the right of the closed notch while one is connected. Not every device tells its battery. Then only its picture shows.
- **Pop-ups:** volume changes, a new song, charging, low battery, finished downloads, rain on its way, Caps Lock and Num Lock, and a short animation when your face unlocked the PC.
- **Screens:** *Screen* under *Settings > General* has the main screen, the second one, all of them, or the one with the pointer. Following the pointer, the notch slides out over the edge of one screen and in on the other. On all of them, each screen has the closed notch, and the one you point at opens. When you unplug the second screen, the notch goes to the main one, and it goes back when you plug it in again.
- **Settings:** the gear at the right, or right-click the notch. *Ctrl+Alt+N* opens the notch and *Ctrl+Alt+H* hides it. On a keyboard where Ctrl+Alt with that key types a letter, it's left alone. Colors, fonts, backgrounds, notch or island shape, corners, size, how lively it moves, where it sits (choose left, middle or right and it flows over there), which screen it is on, what each spot shows, and a switch for each part.

It hides while something fills the whole screen. If you closed it or switched off *Start with Windows*, open **FaceNotch - Open the notch** from the Start menu.

**Claude Code:** choose *Connect* on its page. Connecting adds hooks to `.claude/settings.json` in your user folder. Everything else in that file stays, and a copy from before is kept next to it as `settings.json.before-notch`.
Switching it off in the notch's settings, or uninstalling, takes the hooks out again. A request waits in the notch for a minute, then Claude Code asks in its own window.
Requests that are too long to show in full can't be allowed from the notch. Sessions inside WSL aren't seen. Nothing is sent anywhere.
Connecting also shows how much of your limits is used. That goes through Claude Code's status line and has its own switch, *Claude Code's limits*, under *Settings > AI*. If you already have a status line of your own, it keeps working: it is put aside in `.claude/statusline.before-notch.json`, still runs, and comes back when you switch the limits off or uninstall.
The limits come only from Claude Code in a terminal, on a subscription plan. They show after its next answer.

**Codex:** off until you switch it on under *AI*. The notch only reads the session files Codex keeps on this PC. It can't allow or deny Codex's requests.

**Ask Claude:** this needs your own API key from the [Claude Console](https://platform.claude.com/settings/keys). It is paid per question and is separate from a Claude plan. Choose *Get key* under *Settings > AI*: the Claude Console opens, you create a key there and copy it, and the notch takes it from there. If you copied it already, *Get key* saves it right away. It's kept encrypted for your Windows account and taken out of the copy bar.
Your questions and the answers before them go to Anthropic, and nowhere else. *Opus* is the default. *Haiku* is the cheapest. With *Opus*, Anthropic keeps the questions for 30 days.

**Lyrics:** off until you switch them on. The title, artist and length of the song that plays then go to lrclib.net, a free collection of lyrics. Not every song is in it.

**Updates:** At every start, every 3 hours and shortly after you unlock the PC the notch looks on the [app's GitHub page](https://github.com/soccersanskar/face-unlock/releases) for a newer version, and asks whether you want it when there is one. *Update* gets and installs it after Windows asks for permission, and the notch comes back by itself. *Later* leaves a small line on the home page, and it asks again at the next start. It checks that the download is exactly the file on that page. Switch it off under *Settings > General*.

**Weather:** off until you type a town under *Settings > Pages*, such as Paris or Paris, TX, and press Enter or *Set*. The box then shows the town it found and the temperature. With the box empty you can choose *Find me* instead. That asks Windows where this PC is. If Windows doesn't know or isn't allowed to tell, it looks up roughly where your internet address is with ipwho.is, or geojs.io if that fails. They see that address, as every website does, and nothing else about you. If the town is wrong, type yours over it. Only a place rounded to about 10 kilometres is kept and sent, or the middle of the town you typed. A typed town is looked up once at open-meteo.com. It then asks open-meteo.com for the weather there, or the Norwegian weather service (met.no) if that doesn't answer. It looks again every 15 minutes, and warns you when rain is coming within the hour. It also tells you 30 minutes before sunrise and sunset, and dawn and dusk if you switch those on. Those times are worked out on your PC. Each has its own switch under *Settings > Pop-ups*.

**Google Calendar:** choose *Sign in* at the bottom of the calendar page and sign in to Google in your browser. The notch only asks to read the events in your own calendars, never sees your password, and keeps the permission encrypted for your Windows account. *Disconnect* gives it back to Google too. Until Google has reviewed the app it shows a warning first: choose *Advanced* and then the line that goes on to FaceNotch. Only a limited number of people can sign in until then.
If you build it yourself, get a client of the type "Desktop app" from Google, and save its file as `notch/google.json`. Without that file there is only the way below.
**With an address instead:** choose *Use an address*. Google Calendar's settings open in your browser. Sign in if it asks, choose your calendar, then *Integrate calendar*, and copy the *Secret address in iCal format*. The notch sees that you copied it and connects by itself. It waits for a quarter of an hour, and *Open again* starts over.
Whoever has that address can read your calendar, so it's kept encrypted for your Windows account and taken out of the copy bar. The notch can only read with it. It looks every 5 minutes, and Google can take longer to pass on a change.
A work or school account may not offer the address. Calendars of other services with an address ending in `.ics` work too. *Join* only opens links of Google Meet, Zoom, Teams, Webex, Whereby and Jitsi.

**Notifications:** the notch can read them if you allow it in Windows, and *Only in the notch* below that switch keeps Windows' own pop-ups from sliding in at the side as well. They still arrive in Windows' notification center. It uses the switch that Windows has for each app under *Settings > System > Notifications*, and puts every one back when you turn it off, or when the notch closes or is uninstalled. If the notch was stopped by force, that happens the next time it starts and closes. An app that never sent anything before still pops up once. Alarms and Windows Security always do. While something fills the screen the notch is hidden, and what comes then waits in the notification center. If Windows hasn't allowed it yet, its page for that opens, and the switch goes on by itself once you allow it there. *Show what notifications say* can be switched off, for when others can see your screen.

The notch goes online for these things only: the weather, your calendar, lyrics, questions to Claude and Discord once you set them up, a wallpaper when you pick one, and looking for updates.

**Copies and privacy:** copies stay on this PC, in memory, and are gone when the notch closes or the PC restarts. Pinned text is saved, encrypted for your Windows account.
Copies that a password manager marks as private are left out, but a password copied from an ordinary page or document is not. *Clear* empties the bar, and switching it off in settings stops it completely.
Pasting by click doesn't work in windows that run as administrator. There the item is copied, and Ctrl+V pastes it.

## Why it asks for a password and not the PIN
Windows has no supported way for an add-on to sign in with your PIN. It needs the account password, once.
After that your face takes you to the desktop, and your PIN keeps working as before.
- **Microsoft account:** it's the password you use at outlook.com or account.microsoft.com. If it's refused although it's right,
  open Settings > Accounts > Sign-in options and turn off *only allow Windows Hello sign-in for Microsoft accounts*.
- If you change that password later, save the new one in FaceNotch.

## How safe is it?
Treat it as a convenience. It is clearly weaker than Windows Hello or Face ID.
- An infrared camera senses depth or infrared light. A normal webcam sees only a flat picture.
- Three small models check that it sees a real face and not a photo or a screen. **They can be fooled.** In a test with 114 clips of
  photos, phones, tablets and monitors held up to a camera, 19 got through (27 before). On the 30 of them that weren't used to improve it,
  7 got through, before and after. They were other people's clips, most of them filmed with phones, not your webcam.
  A screen or photo gets through when it fills the whole picture, so that no edge shows. That's why a face that fills the picture
  itself, nearer than about 40 cm, doesn't count until it's a little further back.
  **A life-size paper print or mask of your face almost always gets through** (137 of 162 clips).
  A head turn would stop more of them, but unlocking would no longer be just a look.
- A close lookalike, such as a twin, could get in too. In a small test, 10 people were tried against each other's faces and none got in.
- That is the price of unlocking at a glance without an infrared camera. Since 0.5 your face also works right after the PC starts, so
  the same photo could open a PC that was switched off.
- Windows needs your password to unlock, so the app keeps a copy, encrypted by Windows and readable only by Windows itself
  and administrators. Any administrator on the PC could recover it. So could someone who takes the drive, unless BitLocker is on.
- Your face is kept as numbers, not pictures, on this PC only.
- **Who tried to get in:** when someone else's face is turned down at the lock screen, one small picture of that moment is kept, once per visit. The camera has to
  see them for about three seconds. The pictures are encrypted in the same protected folder, never leave this PC, and go after 30 days or when there are more than 24.
  See, delete or switch them off under **Who tried to get in**. They show anyone who sat there, also family or friends, so tell the people you share the PC with.
  Now and then it can be you, if it didn't recognise you.
- Face unlock never uses the internet. The notch does so only for what is listed under *The notch*.

## If the scan gets stuck
Read the line under the title: it says what the scan is waiting for. After 20 seconds a **Copy details** button appears.
It copies numbers only, no pictures. If the wrong camera is showing, choose **Use another camera**.

## Things it does on purpose
- PIN and password always stay on the lock screen.
- After 5 failed scans it pauses until you sign in another way. Someone sitting in front of the PC counts once every 30 seconds, not all the time.
- If your Windows password changes, it deletes its copy and asks you to save the new one. After any refused sign-in it stops until you sign in with your PIN or password.
- It does not work over Remote Desktop or in admin prompts.

## If something goes wrong
- If the face option doesn't react, sign in another way, open FaceNotch and choose **Copy lock screen log**.
  It has times and events only: no names, passwords, pictures or which keys were pressed.
- If the window is empty or black, press Win+R and run `"C:\Program Files\FaceUnlock\FaceUnlock.exe" --software`.
- Sign in with your PIN or password, then open FaceNotch and turn it off, or uninstall it from Windows Settings.
- If the lock screen itself misbehaves, start Windows in Safe Mode (it loads only Microsoft's own password
  sign-in, so have your password ready), open Command Prompt as administrator and run:

      reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}" /f

## Build it
On Linux with .NET 10, mingw-w64 and NSIS: put `yunet.onnx` and `sface.onnx` (from OpenCV Zoo), `minifasnet.onnx` (garciafido/minifasnet-v2-anti-spoofing-onnx on Hugging Face), `minifasnet-se.onnx` (4_0_0_80x80_MiniFASNetV1SE.pth in minivision-ai/Silent-Face-Anti-Spoofing) and `minifas-se.onnx` (models/best/98.20 in facenox/face-antispoof-onnx) in `models/`, then run `./build.sh`. `tools/models.py` makes the half-size `sface.onnx` and turns the MiniFASNetV1SE file into ONNX; `models/SHA256SUMS` has the checksums of the finished files. `tools/landscape.py` draws the two pictures of the setup, `app/scene/night.jpg` and `dawn.jpg`. `./build.sh noai` makes the edition without AI, `./build.sh notch` the one that is only the notch, `./build.sh notch-noai` that one without AI, and `./build.sh face` the one that is only face unlock.
Tests: `tests/provider/run.sh` (needs Wine), `dotnet run --project tests/core`, `tests/ui`, `tests/pill` and `tests/notch`. `tests/pipe` checks under Windows or Wine that the sign-in animation can't hold up an unlock.

## License
FaceNotch is free software under the MIT license. The models, libraries and fonts below have licenses of their own. All of them are in `Licenses.txt`, where the app is installed.
`minifas-se.onnx` was probably trained on CelebA-Spoof, a dataset for non-commercial research only. Check that before you sell anything built on it.

## Credits
OpenCV and SFace (Apache 2.0), MiniFASNet by Minivision AI (Apache 2.0), face-antispoof-onnx by facenox (Apache 2.0), OpenCvSharp (Apache 2.0), YuNet (MIT), .NET (MIT), Avalonia (MIT), SkiaSharp and HarfBuzz (MIT), Inter, Nunito, Space Grotesk, Newsreader, JetBrains Mono, Barlow Condensed, Oxanium, Pixelify Sans and Quicksand (SIL Open Font License 1.1), Ical.Net (MIT), Noda Time (Apache 2.0), Anthropic C# SDK (Apache 2.0). Lyrics by [LRCLIB](https://lrclib.net/). Weather data by [Open-Meteo.com](https://open-meteo.com/) (CC BY 4.0) and [MET Norway](https://api.met.no/) (CC BY 4.0). Where each wallpaper is from is in `notch/walls/SOURCES.md`. Starting from your natural pose and turning in any order is an idea from Glance (MIT); no code was copied.

The letters in the notch are [Inter](https://rsms.me/inter/) unless you choose others. All nine fonts come with the app, cut down to the letters it uses. Their license is `Font licenses.txt` in the `Notch` folder, where the app is installed.
