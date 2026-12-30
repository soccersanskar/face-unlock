{
const D = window.FaceNotchDownloads, G = window.FaceNotchGuide;
const $ = s => document.querySelector(s);
const main = $('#main'), guide = $('#guide'), heroes = [...document.querySelectorAll('[data-hero]')];
let started = '';

// Background pictures further down the page wait until they're near.
if ('IntersectionObserver' in window) {
  const near = new IntersectionObserver(seen => seen.forEach(e => { if (e.isIntersecting) { e.target.classList.add('near'); near.unobserve(e.target); } }), { rootMargin: '900px' });
  for (const el of document.querySelectorAll('.fp-capture, .fp-color')) near.observe(el);
} else for (const el of document.querySelectorAll('.fp-capture, .fp-color')) el.classList.add('near');

const phone = /android|iphone|ipad|ipod/i.test(navigator.userAgent) || (/mac/i.test(navigator.platform) && navigator.maxTouchPoints > 1);
const mine = phone ? '' : /mac/i.test(navigator.platform) ? 'mac' : /win/i.test(navigator.platform) ? 'windows' : '';
const box = mine && $(`[data-system=${mine}]`);
if (box) box.classList.add('mine');

const isFile = url => /\.(exe|dmg|zip)$/.test(url);
const outside = (a, url) => { a.href = url; if (isFile(url)) a.removeAttribute('target'); else { a.target = '_blank'; a.rel = 'noopener'; } };
function links() {
  for (const box of document.querySelectorAll('.system')) {
    const files = D.files[box.dataset.system];
    for (const a of box.querySelectorAll('.get')) outside(a, files[a.dataset.edition].url);
    const { version, size } = files.full;
    if (version) box.querySelector('.version').textContent = `Version ${version}, ${size}`; // else the page's own number stays
  }
  if (!phone) for (const a of heroes) outside(a, D.files[a.dataset.hero].full.url); // a phone goes to the download page instead
}
links();
D.refresh().then(links, () => {});

// The download goes on by itself: the link points at a file, so the page stays. Then the guide opens.
function open(system, edition) { started = `${system}-${edition}`; setTimeout(() => { location.hash = `setup-${started}`; }, 350); }
$('#downloads')?.addEventListener('click', e => { const a = e.target.closest('.get'); if (a) open(a.closest('.system').dataset.system, a.dataset.edition); });
for (const a of heroes) {
  a.addEventListener('click', () => { if (!phone) open(a.dataset.hero, 'full'); });
  if (mine && a.dataset.hero !== mine) { a.classList.add('ghost'); a.parentNode.append(a); } // your own system comes first
}

const always = 'always' in guide.dataset;
let shown = '';
function route() {
  let [, system, edition, n = 1] = location.hash.match(/^#setup-(\w+)-(\w+?)(?:-(\d+))?$/) || [];
  const asked = !!system && G.has(system, edition);
  if (!asked && always && !shown) [system, edition] = [mine || 'windows', 'full'];
  const show = asked || (always && !shown), was = shown;
  if (show) {
    shown = `${system}-${edition}`;
    guide.innerHTML = G.html(system, edition, started === shown);
    const again = guide.querySelector('[data-again]'); outside(again, again.href);
    guide.hidden = false; if (!always) main.hidden = true;
    let first = true; // the address keeps the step, so a reload or a shared link opens the same one
    G.play(guide, system, edition, n - 1, i => { if (!first) history.replaceState(null, '', `#setup-${shown}${i ? '-' + (i + 1) : ''}`); first = false; });
    if (asked) {
      const swapped = always && was; // only another version was picked: stay near the steps
      if (!swapped) scrollTo({ top: 0, behavior: 'instant' });
      guide.querySelector(swapped ? `[href="#setup-${shown}"]` : 'h1').focus({ preventScroll: true });
    }
  } else if (was && !always) {
    shown = ''; guide.hidden = true; guide.innerHTML = ''; main.hidden = false;
    scrollTo({ top: 0, behavior: 'instant' });
  }
}
addEventListener('hashchange', route);
route();
}

/* the desktop clock: a button for each style */
document.querySelectorAll('[data-desk]').forEach(desk => {
  desk.classList.add('js');
  const pictures = desk.querySelectorAll('img'), buttons = desk.querySelectorAll('button');
  buttons.forEach((button, i) => button.addEventListener('click', () => {
    pictures.forEach((p, n) => p.classList.toggle('on', n === i));
    buttons.forEach((b, n) => b.setAttribute('aria-pressed', n === i));
  }));
});
