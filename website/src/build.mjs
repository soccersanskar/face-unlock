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
const md = s => esc(s).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>').replace(/`(.+?)`/g, '$1').replace(/\[(.+?)\]\((https:.+?)\)/g, '<a href="$2">$1</a>');

// The mark below and google596fdc199639e313.html in site/ show Google that this site is ours. Both have to stay.
const nav = [['features.html', 'Features'], ['guide.html', 'Setup'], ['safety.html', 'Safety'], ['faq.html', 'Questions'], ['changelog.html', "What's new"]];
const pages = {
  'index.html': ['FaceNotch', 'Unlock your Windows PC or Mac with the webcam you already have, and get a notch with your music, controls and copies. Free and open source.', ['notch', 'pics']],
  'features.html': ['Features of FaceNotch', 'Everything FaceNotch does at the lock screen and in the notch, on Windows and Mac.', ['notch', 'pics']],
  'download.html': ['Download FaceNotch', 'Free downloads of FaceNotch for Windows and Mac: full, with no AI features, only the notch or only face unlock.', ['pics']],
  'guide.html': ['Set up FaceNotch', 'Step by step setup with pictures for Windows and Mac, and help when something goes wrong.', ['pics']],
  'safety.html': ['How safe is FaceNotch?', 'How FaceNotch recognizes you, how easily it can be fooled, what it stores and what goes online.', ['pics']],
  'privacy.html': ['Privacy at FaceNotch', 'What FaceNotch reads, keeps and sends, including what it does with your Google Calendar.', []],
  'terms.html': ['Terms of use of FaceNotch', 'FaceNotch is free and comes without warranty. What that means, and what we ask of you.', []],
  'faq.html': ['Questions about FaceNotch', 'Answers about setup, unlocking, safety, the notch and removing FaceNotch.', []],
  'changelog.html': ["What's new in FaceNotch", 'Every version of FaceNotch for Windows and Mac and what changed.', []],
  'about.html': ['About FaceNotch', 'Who makes FaceNotch, what it is built on and how to help.', ['pics']],
  '404.html': ['Page not found', 'This page does not exist.', []],
};

const table = () => `<div class="tablewrap" tabindex="0" role="region" aria-label="All features"><table class="all"><thead><tr><th scope="col">Feature</th><th scope="col">Windows</th><th scope="col">Mac</th></tr></thead>${data.features.map(g => `<tbody><tr><th colspan="3" scope="colgroup">${esc(g.group)}</th></tr>${g.items.map(([n, mac = true]) => `<tr><td>${esc(n)}</td><td><i class="yes"><span>Yes</span></i></td><td>${mac ? '<i class="yes"><span>Yes</span></i>' : '<span class="next">Next version</span>'}</td></tr>`).join('')}</tbody>`).join('')}</table></div>`;
const missing = data.features.flatMap(g => g.items).filter(i => i[1] === false).map(i => i[0][0].toLowerCase() + i[0].slice(1)).map(n => n.replace(/^wi-Fi/, 'Wi-Fi'));
const faq = () => data.faq.map(g => `<section class="light band" id="${g.id}"><div class="wrap split"><h2>${esc(g.group)}</h2><div>${g.items.map(([q, a]) => `<details><summary>${esc(q)}</summary><p>${a}</p></details>`).join('')}</div></div></section>`).join('');
const list = notes => { let h = '', open = false; for (const l of notes.split('\n').filter(x => x.trim())) { const li = l.startsWith('- '); if (li !== open) { h += li ? '<ul>' : '</ul>'; open = li; } h += li ? `<li>${md(l.slice(2))}</li>` : `<p>${md(l)}</p>`; } return h + (open ? '</ul>' : ''); };
const versions = system => data.versions[system].map((v, i) => `<article class="version"><h3>${v.version}</h3><div><h4>${esc(v.title)}</h4>${list(v.notes)}<a href="https://github.com/soccersanskar/face-unlock/releases/tag/${v.tag}">See it on GitHub</a></div></article>`).join('');
const parts = { windowsNow: () => `Version ${data.versions.windows[0].version}`, macNow: () => `Version ${data.versions.mac[0].version}`, table, faq, windowsVersions: () => versions('windows'), macVersions: () => versions('mac'),
  macNote: () => missing.length ? `<p class="also"><b>Coming to the Mac next:</b> ${missing.join(', ')}. Everything else is the same on both.</p>` : '<p class="also">On a Mac, notifications of other apps are off until you turn them on, because macOS asks for an extra permission.</p>' };

for (const [file, [title, about, extra]] of Object.entries(pages)) {
  const body = read(`pages/${file}`).replace(/\{\{(\w+)\}\}/g, (_, k) => parts[k]());
  const guide = '<div id="guide" class="guide" hidden></div>';
  const css = ['base', ...extra, 'site', 'motion'], js = ['downloads', ...extra, 'guide', 'site', 'motion'];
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
</head>
<body>
<a class="skip" href="#main">Skip to the content</a>
<header class="nav">
  <nav class="wrap" aria-label="Main">
    <a class="brand" href="index.html"><img src="images/icon.png" width="28" height="28" alt="">FaceNotch</a>
    <div class="links" id="menu">${nav.map(([h, n]) => `<a class="navlink" href="${h}"${h === file ? ' aria-current="page"' : ''}>${n}</a>`).join('')}</div>
    <a class="pill small" href="download.html"${file === 'download.html' ? ' aria-current="page"' : ''}>Download</a>
    <button class="burger" type="button" aria-label="Menu" aria-expanded="false" aria-controls="menu"><span></span></button>
  </nav>
</header>
${file === 'guide.html' ? guide.replace(' hidden', ' data-always') : ''}
<main id="main">
${body}
</main>
${file === 'guide.html' ? '' : guide}
<footer>
  <div class="wrap">
    <div class="cols">
      <div><a class="brand" href="index.html"><img src="images/icon.png" width="28" height="28" alt="">FaceNotch</a><p>Free, open source and built by one person.</p></div>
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
