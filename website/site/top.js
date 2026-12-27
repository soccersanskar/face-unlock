// The notch at the top of every page. It is the app's own notch, drawn in HTML: pointing at it
// opens it, and the home page plays its scenes in it (home.js).
window.Notch = (() => {
const bar = document.querySelector('.bar'), nt = bar.querySelector('.nt'), root = document.documentElement;
const $ = (s, r = bar) => r.querySelector(s), $$ = (s, r = bar) => [...r.querySelectorAll(s)];
const still = matchMedia('(prefers-reduced-motion: reduce)'), narrow = matchMedia('(max-width:900px)');
const burger = $('.burger'), get = $('.b-get'), rim = $('.nt-rim path'), stops = $$('#rim stop');
bar.classList.add('js');

/* ---------- the shape ---------- */
const P = (w, h, r, e) => `M0 0C${e * .55} 0 ${e} ${e * .45} ${e} ${e}L${e} ${h - r}C${e} ${h - r * .36} ${e + r * .36} ${h} ${e + r} ${h}L${w - e - r} ${h}C${w - e - r * .36} ${h} ${w - e} ${h - r * .36} ${w - e} ${h - r}L${w - e} ${e}C${w - e} ${e * .45} ${w - e * .55} 0 ${w} 0Z`;
let now = [0, 0, 0, 0], from = now, to = now, began = 0, frame = 0;
const draw = () => {
  const [w, h, r, e] = now, p = P(w, h, r, e);
  nt.style.width = w + 'px'; nt.style.height = h + 'px';
  nt.style.setProperty('--cp', `path("${p}")`); rim.setAttribute('d', p);
};
const tick = t => {
  const k = Math.min(1, (t - began) / (to[1] > from[1] ? 460 : 380)), out = x => 1 - (1 - Math.min(1, x)) ** 4; // wide first, then tall, no bounce
  now = to.map((v, i) => from[i] + (v - from[i]) * out(i ? k : k * 1.18));
  draw(); frame = k < 1 ? requestAnimationFrame(tick) : 0;
};
const move = (size, jump) => {
  if (size.every((v, i) => Math.abs(v - to[i]) < .5) && to !== now) return;
  from = now; to = size; cancelAnimationFrame(frame);
  if (jump || still.matches || !from[0]) { now = to; draw(); } else { began = performance.now(); frame = requestAnimationFrame(tick); }
};

/* ---------- what is in it ---------- */
const pages = Object.fromEntries($$('.pg').map(p => [p.dataset.p, p]));
const app = ['home', 'player', 'controls', 'tray', 'calendar', 'weather'];
const wide = { features: 560, guide: 560, safety: 560, faq: 560, download: 496, menu: 420, closed: 132, live: 236, scan: 176 };
const height = { closed: 38, live: 38, scan: 142, home: 262, player: 340, controls: 384, tray: 276, calendar: 290, weather: 304 };
let base = 'closed', skin = 'black', over = '', timer = 0, big = 1;
const size = name => {
  const el = pages[name], room = innerWidth - 8, isApp = app.includes(name), w = Math.min(name === 'closed' && innerWidth < 521 ? 98 : wide[name] || 496, room);
  const s = isApp ? big : name === 'closed' || name === 'live' ? (innerWidth > 900 ? 1.08 : 1) : name === 'scan' ? Math.max(1, big) : 1;
  el.style.setProperty('--w', w); el.style.setProperty('--s', s); el.classList.toggle('slim', w < 440);
  const h = height[name] || el.firstElementChild.offsetHeight, open = h > 60;
  return [w * s, h * s, (open ? 46 : 17) * s, (open ? 14 : 8) * s];
};
let shown = '';
function paint(jump) {
  const name = over || (base === 'live' && innerWidth < 561 ? 'closed' : base), surface = over && !app.includes(over) ? 'black' : over && base in { closed: 1, live: 1 } ? 'graphite' : skin;
  move(size(name), jump);
  if (name !== shown) { for (const k in pages) pages[k].classList.toggle('on', k === name); shown = name; }
  bar.dataset.full = app.includes(name) ? 'app' : over ? 'panel' : '';
  nt.dataset.open = name === 'closed' || name === 'live' ? 'no' : 'yes';
  $$('.nt-bg').forEach(b => b.classList.toggle('on', b.classList.contains('s-' + surface)));
  stops[1].setAttribute('stop-opacity', { black: .1, graphite: .14 }[surface] || .42);
  $$('.b-row li a').forEach(a => a.classList.toggle('on', !!over && a.dataset.panel === over));
  get.setAttribute('aria-expanded', over === 'download');
  burger.setAttribute('aria-expanded', over === 'menu'); burger.setAttribute('aria-label', over === 'menu' ? 'Close the menu' : 'Menu');
}
const open = name => { clearTimeout(timer); if (over === name) return; over = name; paint(); };
const later = (name, ms) => { clearTimeout(timer); timer = setTimeout(() => open(name), ms); };
const fit = () => { big = innerWidth < 700 ? 1 : Math.max(.82, Math.min(innerWidth / 1240, innerHeight / 760, 1.6)); paint(true); };
addEventListener('resize', fit);

/* ---------- opening it: a mouse points, fingers and keys press ---------- */
const mouse = e => e.pointerType === 'mouse';
const resting = () => base === 'closed' || base === 'live';
bar.addEventListener('pointerleave', e => { if (mouse(e) && over && over !== 'menu') later('', 260); });
nt.addEventListener('pointerenter', e => { if (!mouse(e)) return; if (over) clearTimeout(timer); else if (resting() && base !== 'scan') later(base === 'live' ? 'player' : 'home', 250); });
nt.addEventListener('pointerleave', e => { if (!mouse(e)) return; if (app.includes(over)) later('', 260); else if (!over) clearTimeout(timer); });
nt.addEventListener('click', e => { if (!over && resting()) open(base === 'live' ? 'player' : 'home'); });
$('.b-row').addEventListener('pointerover', e => { if (mouse(e) && over && over !== 'menu' && !e.target.closest('[data-panel]')) later('', 260); });
for (const a of $$('[data-panel]')) { // links only go to their page: pointing at them never opens the notch, which would cover them
  a.addEventListener('keydown', e => { if (e.key === 'ArrowDown' && !narrow.matches) { e.preventDefault(); open(a.dataset.panel); $('a', pages[over]).focus(); } });
}
get.addEventListener('click', e => {
  if (over === 'download' || e.metaKey || e.ctrlKey || e.shiftKey) return; // a second press goes to the page with every edition
  e.preventDefault(); open('download'); if (!e.detail) $('a', pages.download).focus();
});
burger.addEventListener('click', () => open(over === 'menu' ? '' : 'menu'));
bar.addEventListener('focusout', e => { if (over && e.relatedTarget && !bar.contains(e.relatedTarget)) open(''); });
addEventListener('keydown', e => {
  if (e.key !== 'Escape' || !over) return;
  const back = over === 'menu' ? burger : $(`.b-row [data-panel=${over}]`), inside = nt.contains(document.activeElement);
  open(''); if (inside && back) back.focus();
});
addEventListener('pointerdown', e => { if (over && !bar.contains(e.target)) open(''); });
addEventListener('hashchange', () => open(''));
narrow.addEventListener('change', () => open(''));

/* ---------- its pages work ---------- */
const all = (key, text) => document.querySelectorAll(`[data-now=${key}]`).forEach(el => { if (el.textContent !== text) el.textContent = text; });
const clock = () => {
  const d = new Date;
  const old = $('.c-in[data-now=time]').textContent;
  all('time', d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }).replace(/\s?[AP]\.?M\.?/i, ''));
  if (old !== $('.c-in[data-now=time]').textContent) document.dispatchEvent(new CustomEvent('roll', { detail: [$('.c-in[data-now=time]'), old] }));
  all('date', d.toLocaleDateString('en-US', { weekday: 'long', month: 'long', day: 'numeric' }));
  all('month', d.toLocaleDateString('en-US', { month: 'long' }));
  const first = new Date(d.getFullYear(), d.getMonth(), 1).getDay(), days = new Date(d.getFullYear(), d.getMonth() + 1, 0).getDate();
  const cells = '<span></span>'.repeat(first) + Array.from({ length: days }, (_, i) => `<span${i + 1 === d.getDate() ? ' class="a"' : ''}>${i + 1}</span>`).join('');
  document.querySelectorAll('[data-month]').forEach(m => { m.querySelectorAll('span').forEach(s => s.remove()); m.insertAdjacentHTML('beforeend', cells); });
};
clock(); setInterval(clock, 15000);

const songs = [['Paper Boats', 'Nora Lind', '224 101 58', '165 58 120', '#ffb99c', 200], ['Night Swim', 'Halden', '46 116 240', '116 62 214', '#a9ccff', 243], ['Green Room', 'Ada & the Tide', '28 160 120', '206 160 60', '#a4ecc9', 187]];
let song = 0, at = 84, playing = true;
const mmss = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
const line = () => { const n = songs[song][5]; all('gone', mmss(at)); all('left', '-' + mmss(n - at)); root.style.setProperty('--done', at / n * 100 + '%'); };
const play = i => {
  song = (i + songs.length) % songs.length; at = 0;
  const [title, artist, c1, c2, tint] = songs[song]; all('song', title); all('artist', artist);
  root.style.setProperty('--c1', c1); root.style.setProperty('--c2', c2); root.style.setProperty('--tint', tint); line();
};
setInterval(() => { if (!playing || document.hidden) return; at += 1; if (at >= songs[song][5]) play(song + 1); else line(); }, 1000);
nt.addEventListener('click', e => {
  const b = e.target.closest('button'); if (!b) return;
  if (b.dataset.go) {
    const go = b.dataset.go, was = pages[shown] && $('.n-tab.a', pages[shown]); if (resting()) open(go); else { base = go; paint(); }
    if (was) document.dispatchEvent(new CustomEvent('slide', { detail: [was, $('.n-tab.a', pages[go])] }));
    if (!e.detail) $(`[data-go=${go}]`, pages[go]).focus();
  } else if (b.dataset.song) play(song + +b.dataset.song);
  else if ('mode' in b.dataset) b.setAttribute('aria-pressed', b.getAttribute('aria-pressed') !== 'true');
  else if ('play' in b.dataset) { playing = !playing; root.classList.toggle('paused', !playing); $$('[data-play]').forEach(x => x.setAttribute('aria-label', playing ? 'Pause' : 'Play')); }
  else if (b.matches('.n-link')) { const on = b.classList.toggle('on'), s = $('small', b); b.setAttribute('aria-pressed', on); s.textContent = on ? s.dataset.on : 'Off'; }
  else if (b.matches('.n-key')) b.setAttribute('aria-pressed', b.getAttribute('aria-pressed') !== 'true');
});
const slides = Object.fromEntries($$('[role=slider]').map(s => [s.dataset.slide, s]));
const level = (kind, v, hand) => {
  const s = slides[kind]; v = Math.max(0, Math.min(100, Math.round(v)));
  if (+s.getAttribute('aria-valuenow') === v && !hand) return;
  s.style.setProperty('--v', v + '%'); s.setAttribute('aria-valuenow', v);
  if (hand) s.dispatchEvent(new CustomEvent('hand', { bubbles: true, detail: { kind, v } }));
};
for (const [kind, s] of Object.entries(slides)) {
  const drag = e => { const r = s.getBoundingClientRect(); level(kind, (r.bottom - e.clientY) / r.height * 100, true); };
  s.addEventListener('pointerdown', e => { s.setPointerCapture(e.pointerId); drag(e); });
  s.addEventListener('pointermove', e => { if (s.hasPointerCapture(e.pointerId)) drag(e); });
  s.addEventListener('keydown', e => { const d = { ArrowUp: 5, ArrowRight: 5, ArrowDown: -5, ArrowLeft: -5 }[e.key]; if (d) { e.preventDefault(); level(kind, +s.getAttribute('aria-valuenow') + d, true); } });
}

/* ---------- the bar takes the color of what lies under it ---------- */
if ('IntersectionObserver' in window) {
  const under = new Set;
  const tone = () => {
    const el = [...under].sort((a, b) => a.compareDocumentPosition(b) & 4 ? -1 : 1).pop();
    if (el) bar.dataset.tone = el.matches('.light,.mist') ? 'light' : el.matches('.show,.turn') || (el.matches('.page') && scrollY < 40) ? 'clear' : 'dark';
  };
  addEventListener('scroll', tone, { passive: true });
  const io = new IntersectionObserver(list => {
    for (const e of list) under[e.isIntersecting ? 'add' : 'delete'](e.target);
    tone();
  }, { rootMargin: '-28px 0px -96% 0px' });
  document.querySelectorAll('main>section,main>.show,.guide,footer').forEach(s => io.observe(s));
}

/* ---------- the look that opens it ---------- */
// Springs and times are the app's own: the bow jumps open, the body grows into a ring, the check mark is drawn.
const S = (t, r, d) => { if (t <= 0) return 0; const w = 2 * Math.PI / r; if (d >= 1) return 1 - Math.exp(-w * t) * (1 + w * t); const q = w * Math.sqrt(1 - d * d); return 1 - Math.exp(-d * w * t) * (Math.cos(q * t) + d * w / q * Math.sin(q * t)); };
const C = x => Math.min(1, Math.max(0, x)), L = (a, b, t) => a + (b - a) * t, F = (t, a, b) => { const x = C((t - a) / (b - a)); return x * x * (3 - 2 * x); };
const scan = $('.scan'), all4 = $('.lock>g'), [bow, body, light, tick4] = all4.children, glow = $('#lks');
const OPEN = 1.5; // seconds from waking to the yes
function lock(t) {
  const b = OPEN, look = F(t, .35, .6) * (1 - F(t, b - .05, b + .1)), wave = Math.cos((t - .35) * 2 * Math.PI / .9);
  const m = S(t - b - .13, .4, .72), up = S(t - b, .26, .5), size = L(.35, 1, S(t - .06, .42, .85)) * (1 - .035 * look * (.5 - .5 * wave));
  all4.setAttribute('transform', `scale(${size.toFixed(4)})`); all4.style.opacity = F(t, .05, .25);
  const w = L(25, 29.2, m), top = L(-7, -29.2, m), end = L(33, 29.2, m), r = Math.min(L(11.5, 29.2, C(m)), (end - top) / 2, w), hole = 26.8 * S(t - b - .24, .34, 1);
  body.setAttribute('d', `M${r - w} ${top}H${w - r}A${r} ${r} 0 0 1 ${w} ${top + r}V${end - r}A${r} ${r} 0 0 1 ${w - r} ${end}H${r - w}A${r} ${r} 0 0 1 ${-w} ${end - r}V${top + r}A${r} ${r} 0 0 1 ${r - w} ${top}Z` + (hole > .2 ? `M${hole} 0A${hole} ${hole} 0 1 0 ${-hole} 0A${hole} ${hole} 0 1 0 ${hole} 0Z` : ''));
  body.style.fill = hole > 1 ? '#fff' : '';
  bow.setAttribute('d', `M-14.5 2V-17A14.5 14.5 0 0 1 14.5 -17V${L(2, -13, C(up * 1.6))}`); bow.setAttribute('transform', `translate(0 ${-9 * up + 14 * C(m)})`); bow.style.opacity = 1 - F(t, b + .14, b + .28);
  light.style.opacity = look; glow.setAttribute('gradientTransform', `translate(0 ${-21 + 68 * (.5 - .5 * Math.cos((t - .35) * 2 * Math.PI / 1.8))})`);
  const mark = F(t, b + .42, b + .68); tick4.style.opacity = mark ? 1 : 0; tick4.style.strokeDashoffset = 1 - mark;
}
let steps = [], turning = 0;
function finish() { steps.forEach(clearTimeout); steps = []; root.classList.remove('night'); if (base === 'scan') { base = 'closed'; paint(); } setTimeout(() => cancelAnimationFrame(turning), 400); }
function unlock() {
  if (still.matches || steps.length) return;
  root.classList.add('night'); skin = 'black'; base = 'closed'; open(''); paint(); lock(0);
  const step = (ms, f) => steps.push(setTimeout(f, ms));
  step(400, () => {
    base = 'scan'; paint(); const start = performance.now();
    const run = n => { lock((n - start) / 1000); turning = requestAnimationFrame(run); }; turning = requestAnimationFrame(run);
  });
  step(400 + OPEN * 1000 + 180, () => { root.classList.remove('night'); document.dispatchEvent(new Event('unlocked')); });
  step(400 + OPEN * 1000 + 1450, finish);
}

fit(); line();
if (document.fonts) document.fonts.ready.then(() => { if (over) paint(true); });
return {
  set(name, surface = skin) { if (steps.length) finish(); if (base === name && skin === surface) return; base = name; skin = surface; paint(); },
  level, unlock, finish, pages, get scanning() { return steps.length > 0; }, get size() { return big; }, get busy() { return !!over; },
};
})();
