// Makes every page of the site: node build.mjs [output folder]
// pages/*.html holds the content, this file the shared header, footer and lists.
import fs from 'fs';
import path from 'path';
import { createHash } from 'crypto';
import { icon, page as notchPage, still, month, hours, fileIcon, fileName, lock } from './notch.mjs';
const here = path.dirname(new URL(import.meta.url).pathname);
const out = process.argv[2] || path.join(here, '../site');
// a new address for every change, so nobody gets a new page with old scripts from the browser's memory
const fresh = f => `${f}?v=${createHash('sha1').update(fs.readFileSync(path.join(out, f))).digest('hex').slice(0, 8)}`;
const stills = html => html.replace(/\{\{still (\w+) (\w+) (\w+) ([^}]+)\}\}/g, (_, name, surface, wall, words) => still(name, surface, wall, words)); // {{still page surface wallpaper description}}
const read = f => fs.readFileSync(path.join(here, f), 'utf8');
const data = JSON.parse(read('data.json'));
const esc = s => s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
const md = s => esc(s).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>').replace(/\*([^*\s][^*]*?)\*/g, '<i>$1</i>').replace(/`(.+?)`/g, '$1').replace(/\[(.+?)\]\((https:.+?)\)/g, '<a href="$2">$1</a>');

// The mark below and google596fdc199639e313.html in site/ show Google that this site is ours. Both have to stay.
const nav = [['features.html', 'Features'], ['guide.html', 'Setup'], ['safety.html', 'Safety'], ['faq.html', 'Questions']];
const pages = {
  'index.html': ['FaceNotch', 'Unlock your Windows PC or Mac with the webcam you already have, and get a notch with your music, controls and files. Free and open source.', ['home']],
  'features.html': ['Features of FaceNotch', 'Everything FaceNotch does at the lock screen, in the notch and on the desktop, on Windows and Mac.', ['pics']],
  'download.html': ['Download FaceNotch', 'Free beta downloads of FaceNotch for Windows and Mac: full, with no AI features, only the notch or only face unlock.', ['pics']],
  'guide.html': ['Set up FaceNotch', 'Step by step setup with pictures for Windows and Mac, and help when something goes wrong.', ['pics']],
  'safety.html': ['How safe is FaceNotch?', 'How FaceNotch recognizes you, how easily it can be fooled, what it stores and what goes online.', ['pics']],
  'privacy.html': ['Privacy at FaceNotch', 'What FaceNotch reads, keeps and sends, including what it does with your Google Calendar.', []],
  'terms.html': ['Terms of use of FaceNotch', 'FaceNotch is free and comes without warranty. What that means, and what we ask of you.', []],
  'faq.html': ['Questions about FaceNotch', 'Answers about setup, unlocking, safety, the notch and removing FaceNotch.', []],
  'changelog.html': ["What's new in FaceNotch", 'Every version of FaceNotch for Windows and Mac and what changed.', []],
  'about.html': ['About FaceNotch', 'Who makes FaceNotch, what it is built on and how to help.', []],
  '404.html': ['Page not found', 'This page does not exist.', []],
};

/* the notch at the top, see top.js. Each link has a panel that opens in the notch */
const card = (href, top, name, text) => `<a class="i-card" href="${href}">${top}${name ? `<b>${esc(name)}</b>` : ''}${esc(text)}</a>`;
const cards = (n, ...c) => `<div class="i-grid" style="--n:${n}">${c.join('')}</div>`;
const foot = (...l) => `<div class="i-foot">${l.map(([h, t]) => `<a href="${h}">${esc(t)}</a>`).join('')}</div>`;
const now = o => data.versions[o][0];
const get = (system, name, text) => `<a class="i-card" data-hero="${system}" href="download.html">${icon('download')}<b>${name}</b>Version ${now(system).version}, ${text}</a>`;
const panels = {
  features: () => cards(2, card('features.html#lock', icon('lock'), 'Lock screen', 'Opens when you look at it'), card('features.html#everyday', icon('music'), 'Every day', 'Music, controls, files, calendar'), card('features.html#desktop', icon('monitor'), 'Your desktop', 'Widgets, clock, wallpapers, dock'), card('features.html#ai', icon('terminal'), 'AI', 'Claude Code and Codex')) + foot(['changelog.html', "What's new"], ['features.html#all', 'Full list']),
  guide: () => cards(2, card('guide.html#setup-windows-full', '', 'On Windows', 'Every step with a picture'), card('guide.html#setup-mac-full', '', 'On a Mac', 'With the Open Anyway step')) + foot(['guide.html#help', 'Something went wrong?']),
  safety: () => cards(2, card('safety.html', '<strong>5 of 56</strong>', '', 'fake faces got in when the developer tried'), card('privacy.html', '', 'Privacy', 'What FaceNotch reads, keeps and sends')) + foot(['safety.html#online', 'What goes online']),
  faq: () => cards(2, ...data.faq.slice(0, 4).map(g => card('faq.html#' + g.id, '', g.group, g.items[0][0]))) + foot(...data.faq.slice(4).map(g => ['faq.html#' + g.id, g.group])),
  download: () => cards(2, get('windows', 'Windows', 'for Windows 10 and 11'), get('mac', 'Mac', 'for Macs with Apple silicon')) + foot(['download.html', 'The setup asks which version you want']),
};
const bar = file => { const here = h => h === file ? ' aria-current="page"' : '', li = ([h, n]) => `<li><a href="${h}" data-panel="${h.slice(0, -5)}"${here(h)}>${n}</a></li>`;
return `<header class="bar" data-tone="${file === 'index.html' ? 'clear' : 'dark'}">
  <div class="b-row">
    <a class="b-brand" href="index.html"><img src="images/icon-64.png" width="28" height="28" alt=""><span class="name">FaceNotch</span><span class="beta">Beta</span></a>
    <nav aria-label="Main"><ul>${nav.slice(0, 2).map(li).join('')}</ul><ul>${nav.slice(2).map(li).join('')}</ul></nav>
    <a class="b-get" href="download.html" data-panel="download"${here('download.html')}>Download</a><button class="burger" type="button" aria-label="Menu" aria-expanded="false" aria-controls="p-menu"><span></span></button>
  </div>
  <div class="nt" data-open="no" role="region" aria-label="The notch, to try">
    <i class="nt-sh"><i></i></i>${['black', 'graphite', 'frosted', 'liquid', 'gradient', 'music'].map(s => `<i class="nt-bg s-${s}"></i>`).join('')}
    <svg class="nt-rim" aria-hidden="true"><defs><linearGradient id="rim" x2="0" y2="1"><stop offset=".1" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#fff" stop-opacity=".1"/></linearGradient></defs><path/></svg>
    <div class="nt-in">
      <div class="pg" data-p="closed"><div class="c-in" data-now="time">8:41</div></div>
      <div class="pg" data-p="live" aria-hidden="true"><div class="c-in c-live"><i class="n-art"></i><span class="c-bars"><i></i><i></i><i></i><i></i></span></div></div>
      <div class="pg" data-p="scan" aria-hidden="true"><div class="scan">${lock('lk')}</div></div>
      ${['home', 'player', 'controls', 'tray', 'calendar', 'weather'].map(n => notchPage(n, true)).join('\n      ')}
      ${Object.entries(panels).map(([k, f]) => `<div class="pg" data-p="${k}"><div class="i-pad">${f()}</div></div>`).join('\n      ')}
      <div class="pg" data-p="menu" id="p-menu"><div class="i-pad i-menu">${[...nav, ['changelog.html', "What's new"], ['privacy.html', 'Privacy']].map(([h, n]) => `<a href="${h}"${here(h)}>${n}</a>`).join('')}</div></div>
    </div>
  </div>
</header>`; };
const SKINS = [['Black', 'fuji', '#000'], ['Graphite', 'tunnel', 'linear-gradient(#17181b,#232529)'], ['Frosted', 'clouds', '#16161e8c', 'blur(8px) saturate(170%)'], ['Liquid', 'temple', '#0c0c1266', 'blur(2px) saturate(165%)'], ['Gradient', 'lights', 'linear-gradient(100deg,#5b3df5,#27a3ff 50%,#ff5fa2)']];
const WALLS = ['bonsai', 'music', 'dew', 'fuji', 'tunnel', 'clouds', 'temple', 'lights', 'mushrooms', 'sakura'];
const ringOf = (v, i, k = '') => `<span${k ? ` style="--k:${k}"` : ''}><svg viewBox="0 0 54 54"><circle cx="27" cy="27" r="24"/><circle cx="27" cy="27" r="24" pathLength="100" stroke-dasharray="${v} 100"/></svg>${icon(i)}</span>`;
const homeParts = {
  walls: () => WALLS.map((w, i) => w === 'music' ? '<div class="wall s-music" data-wall="music"></div>' : i ? `<div class="wall" data-wall="${w}" data-src="images/walls/${w}.webp"></div>` : `<div class="wall on" data-wall="${w}"><picture><source media="(max-aspect-ratio:4/5)" srcset="images/walls/${w}-phone.webp"><img src="images/walls/${w}.webp" alt="" fetchpriority="high"></picture></div>`).join(''),
  skins: () => SKINS.map(([n, w, k, f], i) => `<button type="button" aria-pressed="${!i}"><i style="background-image:url(images/walls/${w}-s.webp);--k:${k}${f ? `;--f:${f}` : ''}"></i>${n}</button>`).join(''),
  files: () => [0, 1, 2, 3].map(i => `<div class="drop">${fileIcon(i)}${fileName(i)}</div>`).join(''),
  widgets: () => `<div class="group"><div class="wd glass w-sky"><b>Home</b><strong>17°</strong><span>${icon('cloud-sun')}<small>H 21° L 12°</small></span>${hours(6)}</div><div class="wd glass w-cal"><b data-now="month">December</b><div class="n-month" data-month>${month()}</div></div><div class="wd glass w-bat">${ringOf(82, 'laptop')}${ringOf(80, 'headphones')}${ringOf(64, 'smartphone')}${ringOf(18, 'keyboard', '#ff9f43')}</div></div><div class="wd w-time"><strong data-now="time">8:41</strong><span data-now="date">Saturday, December 26</span></div><div class="wd glass dock">${[['layout-grid', 'dusk'], ['folder', 'sky', 1], ['globe', 'sea', 1], ['image', 'sun', 1], ['message-circle', 'leaf', 1], ['mail', 'ink'], ['terminal', 'coal'], ['gamepad-2', 'plum']].map(([i, c, run]) => `<i class="app g-${c}${run ? ' run' : ''}">${icon(i)}</i>`).join('')}<hr><div class="side"><i class="n-art"></i><span><b data-now="song">Paper Boats</b><small data-now="artist">Nora Lind</small></span></div><hr><div class="side">${icon('wifi')}${icon('volume-2')}${icon('battery-full')}<b data-now="time">8:41</b></div></div>`,
  /* the whole desktop in one picture: same widgets, clock and dock as on the home page */
  desktop4: () => `<div class="still wide" role="img" aria-label="A desktop with widgets for weather, calendar and batteries, a large clock and a dock"><img src="images/walls/sakura.webp" width="2200" height="1375" loading="lazy" alt=""><div class="st desk4" style="width:1440px;height:900px">${homeParts.widgets()}</div></div>`,
  crowd: () => { const inn = [9, 22, 30, 41, 51]; return `<div><div class="crowd" role="img" aria-label="56 dots, 5 of them yellow because they got in">${Array.from({ length: 56 }, (_, i) => `<svg viewBox="-12 -12 24 24" style="--i:${i}"${inn.includes(i) ? ' class="in"' : ''}><circle r="7"/></svg>`).join('')}</div><p class="crowd-note">Every dot is one try. The yellow ones got in.</p></div>`; },
};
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
const parts = { ...homeParts, desk, soon: () => data.features.some(g => g.items.some(i => i[0].startsWith('Clock in four') && i[1] === false)) ? '<span class="soon">Windows now, Mac in 3.2</span>' : '',
  same: () => missing.length ? 'On Windows and on the Mac.' : 'The same on Windows and on the Mac.',
  macCheck: () => "The Mac has the same check, but wasn't measured separately.", windowsNow: () => `Version ${data.versions.windows[0].version}`, macNow: () => `Version ${data.versions.mac[0].version}`, table, faq, windowsVersions: () => versions('windows'), macVersions: () => versions('mac'),
  macNote: () => missing.length ? `<p class="also"><b>Coming to the Mac next:</b> ${missing.join(', ')}. Everything else is the same on both.</p>` : '<p class="also">On a Mac, notifications of other apps show in the notch once you allow it in macOS, under Accessibility. Copying text from the screen finds no words on macOS 27 yet.</p>' };

for (const [file, [title, about, extra]] of Object.entries(pages)) {
  const body = stills(read(`pages/${file}`)).replace(/\{\{(\w+)\}\}/g, (_, k) => parts[k]());
  const guide = '<div id="guide" class="guide" hidden></div>';
  const css = ['base', 'n4', ...extra.filter(e => e !== 'home'), 'site', 'top', ...extra.filter(e => e === 'home'), 'motion', 'fx'], js = ['downloads', ...extra.filter(e => e !== 'home'), 'guide', 'top', ...extra.filter(e => e === 'home'), 'site', 'motion', 'fx'];
  fs.writeFileSync(path.join(out, file), `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(title)}</title>
<meta name="claude:search" content="${file === 'index.html' ? 'Website of FaceNotch, a free app for Windows and Mac that unlocks a computer by webcam and adds a notch at the top of the screen. Visitors scroll through scenes in which the notch plays music, dims the screen, changes its surface and collects files, pick a download and follow a setup guide with pictures.' : esc(about)}">
${file === 'index.html' ? '<meta name="google-site-verification" content="ipLePyhb-Y3vbVlH5vVr4H5EdH6g7Htc_KvqgUGjza0">\n' : ''}<meta name="description" content="${esc(about)}">
<meta property="og:title" content="${esc(title)}">
<meta property="og:description" content="${esc(about)}">
<meta property="og:type" content="website">
<meta name="theme-color" content="#000000">
<link rel="icon" href="images/icon.png?v=fn">
<link rel="apple-touch-icon" href="images/icon-180.png?v=fn">
${css.map(c => `<link rel="stylesheet" href="${fresh(c + '.css')}">`).join('\n')}
${js.map(j => `<script src="${fresh(j + '.js')}" defer></script>`).join('\n')}
${file === 'index.html' ? NIGHT : ''}</head>
<body>
<a class="skip" href="#main">Skip to the content</a>
${bar(file)}
${file === 'guide.html' ? guide.replace(' hidden', ' data-always') : ''}
<main id="main">
${body}
</main>
${file === 'guide.html' ? '' : guide}
<footer>
  <div class="wrap">
    <div class="cols">
      <div><a class="brand" href="index.html"><img src="images/icon-64.png" width="28" height="28" alt="" loading="lazy">FaceNotch<span class="beta">Beta</span></a><p>Free, open source and built by one person. Still in beta, so some things may not work yet.</p></div>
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
