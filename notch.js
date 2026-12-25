/* FaceNotch website: the clickable notch (#notch-demo) and the customizer (#notch-look). */
(() => {
'use strict';
const still = matchMedia('(prefers-reduced-motion: reduce)');
const $ = (s, r) => r.querySelector(s), $$ = (s, r) => [...r.querySelectorAll(s)];

/* ---------- icons ---------- */
const P = {
  home: '<path d="M3.5 11.4 12 4l8.5 7.4M6 9.5V19a1 1 0 0 0 1 1h10a1 1 0 0 0 1-1V9.5"/>',
  controls: '<path d="M3 8h9.5M18.5 8H21M3 16h2.5M11.5 16H21"/><circle cx="15.5" cy="8" r="2.8"/><circle cx="8.5" cy="16" r="2.8"/>',
  copied: '<rect x="5" y="5" width="14" height="16" rx="2.2"/><path d="M9 7.2V4.5A1.5 1.5 0 0 1 10.5 3h3A1.5 1.5 0 0 1 15 4.5v2.7zM9 12h6M9 16h4"/>',
  shelf: '<path d="m3.5 13.5 2.4-7a1.5 1.5 0 0 1 1.4-1h9.4a1.5 1.5 0 0 1 1.4 1l2.4 7V18a1.5 1.5 0 0 1-1.5 1.5H5A1.5 1.5 0 0 1 3.5 18zM3.5 13.5h5l1.3 2.5h4.4l1.3-2.5h5"/>',
  timer: '<circle cx="12" cy="13.5" r="7.5"/><path d="M12 9.5v4l2.3 1.6M9.8 3h4.4"/>',
  ai: '<path d="M13.2 12.1 21.4 12.7M13 12.7 19.2 16.7M12.6 13.1 16.3 20.1M11.9 13.2 11.1 20.4M11.3 13 6.7 19.900M10.9 12.6 4.3 16.1M10.8 12 2.7 11.8M11 11.4 4.5 7.3M11.5 10.9 7.9 4M12 10.8 12.2 2.5M12.7 11 16.6 4.9M13.1 11.5 20.2 8"/>',
  up: '<path d="m6.5 14.5 5.5-5.5 5.5 5.5"/>',
  cloud: '<path d="M7 18.5a4 4 0 0 1-.6-7.95 5.8 5.8 0 0 1 11.2.95A3.6 3.6 0 0 1 17 18.5z"/>',
  vol: '<path d="M4 9.5v5h3.2L12 18.5v-13L7.2 9.5z"/><path class="n-wave" d="M15.3 9.2a4 4 0 0 1 0 5.6M18 6.5a7.8 7.8 0 0 1 0 11"/><path class="n-off" d="m15.5 9.5 5 5M20.5 9.5l-5 5"/>',
  record: '<circle cx="12" cy="12" r="8.5"/><circle cx="12" cy="12" r="3" fill="currentColor"/>',
  shot: '<path d="M4 8.5V6a2 2 0 0 1 2-2h2.5M15.5 4H18a2 2 0 0 1 2 2v2.5M20 15.5V18a2 2 0 0 1-2 2h-2.5M8.5 20H6a2 2 0 0 1-2-2v-2.5"/><circle cx="12" cy="12" r="3.2"/>',
  text: '<path d="M4 8.5V6a2 2 0 0 1 2-2h2.5M15.5 4H18a2 2 0 0 1 2 2v2.5M20 15.5V18a2 2 0 0 1-2 2h-2.5M8.5 20H6a2 2 0 0 1-2-2v-2.5M8.5 9h7M12 9v6.5"/>',
  pick: '<path d="m12.5 7.5 4 4M14 9l2.7-2.7a1.9 1.9 0 0 1 2.7 0l-1.7-1.7a1.9 1.9 0 0 1 1.7 1.7 1.9 1.9 0 0 1 0 2.7L16.5 11.5M13.5 8.5l-8 8L4.5 19.5l3-1 8-8"/>',
  sun: '<circle cx="12" cy="12" r="4"/><path d="M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M18.4 5.6L17 7M7 17l-1.4 1.4"/>',
  dark: '<path d="M19.5 14.2A8 8 0 0 1 9.8 4.5a8 8 0 1 0 9.7 9.7z"/>',
  awake: '<path d="M5 10h11v5.5a3.5 3.5 0 0 1-3.5 3.5h-4A3.5 3.5 0 0 1 5 15.5zM16 11.5h1.5a2.25 2.25 0 0 1 0 4.5H16M8.5 4v2.5M12.5 4v2.5"/>',
  mic: '<rect x="9" y="3.5" width="6" height="10.5" rx="3"/><path d="M5.5 11.5a6.5 6.5 0 0 0 13 0M12 18v2.8"/>',
  lock: '<rect x="5" y="10.5" width="14" height="9.5" rx="2"/><path d="M8 10.5V7.5a4 4 0 0 1 8 0v3"/>',
  tick: '<path d="m5 12.5 4.7 4.7L19.2 7.5"/>',
  cross: '<path d="m7 7 10 10M17 7 7 17"/>',
  link: '<path d="M10 14a4 4 0 0 0 5.7 0l3-3A4 4 0 0 0 13 5.3l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1"/>',
  lines: '<path d="M5 7.5h14M5 12h14M5 16.5h8"/>',
  code: '<path d="m8.5 7.5-4.5 4.5 4.5 4.5M15.5 7.5 20 12l-4.5 4.5"/>'
};
const ico = (n, c = '') => `<svg class="n-i ${c}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">${P[n]}</svg>`;
const solid = (d, c = '') => `<svg class="n-i ${c}" viewBox="0 0 24 24" fill="currentColor" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round" aria-hidden="true" focusable="false"><path d="${d}"/></svg>`;
const BACK = 'M11.5 7v10L3.5 12zM20.5 7v10l-8-5z', NEXT = 'M12.5 7v10l8-5zM3.5 7v10l8-5z';
const battery = '<span class="n-bat">82%<svg viewBox="0 0 28 14" aria-hidden="true" focusable="false"><rect x=".75" y=".75" width="23" height="12.5" rx="4" fill="none" stroke="currentColor" stroke-opacity=".5" stroke-width="1.3"/><rect x="2.7" y="2.7" width="15.6" height="8.6" rx="2.3" fill="currentColor"/><path d="M25.5 5v4c.9-.2 1.5-1 1.5-2s-.6-1.8-1.5-2z" fill="currentColor" fill-opacity=".5"/></svg></span>';
const bars = '<span class="n-bars" aria-hidden="true"><i></i><i></i><i></i><i></i></span>';

/* ---------- wallpaper: folded sheets of light, drawn in greys ---------- */
const wall = id => `<svg class="n-wall" viewBox="0 0 1200 600" preserveAspectRatio="xMidYMid slice" aria-hidden="true" focusable="false">
<defs>
<linearGradient id="${id}a" x1="0" y1="0" x2=".35" y2="1"><stop offset="0" stop-color="#eceef1"/><stop offset=".55" stop-color="#b3b7be"/><stop offset="1" stop-color="#7d818a"/></linearGradient>
<linearGradient id="${id}b" x1="0" y1="0" x2=".5" y2="1"><stop offset="0" stop-color="#d9dce1"/><stop offset=".32" stop-color="#8f939c"/><stop offset="1" stop-color="#3d4047"/></linearGradient>
<linearGradient id="${id}c" x1="1" y1="0" x2=".35" y2="1"><stop offset="0" stop-color="#f4f5f7"/><stop offset=".3" stop-color="#9da1a9"/><stop offset=".8" stop-color="#33353b"/></linearGradient>
<linearGradient id="${id}d" x1=".1" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="#a9adb5"/><stop offset=".3" stop-color="#4b4e56"/><stop offset="1" stop-color="#17181b"/></linearGradient>
<filter id="${id}s" color-interpolation-filters="sRGB" x="-10%" y="-30%" width="120%" height="160%"><feGaussianBlur stdDeviation="26"/></filter>
<filter id="${id}g" color-interpolation-filters="sRGB"><feTurbulence type="fractalNoise" baseFrequency=".8" numOctaves="2"/><feColorMatrix values="0 0 0 0 .5  0 0 0 0 .5  0 0 0 0 .5  .5 0 0 0 0"/></filter>
</defs>
<rect width="1200" height="600" fill="url(#${id}a)"/>
<ellipse cx="250" cy="40" rx="420" ry="190" fill="#fff" opacity=".55" filter="url(#${id}s)"/>
<path d="M-60 330C180 190 420 250 640 350s420 60 620-110v460H-60z" fill="#1b1c20" opacity=".5" filter="url(#${id}s)"/>
<path d="M-60 350C180 210 420 270 640 370s420 60 620-110v460H-60z" fill="url(#${id}b)"/>
<path d="M200 700C420 640 560 300 860 270s330-90 400-150v600z" fill="#131417" opacity=".5" filter="url(#${id}s)"/>
<path d="M240 700C450 640 590 330 880 300s320-90 380-150v600z" fill="url(#${id}c)"/>
<path d="M-60 470C160 400 330 440 560 520s460 60 700-60v240H-60z" fill="#0b0b0d" opacity=".55" filter="url(#${id}s)"/>
<path d="M-60 500C160 430 330 470 560 545s460 55 700-65v240H-60z" fill="url(#${id}d)"/>
<rect width="1200" height="600" filter="url(#${id}g)" opacity=".1"/>
</svg>`;

/* the app's own landscape: night while locked, dawn when it opens */
const scene = n => `<picture><source media="(max-width:679px)" srcset="images/scene/${n}-small.webp"><img class="n-wall" src="images/scene/${n}.webp" alt=""></picture>`;

/* ---------- work only while on screen ---------- */
const onScreen = (el, fn) => {
  let seen = false;
  const tell = () => fn(seen && !document.hidden);
  new IntersectionObserver(e => { seen = e[e.length - 1].isIntersecting; tell(); }).observe(el);
  document.addEventListener('visibilitychange', tell);
};
const mmss = s => { s = Math.max(0, Math.round(s)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };
const setText = (el, t) => { if (el.textContent !== t) el.textContent = t; };
const fill = el => el.style.setProperty('--p', (el.value - el.min) / (el.max - el.min));

/* ================= 1. demo ================= */
const demo = document.getElementById('notch-demo');
if (demo) buildDemo(demo);

function buildDemo(host) {
  const TABS = [
    ['home', 'Home', 'Time, weather and your music, one glance away.'],
    ['controls', 'Controls', 'The switches you use every day, in one place.'],
    ['copied', 'Copied', 'Everything you copied, ready to use again.'],
    ['shelf', 'Shelf', 'Park files here while you move between windows.'],
    ['timer', 'Timer', 'Set it and forget it. It counts in the closed notch too.'],
    ['ai', 'AI', 'See which coding session is working and which needs you.']
  ];
  const SONGS = [['Paper Boats', 'The Made-Up Band', 242], ['Low Tide', 'The Made-Up Band', 198], ['Window Seat', 'The Made-Up Band', 221]];
  const TILES = [
    ['record', 'Record', 1], ['shot', 'Screenshot', 0, 'Saved'], ['text', 'Copy text', 0, 'Copied'],
    ['pick', 'Pick color', 0, '#C9CCD1'], ['dark', 'Dark mode', 0, ''], ['awake', 'Stay awake', 1],
    ['mic', 'Mute mic', 1], ['lock', 'Lock', 0, 'Locked'], ['timer', '5 min timer', 0, 'Started']
  ];
  const CLIPS = [['lines', 'Moved to 3:30, same room', 'now'], ['link', 'example.com/paper-boats', '4 min'], ['', '#C9CCD1', '12 min'], ['code', 'npm run build', '1 h']];
  const FILES = [['Harbour.jpg', '2.4 MB', 'photo'], ['Budget.xlsx', '38 KB', 'sheet'], ['Lease.pdf', '210 KB', 'page'], ['Launch.key', '6.1 MB', 'slide']];
  const RUNS = [['work', 'shop', 'Running the tests', 'now'], ['need', 'website', 'Needs your answer', '1 min'], ['done', 'photos', 'Finished, 42 tests pass', '6 min'], ['fail', 'weather', 'The build failed', '9 min']];
  const thumb = {
    photo: '<rect x="6" y="9" width="44" height="34" rx="4" fill="#8f939c"/><circle cx="20" cy="20" r="4.5" fill="#f2f3f5"/><path d="M6 39l13-11 9 7 9-10 13 12v2a4 4 0 0 1-4 4H10a4 4 0 0 1-4-4z" fill="#3d4047"/>',
    sheet: '<rect x="11" y="5" width="34" height="42" rx="4" fill="#f2f3f5"/><path d="M16 15h24M16 23h24M16 31h24M16 39h24M24 11v32" stroke="#a9adb5" stroke-width="1.5"/><path d="M27 19h10M27 27h7M27 35h11" stroke="#4b4e56" stroke-width="2.5"/>',
    page: '<path d="M11 9a4 4 0 0 1 4-4h20l10 10v28a4 4 0 0 1-4 4H15a4 4 0 0 1-4-4z" fill="#f2f3f5"/><path d="M35 5v7a3 3 0 0 0 3 3h7z" fill="#a9adb5"/><path d="M17 22h22M17 28h22M17 34h14" stroke="#8f939c" stroke-width="2.2" stroke-linecap="round"/>',
    slide: '<rect x="5" y="10" width="46" height="32" rx="4" fill="#33353b" stroke="#6c7078"/><path d="M12 33V27M19 33V22M26 33V17" stroke="#f2f3f5" stroke-width="3.5" stroke-linecap="round"/><path d="M34 20h10M34 26h7" stroke="#8f939c" stroke-width="2.2" stroke-linecap="round"/>'
  };
  const light = s => `<span class="n-light n-${s}">${ico(s === 'done' ? 'tick' : s === 'fail' ? 'cross' : 'ai')}</span>`;
  const run = ([s, n, t, w]) => `<li class="n-row n-run" data-run="${n}">${light(s)}<b>${n}</b><span class="n-what n-t-${s}">${t}</span><small>${w}</small></li>`;

  const panels = {
    home: `<div class="n-top"><div class="n-clock">8:41</div><div class="n-date"><b>Wednesday</b><span>December 23</span></div>
      <div class="n-wx"><b>${ico('cloud')}57°</b><span>Partly cloudy</span></div></div>
      <div class="n-player"><div class="n-cover" data-song="0"><i></i><i></i><i></i></div>
      <div class="n-song"><div class="n-name"><b></b><span></span></div>
      <input class="n-range n-seek" type="range" min="0" step="1" aria-label="Song position">
      <div class="n-under"><span class="n-at"></span><div class="n-keys"><button type="button" class="n-key" data-skip="-1" aria-label="Previous song">${solid(BACK)}</button><button type="button" class="n-key n-play">${solid('M7 5h2.4v14H7zM14.6 5H17v14h-2.4z', 'n-pa')}${solid('M8 5.5v13l10.5-6.5z', 'n-pl')}</button><button type="button" class="n-key" data-skip="1" aria-label="Next song">${solid(NEXT)}</button></div><span class="n-left"></span></div></div></div>`,
    controls: `<div class="n-volume"><button type="button" class="n-speaker" aria-label="Mute the sound" aria-pressed="false">${ico('vol')}</button><input class="n-range" type="range" min="0" max="100" value="70" aria-label="Volume"><output>70</output></div>
      <div class="n-tiles">${TILES.map(([i, t, on, said]) => `<button type="button" class="n-tile" data-tile="${i}" ${on ? 'aria-pressed="false"' : `data-said="${said}"`}><span class="n-swap">${ico(i)}${ico('tick', 'n-ok')}</span><span class="n-label">${t}</span></button>`).join('')}</div>`,
    copied: `<ul class="n-list">${CLIPS.map(([i, t, w]) => `<li><button type="button" class="n-row n-clip"><span class="n-swap">${i ? ico(i) : '<svg class="n-i" viewBox="0 0 24 24" aria-hidden="true"><rect x="4" y="4" width="16" height="16" rx="5" fill="#c9ccd1"/></svg>'}${ico('tick', 'n-ok')}</span><span class="n-what">${t}</span><small>${w}</small></button></li>`).join('')}</ul>`,
    shelf: `<div class="n-shelf"><ul class="n-files">${FILES.map(([n, s, k]) => `<li><button type="button" class="n-file" aria-label="Take ${n} off the shelf"><svg viewBox="0 0 56 52" fill="none" aria-hidden="true" focusable="false">${thumb[k]}</svg><b>${n}</b><small>${s}</small></button></li>`).join('')}</ul><p class="n-empty">${ico('shelf')}Drag files here to park them</p></div>
      <div class="n-foot"><span></span><button type="button" class="n-pill" disabled>Put them back</button></div>`,
    timer: `<div class="n-timer"><div class="n-ring"><svg viewBox="0 0 120 120" aria-hidden="true" focusable="false"><circle cx="60" cy="60" r="55"/><circle class="n-arc" cx="60" cy="60" r="55" pathLength="100"/></svg><span role="timer" aria-label="Time left"></span></div>
      <div class="n-set"><fieldset class="n-presets"><legend>Minutes</legend>${[1, 5, 15, 25].map(m => `<button type="button" class="n-pill" data-min="${m}" aria-label="${m} ${m > 1 ? 'minutes' : 'minute'}" aria-pressed="${m === 5}">${m}</button>`).join('')}</fieldset>
      <div class="n-go"><button type="button" class="n-pill n-main n-start">Start</button><button type="button" class="n-pill n-reset">Reset</button></div></div></div>`,
    ai: `<div class="n-ask"><div class="n-q"></div></div><ul class="n-list">${RUNS.map(run).join('')}</ul>`
  };

  /* the face, its ring of ticks and the check, as in the unlock animation above it */
  const TICKS = 72;
  const ring = () => {
    const pts = [], M = 2160, n = 3.4; let len = 0, out = '';
    for (let i = 0; i <= M; i++) {
      const a = -Math.PI / 2 + i / M * 2 * Math.PI, c = Math.cos(a), s = Math.sin(a), k = 90 * (Math.abs(c) ** n + Math.abs(s) ** n) ** (-1 / n);
      if (i) len += Math.hypot(c * k - pts[i - 1][0], s * k - pts[i - 1][1]);
      pts.push([c * k, s * k, len]);
    }
    for (let i = 0, a = 0; i < TICKS; i++) {
      while (pts[a][2] < len * i / TICKS) a++;
      const [x, y] = pts[a], t = Math.atan2(Math.sign(y) * Math.abs(y) ** (n - 1), Math.sign(x) * Math.abs(x) ** (n - 1)) * 180 / Math.PI + 90;
      out += `<g transform="translate(${x.toFixed(2)} ${y.toFixed(2)}) rotate(${t.toFixed(2)})"><path class="n-tk" style="--i:${i}" d="M0-4.5V4.5"/></g>`;
    }
    return out;
  };
  const faceId = `<svg class="n-face" viewBox="-110 -110 220 220" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><g stroke-width="2.4">${ring()}</g><g class="n-glyph" stroke-width="6.5"><g class="n-brackets">${[0, 90, 180, 270].map(a => `<path transform="rotate(${a})" d="M-47-21V-29A18 18 0 0 1-29-47H-21"/>`).join('')}</g><path class="n-eyes" d="M-17-21V-6M17-21V-6"/><path class="n-smile" d="M-20 10.5Q-11.5 20.5 0 20.5T20 10.5"/><path class="n-flat" d="M-17 16H17"/></g><path class="n-check" stroke-width="8" d="M-33 3-11 25 35-27"/></svg>`;
  const padlock = '<svg class="n-pad" viewBox="0 0 20 20"><path d="M6.3 9V6.6a3.7 3.7 0 0 1 7.4 0V9" fill="none" stroke="currentColor" stroke-width="1.9"/><rect x="4" y="8.7" width="12" height="8.8" rx="2.3" fill="currentColor"/></svg>';
  const pieces = '<i class="n-disc"></i><i class="n-disc"></i><i class="n-slab"></i><i class="n-slab"></i>';

  host.innerHTML = `<div class="n-root n-demo"><div class="n-stage">${scene('dawn')}<div class="n-night"></div><div class="n-flash"></div>
    <div class="n-lock" aria-hidden="true">${scene('night')}<div class="n-dusk"></div><div class="n-when"><span></span><b></b></div></div>
    <div class="n-notch"><div class="n-shape" aria-hidden="true"><i class="n-shadow"></i><div class="n-rim">${pieces}</div><div>${pieces}<i class="n-ear"></i><i class="n-ear"></i></div></div><div class="n-body">
      <button type="button" class="n-closed" aria-label="Open the notch"><span class="n-c n-c-idle"><span class="n-c-left"></span><b>8:41</b>${battery}</span><span class="n-c n-c-song"><span class="n-c-title"><i class="n-cover" data-song="0"><i></i><i></i><i></i></i><span></span></span>${bars}<span class="n-hair"><i></i></span></span></button>
      <div class="n-open"><div class="n-head"><div class="n-tabs" role="tablist" aria-label="Pages of the notch"><span class="n-pillbg"></span>${TABS.map(([k, t], i) => `<button type="button" role="tab" id="n-tab-${k}" aria-controls="n-panel-${k}" aria-label="${t}" title="${t}" aria-selected="${!i}" tabindex="${i ? -1 : 0}">${ico(k)}</button>`).join('')}</div>
        <span class="n-mini">8:41</span>${battery}<button type="button" class="n-close" aria-label="Close the notch" title="Close">${ico('up')}</button></div>
        <div class="n-panels">${TABS.map(([k]) => `<section class="n-panel n-p-${k}" role="tabpanel" id="n-panel-${k}" aria-labelledby="n-tab-${k}">${panels[k]}</section>`).join('')}</div></div>
      <div class="n-id" aria-hidden="true">${padlock}${faceId}</div>
    </div></div>
    <button type="button" class="n-bubble"><i>${ico('ai')}</i></button>
    <p class="n-caption"><b></b><span></span></p></div>
    <div class="n-bar" role="group" aria-label="Try the face unlock"><div class="n-say"><p aria-live="polite">Lock this computer, then unlock it with a look.</p><small>This is a simulation. Your camera stays off.</small></div>
      <div class="n-acts"><button type="button" class="n-act n-main" data-do="lock">Lock it</button><button type="button" class="n-act n-main" data-do="look" hidden>Look at it</button><button type="button" class="n-act" data-do="other" hidden>Pretend to be a stranger</button></div></div>
    <p class="n-sr" role="status"></p></div>`;

  const root = $('.n-root', host), stage = $('.n-stage', host), notch = $('.n-notch', host), openBox = $('.n-open', host), closed = $('.n-closed', host);
  const tabs = $$('[role=tab]', host), pans = $$('.n-panel', host), pill = $('.n-pillbg', host), status = $('.n-sr', host), cap = $('.n-caption', host), head = $('.n-head', host);
  let at = 0, open = true, live = false, playing = !still.matches, song = 0, pos = 93;
  const say = t => { status.textContent = ''; requestAnimationFrame(() => { status.textContent = t; }); };

  /* the black shape: discs and slabs moved by one spring, so only transforms change */
  const B = [], sets = [$$('.n-rim i', host), $$('.n-shape>div:last-child i', host)], shade = $('.n-shadow', host);
  let goal, raf = 0, then = 0;
  const draw = () => {
    const [w, h] = B.map(b => b.x), r = Math.max(0, Math.min(B[2].x, h / 2)), e = B[3].x;
    sets.forEach((q, n) => {
      const g = n ? 0 : 1, W = w + 2 * g, H = h + g, R = r + g;
      q[0].style.transform = `translate(${-W / 2}px,${H - 2 * R}px) scale(${R / 50})`;
      q[1].style.transform = `translate(${W / 2 - 2 * R}px,${H - 2 * R}px) scale(${R / 50})`;
      q[2].style.transform = `translate(${-W / 2 + R}px,-2px) scale(${(W - 2 * R) / 100},${(H + 2) / 100})`;
      q[3].style.transform = `translate(${-W / 2}px,-2px) scale(${W / 100},${(H + 2 - R) / 100})`;
      if (n) { q[4].style.transform = `translate(${-w / 2 - e + .5}px,0) scale(${e / 40})`; q[5].style.transform = `translate(${w / 2 + e - .5}px,0) scale(${-e / 40},${e / 40})`; }
    });
    shade.style.transform = `translate(${-w / 2}px,0) scale(${w / 200},${h / 200})`;
  };
  const snap = () => { cancelAnimationFrame(raf); raf = 0; B.forEach((b, i) => { b.x = goal[i]; b.v = 0; }); draw(); };
  const spring = now => {
    if (now < then) { raf = requestAnimationFrame(spring); return; }
    let dt = Math.min(.05, (now - then) / 1000), busy = false; then = now;
    for (; dt > 0; dt -= .004) B.forEach((b, i) => { const s = Math.min(dt, .004); b.v += ((goal[i] - b.x) * 215 - b.v * 22.5) * s; b.x += b.v * s; });
    B.forEach((b, i) => { if (Math.abs(goal[i] - b.x) > .15 || Math.abs(b.v) > 3) busy = true; });
    if (!busy) return snap();
    draw(); raf = requestAnimationFrame(spring);
  };
  const reshape = () => {
    goal = [notch.offsetWidth, notch.offsetHeight, parseFloat(getComputedStyle($('.n-body', notch)).borderBottomLeftRadius), parseFloat(getComputedStyle(notch, '::before').width)];
    if (!B.length) { goal.forEach(x => B.push({ x, v: 0 })); return draw(); }
    if (!live || still.matches) return snap();
    if (!raf) { then = performance.now() + (goal[1] < B[1].x - 40 ? 75 : 0); /* shrinking waits for the page to fade */ raf = requestAnimationFrame(spring); }
  };

  /* size and pages */
  const measure = () => {
    notch.style.setProperty('--h', head.offsetHeight + pans[at].offsetHeight + 'px');
    const t = tabs[at];
    pill.style.transform = `translate(${t.offsetLeft + t.offsetWidth / 2}px,-50%) translateX(-50%)`;
  };
  const caption = () => {
    if (locked) return;
    const [, a, b] = open ? TABS[at] : ['', 'Closed', 'Small until you need it. Click the notch to open it.'];
    $('b', cap).textContent = a; $('span', cap).textContent = b;
    if (cap.animate && !still.matches) cap.animate([{ opacity: 0, transform: 'translateY(6px)' }, { opacity: 1, transform: 'none' }], { duration: 420, easing: 'cubic-bezier(.22,1,.36,1)' });
  };
  const show = (i, focus) => {
    const from = at; at = i;
    pans.forEach((p, n) => {
      p.classList.toggle('n-on', n === i); p.inert = n !== i;
      p.style.setProperty('--x', n === i ? 0 : (n === from ? Math.sign(from - i) : Math.sign(n - i)));
    });
    tabs.forEach((t, n) => { t.setAttribute('aria-selected', n === i); t.tabIndex = n === i ? 0 : -1; });
    notch.classList.toggle('n-is-home', i === 0);
    if (focus) tabs[i].focus({ preventScroll: true });
    measure(); if (from !== i) caption();
  };
  const setOpen = o => {
    if (o === open) return;
    open = o; notch.classList.toggle('n-shut', !o);
    openBox.inert = !o; closed.inert = o;
    (o ? tabs[at] : closed).focus({ preventScroll: true });
    caption(); paintClosed(); loop();
  };

  /* lock, look, stranger. Every button works at any moment: a new choice drops the steps still to come */
  const bar = $('.n-bar', host), line = $('[aria-live]', bar), btn = k => $(`[data-do=${k}]`, bar);
  let today = '', locked = false, steps = [], ending = null;
  const bubble = $('.n-bubble', host);
  const PHASES = ['n-lk', 'n-sc', 'n-sweep', 'n-ok-id', 'n-no-id'];
  const phase = (...on) => PHASES.forEach(c => notch.classList.toggle(c, on.includes(c)));
  const later = (ms, fn) => steps.push(setTimeout(fn, ms));
  const drop = () => { steps.forEach(clearTimeout); steps = []; ending = null; };
  const tell = t => setText(line, t);
  let minute = '';
  const paintWhen = () => {
    const d = new Date(), key = d.toDateString() + d.getHours() + ':' + d.getMinutes();
    if (key === minute) return;
    minute = key;
    const f = o => d.toLocaleDateString('en-US', o), time = d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }).replace(/[^\d:.]/g, '');
    setText($('.n-when span', host), f({ weekday: 'long', month: 'long', day: 'numeric' }));
    $$('.n-when b,.n-clock,.n-c-idle>b,.n-mini', host).forEach(e => setText(e, time));
    setText($('.n-date b', host), f({ weekday: 'long' }));
    setText($('.n-date span', host), f({ month: 'long', day: 'numeric' }));
    today = f({ weekday: 'short' }) + ' ' + d.getDate(); paintClosed();
  };
  let quiet = false; // while the page plays the first unlock by itself, the focus stays where it is
  const offer = (next, force) => {
    const f = document.activeElement, mine = force || bar.contains(f) || f === document.body;
    btn('lock').hidden = locked; btn('look').hidden = btn('other').hidden = !locked;
    if (mine && !quiet) btn(next).focus({ preventScroll: true });
  };
  const lock = () => {
    drop(); locked = true; paintWhen();
    openBox.inert = closed.inert = true;
    notch.classList.remove('n-shut'); phase('n-lk'); stage.classList.add('n-locked');
    tell('Locked. Now show it your face, or someone else\u2019s.'); offer('look', true); loop();
  };
  const unlock = () => {
    drop(); locked = false; open = true;
    phase(); stage.classList.remove('n-locked');
    openBox.inert = false; closed.inert = true;
    show(0); caption(); tell('Unlocked. The notch is yours to use.'); offer('lock'); loop();
  };
  const refuse = () => {
    drop(); phase('n-lk');
    tell('Not you, so it stays locked. The real app keeps a picture of who tried, on your computer only.'); offer('look');
  };
  const scan = you => {
    drop(); phase('n-sc'); void notch.offsetWidth; phase('n-sc', 'n-sweep');
    tell(you ? 'Looking at you\u2026' : 'Looking at a stranger\u2026');
    ending = you ? unlock : refuse;
    later(780, () => { phase('n-sc', 'n-sweep', you ? 'n-ok-id' : 'n-no-id'); tell(you ? 'It\u2019s you.' : 'That is not you.'); });
    later(you ? 1180 : 1650, ending);
  };
  bar.addEventListener('click', e => {
    const b = e.target.closest('[data-do]'); if (!b) return;
    ({ lock, look: () => scan(true), other: () => scan(false) })[b.dataset.do]();
  });
  tabs.forEach((t, i) => {
    t.addEventListener('click', () => show(i));
    t.addEventListener('keydown', e => {
      const n = { ArrowRight: i + 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
      if (n === undefined) return;
      e.preventDefault(); show((n + tabs.length) % tabs.length, true);
    });
  });
  $('.n-close', host).addEventListener('click', () => setOpen(false));
  closed.addEventListener('click', () => setOpen(true));
  $('.n-bubble', host).addEventListener('click', () => { show(TABS.length - 1); setOpen(true); });
  document.addEventListener('keydown', e => {
    const f = document.activeElement;
    if (e.key === 'Escape' && locked && ending && live && (host.contains(f) || f === document.body)) { drop(); phase('n-lk'); tell('Stopped. It is still locked.'); return; }
    if (e.key === 'Escape' && !locked && open && live && !e.defaultPrevented && (host.contains(f) || f === document.body)) setOpen(false);
  });

  /* player */
  const seek = $('.n-seek', host), play = $('.n-play', host), hair = $('.n-hair i', host);
  const paintSong = () => {
    const [n, a, len] = SONGS[song];
    setText($('.n-name b', host), n); setText($('.n-name span', host), a); setText($('.n-c-title > span', host), n);
    $$('.n-cover', host).forEach(c => { c.dataset.song = song; });
    root.style.setProperty('--tint', ['#ff6b81', '#ffb45e', '#8fd3b0'][song]);
    seek.max = len; paintPos();
  };
  const paintPos = () => {
    const len = SONGS[song][2];
    seek.value = pos; seek.style.setProperty('--p', pos / len);
    seek.setAttribute('aria-valuetext', `${mmss(pos)} of ${mmss(len)}`);
    setText($('.n-at', host), mmss(pos)); setText($('.n-left', host), '-' + mmss(len - Math.round(pos)));
    hair.style.transform = `translateX(${(pos / len - 1) * 100}%)`;
  };
  const setPlaying = p => {
    playing = p; root.classList.toggle('n-playing', p);
    play.setAttribute('aria-label', p ? 'Pause' : 'Play'); paintClosed(); loop();
  };
  const skip = d => {
    song = (song + d + SONGS.length) % SONGS.length; pos = 0; paintSong();
    if (!still.matches) $$('.n-p-home .n-cover, .n-name', host).forEach(el => el.animate([{ opacity: 0, transform: `translateX(${d * 10}px) scale(.97)` }, { opacity: 1, transform: 'none' }], { duration: 380, easing: 'cubic-bezier(.22,1,.36,1)' }));
  };
  play.addEventListener('click', () => setPlaying(!playing));
  $$('[data-skip]', host).forEach(b => b.addEventListener('click', () => {
    const d = +b.dataset.skip;
    if (d < 0 && pos > 4 && song === 0) { pos = 0; paintPos(); } else skip(d);
    say(SONGS[song][0]);
  }));
  seek.addEventListener('input', () => { pos = +seek.value; paintPos(); });

  /* controls */
  const vol = $('.n-volume .n-range', host), speaker = $('.n-speaker', host); let before = 70, rec = 0;
  const paintVol = () => { fill(vol); setText($('.n-volume output', host), vol.value); speaker.setAttribute('aria-pressed', vol.value === '0'); };
  vol.addEventListener('input', () => { if (+vol.value) before = +vol.value; paintVol(); });
  speaker.addEventListener('click', () => { vol.value = +vol.value ? 0 : before; paintVol(); });
  const ticks = new WeakMap();
  const tick = (el, label, said) => {
    if (!ticks.has(el)) ticks.set(el, { text: label.textContent });
    const t = ticks.get(el); clearTimeout(t.id);
    el.classList.add('n-ticked'); label.textContent = said; say(said);
    t.id = setTimeout(() => { el.classList.remove('n-ticked'); label.textContent = t.text; }, 1500);
  };
  $$('.n-tile', host).forEach(b => b.addEventListener('click', () => {
    const k = b.dataset.tile, label = $('.n-label', b);
    if (k === 'lock') return lock();
    if (b.dataset.said) {
      if (k === 'shot' && !still.matches) $('.n-flash', host).animate([{ opacity: .75 }, { opacity: 0 }], { duration: 500, easing: 'ease-out' });
      if (k === 'timer') { setMin(5); startTimer(); }
      return tick(b, label, b.dataset.said);
    }
    // like the app: this button names what it switches to
    if (k === 'dark') {
      const dark = stage.classList.toggle('n-dark');
      $('svg', b).outerHTML = ico(dark ? 'sun' : 'dark');
      return void (label.textContent = dark ? 'Light mode' : 'Dark mode');
    }
    const on = b.getAttribute('aria-pressed') !== 'true';
    b.setAttribute('aria-pressed', on);
    if (k === 'record') { rec = on ? performance.now() : 0; label.textContent = on ? '0:00' : 'Record'; b.setAttribute('aria-label', 'Record'); loop(); }
  }));

  /* copied */
  $$('.n-clip', host).forEach(b => b.addEventListener('click', () => tick(b, $('small', b), 'Copied')));

  /* shelf */
  const files = $$('.n-file', host), putBack = $('.n-foot .n-pill', host), shelf = $('.n-shelf', host);
  const paintShelf = () => {
    const n = files.filter(f => !f.parentNode.hidden).length;
    $('.n-foot span', host).textContent = n ? `${n} ${n > 1 ? 'files' : 'file'} parked` : 'The shelf is empty';
    putBack.disabled = n === files.length; shelf.classList.toggle('n-none', !n);
  };
  files.forEach((f, i) => f.addEventListener('click', () => {
    const li = f.parentNode; if (li.dataset.going) return; li.dataset.going = 1;
    const gone = () => {
      delete li.dataset.going; li.hidden = true; paintShelf(); say(FILES[i][0] + ' taken off the shelf');
      const next = files.find(x => !x.parentNode.hidden); (next || putBack).focus({ preventScroll: true });
    };
    if (still.matches) return gone();
    li.animate([{ opacity: 1, transform: 'none' }, { opacity: 0, transform: 'translateY(14px) scale(.9)' }], { duration: 200, easing: 'ease-in' }).onfinish = gone;
  }));
  putBack.addEventListener('click', () => {
    files.forEach((f, i) => {
      const li = f.parentNode; if (!li.hidden) return; li.hidden = false;
      if (!still.matches) li.animate([{ opacity: 0, transform: 'translateY(14px) scale(.9)' }, { opacity: 1, transform: 'none' }], { duration: 420, delay: i * 40, easing: 'cubic-bezier(.22,1,.36,1)', fill: 'backwards' });
    });
    paintShelf(); files[0].focus({ preventScroll: true });
  });

  /* timer: keeps an end time, so it stays right while the page is elsewhere */
  const T = { total: 300, left: 300, end: 0 }, arc = $('.n-arc', host), start = $('.n-start', host);
  const paintTimer = () => {
    const left = T.end ? Math.max(0, (T.end - performance.now()) / 1000) : T.left;
    if (T.end && left <= 0) { T.end = 0; T.left = 0; say('Timer done'); paintClosed(); }
    const done = !T.end && T.left === 0;
    setText($('.n-ring span', host), done ? 'Done' : mmss(Math.ceil(left)));
    $('.n-ring', host).classList.toggle('n-done', done);
    arc.style.strokeDashoffset = done ? 0 : 100 - left / T.total * 100;
    setText(start, T.end ? 'Pause' : done ? 'Again' : T.left < T.total ? 'Resume' : 'Start');
    if (T.end) paintClosed();
  };
  const setMin = m => { T.total = T.left = m * 60; T.end = 0; $$('[data-min]', host).forEach(b => b.setAttribute('aria-pressed', +b.dataset.min === m)); paintTimer(); paintClosed(); loop(); };
  const startTimer = () => { if (!T.left) T.left = T.total; T.end = performance.now() + T.left * 1000; paintTimer(); loop(); };
  $$('[data-min]', host).forEach(b => b.addEventListener('click', () => setMin(+b.dataset.min)));
  start.addEventListener('click', () => {
    if (T.end) { T.left = Math.max(.01, (T.end - performance.now()) / 1000); T.end = 0; paintTimer(); paintClosed(); loop(); } else startTimer();
  });
  $('.n-reset', host).addEventListener('click', () => setMin(T.total / 60));

  /* AI */
  const q = $('.n-q', host); let aiWait;
  const setRun = (s, t) => { const li = $('[data-run=website]', host); li.outerHTML = run([s, 'website', t, 'now']); paintBubble(); };
  /* coding sessions keep to their own bubble: yellow when one waits for you, blue while they work */
  const paintBubble = () => {
    const need = !!$('.n-run .n-need', host);
    bubble.classList.toggle('n-asks', need);
    bubble.setAttribute('aria-label', need ? 'Open AI. A coding session needs your answer.' : 'Open AI. Coding sessions are working.');
  };
  const ask = focus => {
    q.innerHTML = `<p><span class="n-light n-need">${ico('ai')}</span><b>website wants to run a command</b></p><code>npm install --save-dev typescript</code><div class="n-go"><button type="button" class="n-pill n-main" data-a="1">Allow</button><button type="button" class="n-pill" data-a="0">Deny</button></div>`;
    if (focus) { setRun('need', 'Needs your answer'); $('[data-a]', q).focus({ preventScroll: true }); }
  };
  q.addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    clearTimeout(aiWait);
    if (!b.dataset.a) return ask(true);
    const yes = b.dataset.a === '1', word = yes ? 'Allowed. It is back at work.' : 'Denied. It will find another way.';
    q.innerHTML = `<p>${`<span class="n-light ${yes ? 'n-done' : ''}">${ico(yes ? 'tick' : 'cross')}</span>`}<b>${word}</b></p><code>npm install --save-dev typescript</code><div class="n-go"><button type="button" class="n-pill">Ask me again</button></div>`;
    $('button', q).focus({ preventScroll: true }); say(word);
    setRun('work', yes ? 'Installing typescript' : 'Trying without it');
    aiWait = setTimeout(() => setRun('done', yes ? 'Finished, types added' : 'Finished without it'), 3200);
  });

  /* closed notch */
  function paintClosed() {
    notch.classList.toggle('n-song-on', playing);
    const left = T.end ? (T.end - performance.now()) / 1000 : 0;
    const el = $('.n-c-left', host), t = left > 0 ? mmss(Math.ceil(left)) : today;
    if (el.dataset.t !== t) { el.dataset.t = t; el.innerHTML = (left > 0 ? ico('timer') : '') + t; }
    el.classList.toggle('n-counting', left > 0);
  }

  /* one clock for everything, stopped when nobody looks */
  let clock = 0, last = 0;
  function loop() {
    const need = live;
    root.classList.toggle('n-rest', !live);
    if (need && !clock) { last = performance.now(); clock = setInterval(step, 250); }
    if (!need && clock) { clearInterval(clock); clock = 0; }
  }
  function step() {
    const now = performance.now(), d = (now - last) / 1000; last = now;
    if (playing) { pos += d; if (pos >= SONGS[song][2]) skip(1); else paintPos(); }
    if (T.end) { paintTimer(); if (!T.end) loop(); }
    paintWhen();
    if (rec) setText($('[data-tile=record] .n-label', host), mmss(Math.floor((now - rec) / 1000)));
  }

  paintWhen(); ask(); paintBubble(); paintSong(); paintVol(); paintShelf(); paintTimer(); setPlaying(playing); closed.inert = true;
  show(0); caption();
  const ro = new ResizeObserver(measure); pans.forEach(p => ro.observe(p)); ro.observe(head);
  new ResizeObserver(reshape).observe(notch);
  requestAnimationFrame(() => requestAnimationFrame(() => root.classList.add('n-ready')));
  onScreen(stage, v => { live = v; if (v) { paintWhen(); paintTimer(); } else { if (ending) ending(); if (goal) snap(); } loop(); });
  if ('intro' in host.dataset && !still.matches) {
    quiet = true; lock(); tell('Watch it unlock. After that, it is yours to try.');
    const seen = new IntersectionObserver(([e]) => {
      if (!e.isIntersecting) return;
      seen.disconnect();
      setTimeout(() => { if (quiet) scan(true); }, 1000);
      setTimeout(() => { quiet = false; }, 2600);
    }, { threshold: .25 });
    seen.observe(stage);
    bar.addEventListener('click', () => { quiet = false; }, true);
  }
}

/* ================= 2. customizer ================= */
const look = document.getElementById('notch-look');
if (look) buildLook(look);

function buildLook(host) {
  const COLORS = [['White', '#ffffff'], ['Red', '#ff453a'], ['Orange', '#ff9a2e'], ['Yellow', '#ffd338'], ['Green', '#3ddc6f'], ['Blue', '#4a9dff'], ['Purple', '#a97bff'], ['Pink', '#ff6fae']];
  const FONTS = { Inter: ['Inter', [250, 600, 800]], Narrow: ['"FN Narrow"', [400, 400, 400]], Serif: ['"FN Serif"', [250, 450, 750]] };
  const seg = (name, label, opts, on) => `<div class="n-line" role="radiogroup" aria-label="${label}"><span aria-hidden="true">${label}</span><div class="n-seg">${opts.map((o, i) => `<label><input type="radio" name="n-${name}" value="${o}" ${i === on ? 'checked' : ''}><span>${o}</span></label>`).join('')}</div></div>`;
  host.innerHTML = `<div class="n-root n-look"><div class="n-lookgrid">
    <div class="n-previews" role="img" aria-label="Preview of the closed and the open notch in your style">
      <div class="n-stage n-s1">${scene('night')}<div class="n-notch"><div class="n-body"><div class="n-c"><span class="n-c-left">Wed 23</span><b class="n-lclock">8:41</b>${battery}</div></div></div></div>
      <div class="n-stage n-s2">${scene('dawn')}<div class="n-notch"><div class="n-body"><div class="n-head"><div class="n-tabs"><span class="n-pillbg"></span>${['home', 'controls', 'copied', 'shelf', 'timer', 'ai'].map(k => `<span>${ico(k)}</span>`).join('')}</div>${battery}</div>
        <div class="n-top"><div class="n-clock n-lclock">8:41</div><div class="n-date"><b>Wednesday</b><span>December 23</span></div><div class="n-wx"><b>${ico('cloud')}57°</b><span>Partly cloudy</span></div></div>
        <div class="n-lbar"><i></i></div></div></div></div>
    </div>
    <div class="n-panelbox">
      <div class="n-line" role="radiogroup" aria-label="Color"><span aria-hidden="true">Color</span><div class="n-dots">${COLORS.map(([n, c], i) => `<label title="${n}" style="--c:${c}"><input type="radio" name="n-color" value="${c}" aria-label="${n}" ${i ? '' : 'checked'}><span></span></label>`).join('')}</div></div>
      <label class="n-line"><span>Your own color</span><input class="n-range n-knob n-hue" type="range" min="0" max="360" value="200" aria-label="Your own color, hue"></label>
      <label class="n-line"><span>Size</span><span class="n-size"><input class="n-range n-knob" type="range" min="80" max="130" step="5" value="100" aria-label="Size in percent"><output>100%</output></span></label>
      ${seg('shape', 'Shape', ['Notch', 'Island'], 0)}${seg('font', 'Clock font', ['Inter', 'Narrow', 'Serif'], 0)}${seg('weight', 'Clock weight', ['Thin', 'Normal', 'Bold'], 1)}
      <p class="n-note" role="status"></p>
    </div></div></div>`;
  const root = $('.n-root', host), hue = $('.n-hue', host), size = $('.n-size input', host), out = $('.n-size output', host), note = $('.n-note', host);
  const val = n => $(`[name=n-${n}]:checked`, host).value;
  const accent = c => root.style.setProperty('--accent', c);
  const paint = () => {
    const f = FONTS[val('font')], one = val('font') === 'Narrow', w = ['Thin', 'Normal', 'Bold'].indexOf(val('weight'));
    root.style.setProperty('--clock', f[0]); root.style.setProperty('--clockw', f[1][w]);
    root.classList.toggle('n-narrow', one);
    $$('[name=n-weight]', host).forEach(i => { i.disabled = one; });
    setText(note, one ? 'Narrow comes in one weight.' : '');
    root.classList.toggle('n-island', val('shape') === 'Island');
    root.style.setProperty('--size', size.value / 100); out.textContent = size.value + '%'; fill(size);
  };
  const paintHue = () => { const c = `hsl(${hue.value} 100% 67%)`; hue.style.setProperty('--c', c); fill(hue); return c; };
  hue.addEventListener('input', () => { accent(paintHue()); $$('[name=n-color]', host).forEach(i => { i.checked = false; }); });
  $$('[name=n-color]', host).forEach(i => i.addEventListener('change', () => accent(i.value)));
  size.addEventListener('input', paint);
  $$('.n-seg input', host).forEach(i => i.addEventListener('change', paint));
  accent('#ffffff'); paintHue(); paint(); root.classList.add('n-playing');
  onScreen(root, v => root.classList.toggle('n-rest', !v));
}
})();
