// The setup guide: one step at a time on a drawn screen, where a pointer shows what to click.
// A step's scene is one picture or several in a row. at: the spot to click, in percent of the picture (left, top, width, height).
{
const icon = '<img src="images/icon.png?v=fn" alt="">';
const pic = (name, at, kind = 'win') => ({ html: `<img class="g-${kind}" src="images/setup/${name}.webp" alt="">`, at });
const face = (name, at) => pic('windows-face-' + name, at), mac = (name, at) => pic('mac-' + name, at, 'mac'), notch = (name, at) => pic('windows-' + name, at, 'top');
const panel = (name, at) => pic('windows-' + name, at, 'top g-exact'), sheet = (name, at) => pic('mac-' + name, at, 'top g-small');
const win = (html, kind = '') => ({ html: `<div class="f-win ${kind}">${html}</div>` });

const FILE = '%file%';
const chooser = (where) => ({ h: 'Choose your version', p: `The setup asks <b>Which FaceNotch do you want?</b> Full is already picked, and the others are fetched by the setup. Pick one, then click <b>Install</b>.`, scene: [{ html: '<img class="g-win" src="images/setup/windows-chooser.webp" alt="">', at: [7.4, 79.6, 85, 8.6] }] });
const windowsOpen = [
  { h: 'Open the file you downloaded', p: `It's called <b>${FILE}</b> and is in your Downloads folder. If your browser says the file isn't often downloaded, choose <b>Keep</b>.`,
    scene: [win(`<div class="f-file">${icon}<div><b>${FILE}</b>Open it from your Downloads</div></div><div class="f-row"><span class="f-click">Open file</span></div>`)] },
  { h: 'Get past the Windows warning', p: `Windows warns about apps that aren't signed, and this one isn't. If you trust it, click <b>More info</b>, then <b>Run anyway</b>.`, note: `If Smart App Control blocks it and there is no Run anyway, FaceNotch can't be installed on that PC for now.`,
    scene: [
      win(`<strong>Windows protected your PC</strong><p>Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.</p><span class="f-link f-click">More info</span><div class="f-row"><span>Don't run</span></div>`, 'f-smart'),
      win(`<strong>Windows protected your PC</strong><p>Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.</p><p>App: ${FILE}<br>Publisher: Unknown publisher</p><div class="f-row"><span class="f-click">Run anyway</span><span>Don't run</span></div>`, 'f-smart'),
    ] },
  { h: 'Let it install', p: `Windows asks if the app may make changes. Choose <b>Yes</b>.`,
    scene: [win(`<p>User Account Control</p><strong>Do you want to allow this app from an unknown publisher to make changes to your device?</strong><p>${FILE}</p><div class="f-row"><span class="f-click">Yes</span><span>No</span></div>`)] },
  chooser(),
];
const skip = ` You can also click <b>Not now</b>.`;
const perms = faceToo => [
  ...(faceToo ? [{ h: 'Allow the camera', p: `Click <b>Allow</b>. The notch uses it for face unlock and the mirror. Pictures are checked on this PC and never uploaded.${skip}`, note: `A stranger's picture is kept on your PC for 30 days. You can switch that off.`, scene: [panel('perm-camera', [51.8, 77.3, 24.9, 11])] }] : []),
  { h: 'Show messages in the notch', p: `Click <b>Allow</b> to see other apps' messages in the notch. They are never saved or sent, and those apps' own pop-ups are held back.${skip}`, scene: [panel('perm-notifications', [51.8, 77.3, 24.9, 11])] },
  { h: 'Weather where you are', p: `Click <b>Allow</b> for your weather. Your position, rounded to about 1 km, goes to a weather service. If Windows can't find you, your internet address is used.${skip}`, note: `You can type your town instead.`, scene: [panel('perm-location', [51.8, 77.3, 24.9, 11])] },
  { h: 'Google Calendar, if you want', p: `Click <b>Sign in</b> to see your events. It can only read them.${skip}`, note: `Google hasn't reviewed the app yet. If it warns you, click Advanced, then Go to FaceNotch.`, scene: [panel('perm-calendar', [51.8, 77.3, 24.9, 11])] },
];
const windowsNotch = faceToo => [
  { h: 'Set up the notch', p: `The notch opens at the top of your screen. Click <b>Set it up</b>. You can change everything later.`, scene: [panel('meet-your-notch', [23.1, 76.9, 24.9, 15.1])] },
  { h: 'Make it yours', p: `Pick a font, a color and a shape, then click <b>Next</b>.`, scene: [panel('make-it-yours', [68.2, 85, 25.2, 10.6])] },
  { h: 'Choose what goes in', p: `Tap what you'd like to have. White means on.`, scene: [panel('whats-inside', [68.2, 83.7, 25.2, 11.5])] },
  ...perms(faceToo),
  { h: 'Let it show you around', p: `FaceNotch now walks you through the notch, one short step at a time. Click <b>Next</b>, or <b>Skip</b> if you'd rather look around yourself.`, note: `You can open it again under Settings, General.`, scene: [panel('tour-1', [75.6, 88.7, 17.7, 8.3]), panel('tour-2')] },
];
const windowsFace = [
  { h: 'Start the setup', p: `Click <b>Start</b>. Sit where you normally do, with some light on your face.`, scene: [face('welcome', [7.8, 75.4, 84.2, 12.9])] },
  { h: 'Pick your camera', p: `With more than one camera, choose the one you sit in front of and click <b>Continue</b>. With only one, you won't see this.`, note: `If Windows has the camera switched off, the setup says so. Click <b>Open</b> and switch it on.`, scene: [face('camera', [7.8, 78.6, 84.2, 7.6])] },
  { h: 'Look, then turn your head', p: `Look at the camera, then slowly turn your head to one side and then the other, until the marks around your face are lit. This teaches it your face, so later one look is enough.`, scene: [face('look')] },
  { h: 'Type your Windows password once', p: `Use your password, <b>not your PIN</b>. It's kept encrypted on this PC so your face can sign you in. Your PIN keeps working.`, scene: [face('password', [7.8, 71.1, 84.2, 10.3])] },
  { h: 'Add it to your lock screen', p: `Click <b>Turn on face unlock</b>, then <b>Yes</b> when Windows asks.`, note: `A good photo or video of you could still fool a webcam.`, scene: [face('lock', [7.8, 70.5, 84.2, 10.5])] },
  { h: 'Try it', p: `Press <b>Windows + L</b> to lock your PC, then look at the camera. The lock springs open and you're in.`, note: `If it doesn't open, sign in with your PIN or password as always.`, scene: [face('done'), notch('face-try')] },
];
// with the notch, the last page of the face setup leads on to it
const windowsBoth = [...windowsFace.slice(0, -1), { ...windowsFace.at(-1), p: windowsFace.at(-1).p + ` Then click <b>Set up your notch</b>.`, scene: [notch('face-try'), face('done', [7.8, 67.5, 84.2, 10.8])] }];
const macOpen = [
  { h: 'Drag FaceNotch into Applications', p: `Open <b>${FILE}</b> and drag FaceNotch onto the Applications folder. <b>Do this first</b>, then open it from Applications, not from this window.`, scene: [mac('disk-image', [65, 27, 19, 23])] },
  { h: 'Open it from Applications', p: `Open your <b>Applications</b> folder and double-click <b>FaceNotch</b>.`, scene: [win(`<div class="f-file">${icon}<div><b>FaceNotch</b>In your Applications folder</div></div><div class="f-row"><span class="f-click">Double-click</span></div>`)] },
  { h: 'macOS blocks it, so click Done', p: `macOS says it can't check the app, because it isn't registered with Apple. Click <b>Done</b>, not Move to Trash.`, scene: [mac('not-opened', [6, 85, 88, 9.5])] },
  { h: 'Choose Open Anyway', p: `You only need this the first time. If you trust it, open <b>System Settings &gt; Privacy &amp; Security</b> and scroll down. Click <b>Open Anyway</b> next to FaceNotch and type your Mac password.`, note: `Nothing happens after that? Close System Settings and see if FaceNotch is behind it. Still nothing? Restart your Mac and open FaceNotch from Applications again. If the Open Anyway button is gone, open FaceNotch once more.`, scene: [mac('open-anyway', [81, 65, 15, 4.5])] },
  { h: 'Choose your version', p: `The setup asks <b>Choose your FaceNotch</b>. Pick one and click <b>Continue</b>. Full is already picked, and the app fetches any other one itself.`, scene: [mac('choose', [5, 85.8, 89.7, 9.1])] },
];
const macFace = [
  { h: 'Start the setup', p: `Click <b>Continue</b>.`, scene: [sheet('welcome', [51.9, 79.6, 41.9, 13])] },
  { h: 'Allow the camera', p: `Click <b>Allow camera</b>, and allow it when macOS asks. It's for unlocking, the setup and the mirror. It never records video or sends pictures anywhere.`, note: `With Not now, face unlock stays off.`, scene: [sheet('camera', [51.9, 80.4, 41.9, 12.5])] },
  { h: 'Slowly turn your head', p: `Look at the camera and turn your head slowly to one side, then the other. It goes on by itself.`, scene: [sheet('face'), sheet('captured')] },
  { h: 'Name your face', p: `Type a name and click <b>Continue</b>. You can add more faces later.`, scene: [sheet('name', [51.9, 75.5, 41.9, 15.7])] },
  { h: 'Type your Mac password once', p: `Type it and click <b>Continue</b>. FaceNotch types it for you at the lock screen. It's kept encrypted on this Mac.`, scene: [sheet('password', [51.9, 77, 41.9, 13.6])] },
  { h: 'Switch on Accessibility', p: `Click <b>Open System Settings</b> and switch on FaceNotch under <b>Accessibility</b>. It needs this to type your password at the lock screen. It never records what you type.`, note: `Accessibility gives an app a lot of control over your Mac. On macOS 27.3 or newer, the settings open System &amp; App Protection Override. Click +, choose FaceNotch, then Override System Protections.`, scene: [sheet('accessibility', [51.9, 80.3, 42.1, 12.6])] },
];
const macNotch = [
  { h: 'Pick a look', p: `Black, glass or gradient. Click <b>Continue</b>. There is much more in Settings.`, scene: [sheet('look', [51.9, 79.6, 41.9, 13])] },
  { h: 'Choose what goes in', p: `Click to switch things on or off, then <b>Finish</b>. Anything that needs another permission asks only when you switch it on.`, scene: [sheet('inside', [51.9, 81, 41.9, 12.1])] },
];
const macDone = { h: 'You’re all set', p: `Click <b>Done</b>.`, scene: [sheet('done', [6, 79.6, 87.8, 13])] };

const macTour = { h: 'Let it show you around', p: `FaceNotch then walks you through the notch, one short step at a time. Click <b>Next</b>, or <b>Skip</b> if you'd rather look around yourself.`, scene: [sheet('tour', [81.4, 87.6, 13.6, 7.1])] };

const steps = {
  windows: { full: [...windowsOpen, ...windowsBoth, ...windowsNotch(true)], noai: [...windowsOpen, ...windowsBoth, ...windowsNotch(true)], notch: [...windowsOpen, ...windowsNotch(false)], notchnoai: [...windowsOpen, ...windowsNotch(false)], face: [...windowsOpen, ...windowsFace] },
  mac: { full: [...macOpen, ...macFace, ...macNotch, macDone, macTour], noai: [...macOpen, ...macFace, ...macNotch, macDone, macTour], notch: [...macOpen, ...macNotch, macDone, macTour], notchnoai: [...macOpen, ...macNotch, macDone, macTour], face: [...macOpen, ...macFace, macDone] },
};
const names = { windows: 'Windows', mac: 'Mac', full: 'Full', notch: 'Only notch', face: 'Only face unlock' };
const fileNames = { windows: 'FaceUnlockSetup.exe', mac: 'FaceNotch-Mac.dmg' }; // one download each: the setup asks which version

const onlyNotch = e => e.startsWith('notch');
// Without AI the steps are the same, so those two editions share a button with the ones that have it
const kind = e => ({ noai: 'full', notchnoai: 'notch' })[e] || e;
// The last page is not a step: it says that it's done, with the notch as it will look
const end = (s, e) => ({ h: `That's it`, p: `${onlyNotch(e) ? 'The notch is at the top of your screen. Point at it and it opens.' : `Lock your ${s === 'mac' ? 'Mac' : 'PC'} and look at the camera.${e === 'face' ? '' : ' The notch opens when you point at the top of the screen.'}`}${e === 'full' ? ' For the AI parts, open its AI page and connect Claude Code.' : ''}`, note: `Stuck somewhere? <a href="guide.html#help">See what helps</a>, or <a href="${FaceNotchDownloads.releases.replace('releases', 'issues')}">tell us on GitHub</a> which step it was.`,
  scene: [{ html: `<div class="g-pop"><svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2.400" stroke-linecap="round" stroke-linejoin="round"><path d="m5 12.500 4.800 4.800L19 7.500"/></svg>${onlyNotch(e) ? 'Ready' : 'Face unlock is on'}</div>` }] });
const list = (s, e) => [...steps[s][e], end(s, e)];

const arrow = d => `<svg viewBox="0 0 20 20" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.200" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${d}"/></svg>`;
const still = matchMedia('(prefers-reduced-motion: reduce)');
let stop = () => {};

window.FaceNotchGuide = {
  has: (s, e) => !!steps[s]?.[e],
  html(s, e, started) {
    const link = (to, on, name) => `<a href="#setup-${to}"${on ? ' aria-current="true"' : ''}>${name}</a>`;
    const again = `<a href="${FaceNotchDownloads.files[s].full.url}" data-again>`;
    return `<div class="wrap">
      <div class="g-head"><h1 tabindex="-1">Set up FaceNotch</h1>
      <nav class="pick" aria-label="Choose your version"><div>${['windows', 'mac'].map(x => link(`${x}-${e}`, x === s, names[x])).join('')}</div><div>${['full', 'notch', 'face'].map(x => link(`${s}-${x}`, x === kind(e), names[x])).join('')}</div></nav></div>
      <p class="status">${started ? `Your download is starting. ${again}Download it again</a> if nothing happens.` : `${again}Download the file</a> first, if you haven't yet.`}${s === 'windows' && !onlyNotch(e) ? ' You need your Windows password, not just your PIN.' : ''}${kind(e) !== e ? ' This is the version with no AI features.' : e !== 'face' ? ' The steps are the same with no AI features.' : ''}</p>
      <div class="g-play">
        <div class="g-screen" aria-hidden="true"><div class="g-scene"></div><div class="g-ring"></div><svg class="g-cursor" viewBox="0 0 24 24" width="30" height="30"><path d="M5 2.500v17l4.600-4.200 2.800 6.200 3-1.400-2.800-6 6.200-.400Z" fill="#000" stroke="#fff" stroke-width="1.500" stroke-linejoin="round"/></svg></div>
        <div class="g-side"><ol class="g-dots">${list(s, e).map((x, i) => `<li><button type="button" aria-label="Step ${i + 1}: ${x.h.replace(/<[^>]*>/g, '')}"></button></li>`).join('')}</ol>
          <div class="g-text" aria-live="polite"></div>
          <div class="g-go"><button type="button" class="g-back" aria-label="Back">${arrow('M12.500 4 6.500 10l6 6')}</button><button type="button" class="pill g-next">Next</button></div>
        </div>
      </div></div>`;
  },
  // Shows step n (from 0) of the guide that is on the page now, and calls moved(n) at every change
  play(box, s, e, n, moved) {
    stop();
    const all = list(s, e), $ = q => box.querySelector(q);
    const screen = $('.g-screen'), scene = $('.g-scene'), ring = $('.g-ring'), cursor = $('.g-cursor'), text = $('.g-text'), next = $('.g-next'), back = $('.g-back');
    const dots = [...box.querySelectorAll('.g-dots button')];
    let at = -1, waits = [];
    const later = (ms, f) => waits.push(setTimeout(f, ms));
    const drop = () => { waits.forEach(clearTimeout); waits = []; };
    stop = drop;
    // where to click, in pixels of the screen
    const spot = (el, beat) => {
      const S = screen.getBoundingClientRect(), hit = beat.at ? el : el.querySelector('.f-click');
      if (!hit) return null;
      const r = hit.getBoundingClientRect(), a = beat.at || [0, 0, 100, 100], k = S.width / screen.offsetWidth || 1;
      return { x: (r.left - S.left + r.width * a[0] / 100) / k, y: (r.top - S.top + r.height * a[1] / 100) / k, w: r.width * a[2] / 100 / k, h: r.height * a[3] / 100 / k };
    };
    function place(b) {
      const beat = all[at].scene[b], el = scene.lastElementChild?.firstElementChild, p = el && spot(el, beat);
      if (!p) return null;
      ring.style.cssText = `left:${p.x - 5}px;top:${p.y - 5}px;width:${p.w + 10}px;height:${p.h + 10}px;border-radius:${beat.at ? Math.min(p.h / 2 + 5, 26) : 9}px`;
      cursor.style.transform = `translate(${p.x + p.w * .62}px,${p.y + p.h * .55}px)`;
      return p;
    }
    let beatNow = 0;
    function beat(b) {
      beatNow = b;
      const { html } = all[at].scene[b], old = [...scene.children], layer = document.createElement('div');
      layer.className = 'g-layer'; layer.innerHTML = html.replaceAll(FILE, fileNames[s]);
      scene.append(layer);
      ring.classList.remove('on'); cursor.classList.remove('press');
      if (still.matches) old.forEach(o => o.remove());
      else {
        const same = b > 0, top = layer.firstElementChild.matches('.g-top,.g-pop');
        layer.animate([{ opacity: same ? 0 : 0, transform: same ? 'none' : top ? 'translateY(-60%)' : 'translateY(34px) scale(.97)' }, { opacity: 1, transform: 'none' }], { duration: same ? 260 : 620, easing: 'cubic-bezier(.22,1,.36,1)' });
        old.forEach(o => { o.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 220, delay: same ? 120 : 0, fill: 'forwards' }).onfinish = () => o.remove(); });
      }
      const more = all[at].scene.length > b + 1, img = layer.querySelector('img[class]');
      const mine = at, go = () => {
        if (at !== mine) return; // the picture came after the next step was opened
        if (still.matches) { const p = place(b); cursor.classList.remove('on'); ring.classList.toggle('on', !!p); if (more) later(2600, () => beat(b + 1)); return; }
        later(700, () => {
          const p = place(b); cursor.classList.toggle('on', !!p);
          if (!p) return more && later(1500, () => beat(b + 1));
          later(850, () => { cursor.classList.add('press'); ring.classList.add('on'); });
          later(1100, () => cursor.classList.remove('press'));
          if (more) later(1700, () => beat(b + 1));
        });
      };
      img && !img.complete ? img.decode().then(() => layer.isConnected && go(), go) : go();
    }
    function show(i, quiet) {
      const last = i === all.length - 1;
      drop(); at = i;
      const x = all[i];
      text.innerHTML = `<p class="g-count">${last ? 'Done' : `Step ${i + 1} of ${all.length - 1}`}</p><h2>${x.h}</h2><p>${x.p}</p>${x.note ? `<p class="note">${x.note}</p>` : ''}`.replaceAll(FILE, fileNames[s]);
      if (!still.matches && !quiet) text.animate([{ opacity: 0, transform: 'translateY(10px)' }, { opacity: 1, transform: 'none' }], { duration: 420, easing: 'cubic-bezier(.22,1,.36,1)' });
      dots.forEach((d, k) => { d.classList.toggle('past', k <= i); k === i ? d.setAttribute('aria-current', 'step') : d.removeAttribute('aria-current'); });
      back.disabled = !i; next.textContent = last ? 'Start over' : i === all.length - 2 ? 'Finish' : 'Next';
      beat(0); moved(i);
      for (const y of all[i + 1]?.scene || []) { const m = y.html.match(/src="([^"]+)"/); if (m) new Image().src = m[1]; }
    }
    const step = d => { const i = at + d; show(i >= all.length ? 0 : Math.max(0, i)); };
    next.onclick = () => step(1); back.onclick = () => { step(-1); if (back.disabled) next.focus({ preventScroll: true }); };
    ring.onclick = () => all[at].scene.length > beatNow + 1 ? (drop(), beat(beatNow + 1)) : step(1); // clicking the real button works too
    dots.forEach((d, i) => { d.onclick = () => show(i); });
    box.onkeydown = k => { if (k.target.closest('.pick')) return; if (k.key === 'ArrowRight' && at < all.length - 1) step(1); if (k.key === 'ArrowLeft' && at) step(-1); };
    new ResizeObserver(() => { if (at >= 0) place(beatNow); }).observe(screen);
    show(Math.min(n, all.length - 1), true);
  },
};
}
