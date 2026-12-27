// Small motion that answers the hand: magnetic buttons, a light under the pointer, letters that
// find their place, rolling digits, sliding tabs and a row with depth. Nothing of it runs with reduced motion.
if (!matchMedia('(prefers-reduced-motion: reduce)').matches) {
const root = document.documentElement, $$ = (s, r = document) => [...r.querySelectorAll(s)];
root.classList.add('fx');
const EASE = 'cubic-bezier(.22,1,.36,1)';
const once = (el, f, at = .6) => { if (!el) return; new IntersectionObserver((l, o) => { if (l.some(e => e.isIntersecting)) { o.disconnect(); f(); } }, { threshold: at }).observe(el); };

/* ---------- the pointer: one listener, one frame ---------- */
const pulled = new Map, lights = $$('.i-card,.system,.tests>div'), dots = $$('.crowd circle'), crowd = document.querySelector('.crowd');
lights.forEach(el => el.classList.add('lit-up'));
const magnets = $$('.actions .pill,.b-get'); let x = -999, y = -999, frame = 0, lit = null, warm = false;
const move = () => {
  frame = 0; let busy = false;
  for (const el of magnets) {
    const s = pulled.get(el) || [0, 0]; let tx = 0, ty = 0;
    if (x > -900 && el.offsetParent !== null) {
      const r = el.getBoundingClientRect(), cx = r.left + r.width / 2 - s[0], cy = r.top + r.height / 2 - s[1], dx = x - cx, dy = y - cy;
      if (Math.abs(dx) < r.width / 2 + 22 && Math.abs(dy) < r.height / 2 + 22) { tx = Math.max(-9, Math.min(9, dx * .16)); ty = Math.max(-7, Math.min(7, dy * .26)); }
    }
    if (!tx && !ty && !s[0] && !s[1]) continue;
    s[0] += (tx - s[0]) * .2; s[1] += (ty - s[1]) * .2;
    if (Math.abs(s[0] - tx) + Math.abs(s[1] - ty) < .05) { s[0] = tx; s[1] = ty; } else busy = true;
    el.style.translate = s[0] || s[1] ? `${s[0].toFixed(2)}px ${s[1].toFixed(2)}px` : ''; pulled.set(el, s);
  }
  if (lit) { const r = lit.getBoundingClientRect(); lit.style.setProperty('--mx', x - r.left + 'px'); lit.style.setProperty('--my', y - r.top + 'px'); }
  if (crowd) {
    const r = crowd.getBoundingClientRect(), on = x > r.left - 60 && x < r.right + 60 && y > r.top - 60 && y < r.bottom + 60;
    if (on || warm) for (const c of dots) { const q = c.parentNode.getBoundingClientRect(), d = Math.hypot(x - q.left - q.width / 2, y - q.top - q.height / 2); c.style.setProperty('--near', (1 + .4 * Math.max(0, 1 - d / 110)).toFixed(2)); }
    warm = on;
  }
  if (busy) ask();
};
const ask = () => { if (!frame) frame = requestAnimationFrame(move); };
addEventListener('pointermove', e => {
  if (e.pointerType !== 'mouse') return;
  x = e.clientX; y = e.clientY; const el = e.target.closest?.('.lit-up') || null;
  if (el !== lit) { lit?.classList.remove('near'); lit = el; lit?.classList.add('near'); }
  ask();
}, { passive: true });
root.addEventListener('pointerleave', () => { x = y = -999; lit?.classList.remove('near'); lit = null; ask(); });

/* ---------- letters find their place, every letter keeps its room so that nothing jumps ---------- */
const ABC = 'abcdefghijkmnopqrsuvxyz';
function decode(el) {
  if (!el || el.children.length) return;
  const text = el.textContent, node = el.firstChild, range = document.createRange(); if (!node) return;
  const wide = [...text].map((c, i) => { range.setStart(node, i); range.setEnd(node, i + 1); return range.getBoundingClientRect().width; });
  const box = el.closest('h1,h2'), cells = []; box.setAttribute('aria-label', box.textContent); el.textContent = '';
  let word = null;
  [...text].forEach((c, i) => {
    if (c === ' ') { word = null; el.append(' '); return; }
    if (!word) { word = document.createElement('span'); word.className = 'dec'; el.append(word); }
    const cell = document.createElement('i'); cell.style.width = wide[i] + 'px'; cell.textContent = c; word.append(cell); cells.push([cell, c]);
  });
  const start = performance.now(), each = 620 / cells.length; let last = 0;
  const run = t => {
    const k = t - start, swap = t - last > 45; if (swap) last = t; let open = 0;
    cells.forEach(([cell, c], i) => { const done = k > 160 + i * each; if (!done) open++; if (done) { if (cell.textContent !== c) cell.textContent = c; cell.className = ''; } else if (swap && /[a-z]/i.test(c)) { cell.textContent = ABC[Math.random() * ABC.length | 0]; cell.className = 'off'; } });
    if (open) requestAnimationFrame(run); else { el.textContent = text; box.removeAttribute('aria-label'); }
  };
  requestAnimationFrame(run);
}
document.addEventListener('unlocked', () => decode(document.querySelector('.sc-hero h1 span')));
once(document.querySelector('.turn h2'), () => decode(document.querySelector('.turn h2')));

/* ---------- digits roll ---------- */
const column = (from, to) => { const list = []; for (let d = from; ; d = (d + 1) % 10) { list.push(d); if (d === to) break; } return list; };
function roll(el, was = '') { // was: what stood there before, else every digit starts at zero
  const text = el.textContent; el.setAttribute('aria-label', text); if (!el.hasAttribute('role')) el.setAttribute('role', 'text');
  let n = 0; el.textContent = '';
  for (const [i, c] of [...text].entries()) {
    const before = was.length === text.length ? was[i] : '0';
    if (!/\d/.test(c) || (was && before === c)) { el.append(c); continue; }
    const list = column(/\d/.test(before) ? +before : 0, +c), o = document.createElement('span'), inn = document.createElement('span');
    o.className = 'odo'; o.setAttribute('aria-hidden', 'true'); inn.className = 'odo-in'; inn.innerHTML = list.map(d => `<i>${d}</i>`).join(''); o.append(inn); el.append(o);
    inn.animate([{ transform: 'none' }, { transform: `translateY(-${list.length - 1}em)` }], { duration: was ? 500 : 900 + n * 160, easing: EASE, fill: 'forwards' }); n++;
  }
  setTimeout(() => { if (el.querySelector('.odo')) el.textContent = text; el.removeAttribute('aria-label'); el.removeAttribute('role'); }, was ? 560 : 1500);
}
document.addEventListener('roll', e => roll(...e.detail));
$$('.tests strong').forEach(el => once(el, () => setTimeout(() => roll(el), 250)));

/* ---------- the picked tab's background slides over from the last one ---------- */
function slide(from, to) {
  if (!from || !to || from === to) return;
  const a = from.at || from.getBoundingClientRect(), b = to.getBoundingClientRect(); if (!a.width || !b.width) return;
  const z = b.width / to.offsetWidth || 1;
  to.animate([{ left: (a.left - b.left) / z + 'px', right: (b.right - a.right) / z + 'px' }, { left: 0, right: 0 }], { duration: 420, easing: EASE, pseudoElement: '::before' });
}
document.addEventListener('slide', e => slide(...e.detail));
for (const box of $$('.desk-pick,.skins')) {
  let on = box.querySelector('[aria-pressed=true]');
  new MutationObserver(() => { const now = box.querySelector('[aria-pressed=true]'); if (now && now !== on) { slide(on, now); on = now; } }).observe(box, { subtree: true, attributeFilter: ['aria-pressed'] });
}

/* ---------- a row with depth ---------- */
for (const row of $$('[data-flow]')) {
  row.classList.add('flow'); const cards = [...row.children]; let queued = false, mid = -1;
  const bar = document.createElement('div'); bar.className = 'flow-dots'; bar.innerHTML = cards.map(c => `<button type="button" aria-label="${c.querySelector('h3').textContent}"><i></i></button>`).join(''); row.after(bar);
  const go = (i, how = 'smooth') => row.scrollTo({ left: cards[i].offsetLeft + cards[i].offsetWidth / 2 - row.offsetLeft - row.clientWidth / 2, behavior: how });
  const draw = () => {
    queued = false; const w = cards[0].offsetWidth, at = row.scrollLeft + row.clientWidth / 2 + row.offsetLeft; let best = 0, near = 9;
    cards.forEach((c, i) => {
      const d = (c.offsetLeft + w / 2 - at) / w, k = Math.min(1, Math.abs(d)); if (Math.abs(d) < near) { near = Math.abs(d); best = i; }
      c.style.transform = `translateX(${-Math.sign(d) * k * 9}%) scale(${1 - .2 * k})`; c.style.filter = k > .04 ? `blur(${(k * 3.5).toFixed(1)}px)` : ''; c.style.opacity = 1 - .35 * k; c.style.zIndex = 9 - Math.round(k * 9);
    });
    if (best !== mid) { mid = best; [...bar.children].forEach((b, i) => b.setAttribute('aria-pressed', i === best)); }
  };
  const later = () => { if (!queued) { queued = true; requestAnimationFrame(draw); } };
  row.addEventListener('scroll', later, { passive: true }); addEventListener('resize', later);
  cards.forEach((c, i) => c.addEventListener('click', () => go(i))); [...bar.children].forEach((b, i) => b.addEventListener('click', () => go(i)));
  row.addEventListener('keydown', e => { const d = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (d) { e.preventDefault(); go(Math.max(0, Math.min(cards.length - 1, mid + d))); } });
  go(2, 'instant'); draw();
}
}
