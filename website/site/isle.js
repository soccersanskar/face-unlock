// The notch at the top: closed while you read, open for the menu and the downloads.
{
const isle = document.querySelector('.isle'), root = document.documentElement;
const $ = (s, r = isle) => r.querySelector(s), $$ = (s, r = isle) => [...r.querySelectorAll(s)];
const slim = matchMedia('(max-width:860px)'), still = matchMedia('(prefers-reduced-motion: reduce)');
const burger = $('.burger'), get = $('.i-get'), links = $('.i-links');
isle.classList.add('js');
let rest = 'wide', open = '', timer = 0; // rest: how it looks with nothing open

const paint = () => {
  isle.dataset.state = open === 'menu' ? 'menu' : open ? 'open' : rest;
  $$('.i-panel').forEach(p => p.classList.toggle('on', p.id === 'i-' + open));
  $$('.i-links a').forEach(a => a.classList.toggle('on', !!open && a.dataset.panel === open));
  get.setAttribute('aria-expanded', open === 'download');
  burger.setAttribute('aria-expanded', open === 'menu'); burger.setAttribute('aria-label', open === 'menu' ? 'Close the menu' : 'Menu');
};
const show = name => {
  clearTimeout(timer); if (busy) finish();
  open = name;
  const el = name === 'menu' ? links : name && $('#i-' + name);
  if (el) isle.style.setProperty('--ph', el.offsetHeight + 'px');
  paint();
};
const later = (name, ms) => { clearTimeout(timer); timer = setTimeout(() => show(name), ms); };

/* a mouse opens it by pointing, fingers and keys by pressing */
const mouse = e => e.pointerType === 'mouse';
isle.addEventListener('pointerenter', e => { if (mouse(e) && !slim.matches) { clearTimeout(timer); if (busy) finish(); rest = 'wide'; paint(); } });
isle.addEventListener('pointerleave', e => { if (mouse(e) && open !== 'menu') { later('', 260); } });
for (const a of $$('[data-panel]')) {
  a.addEventListener('pointerenter', e => { if (mouse(e) && !slim.matches) later(a.dataset.panel, open ? 60 : 130); });
  a.addEventListener('keydown', e => { if (e.key === 'ArrowDown' && !slim.matches) { e.preventDefault(); show(a.dataset.panel); $(`#i-${open} a`).focus(); } });
}
get.addEventListener('click', e => {
  if (open === 'download' || e.metaKey || e.ctrlKey || e.shiftKey) return; // a second press goes to the page with every edition
  e.preventDefault(); show('download');
  if (!e.detail) $('#i-download a').focus();
});
burger.addEventListener('click', () => show(open === 'menu' ? '' : 'menu'));
isle.addEventListener('click', e => { if (rest === 'small' && !slim.matches && !e.target.closest('a,button')) { rest = 'wide'; paint(); } });
isle.addEventListener('focusin', e => { if (e.target.matches(':focus-visible')) { if (busy) finish(); rest = 'wide'; paint(); } });
isle.addEventListener('focusout', e => { if (open && e.relatedTarget && !isle.contains(e.relatedTarget)) show(''); });
addEventListener('keydown', e => {
  if (e.key !== 'Escape' || !open) return;
  const back = open === 'menu' ? burger : $(`[data-panel=${open}]`), inside = isle.contains(document.activeElement);
  show(''); if (inside) back.focus();
});
addEventListener('pointerdown', e => { if (open && !isle.contains(e.target)) show(''); });
addEventListener('hashchange', () => show(''));
slim.addEventListener('change', () => show(''));

/* closes on the way down, opens on the way up */
let last = scrollY, turn = scrollY;
addEventListener('scroll', () => {
  const y = scrollY, down = y > last;
  if (busy && y > 60) finish();
  if (down !== turn < last) turn = last;
  last = y;
  const was = rest;
  if (y < 140) rest = 'wide'; else if (down && y - turn > 24) rest = 'small'; else if (!down && turn - y > 90) rest = 'wide';
  if (rest !== was) { if (rest === 'small' && open && open !== 'menu' && !isle.matches(':hover')) open = ''; paint(); }
}, { passive: true });

/* what the closed notch shows depends on what you read */
const spots = document.querySelectorAll('[data-live]');
if (spots.length && 'IntersectionObserver' in window) {
  let since = 0; const near = new Set;
  const io = new IntersectionObserver(list => {
    for (const e of list) near[e.isIntersecting ? 'add' : 'delete'](e.target);
    const k = [...near].pop()?.dataset.live || '';
    $$('.i-live>span').forEach(s => { const on = s.dataset.k === k; if (on && k === 'record' && !s.classList.contains('on')) since = performance.now(); s.classList.toggle('on', on); });
  }, { rootMargin: '-42% 0px -42% 0px' });
  spots.forEach(s => io.observe(s));
  const b = $('.i-live [data-k=record] b');
  setInterval(() => { if (b.parentNode.classList.contains('on') && !document.hidden) b.textContent = '0:' + String(Math.floor((performance.now() - since) / 1000) % 60).padStart(2, '0'); }, 500);
}

/* the home page unlocks: a look at the ring, a check mark, and the sun comes up */
var busy = false; let steps = [];
const scan = $('.i-scan'), ring = $('.i-ring');
function finish() {
  steps.forEach(clearTimeout); steps = []; busy = false;
  root.classList.remove('night'); scan.classList.remove('done'); paint();
}
function unlock() {
  if (busy || still.matches) return;
  if (!ring.innerHTML) {
    const N = 72, n = 3.4, R = 84; let out = '', pts = [], len = 0;
    for (let i = 0; i <= 1440; i++) {
      const a = -Math.PI / 2 + i / 720 * Math.PI, c = Math.cos(a), s = Math.sin(a), k = R * (Math.abs(c) ** n + Math.abs(s) ** n) ** (-1 / n);
      if (i) len += Math.hypot(c * k - pts[i - 1][0], s * k - pts[i - 1][1]);
      pts.push([c * k, s * k, len]);
    }
    for (let i = 0, a = 0; i < N; i++) {
      while (pts[a][2] < len * i / N) a++;
      const [x, y] = pts[a], r = Math.atan2(Math.sign(y) * Math.abs(y) ** (n - 1), Math.sign(x) * Math.abs(x) ** (n - 1)) * 180 / Math.PI + 90;
      out += `<path style="--i:${(i / N).toFixed(3)}" transform="translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${r.toFixed(1)})" d="M0 -4.500V4.500"/>`;
    }
    ring.innerHTML = out;
  }
  busy = true; open = ''; root.classList.add('night'); scan.classList.remove('done');
  const at = (ms, f) => steps.push(setTimeout(f, ms));
  at(450, () => { isle.dataset.state = 'scan'; });
  at(2500, () => scan.classList.add('done'));
  at(2850, () => root.classList.remove('night'));
  at(3250, finish);
}
document.querySelector('[data-replay]')?.addEventListener('click', () => { scrollTo({ top: 0, behavior: 'smooth' }); setTimeout(unlock, scrollY > 40 ? 500 : 0); });
paint();
if (root.classList.contains('night')) { if (scrollY > 60 || location.hash) finish(); else unlock(); }
}
