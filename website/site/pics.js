/* FaceNotch website: still pictures. Fills every <div data-pic="NAME">. */
(() => {
'use strict';
const P = {
  home: '<path d="M3.5 11.4 12 4l8.5 7.4M6 9.5V19a1 1 0 0 0 1 1h10a1 1 0 0 0 1-1V9.5"/>',
  controls: '<path d="M3 8h9.5M18.5 8H21M3 16h2.5M11.5 16H21"/><circle cx="15.5" cy="8" r="2.8"/><circle cx="8.5" cy="16" r="2.8"/>',
  copied: '<rect x="5" y="5" width="14" height="16" rx="2.2"/><path d="M9 7.2V4.5A1.5 1.5 0 0 1 10.5 3h3A1.5 1.5 0 0 1 15 4.5v2.7zM9 12h6M9 16h4"/>',
  cal: '<rect x="4" y="5.500" width="16" height="14.500" rx="2.200"/><path d="M4 10h16M8.500 3.500v4M15.500 3.500v4"/>',
  ai: '<path fill="currentColor" stroke-width="1" d="M12 3c.8 5.5 3.5 8.2 9 9-5.5.8-8.2 3.5-9 9-.8-5.5-3.5-8.2-9-9 5.5-.8 8.2-3.5 9-9z"/>',
  face: '<path d="M4 8.500V6.500A2.500 2.500 0 0 1 6.500 4h2M15.500 4h2A2.500 2.500 0 0 1 20 6.500v2M20 15.500v2a2.500 2.500 0 0 1-2.500 2.500h-2M8.500 20h-2A2.500 2.500 0 0 1 4 17.500v-2M9.200 9v1.500M14.800 9v1.500M8.800 14.500q3.200 2.600 6.400 0"/>',
  cloud: '<path d="M7 18.5a4 4 0 0 1-.6-7.95 5.8 5.8 0 0 1 11.2.95A3.6 3.6 0 0 1 17 18.5z"/>',
  rain: '<path d="M7 15a3.700 3.700 0 0 1-.5-7.350 5.700 5.700 0 0 1 11 .9A3.300 3.300 0 0 1 17 15zM8.500 18l-.8 2M12.500 18l-.8 2M16.500 18l-.8 2"/>',
  sun: '<circle cx="12" cy="12" r="3.800"/><path d="M12 3.500v1.800M12 18.700v1.800M3.500 12h1.800M18.700 12h1.800M6 6l1.300 1.300M16.700 16.700 18 18M18 6l-1.300 1.300M7.300 16.700 6 18"/>',
  vol: '<path d="M4 9.5v5h3.2L12 18.5v-13L7.2 9.5zM15.3 9.2a4 4 0 0 1 0 5.6M18 6.5a7.8 7.8 0 0 1 0 11"/>',
  globe: '<circle cx="12" cy="12" r="8.500"/><path d="M3.500 12h17M12 3.500c5 5.200 5 11.800 0 17-5-5.200-5-11.800 0-17z"/>',
  note: '<path d="M9 17.500V6l10-2v11.500"/><circle cx="6.500" cy="17.500" r="2.500"/><circle cx="16.500" cy="15.500" r="2.500"/>',
  game: '<path d="M8 7h8a5 5 0 0 1 4.800 4.200l.7 4.300c.4 2.700-2.800 3.700-4.200 1.500L16 15H8l-1.300 2c-1.400 2.200-4.600 1.200-4.200-1.500l.7-4.300A5 5 0 0 1 8 7zM8 9.700v3M6.500 11.200h3M15.800 11.200h.1"/>',
  tick: '<path d="m5 12.500 4.700 4.700L19.2 7.500"/>',
  lines: '<path d="M5 7.500h14M5 12h14M5 16.500h8"/>',
  link: '<path d="M10 14a4 4 0 0 0 5.7 0l3-3A4 4 0 0 0 13 5.3l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.700 5.700l1-1"/>',
  code: '<path d="m8.5 7.5-4.5 4.5 4.5 4.5M15.5 7.5 20 12l-4.5 4.5"/>',
  bell: '<path d="M6 16.500V11a6 6 0 0 1 12 0v5.500l1.500 1.500h-15zM10 20.500h4"/>'
};
const ico = (n, c = '') => `<svg class="fp-i ${c}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${P[n]}</svg>`;
const solid = d => `<svg class="fp-i" viewBox="0 0 24 24" fill="currentColor" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round"><path d="${d}"/></svg>`;
const T = (s, c = '') => `<span class="fp-t ${c}">${s}</span>`;
const bat = `<span class="fp-t fp-bat">82%<svg viewBox="0 0 28 14"><rect x=".75" y=".75" width="23" height="12.5" rx="4" fill="none" stroke="currentColor" stroke-opacity=".5" stroke-width="1.3"/><rect x="2.7" y="2.7" width="15.6" height="8.6" rx="2.3" fill="currentColor"/><path d="M25.5 5v4c.9-.2 1.5-1 1.5-2s-.6-1.8-1.5-2z" fill="currentColor" fill-opacity=".5"/></svg></span>`;
const bars = h => `<span class="fp-bars">${h.map(v => `<i style="height:${v}%"></i>`).join('')}</span>`;
const notch = (body, c = '') => `<div class="fp-notch ${c}"><div class="fp-body">${body}</div></div>`;
const page = (tab, body, c = '') => notch(`<div class="fp-head">${['home', 'controls', 'copied', 'cloud', 'cal', 'ai', 'face'].map(k => `<span class="${k === tab ? 'fp-on' : ''}">${ico(k)}</span>`).join('')}${bat}</div><div class="fp-main">${body}</div>`, c);
const row = (...a) => `<div class="fp-row">${a.join('')}</div>`;
const slide = p => `<span class="fp-slide"><i style="width:${p}%"></i></span>`;

/* neutral people: plain head and shoulders */
const HEADS = {
  a: '<circle cx="50" cy="40" r="17"/><path d="M16 100c0-24 14-35 34-35s34 11 34 35z"/>',
  b: '<path d="M50 20c14 0 21 10 21 23 0 11 3 17 6 21-8 5-18 6-27 6s-19-1-27-6c3-4 6-10 6-21 0-13 7-23 21-23z"/><path d="M15 100c0-23 14-33 35-33s35 10 35 33z"/>',
  c: '<path d="M32 36c0-13 8-19 18-19s18 6 18 19l3 1c1 3-2 5-5 5-2 10-8 16-16 16s-14-6-16-16c-3 0-6-2-5-5z"/><path d="M14 100c0-24 15-34 36-34s36 10 36 34z"/>'
};
const head = (k, glasses) => `<svg class="fp-person" viewBox="0 0 100 100"><rect width="100" height="100" fill="#33353b"/><g fill="#a9adb5">${HEADS[k]}</g>${glasses ? '<path d="M34 39h32" stroke="#1c1c1e" stroke-width="3"/><g fill="#d9dce1" stroke="#1c1c1e" stroke-width="3"><rect x="34.500" y="35" width="13" height="10" rx="4"/><rect x="52.500" y="35" width="13" height="10" rx="4"/></g>' : ''}</svg>`;

/* the face glyph and its ring, as in the unlock animation, part of the way round */
const scan = () => {
  const pts = [], M = 2880, N = 96, R = 90, n = 3.4; let len = 0, out = '';
  for (let i = 0; i <= M; i++) {
    const a = -Math.PI / 2 + i / M * 2 * Math.PI, c = Math.cos(a), s = Math.sin(a), k = R * (Math.abs(c) ** n + Math.abs(s) ** n) ** (-1 / n);
    if (i) len += Math.hypot(c * k - pts[i - 1][0], s * k - pts[i - 1][1]);
    pts.push([c * k, s * k, len]);
  }
  for (let i = 0, a = 0; i < N; i++) {
    while (pts[a][2] < len * i / N) a++;
    const [x, y] = pts[a], r = Math.atan2(Math.sign(y) * Math.abs(y) ** (n - 1), Math.sign(x) * Math.abs(x) ** (n - 1)) * 180 / Math.PI + 90;
    const p = i / N, near = .64 - p, lit = near >= 0, glow = lit ? Math.exp(-near * 7.5) : 0, h = lit ? 3.6 + glow * 4 : 2.6;
    out += `<path transform="translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${r.toFixed(1)})" d="M0 ${-h + glow * 3}V${h + glow * 3}" opacity="${(lit ? .72 + glow * .28 : .22).toFixed(2)}"/>`;
  }
  return `<svg class="fp-scan" viewBox="-104 -104 208 208" fill="none" stroke="#fff" stroke-linecap="round"><g stroke-width="2.200">${out}</g><g stroke-width="6.500" stroke-linejoin="round">${[0, 90, 180, 270].map(r => `<path transform="rotate(${r})" d="M-47-21V-29A18 18 0 0 1-29-47H-21"/>`).join('')}<path d="M-17-21V-6M17-21V-6M-20 10.500Q-11.500 20.500 0 20.500T20 10.500"/></g></svg>`;
};

/* loupe: big pixels of a sunset */
const loupe = () => {
  const mixc = (a, b, k) => a.map((v, i) => Math.round(v + (b[i] - v) * k)), hex = c => '#' + c.map(v => v.toString(16).padStart(2, '0')).join('').toUpperCase();
  const at = (x, y) => Math.hypot(x - 7.6, y - 2.6) < 3.6 ? [240, 218, 222] : mixc([255, 95, 69], [58, 40, 168], Math.min(1, Math.max(0, (x + y * 1.300) / 26)));
  let r = ''; const N = 11;
  for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) r += `<rect x="${x * 10}" y="${y * 10}" width="9.700" height="9.700" fill="${hex(at(x, y))}"/>`;
  return [`<svg class="fp-loupe" viewBox="-5 -5 120 120"><defs><clipPath id="fp-lc"><circle cx="55" cy="55" r="52"/></clipPath></defs><circle cx="55" cy="55" r="56" fill="#0b0b0c"/><g clip-path="url(#fp-lc)"><rect width="110" height="110" fill="#1c1c1e"/>${r}</g><circle cx="55" cy="55" r="54" fill="none" stroke="#fff" stroke-width="3.500"/><rect x="49" y="49" width="11.700" height="11.700" rx="1.500" fill="none" stroke="#000" stroke-width="4"/><rect x="49" y="49" width="11.700" height="11.700" rx="1.500" fill="none" stroke="#fff" stroke-width="2"/></svg>`, hex(at(5, 5))];
};

const cover = '<span class="fp-cover"><i></i></span>';
const clip = (i, t, w, on) => row(i, T(t, 'fp-grow'), T(w, 'fp-dim')).replace('fp-row', on ? 'fp-row fp-hot' : 'fp-row');
const session = (s, i, n, t) => row(ico(i, 'fp-' + s), T(n, 'fp-b'), T(t, 'fp-grow fp-' + (s === 'need' ? 'need' : 'dim')));
const app = (i, n, v) => `<div class="fp-app"><span class="fp-chip">${ico(i)}</span>${T(n)}${slide(v)}${T(v, 'fp-num')}</div>`;
const mini = (left, right, c) => `<div class="fp-tile">${notch(left + right, 'fp-mini ' + c)}</div>`;

const PICS = {
  lock: ['A locked screen. The notch is open and a ring of light travels round a face.', () => notch(scan(), 'fp-square') + `<div class="fp-when">${T('Wednesday, December 23')}<b>8:41</b></div>`, 'fp-dark'],
  faces: ['The faces the computer knows: Me, Me with glasses and Alex.', () => page('face', row(head('a'), T('Me', 'fp-b fp-grow'), T('Today', 'fp-dim')) + row(head('a', 1), T('Me with glasses', 'fp-b fp-grow'), T('Monday', 'fp-dim')) + row(head('b'), T('Alex', 'fp-b fp-grow'), T('Dec 12', 'fp-dim')), 'fp-tall')],
  visitors: ['Who tried to get in: three unknown people with the time of each try.', () => page('face', T('Who tried to get in', 'fp-title') + `<div class="fp-three">${[['c', 'Today', '2:14 PM'], ['b', 'Monday', '9:32 AM'], ['a', 'Dec 18', '6:05 PM']].map(([h, d, t]) => `<div>${head(h)}${T(t, 'fp-b')}${T(d, 'fp-dim')}</div>`).join('')}</div>`)],
  music: ['The player with cover art, song controls and moving bars.', () => page('home', `<div class="fp-play">${cover}<div><div class="fp-song"><div>${T('Paper Boats', 'fp-title')}${T('The Made-Up Band', 'fp-dim')}</div>${bars([45, 100, 65, 85, 35])}</div>${slide(38)}<div class="fp-times">${T('1:33', 'fp-dim')}${T('-2:29', 'fp-dim')}</div></div></div><div class="fp-keys">${solid('M11.5 7v10L3.5 12zM20.5 7v10l-8-5z')}${solid('M7 5h2.4v14H7zM14.6 5H17v14h-2.4z')}${solid('M12.5 7v10l8-5zM3.5 7v10l8-5z')}</div>`)],
  copies: ['A list of copied items. One is ticked and copied again.', () => page('copied', clip(ico('lines'), 'Moved to 3:30', 'now') + clip(ico('tick'), 'example.com/boats', 'Copied', 1) + clip('<i class="fp-sw"></i>', '#C9CCD1', '12 min') + clip(ico('code'), 'npm run build', '1 h'))],
  volume: ['A volume slider for each app: Browser, Music and Game.', () => page('controls', `<div class="fp-app">${`<span class="fp-chip fp-bare">${ico('vol')}</span>`}${T('All')}${slide(70)}${T(70, 'fp-num')}</div><hr>` + app('globe', 'Browser', 45) + app('note', 'Music', 80) + app('game', 'Game', 25))],
  capture: ['A frozen screen with a dashed box around some words. The notch says Copied.', () => `<div class="fp-doc"><b class="fp-t">Saturday</b><i style="width:88%"></i><i style="width:70%"></i><span class="fp-pick">${T('The ferry leaves')}${T('at 7:40 from pier 4')}</span><i style="width:82%"></i><i style="width:54%"></i></div>` + notch(ico('tick', 'fp-done') + T('Copied', 'fp-b'), 'fp-shut fp-short')],
  color: ['A magnifier over large pixels, showing the color code of the one in the middle.', () => { const [svg, hex] = loupe(); return `<div class="fp-art"><i></i></div>${svg}<span class="fp-hex"><i style="background:${hex}"></i>${T(hex, 'fp-b')}</span>` + notch(ico('tick', 'fp-done') + T('Color copied', 'fp-b'), 'fp-shut fp-short fp-midw'); }],
  weather: ['The weather: 57 degrees and partly cloudy, with the next hours.', () => page('cloud', `<div class="fp-now">${ico('cloud')}<b>57°</b><div>${T('Partly cloudy', 'fp-b')}${T('High 61°, low 48°', 'fp-dim')}</div></div><div class="fp-hours">${[['Now', 'cloud', 57], ['9', 'cloud', 58], ['10', 'sun', 60], ['11', 'sun', 61], ['12', 'rain', 59]].map(([h, i, t]) => `<div>${T(h, 'fp-dim')}${ico(i)}${T(t + '°', 'fp-b')}</div>`).join('')}</div>`)],
  day: ['A calendar month with the next meeting, a Join button and a reminder.', () => page('cal', `<div class="fp-day"><div class="fp-month">${[...'SMTWTFS'].map(d => T(d, 'fp-dim')).join('')}<span></span><span></span>${Array.from({ length: 31 }, (_, i) => T(i + 1, i === 22 ? 'fp-today' : i < 22 ? 'fp-past' : '')).join('')}</div><div class="fp-next"><div class="fp-card">${T('Design review', 'fp-b')}${T('In 19 min', 'fp-dim')}<span class="fp-t fp-pill fp-white">Join</span></div><div class="fp-card fp-rem">${ico('bell')}<div>${T('Call Sam', 'fp-b')}${T('5:00 PM', 'fp-dim')}</div></div></div></div>`, 'fp-tall')],
  ai: ['Three coding sessions: one working, one finished and one that asks to run a command, with Allow and Deny.', () => page('ai', `<div class="fp-ask">${ico('ai', 'fp-need')}${T('website wants to run a command', 'fp-b')}</div><div class="fp-btns"><span class="fp-t fp-pill fp-white">Allow</span><span class="fp-t fp-pill">Deny</span></div>` + session('work', 'ai', 'shop', 'Running the tests') + session('need', 'ai', 'website', 'Needs your answer') + session('good', 'tick', 'photos', 'Finished'), 'fp-ai')],
  look: ['The closed notch in four styles, with different colors, clock fonts and shapes.', () => `<div class="fp-four">${mini(T('8:41', 'fp-clock'), bars([45, 100, 65, 85]), 'fp-l1')}${mini(T('8:41', 'fp-clock'), bars([80, 40, 100, 55]), 'fp-l2 fp-island')}${mini(T('8:41', 'fp-clock'), bars([60, 90, 45, 100]), 'fp-l3 fp-island')}${mini(T('8:41', 'fp-clock'), bars([100, 55, 75, 40]), 'fp-l4')}</div>`]
};

/* one wallpaper, drawn once by the browser and reused as an image */
const wall = `<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="900" viewBox="0 0 1200 900"><defs><linearGradient id="a" x1="0" y1="0" x2=".35" y2="1"><stop offset="0" stop-color="#eceef1"/><stop offset=".55" stop-color="#b3b7be"/><stop offset="1" stop-color="#7d818a"/></linearGradient><linearGradient id="b" x1="0" y1="0" x2=".5" y2="1"><stop offset="0" stop-color="#d9dce1"/><stop offset=".32" stop-color="#8f939c"/><stop offset="1" stop-color="#3d4047"/></linearGradient><linearGradient id="c" x1="1" y1="0" x2=".35" y2="1"><stop offset="0" stop-color="#f4f5f7"/><stop offset=".3" stop-color="#9da1a9"/><stop offset=".8" stop-color="#33353b"/></linearGradient><linearGradient id="d" x1=".1" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="#a9adb5"/><stop offset=".3" stop-color="#4b4e56"/><stop offset="1" stop-color="#17181b"/></linearGradient><filter id="s" x="-10%" y="-30%" width="120%" height="160%" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="30"/></filter></defs><rect width="1200" height="900" fill="url(#a)"/><g transform="scale(1 1.500)"><ellipse cx="250" cy="40" rx="420" ry="170" fill="#fff" opacity=".55" filter="url(#s)"/><path d="M-60 330C180 190 420 250 640 350s420 60 620-110v460H-60z" fill="#1b1c20" opacity=".5" filter="url(#s)"/><path d="M-60 350C180 210 420 270 640 370s420 60 620-110v460H-60z" fill="url(#b)"/><path d="M200 700C420 640 560 300 860 270s330-90 400-150v600z" fill="#131417" opacity=".5" filter="url(#s)"/><path d="M240 700C450 640 590 330 880 300s320-90 380-150v600z" fill="url(#c)"/><path d="M-60 470C160 400 330 440 560 520s460 60 700-60v240H-60z" fill="#0b0b0d" opacity=".55" filter="url(#s)"/><path d="M-60 500C160 430 330 470 560 545s460 55 700-65v240H-60z" fill="url(#d)"/></g></svg>`;
document.documentElement.style.setProperty('--fp-wall', `url("data:image/svg+xml,${encodeURIComponent(wall)}")`);

document.querySelectorAll('[data-pic]').forEach(el => {
  const p = PICS[el.dataset.pic]; if (!p) return;
  el.setAttribute('role', 'img'); el.setAttribute('aria-label', p[0]);
  el.innerHTML = `<div class="fp-stage fp-${el.dataset.pic} ${p[2] || ''}">${p[1]()}</div>`;
});
})();
