// The scenes of the home page. Scrolling moves the story, the notch in top.js plays it.
{
const root = document.documentElement, show = document.querySelector('.show'), N = window.Notch;
const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const still = matchMedia('(prefers-reduced-motion: reduce)');
show.classList.add('js-show'); root.classList.add('js-tray');
const scenes = $$('.scene').map(el => ({ el, name: el.dataset.scene, cap: $('.cap', el) }));
const walls = Object.fromEntries($$('.wall').map(w => [w.dataset.wall, w])), dim = $('.dim');
const clamp = x => Math.max(0, Math.min(1, x)), ease = x => 1 - (1 - clamp(x)) ** 3, part = (p, a, b) => clamp((p - a) / (b - a));

const load = name => { const w = walls[name]; if (w && w.dataset.src) { w.innerHTML = `<picture><source media="(max-aspect-ratio:4/5)" srcset="images/walls/${name}-phone.webp"><img src="${w.dataset.src}" alt="" decoding="async"></picture>`; delete w.dataset.src; } };
let wall = 'bonsai';
const hang = name => { if (name === wall) return; load(name); wall = name; for (const k in walls) walls[k].classList.toggle('on', k === name); };
const dark = v => { dim.style.opacity = v; };

/* looks: one wallpaper and one surface for every stretch of the way */
const LOOKS = [['fuji', 'black'], ['tunnel', 'graphite'], ['clouds', 'frosted'], ['temple', 'liquid'], ['lights', 'gradient']];
const skins = $$('.skins button'); let look = -1;
const pick = i => { if (i === look) return; look = i; hang(LOOKS[i][0]); N.set('home', LOOKS[i][1]); skins.forEach((b, n) => b.setAttribute('aria-pressed', n === i)); if (LOOKS[i + 1]) load(LOOKS[i + 1][0]); };
skins.forEach((b, i) => b.addEventListener('click', () => {
  const s = scenes.find(s => s.name === 'looks'), r = s.el.getBoundingClientRect();
  scrollTo({ top: scrollY + r.top + (r.height - innerHeight) * (i + .5) / LOOKS.length, behavior: 'instant' }); // the page stays where the look belongs
}));

/* files fly from the desktop into their place in the tray */
const drops = $$('.drop'), SPOT = [[.15, .36], [.84, .3], [.23, .62], [.79, .6]], SPOTS = [[.16, .52], [.84, .5], [.34, .58], [.66, .57]];
const tiles = $$('[data-file]', N.pages.tray);
const fly = p => drops.forEach((d, i) => {
  const t = still.matches ? (p > .1 ? 1 : 0) : part(p, .12 + i * .13, .36 + i * .13), k = t < .5 ? 4 * t ** 3 : 1 - (-2 * t + 2) ** 3 / 2;
  const [x, y] = (innerWidth < 700 ? SPOTS : SPOT)[i], r = tiles[i].getBoundingClientRect(), tx = r.left + r.width / 2, ty = r.top + r.height * .4;
  const X = x * innerWidth, Y = y * innerHeight;
  d.style.transform = `translate(${X + (tx - X) * k}px,${Y + (ty - Y) * k - Math.sin(k * Math.PI) * 40}px) scale(${1 - .38 * k})`;
  d.style.opacity = t < 1 ? 1 : 0; tiles[i].classList.toggle('in', t >= 1);
});

/* widgets settle into their places, the dock comes up */
const pieces = $$('.wd'), dock = $('.dock'); let home = [];
const measure = () => {
  const big = innerWidth > 900 ? Math.max(.7, Math.min(innerWidth / 1440, innerHeight / 860, 1.4)) : Math.min(1, (innerWidth - 24) / 336, innerHeight * .46 / 352);
  $('.desk4').style.setProperty('--z', big);
  $('.group').style.marginLeft = innerWidth > 900 ? '' : -168 * big + 'px';
  dock.style.setProperty('--dw', dock.offsetWidth + 'px');
  pieces.forEach(w => { w.style.transform = ''; });
  const top = $('.stage').getBoundingClientRect().top;
  home = pieces.map(w => { const r = w.getBoundingClientRect(), z = w.closest('.group') ? big : 1; return [(innerWidth / 2 - r.left - r.width / 2) / z * .16, 90 / z]; });
};
const spread = p => pieces.forEach((w, i) => {
  if (w === dock) { const k = still.matches ? 1 : ease(part(p, .34, .56)); w.style.transform = `translateY(${(1 - k) * 120}px)`; w.style.opacity = k ? 1 : 0; return; }
  const k = still.matches ? 1 : ease(part(p, .02 + i * .07, .28 + i * .07)), [x, y] = home[i];
  w.style.transform = `translate(${x * (1 - k)}px,${y * (1 - k)}px) scale(${.86 + .14 * k})`; w.style.opacity = clamp(k * 2.5);
});
const apps = $$('.app', dock);
$('.stage').addEventListener('pointermove', e => {
  if (still.matches || e.pointerType !== 'mouse') return;
  const near = e.clientY > innerHeight - 130;
  apps.forEach(a => { const r = a.getBoundingClientRect(), d = Math.abs(e.clientX - r.left - r.width / 2), s = near ? 50 * (1 + .44 * Math.max(0, 1 - d / 130) ** 1.3) : 50; a.style.width = a.style.height = s + 'px'; a.style.fontSize = s * .54 + 'px'; });
});

/* the scenes */
let hand = false; // someone moved the slider: scrolling leaves it alone until the scene changes
document.addEventListener('hand', e => { if (e.detail.kind === 'light' && act?.name === 'controls') { hand = true; dim.classList.add('hand'); dark(.78 * (1 - e.detail.v / 100)); } });
const enter = {
  hero: () => { hang('bonsai'); dark(0); N.set('closed', 'black'); load('dew'); },
  music: () => { hang('music'); dark(0); N.set('player', 'music'); load('dew'); },
  controls: () => { hand = false; hang('dew'); N.set('controls', 'liquid'); load('fuji'); },
  looks: () => { dark(0); look = -1; load('tunnel'); },
  tray: () => { hang('mushrooms'); dark(0); N.set('tray', 'graphite'); load('sakura'); },
  desktop: () => { hang('sakura'); dark(0); N.set('closed', 'black'); measure(); },
};
const run = {
  controls: p => { if (hand) return; const v = 12 + 88 * ease(part(p, .08, .72)); dim.classList.toggle('hand', p > .02 && p < .98); N.level('light', v); dark(.78 * (1 - v / 100)); },
  looks: p => pick(Math.min(LOOKS.length - 1, Math.floor(p * LOOKS.length))),
  tray: fly,
  desktop: spread,
};
let act = null, queued = false;
function update() {
  queued = false;
  const vh = innerHeight; let next = scenes[0], end = false;
  for (const s of scenes) {
    s.r = s.el.getBoundingClientRect(); s.p = clamp(-s.r.top / Math.max(1, s.r.height - vh));
    if (s.r.top <= vh * .5) next = s;
    const o = Math.min(s === scenes[0] ? 1 : clamp((1 - s.r.top / vh - .5) / .4), clamp((s.r.bottom / vh - .55) / .4));
    s.cap.style.setProperty('--o', o.toFixed(3)); s.cap.style.visibility = o ? '' : 'hidden';
  }
  end = next.r.bottom < vh * .5;
  if (N.scanning) { if (scrollY < vh * .3) return; N.finish(); }
  const name = end ? 'end' : next.name;
  if (act?.name !== name) {
    act = end ? { name } : next;
    dim.classList.remove('hand');
    for (const s of scenes) root.classList.toggle('at-' + s.name, s.name === name || (end && s.name === 'desktop' && next.r.bottom > 0));
    if (end) N.set('live', 'black'); else enter[name]();
  }
  if (!end) run[name]?.(next.p);
}
const ask = () => { if (!queued) { queued = true; requestAnimationFrame(update); } };
addEventListener('scroll', ask, { passive: true });
addEventListener('resize', () => { if (act?.name === 'desktop') measure(); ask(); });
// moving with the keyboard may bring a caption that is still away: show it at once
show.addEventListener('focusin', e => { const c = e.target.closest('.scene .cap'); if (c) { const s = c.parentNode, r = s.getBoundingClientRect(); if (r.top > 4 || r.bottom < innerHeight) scrollTo({ top: scrollY + r.top + 2, behavior: 'instant' }); } });
if (root.classList.contains('night')) { if (scrollY > 60 || location.hash) N.finish(); else N.unlock(); }
update(); addEventListener('load', () => load('dew'));

/* the words light up as you read */
const swell = $('.swell');
if (swell && !still.matches) {
  swell.innerHTML = swell.textContent.trim().split(' ').map(w => `<span>${w}</span>`).join(' ');
  const words = $$('span', swell);
  const lit = () => { const r = swell.getBoundingClientRect(), k = clamp((innerHeight * .82 - r.top) / (r.height + innerHeight * .28)); const n = k * words.length; words.forEach((w, i) => w.classList.toggle('lit', i < n)); };
  addEventListener('scroll', lit, { passive: true }); lit();
}
const crowd = $('.crowd');
if ('IntersectionObserver' in window) new IntersectionObserver((l, o) => { if (l[0].isIntersecting) { crowd.classList.add('seen'); o.disconnect(); } }, { threshold: .25 }).observe(crowd); else crowd.classList.add('seen');
}
