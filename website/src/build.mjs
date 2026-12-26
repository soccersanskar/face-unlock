// Makes every page of the site: node build.mjs [output folder]
// pages/*.html holds the content, this file the shared header, footer and lists.
import fs from 'fs';
import path from 'path';
import { createHash } from 'crypto';
const here = path.dirname(new URL(import.meta.url).pathname);
const out = process.argv[2] || path.join(here, '../site');
// a new address for every change, so nobody gets a new page with old scripts from the browser's memory
const fresh = f => `${f}?v=${createHash('sha1').update(fs.readFileSync(path.join(out, f))).digest('hex').slice(0, 8)}`;
const read = f => fs.readFileSync(path.join(here, f), 'utf8');
const data = JSON.parse(read('data.json'));
const esc = s => s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
const md = s => esc(s).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>').replace(/\*([^*\s][^*]*?)\*/g, '<i>$1</i>').replace(/`(.+?)`/g, '$1').replace(/\[(.+?)\]\((https:.+?)\)/g, '<a href="$2">$1</a>');

// The mark below and google596fdc199639e313.html in site/ show Google that this site is ours. Both have to stay.
const nav = [['features.html', 'Features'], ['guide.html', 'Setup'], ['safety.html', 'Safety'], ['faq.html', 'Questions'], ['changelog.html', "What's new"]];
const pages = {
  'index.html': ['FaceNotch', 'Unlock your Windows PC or Mac with the webcam you already have, and get a notch with your music, controls and copies. Free and open source.', ['notch', 'pics']],
  'features.html': ['Features of FaceNotch', 'Everything FaceNotch does at the lock screen and in the notch, on Windows and Mac.', ['notch', 'pics']],
  'download.html': ['Download FaceNotch', 'Free beta downloads of FaceNotch for Windows and Mac: full, with no AI features, only the notch or only face unlock.', ['pics']],
  'guide.html': ['Set up FaceNotch', 'Step by step setup with pictures for Windows and Mac, and help when something goes wrong.', ['pics']],
  'safety.html': ['How safe is FaceNotch?', 'How FaceNotch recognizes you, how easily it can be fooled, what it stores and what goes online.', ['pics']],
  'privacy.html': ['Privacy at FaceNotch', 'What FaceNotch reads, keeps and sends, including what it does with your Google Calendar.', []],
  'terms.html': ['Terms of use of FaceNotch', 'FaceNotch is free and comes without warranty. What that means, and what we ask of you.', []],
  'faq.html': ['Questions about FaceNotch', 'Answers about setup, unlocking, safety, the notch and removing FaceNotch.', []],
  'changelog.html': ["What's new in FaceNotch", 'Every version of FaceNotch for Windows and Mac and what changed.', []],
  'about.html': ['About FaceNotch', 'Who makes FaceNotch, what it is built on and how to help.', ['pics']],
  '404.html': ['Page not found', 'This page does not exist.', []],
};

/* the notch at the top, see isle.js. Each link of the menu has a panel that opens under it */
const line = d => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${d}</svg>`;
const BURST = '<path d="M13.2 12.1 21.4 12.7M13 12.7 19.2 16.7M12.6 13.1 16.3 20.1M11.9 13.2 11.1 20.4M11.3 13 6.7 19.900M10.9 12.6 4.3 16.1M10.8 12 2.7 11.8M11 11.4 4.5 7.3M11.5 10.9 7.9 4M12 10.8 12.2 2.5M12.7 11 16.6 4.9M13.1 11.5 20.2 8"/>';
const PAD = '<rect x="5" y="10.5" width="14" height="9.5" rx="2"/><path d="M8 10.5V7.500a4 4 0 0 1 8 0"/>';
const FACE = '<path d="M4 8.500V6.500A2.500 2.500 0 0 1 6.500 4h2M15.500 4h2A2.500 2.500 0 0 1 20 6.500v2M20 15.500v2a2.500 2.500 0 0 1-2.500 2.500h-2M8.500 20h-2A2.500 2.500 0 0 1 4 17.500v-2M9.200 9v1.500M14.800 9v1.500M8.800 14.500q3.200 2.600 6.400 0"/>';
const NOTE = '<path d="M9 17.500V6l10-2v11.500"/><circle cx="6.500" cy="17.500" r="2.500"/><circle cx="16.500" cy="15.500" r="2.500"/>';
const PICK = '<path d="M4 8.5V6a2 2 0 0 1 2-2h2.5M15.5 4H18a2 2 0 0 1 2 2v2.5M20 15.5V18a2 2 0 0 1-2 2h-2.5M8.500 20H6a2 2 0 0 1-2-2v-2.5M8.500 9h7M12 9v6.500"/>';
const card = (href, top, name, text) => `<a class="i-card" href="${href}">${top}<b>${esc(name)}</b>${esc(text)}</a>`;
const cards = (n, ...c) => `<div class="i-grid" style="--n:${n}">${c.join('')}</div>`;
const foot = (...l) => `<div class="i-foot">${l.map(([h, t]) => `<a href="${h}">${esc(t)}</a>`).join('')}</div>`;
const now = o => data.versions[o][0];
const panels = {
  features: () => cards(4, card('features.html#lock', line(FACE), 'Lock screen', 'Opens when you look at it'), card('features.html#everyday', line(NOTE), 'Every day', 'Music, copies, weather'), card('features.html#desktop', line('<rect x="3.500" y="5" width="17" height="11.500" rx="2"/><path d="M9 20h6M12 16.500V20"/>'), 'Your desktop', 'A clock and wallpapers'), card('features.html#ai', line(BURST), 'AI', 'Claude Code and Codex')),
  guide: () => cards(3, card('guide.html#setup-windows-full', '', 'On Windows', 'Every step with a picture'), card('guide.html#setup-mac-full', '', 'On a Mac', 'With the Open Anyway step'), card('guide.html#help', '', 'Something went wrong?', 'What to do about it')),
  safety: () => cards(3, card('safety.html', '<strong>5 of 56</strong>', '', 'fake faces got in when the developer tried'), card('privacy.html', '', 'Privacy', 'What it reads, keeps and sends'), card('safety.html#online', '', 'What goes online', 'The whole list')),
  faq: () => cards(3, ...data.faq.slice(0, 3).map(g => card('faq.html#' + g.id, '', g.group, g.items[0][0]))) + foot(...data.faq.slice(3).map(g => ['faq.html#' + g.id, g.group])),
  changelog: () => cards(2, card('changelog.html#windows', '', `Windows ${now('windows').version}`, now('windows').title), card('changelog.html#mac', '', `Mac ${now('mac').version}`, now('mac').title)),
  download: () => cards(2, `<a class="i-card" data-hero="windows" href="download.html"><b>Windows</b>Version ${now('windows').version}, for Windows 10 and 11</a>`, `<a class="i-card" data-hero="mac" href="download.html"><b>Mac</b>Version ${now('mac').version}, for Macs with Apple silicon</a>`) + foot(['download.html', 'Only the notch, only face unlock, or no AI']),
};
const isle = file => `<header class="isle" data-state="wide">
  <nav class="i-body" aria-label="Main">
    <div class="i-bar">
      <a class="i-brand" href="index.html"><img src="images/icon.png" width="28" height="28" alt="">FaceNotch<span class="beta">Beta</span></a>
      <span class="i-live" aria-hidden="true"><span data-k="music"><i class="i-cover"></i><span class="i-bars"><i></i><i></i><i></i></span></span><span data-k="lock">${line(PAD)}</span><span data-k="ai">${line(BURST)}</span><span data-k="copied">${line('<path d="m5 12.500 4.700 4.700L19.200 7.500"/>')}</span><span data-k="meet">${line('<rect x="4" y="5.500" width="16" height="14.500" rx="2.200"/><path d="M4 10h16M8.500 3.500v4M15.500 3.500v4"/>')}<b>19 min</b></span><span data-k="record"><i></i><b>0:00</b></span></span>
      <div class="i-end"><a class="i-get" href="download.html" data-panel="download"${file === 'download.html' ? ' aria-current="page"' : ''}>Download</a><button class="burger" type="button" aria-label="Menu" aria-expanded="false" aria-controls="menu"><span></span></button></div>
    </div>
    <ul class="i-links" id="menu">${nav.map(([h, n]) => `<li><a href="${h}" data-panel="${h.slice(0, -5)}"${h === file ? ' aria-current="page"' : ''}>${n}</a></li>`).join('')}<li class="i-only"><a href="privacy.html">Privacy</a></li></ul>
    ${Object.entries(panels).map(([k, f]) => `<div class="i-panel" id="i-${k}">${f()}</div>`).join('\n    ')}
    <div class="i-scan" aria-hidden="true"><svg class="i-ring" viewBox="-104 -104 208 208" fill="none"></svg><svg class="i-face" viewBox="-14 -14 52 52" fill="none" stroke="#fff" stroke-width="1.300" stroke-linecap="round">${FACE}</svg><svg class="i-tick" viewBox="-14 -14 52 52" fill="none" stroke="currentColor" stroke-width="1.900" stroke-linecap="round" stroke-linejoin="round"><path pathLength="1" d="m5 12.500 4.700 4.700L19.200 7.500"/></svg></div>
  </nav>
</header>`;
// the home page starts at night, once per visit, and only where motion is welcome
const NIGHT = `<script>if(!matchMedia('(prefers-reduced-motion:reduce)').matches&&!location.hash){let seen;try{seen=sessionStorage.fnSeen;sessionStorage.fnSeen=1}catch(e){}if(!seen)document.documentElement.classList.add('night')}</script>\n`;

const table = () => `<div class="tablewrap" tabindex="0" role="region" aria-label="All features"><table class="all"><thead><tr><th scope="col">Feature</th><th scope="col">Windows</th><th scope="col">Mac</th></tr></thead>${data.features.map(g => `<tbody><tr><th colspan="3" scope="colgroup">${esc(g.group)}</th></tr>${g.items.map(([n, mac = true]) => `<tr><td>${esc(n)}</td><td><i class="yes"><span>Yes</span></i></td><td>${mac ? '<i class="yes"><span>Yes</span></i>' : '<span class="next">Next version</span>'}</td></tr>`).join('')}</tbody>`).join('')}</table></div>`;
const missing = data.features.flatMap(g => g.items).filter(i => i[1] === false).map(i => i[0][0].toLowerCase() + i[0].slice(1)).map(n => n.replace(/^wi-Fi/, 'Wi-Fi'));
const faq = () => data.faq.map(g => `<section class="light band" id="${g.id}"><div class="wrap split"><h2>${esc(g.group)}</h2><div>${g.items.map(([q, a]) => `<details><summary>${esc(q)}</summary><p>${a}</p></details>`).join('')}</div></div></section>`).join('');
const list = notes => { let h = '', open = false; for (const l of notes.split('\n').filter(x => x.trim())) { const li = l.startsWith('- '); if (li !== open) { h += li ? '<ul>' : '</ul>'; open = li; } h += li ? `<li>${md(l.slice(2))}</li>` : `<p>${md(l)}</p>`; } return h + (open ? '</ul>' : ''); };
const versions = system => data.versions[system].map((v, i) => `<article class="version"><h3>${v.version}</h3><div><h4>${esc(v.title)}</h4>${list(v.notes)}<a href="https://github.com/soccersanskar/face-unlock/releases/tag/${v.tag}">See it on GitHub</a></div></article>`).join('');
const DESK = [['day', 'Day', 'The name of the day in large letters over pink mountain peaks'], ['time', 'Time', 'A thin clock over northern lights'], ['stacked', 'Stacked', 'Hours above minutes over desert dunes'], ['dial', 'Dial', 'A round clock over a canyon']];
const desk = () => `<div class="desk" data-desk>${DESK.map(([k, , alt], i) => `<img src="images/desk/${k}.webp" srcset="images/desk/${k}-small.webp 960w, images/desk/${k}.webp 1920w" sizes="(max-width:620px) 180vw, 1200px" width="1920" height="1080" loading="lazy" alt="${alt}"${i ? '' : ' class="on"'}>`).join('')}<div class="desk-pick" role="group" aria-label="Style of the clock">${DESK.map(([, n], i) => `<button type="button" aria-pressed="${!i}">${n}</button>`).join('')}</div></div>`;
// these three say what only Windows has, until data.json holds no `false` any more
const parts = { desk, soon: () => data.features.some(g => g.items.some(i => i[0].startsWith('Clock in four') && i[1] === false)) ? '<span class="soon">Windows now, Mac in 3.2</span>' : '',
  same: () => missing.length ? 'On Windows and on the Mac.' : 'The same on Windows and on the Mac.',
  macCheck: () => "The Mac has the same check, but wasn't measured separately.", windowsNow: () => `Version ${data.versions.windows[0].version}`, macNow: () => `Version ${data.versions.mac[0].version}`, table, faq, windowsVersions: () => versions('windows'), macVersions: () => versions('mac'),
  macNote: () => missing.length ? `<p class="also"><b>Coming to the Mac next:</b> ${missing.join(', ')}. Everything else is the same on both.</p>` : '<p class="also">On a Mac, notifications of other apps are off until you turn them on, because macOS asks for an extra permission.</p>' };

for (const [file, [title, about, extra]] of Object.entries(pages)) {
  const body = read(`pages/${file}`).replace(/\{\{(\w+)\}\}/g, (_, k) => parts[k]());
  const guide = '<div id="guide" class="guide" hidden></div>';
  const css = ['base', 'isle', ...extra, 'site', 'motion'], js = ['downloads', ...extra, 'guide', 'isle', 'site', 'motion'];
  fs.writeFileSync(path.join(out, file), `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(title)}</title>
<meta name="claude:search" content="${file === 'index.html' ? 'Website of FaceNotch, a free app for Windows and Mac that unlocks a computer by webcam and adds a notch at the top of the screen. Visitors pick a download, try the unlock and the notch, and follow a setup guide with pictures. Several pages in black, white and silver.' : esc(about)}">
${file === 'index.html' ? '<meta name="google-site-verification" content="ipLePyhb-Y3vbVlH5vVr4H5EdH6g7Htc_KvqgUGjza0">\n' : ''}<meta name="description" content="${esc(about)}">
<meta property="og:title" content="${esc(title)}">
<meta property="og:description" content="${esc(about)}">
<meta property="og:type" content="website">
<meta name="theme-color" content="#000000">
<link rel="icon" href="images/icon.png">
${css.map(c => `<link rel="stylesheet" href="${fresh(c + '.css')}">`).join('\n')}
${js.map(j => `<script src="${fresh(j + '.js')}" defer></script>`).join('\n')}
${file === 'index.html' ? NIGHT : ''}</head>
<body>
<a class="skip" href="#main">Skip to the content</a>
${isle(file)}
${file === 'guide.html' ? guide.replace(' hidden', ' data-always') : ''}
<main id="main">
${body}
</main>
${file === 'guide.html' ? '' : guide}
<footer>
  <div class="wrap">
    <div class="cols">
      <div><a class="brand" href="index.html"><img src="images/icon.png" width="28" height="28" alt="">FaceNotch<span class="beta">Beta</span></a><p>Free, open source and built by one person. Still in beta, so some things may not work yet.</p></div>
      <div><b>App</b><a href="features.html">Features</a><a href="download.html">Download</a><a href="changelog.html">What's new</a></div>
      <div><b>Help</b><a href="guide.html">Setup guide</a><a href="faq.html">Questions</a><a href="https://github.com/soccersanskar/face-unlock/issues">Report a problem</a></div>
      <div><b>Project</b><a href="safety.html">Safety</a><a href="privacy.html">Privacy</a><a href="terms.html">Terms</a><a href="about.html">About</a><a href="https://github.com/soccersanskar/face-unlock">Code on GitHub</a></div>
    </div>
    <p class="legal">FaceNotch isn't made by or connected to Microsoft, Apple, Google, Anthropic or OpenAI. Their names belong to them. It comes without warranty. This site has no trackers and no cookies. To link the newest files, it asks GitHub what is published.</p>
  </div>
</footer>
</body>
</html>
`);
}
console.log('Built', Object.keys(pages).length, 'pages. Mac still misses:', missing.join(', ') || 'nothing');
