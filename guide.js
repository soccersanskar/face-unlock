// The setup guide. A step's picture is drawn here, or is a file: fig: '<img src="images/setup/…" alt="…">'
{
const icon = '<img src="images/icon.png" alt="">';
const art = {
  face: '<path d="M34 14h-8a12 12 0 0 0-12 12v8M66 14h8a12 12 0 0 1 12 12v8M34 86h-8a12 12 0 0 1-12-12v-8M66 86h8a12 12 0 0 0 12-12v-8M38 38v9M62 38v9M36 60q14 13 28 0"/>',
  check: '<path d="M26 52l17 17 32-36"/>',
  lock: '<rect x="26" y="45" width="48" height="36" rx="9"/><path d="M35 45V34a15 15 0 0 1 30 0v11"/>',
  key: '<circle cx="35" cy="62" r="15"/><path d="M46 51l28-28M64 33l10 10"/>',
  camera: '<rect x="16" y="32" width="46" height="36" rx="9"/><path d="M62 46l20-11v30l-20-11"/>',
  notch: '<path d="M10 24h16v20a10 10 0 0 0 10 10h28a10 10 0 0 0 10-10V24h16"/>',
  scan: '<circle cx="50" cy="50" r="42" stroke-width="7" stroke-dasharray="1.500 5.100" pathLength="264" stroke="#6b6e76"/><path d="M50 8a42 42 0 0 1 36 63" stroke-width="7" stroke-dasharray="1.500 5.100" stroke="#fff"/><path d="M50 27c-9 0-14 7-14 15s6 17 14 17 14-9 14-17-5-15-14-15ZM27 78c4-10 13-13 23-13s19 3 23 13" stroke-width="3.500"/>',
};
const draw = (n, s = 84) => `<svg width="${s}" height="${s}" viewBox="0 0 100 100" fill="none" stroke="#fff" stroke-width="6" stroke-linecap="${n === 'scan' ? 'butt' : 'round'}" stroke-linejoin="round" aria-hidden="true">${art[n]}</svg>`;
const app = (pic, title, text, button, field) => `<div class="f-app">${draw(pic, pic === 'scan' ? 132 : 84)}<strong>${title}</strong><span>${text}</span>${field ? '<div class="f-field">••••••••</div>' : ''}${button ? `<div class="f-btn f-click">${button}</div>` : ''}</div>`;

const FILE = '%file%';
const windowsOpen = [
  { h: 'Open the file you downloaded', p: `It's called <b>${FILE}</b> and is in your Downloads folder. If your browser says the file isn't often downloaded, choose <b>Keep</b>.`,
    fig: `<div class="f-win"><div class="f-file">${icon}<div><b>${FILE}</b>Open it from your Downloads</div></div><div class="f-row"><span class="f-click">Open file</span></div></div>` },
  { h: 'Get past the Windows warning', p: `Windows warns about apps that aren't signed, and this one isn't. If you trust it, click <b>More info</b>, then <b>Run anyway</b>.`, note: `If Smart App Control blocks it and there is no Run anyway, FaceNotch can't be installed on that PC for now.`,
    fig: `<div class="f-win f-smart"><strong>Windows protected your PC</strong><p>Microsoft Defender SmartScreen prevented an unrecognized app from starting.</p><span class="f-link f-click">More info</span></div><div class="f-win f-smart"><p>App: ${FILE}<br>Publisher: Unknown publisher</p><div class="f-row"><span class="f-click">Run anyway</span><span>Don't run</span></div></div>` },
  { h: 'Let it install', p: `Windows asks if the app may make changes. Choose <b>Yes</b>. FaceNotch then installs and opens by itself.`,
    fig: `<div class="f-win"><p>User Account Control</p><strong>Do you want to allow this app from an unknown publisher to make changes to your device?</strong><p>${FILE}</p><div class="f-row"><span class="f-click">Yes</span><span>No</span></div></div>` },
];
const wide = (alt, name) => `<div class="fig wide" role="img" aria-label="${alt}"><img src="images/setup/windows-${name}.webp" alt="" loading="lazy"></div>`;
const windowsNotch = [
  { h: 'Set up the notch', p: `The notch opens at the top of your screen. Click <b>Set it up</b>. It takes a minute, and you can change everything later.`, pic: wide('The welcome screen of the notch', 'meet-your-notch') },
  { h: 'Make it yours', p: `Pick a font, a color and a shape. The picture at the top shows how it will look. On the next screen you choose what the small notch shows.`, pic: wide('Font, color and shape of the notch', 'make-it-yours') },
  { h: 'Choose what goes in', p: `Tap the pages you want, then the pop-ups you want to get. White means on.`, pic: wide('The pages of the notch', 'whats-inside') },
  { h: 'Add your weather', p: `Type your town, or click <b>Find me</b>. Google Calendar is optional. On the last screen, leave <b>Look for new versions</b> on and click <b>Start using it</b>.`, pic: wide('Weather and calendar', 'weather-and-meetings') },
];
const shot = (alt, ...names) => `<div class="fig photo${names.length > 1 ? ' two' : ''}" role="img" aria-label="${alt}">${names.map(n => `<img src="images/setup/${n}.webp" alt="" loading="lazy">`).join('')}</div>`;
const windowsFace = [
  { h: 'Start the setup', p: `Click <b>Set up my face</b>. Sit where you normally do, with some light on your face.`, pic: shot('The welcome screen', 'windows-face-welcome') },
  { h: 'Look, then turn your head', p: `Look at the camera, then slowly turn your head to one side and then the other, until the line around the picture is closed. This teaches it your face, so later one look is enough.`, pic: shot('The face scan, straight on and with the head turned', 'windows-face-look', 'windows-face-turn') },
  { h: 'Type your Windows password once', p: `Use your password, <b>not your PIN</b>. With a Microsoft account, it's the one for outlook.com. Your PIN keeps working as before.`, pic: shot('The password step', 'windows-face-password') },
  { h: 'Add it to your lock screen', p: `Click <b>Turn on face unlock</b>, then <b>Yes</b> when Windows asks.`, pic: shot('The lock screen step', 'windows-face-lock') },
  { h: 'Try it', p: `Click <b>Lock now and try it</b> and look at the camera. There is nothing to press.`, note: `If it doesn't open, sign in with your PIN or password as always.`, pic: shot('The last screen of the setup', 'windows-face-done') },
];
const macOpen = [
  { h: 'Drag FaceNotch into Applications', p: `Open <b>${FILE}</b> from your Downloads. In the window that opens, drag FaceNotch onto the Applications folder. Then open it from Applications.`, pic: shot('The disk image with FaceNotch and the Applications folder', 'mac-disk-image') },
  { h: 'macOS blocks it, so click Done', p: `macOS says it can't check the app, because it isn't registered with Apple. Click <b>Done</b>, not Move to Trash.`, pic: shot('The message that FaceNotch was not opened', 'mac-not-opened') },
  { h: 'Choose Open Anyway', p: `If you trust it, open <b>System Settings &gt; Privacy &amp; Security</b> and scroll down. Click <b>Open Anyway</b> next to FaceNotch and type your Mac password. You only do this once.`, note: `The button is there for about an hour after you tried to open the app. If it's gone, open FaceNotch once more.`, pic: shot('Privacy and Security in System Settings, with the Open Anyway button', 'mac-open-anyway') },
];
const macFace = [
  { h: 'Start the setup', p: `Click <b>Set up my face</b>.`, pic: shot('The welcome screen', 'mac-welcome') },
  { h: 'Let it see you', p: `Click <b>Continue</b>, and allow the camera when macOS asks.`, pic: shot('The camera step', 'mac-camera') },
  { h: 'Look, then turn your head', p: `Look at the camera and slowly turn your head. This is only for the setup, never for unlocking. When your face is learned, it goes on by itself.`, pic: shot('The face scan, and the check mark when it is done', 'mac-face', 'mac-captured') },
  { h: 'Type your Mac password once', p: `FaceNotch types it for you at the lock screen. It's kept encrypted on this Mac.`, pic: shot('The password step', 'mac-password') },
  { h: 'Let it unlock your Mac', p: `Click <b>Open the settings</b> and switch on FaceNotch in the list. Come back and click <b>I've allowed it, start again</b>. This gives the app a lot of control over your Mac. It uses it to type your password at the lock screen.`, note: `On macOS 27.3 or newer, the settings open System &amp; App Protection Override. Click +, choose FaceNotch, then Override System Protections.`, pic: shot('The permission step, before and after the settings were opened', 'mac-typing', 'mac-typing-help') },
  { h: 'Try it', p: `Click <b>Lock now and try it</b> and look at the camera.`, note: `After a restart, a Mac always wants your password first.`, pic: shot('The last screen of the setup', 'mac-done') },
];
const macNotch = { h: 'Start the notch', p: `Click <b>Start</b>, then point at the top of the screen. The notch opens. The gear at its right has all the settings.`, pic: shot('The only setup screen of this edition', 'mac-notch-only') };

const steps = {
  windows: { full: [...windowsOpen, ...windowsFace, ...windowsNotch], noai: [...windowsOpen, ...windowsFace, ...windowsNotch], notch: [...windowsOpen, ...windowsNotch] },
  mac: { full: [...macOpen, ...macFace], noai: [...macOpen, ...macFace], notch: [...macOpen, macNotch] },
};
const names = { windows: 'Windows', mac: 'Mac', full: 'Everything', noai: 'Without AI', notch: 'Only the notch' };
const fileNames = { windows: { full: 'FaceUnlockSetup.exe', noai: 'FaceUnlockSetup-NoAI.exe', notch: 'FaceNotchSetup-NotchOnly.exe' }, mac: { full: 'FaceNotch-Mac.dmg', noai: 'FaceNotch-Mac-NoAI.dmg', notch: 'FaceNotch-Mac-NotchOnly.dmg' } };

window.FaceNotchGuide = {
  has: (s, e) => !!steps[s]?.[e],
  html(s, e, started) {
    const link = (to, on, name) => `<a href="#setup-${to}"${on ? ' aria-current="true"' : ''}>${name}</a>`;
    const again = `<a href="${FaceNotchDownloads.files[s][e].url}" data-again>`;
    return `<div class="wrap"><a class="back" href="download.html">‹ All downloads</a>
      <h1 tabindex="-1">Set up FaceNotch on ${s === 'mac' ? 'your Mac' : 'Windows'}</h1>
      <p class="status">${started ? `Your download is starting. ${again}Download it again</a> if nothing happens.` : `${again}Download the file</a> first, if you haven't yet.`}${s === 'windows' && e !== 'notch' ? ' Before you start, make sure you know your Windows password, not just your PIN.' : ''}</p>
      <nav class="pick" aria-label="Choose your version"><div>${['windows', 'mac'].map(x => link(`${x}-${e}`, x === s, names[x])).join('')}</div><div>${['full', 'noai', 'notch'].map(x => link(`${s}-${x}`, x === e, names[x])).join('')}</div></nav>
      <ol class="steps">${steps[s][e].map(x => `<li><div><h2>${x.h}</h2><p>${x.p}</p>${x.note ? `<p class="note">${x.note}</p>` : ''}</div>${x.pic || `<div class="fig" aria-hidden="true">${x.fig}</div>`}</li>`).join('').replaceAll(FILE, fileNames[s][e])}</ol>
      <div class="done"><h2>That's it</h2><p>${s === 'mac' && e !== 'notch' ? 'Point at the top of the screen to open the notch. ' : ''}${e === 'full' ? 'Want the AI parts? Open the notch, go to its AI page and connect Claude Code. ' : ''}Stuck somewhere? <a href="${FaceNotchDownloads.releases.replace('releases', 'issues')}">Tell us on GitHub</a> which step it was.</p></div></div>`;
  },
};
}
