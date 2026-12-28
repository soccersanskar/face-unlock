# FaceNotch for Mac

A notch with music, controls, search, a calendar, copies, a shelf, a timer, reminders and a note, and, if you like, face unlock for the lock screen. Native Swift, for Apple silicon and macOS 14 or later.

There are five editions, built from the same source:

- **Full**: a light for Claude Code, its requests and limits, Codex, and Ask Claude with your own API key.
- **Full, no AI features**: compiled with `-D NOAI`, has none of that and disconnects from Claude Code if the other edition was there before.
- **Only notch**: compiled with `-D NOTCHONLY`, has no face unlock. It never asks for your password. The AI parts are off until you switch on "Claude and Codex" in its settings.
- **Only notch, no AI features**: compiled with both, `-D NOTCHONLY -D NOAI`.
- **Only face unlock**: compiled with `-D FACEONLY`, has no notch and asks for nothing that only the notch needs.

All have the same place and name, so installing one replaces the other and keeps your settings. The ones with face unlock also keep your face; macOS asks for your Mac password once after every update or change, because the app isn't signed through Apple. The two with only the notch never ask. They delete the stored password, faces, pictures of strangers and an API key from another edition, and give back the permissions that only face unlock needed. After changing back, open the settings and click "Finish the setup".

Each edition comes as a disk image. macOS stops the first opening, because Apple doesn't know who made it; the window of the disk image shows the way through System Settings > Privacy & Security > Open Anyway.

When it starts, the app asks GitHub for a newer version (a switch in the settings turns that off) and offers it in the notch. It checks the file against the sum on the release page, and installs it only if it's signed with the same key as the app itself, newer and of the same edition.

**Locked apps** (the editions with face unlock): chosen apps are covered when they come to the front and open for your face or the password of this Mac. They're added under Face unlock in the settings. It is a privacy lock for someone who sits down at your unlocked Mac, not encryption: someone who knows how can end FaceNotch in Activity Monitor. A website inside a browser can't be locked alone, so lock the browser.

After the setup, a short walkthrough goes through everything that edition has, in the notch itself. After an update, "See what's new" does the same for what came since the version before. Both can be opened again, under About in the settings. The steps are in `Sources/Guide.swift`, each with the version it came in.

The weather goes online only once a town is chosen, and sends nothing but the place. The stocks widget needs your own free key from twelvedata.com, kept encrypted with a key in the keychain. It asks api.twelvedata.com only while it is on the desktop, sending your key with the symbol of each stock, or with what you type into its search; clicking a stock opens its page at finance.yahoo.com (or a Google search for one listed outside the United States). Lyrics are off until you switch them on, and then send the names of song and singer to lrclib.net.

**Discord calls:** with notifications on (they need Accessibility), Discord's banner for a call that's coming in shows in the notch as a card, and a click opens Discord. It can't be answered from the notch. The call wording is recognized in English only; any other Discord banner shows as an ordinary notification, which opens Discord too.

Voice commands are heard by macOS' own speech recognition, on this Mac only (`requiresOnDeviceRecognition`); where that isn't there, the notch says so. The microphone opens after the mic button or ⌃⌥/ (or ⌃⌥⇧V) and closes after one command. What's understood is in `Sources/SpokenMatch.swift`, which needs nothing of macOS. macOS lets no app switch Focus, so that runs two shortcuts of your own, "FaceNotch Focus On" and "FaceNotch Focus Off".

Mail shows in the notch with its sender and subject, never the text. It comes from the banners of Mail, Outlook, Thunderbird and web mail. A Gmail, iCloud or Yahoo account can be added as well, with an app password. Such a password can open the whole mailbox; FaceNotch opens the inbox for reading only, asks only for sender and subject, keeps the password encrypted on this Mac and sends it nowhere but to the mail server. It can be revoked at any time, and Remove deletes it.

macOS asks for a permission only when something needs it: the microphone and speech recognition for the first voice command, Bluetooth for Disconnect, the camera for the mirror, calendars for your meetings, the sound of this Mac for bars that follow the music, and Accessibility for pasting with a click and for showing other apps' notifications. macOS lets no app replace its own banners and volume sign, so those stay. The calendar page can also sign in with Google: your browser opens Google's own page, and FaceNotch only gets to read your events. That button needs a Google client of your own when you build the app yourself (`GOOGLE_CLIENT`, the contents of the file Google gives out for a desktop app); without one, the page takes a calendar's address.

Discord goes online only if you connect it, with a free Discord application of your own. Then FaceNotch asks Discord for a pass, keeps it sealed on this Mac, and loads the pictures of the people in your call. Mute and deafen without connecting only press Discord's own shortcuts. Send to phone opens a small server in your own network while its code is on, and ends it after 10 minutes; nothing goes to the internet.

- `Sources/`: the app. `Checks.swift` holds the tests (`--test`), pictures of every screen (`--shots`), the icon (`--icon`) and what's behind the app in the disk image (`--cover`).
- `tools/build.sh` builds all editions, `tools/models.py` gets and converts the face models, `tools/fonts.py` gets two of the fonts, `tools/dmg.py` makes the disk images. `SIGN` names a certificate from your keychain, without it the app is signed for this Mac only.
- `tools/lock-test.sh` records the screen and locks the Mac it runs on, so only use it on a machine for testing.
- `Sources/Scene.swift` draws the setup: a landscape in the night, with a sunrise when a face opens the Mac. `tools/person/` is somebody who doesn't exist, drawn by a computer, for the pictures of it.
