// Scroll animations for every page. Uses one observer and, only where needed, one scroll handler.
{
const root = document.documentElement;
if (!matchMedia('(prefers-reduced-motion: reduce)').matches && 'IntersectionObserver' in window) {
  root.classList.add('m-on');
  const seen = new IntersectionObserver(entries => {
    for (const { target, isIntersecting, boundingClientRect } of entries) if (isIntersecting || boundingClientRect.bottom < 0) {
      target.classList.add('m-in'); seen.unobserve(target);
      setTimeout(() => target.classList.add('m-done'), 1700); // gives hover effects their own timing back
    }
  }, { rootMargin: '0px 0px -9% 0px' });
  const add = (box, what, step = .08, kind = '') => box.querySelectorAll(what).forEach(group => {
    const items = group.matches('[data-each]') || step ? [...group.children] : [group];
    items.forEach((el, i) => prepare(el, i * step, kind));
  });
  function prepare(el, delay = 0, kind = '') {
    if (el.classList.contains('m') || el.getBoundingClientRect().top < innerHeight * .9) return; // never hide what is already in view
    el.classList.add('m', ...(kind ? [kind] : [])); el.style.setProperty('--d', Math.min(delay, .4) + 's'); seen.observe(el);
  }
  const wake = box => {
    add(box, '.head, .trio, .cards, .flow, .tests, .systems, .split dl, .safety>div, .safety>dl, .duo, .pairs, .lights, .split>div:not(:has(>dl))', .08);
    add(box, '.split>h2, article.version, .close .wrap, .verdict, .also, .more, .done', 0);
    add(box, '#notch-demo, #notch-look, .fig', 0, 'm-big');
    add(box, '.steps>li>div:first-child', 0);
    box.querySelectorAll('.all .yes').forEach((t, i) => { if (t.getBoundingClientRect().top < innerHeight) return; t.classList.add('m-tick'); t.style.setProperty('--d', (i % 2) * .1 + 's'); seen.observe(t); });
  };
  document.querySelectorAll('.hero h1,.hero .lead,.hero .actions,.hero .fine,.page h1,.page .head p,.page .jump,.page .story').forEach((el, i) => { el.classList.add('m-start'); el.style.setProperty('--d', i * .08 + 's'); });
  wake(document.querySelector('#main'));

  // following a link into the page or printing shows everything at once
  addEventListener('beforeprint', () => document.querySelectorAll('.m,.m-tick').forEach(el => el.classList.add('m-in', 'm-done')));

  const line = document.querySelector('.say p'), guide = document.querySelector('#guide');
  let words = [];
  if (line) {
    const text = line.textContent; line.setAttribute('aria-label', text); line.setAttribute('role', 'text');
    line.replaceChildren(...text.split(' ').flatMap(w => { const s = document.createElement('span'); s.ariaHidden = 'true'; s.textContent = w; return [s, ' ']; }));
    words = [...line.querySelectorAll('span')];
  }
  const bar = document.createElement('i'); bar.className = 'm-bar'; bar.hidden = true;
  document.querySelector('.nav').append(bar);
  let due = 0;
  const paint = () => {
    due = 0;
    if (words.length) {
      const r = line.getBoundingClientRect(), lit = (innerHeight * .86 - r.top) / (innerHeight * .42 + r.height * .5) * words.length;
      words.forEach((w, i) => w.classList.toggle('lit', i < lit));
    }
    if (guide && !guide.hidden) {
      const list = guide.querySelector('.steps')?.getBoundingClientRect();
      if (list) { bar.hidden = false; bar.style.transform = `scaleX(${Math.max(0, Math.min(1, (innerHeight * .6 - list.top) / list.height))})`; }
    } else bar.hidden = true;
  };
  const ask = () => { due ||= requestAnimationFrame(paint); };
  addEventListener('scroll', ask, { passive: true }); addEventListener('resize', ask);
  if (guide) new MutationObserver(() => { if (!guide.hidden) wake(guide); ask(); }).observe(guide, { childList: true });
  if (guide && !guide.hidden) wake(guide);
  ask();
}
}
