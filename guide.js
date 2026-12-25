// The setup guide: one step at a time on a drawn screen, where a pointer shows what to click.
// A step's scene is one picture or several in a row. at: the spot to click, in percent of the picture (left, top, width, height).
{
const icon = '<img src="images/icon.png" alt="">';
const pic = (name, at, kind = 'win') => ({ html: `<img class="g-${kind}" src="images/setup/${name}.webp" alt="">`, at });
const face = (name, at) => pic('windows-face-' + name, at), mac = (name, at) => pic('mac-' + name, at, 'mac'), notch = (name, at) => pic('windows-' + name, at, 'top');
const win = (html, kind = '') => ({ html: `<div class="f-win ${kind}">${html}</div>` });

const FILE = '%file%';
const windowsOpen = [
  { h: 'Open the file you downloaded', p: `It's called <b>${FILE}</b> and is in your Downloads folder. If your browser says the file isn't often downloaded, choose <b>Keep</b>.`,
    scene: [win(`<div class="f-file">${icon}<div><b>${FILE}</b>Open it from your Downloads</div></div><div class="f-row"><span class="f-click">Open file</span></div>`)] },
  { h: 'Get past the Windows warning', p: `Windows warns about apps that aren't signed, and this one isn't. If you trust it, click <b>More info</b>, then <b>Run anyway</b>.`, note: `If Smart App Control blocks it and there is no Run anyway, FaceNotch can't be installed on that PC for now.`,
    scene: [
      win(`<strong>Windows protected your PC</strong><p>Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.</p><span class="f-link f-click">More info</span><div class="f-row"><span>Don't run</span></div>`, 'f-smart'),
      win(`<strong>Windows protected your PC</strong><p>Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.</p><p>App: ${FILE}<br>Publisher: Unknown publisher</p><div class="f-row"><span class="f-click">Run anyway</span><span>Don't run</span></div>`, 'f-smart'),
    ] },
  { h: 'Let it install', p: `Windows asks if the app may make changes. Choose <b>Yes</b>. FaceNotch then installs and opens by itself.`,
    scene: [win(`<p>User Account Control</p><strong>Do you want to allow this app from an unknown publisher to make changes to your device?</strong><p>${FILE}</p><div class="f-row"><span class="f-click">Yes</span><span>No</span></div>`)] },
];
const windowsNotch = [
  { h: 'Set up the notch', p: `The notch opens at the top of your screen. Click <b>Set it up</b>. It takes a minute, and you can change everything later.`, scene: [notch('meet-your-notch', [23.5, 73, 25, 14])] },
  { h: 'Make it yours', p: `Pick a font, a color and a shape. The picture at the top shows how it will look. On the next screen you choose what the small notch shows.`, scene: [notch('make-it-yours', [64.5, 77.1, 25.5, 9.3])] },
  { h: 'Choose what goes in', p: `Tap the pages you want, then the pop-ups you want to get. White means on.`, scene: [notch('whats-inside', [64.5, 74.1, 25.5, 11.6])] },
  { h: 'Add your weather', p: `Type your town, or click <b>Find me</b>. Google Calendar is optional. On the last screen, leave <b>Look for new versions</b> on and click <b>Start using it</b>.`, scene: [notch('weather-and-meetings', [64.5, 74.1, 25.5, 11.6])] },
  { h: 'Let it show you around', p: `FaceNotch now walks you through the notch, one short step at a time. Click <b>Next</b>, or <b>Skip</b> if you'd rather look around yourself.`, note: `You can open it again under Settings, General.`, scene: [notch('tour-1', [71.5, 78, 18.5, 10.3]), notch('tour-2')] },
];
const windowsFace = [
  { h: 'Start the setup', p: `Click <b>Start</b>. Sit where you normally do, with some light on your face.`, scene: [face('welcome'), face('sunrise'), face('open', [7.7, 88.5, 84.6, 7.3])] },
  { h: 'Look, then turn your head', p: `Look at the camera, then slowly turn your head to one side and then the other, until all the marks under your chin are lit. This teaches it your face, so later one look is enough.`, scene: [face('look'), face('turn'), face('turn2'), face('you')] },
  { h: 'Type your Windows password once', p: `Use your password, <b>not your PIN</b>. With a Microsoft account, it's the one for outlook.com. Your PIN keeps working as before.`, scene: [face('password', [7.7, 82, 84.6, 7.3])] },
  { h: 'Add it to your lock screen', p: `Click <b>Turn on face unlock</b>, then <b>Yes</b> when Windows asks.`, scene: [face('lock', [7.7, 82, 84.6, 7.3])] },
  { h: 'Try it', p: `Click <b>Lock now and try it</b> and look at the camera. There is nothing to press.`, note: `If it doesn't open, sign in with your PIN or password as always.`, scene: [face('done', [7.7, 74.2, 84.6, 7.3])] },
];
const macOpen = [
  { h: 'Drag FaceNotch into Applications', p: `Open <b>${FILE}</b> and drag FaceNotch onto the Applications folder. <b>Do this first</b>, then open it from Applications, not from this window.`, scene: [mac('disk-image', [65, 27, 19, 23])] },
  { h: 'macOS blocks it, so click Done', p: `macOS says it can't check the app, because it isn't registered with Apple. Click <b>Done</b>, not Move to Trash.`, scene: [mac('not-opened', [6, 85, 88, 9.5])] },
  { h: 'Choose Open Anyway', p: `If you trust it, open <b>System Settings &gt; Privacy &amp; Security</b> and scroll down. Click <b>Open Anyway</b> next to FaceNotch and type your Mac password. You only do this once.`, note: `Nothing happens after that? Close System Settings and see if FaceNotch is behind it. Still nothing? Restart your Mac and open FaceNotch from Applications again. If the Open Anyway button is gone, open FaceNotch once more.`, scene: [mac('open-anyway', [81, 65, 15, 4.5])] },
];
const macFace = [
  { h: 'Start the setup', p: `Click <b>Start</b>.`, scene: [mac('welcome', [7.4, 83.2, 84.6, 7.3])] },
  { h: 'Let it see you', p: `Click <b>Continue</b>, and allow the camera when macOS asks.`, scene: [mac('camera', [7.4, 87.7, 84.6, 7.3])] },
  { h: 'Look, then turn your head', p: `Look at the camera and slowly turn your head. This is only for the setup, never for unlocking. Then look at the camera once more, to see that it knows you.`, scene: [mac('face'), mac('try')] },
  { h: 'Type your Mac password once', p: `FaceNotch types it for you at the lock screen. It's kept encrypted on this Mac.`, scene: [mac('password', [7.4, 83.2, 84.6, 7.3])] },
  { h: 'Let it unlock your Mac', p: `Click <b>Open the settings</b> and switch on FaceNotch in the list. Come back and click <b>I've allowed it, start again</b>. This gives the app a lot of control over your Mac. It uses it to type your password at the lock screen.`, note: `On macOS 27.3 or newer, the settings open System &amp; App Protection Override. Click +, choose FaceNotch, then Override System Protections.`, scene: [mac('typing', [7.4, 82.6, 84.6, 7.3]), mac('typing-help', [5.6, 91.9, 40, 4.4])] },
  { h: 'Try it', p: `Click <b>Lock now and try it</b> and look at the camera.`, note: `After a restart, a Mac always wants your password first.`, scene: [mac('done', [7.4, 82.6, 84.6, 7.3])] },
];
const macNotch = { h: 'Start the notch', p: `Click <b>Start</b>, then point at the top of the screen. The notch opens. The gear at its right has all the settings.`, scene: [mac('notch-only', [7.4, 87.7, 84.6, 7.3])] };

const macTour = { h: 'Let it show you around', p: `FaceNotch now walks you through the notch, one short step at a time. Click <b>Next</b>, or <b>Skip</b> if you'd rather look around yourself.`, note: `You can open it again under Settings, General.`, scene: [pic('mac-tour-1', [84.5, 81.1, 8.1, 4.6], 'top'), pic('mac-tour-2', undefined, 'top')] };

const steps = {
  windows: { full: [...windowsOpen, ...windowsFace, ...windowsNotch], noai: [...windowsOpen, ...windowsFace, ...windowsNotch], notch: [...windowsOpen, ...windowsNotch], notchnoai: [...windowsOpen, ...windowsNotch], face: [...windowsOpen, ...windowsFace] },
  mac: { full: [...macOpen, ...macFace, macTour], noai: [...macOpen, ...macFace, macTour], notch: [...macOpen, macNotch, macTour], notchnoai: [...macOpen, macNotch, macTour], face: [...macOpen, ...macFace] },
};
const names = { windows: 'Windows', mac: 'Mac', full: 'Full', notch: 'Only notch', face: 'Only face unlock' };
const fileNames = { windows: { full: 'FaceUnlockSetup.exe', noai: 'FaceUnlockSetup-NoAI.exe', notch: 'FaceNotchSetup-NotchOnly.exe', notchnoai: 'FaceNotchSetup-NotchOnly-NoAI.exe', face: 'FaceNotchSetup-FaceOnly.exe' }, mac: { full: 'FaceNotch-Mac.dmg', noai: 'FaceNotch-Mac-NoAI.dmg', notch: 'FaceNotch-Mac-NotchOnly.dmg', notchnoai: 'FaceNotch-Mac-NotchOnly-NoAI.dmg', face: 'FaceNotch-Mac-FaceOnly.dmg' } };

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
    const again = `<a href="${FaceNotchDownloads.files[s][e].url}" data-again>`;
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
      layer.className = 'g-layer'; layer.innerHTML = html.replaceAll(FILE, fileNames[s][e]);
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
      text.innerHTML = `<p class="g-count">${last ? 'Done' : `Step ${i + 1} of ${all.length - 1}`}</p><h2>${x.h}</h2><p>${x.p}</p>${x.note ? `<p class="note">${x.note}</p>` : ''}`.replaceAll(FILE, fileNames[s][e]);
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
