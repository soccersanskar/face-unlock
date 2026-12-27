// The 4.0 notch as HTML. The bar of every page and the pictures on the features page are drawn from here.
// Icons: Lucide (ISC licence), copied into icons.json by icons.mjs.
import fs from 'fs';
import path from 'path';
const here = path.dirname(new URL(import.meta.url).pathname);
const icons = JSON.parse(fs.readFileSync(path.join(here, 'icons.json'), 'utf8'));
export const icon = (name, more = '') => {
  if (!icons[name]) throw new Error('No icon ' + name);
  return `<svg class="ic${more ? ' ' + more : ''}" viewBox="0 0 24 24" aria-hidden="true">${icons[name]}</svg>`;
};

/* flat at the top, ears that lean in, corners that never change their curve suddenly. Same formula in top.js */
export const shape = (w, h, r, e) => `M0 0C${e * .55} 0 ${e} ${e * .45} ${e} ${e}L${e} ${h - r}C${e} ${h - r * .36} ${e + r * .36} ${h} ${e + r} ${h}L${w - e - r} ${h}C${w - e - r * .36} ${h} ${w - e} ${h - r * .36} ${w - e} ${h - r}L${w - e} ${e}C${w - e} ${e * .45} ${w - e * .55} 0 ${w} 0Z`;

const TABS = [['home', 'house', 'Home'], ['player', 'music', 'Music'], ['controls', 'sliders-horizontal', 'Controls'], ['tray', 'inbox', 'Tray'], ['calendar', 'calendar', 'Calendar'], ['weather', 'cloud-sun', 'Weather']];
const tabs = (on, live, clock = true) => {
  if (on === 'claude') return tabs('weather', live).replace(icon('cloud-sun') + '<b>Weather</b>', icon('terminal') + '<b>Claude</b>');
  const el = live ? 'button' : 'span';
  return `<div class="n-top"><div class="n-tabs">${TABS.map(([id, ic, name]) => `<${el}${live ? ` type="button" data-go="${id}" aria-label="${name}"` : ''} class="n-tab${id === on ? ' a' : ''}">${icon(ic)}${id === on ? `<b>${name}</b>` : ''}</${el}>`).join('')}</div>${clock ? '<span class="n-time" data-now="time">8:41</span>' : ''}</div>`;
};
const player = (live, all) => { const el = live ? 'button' : 'span', a = n => live ? ` type="button" aria-label="${n}"` : ''; const more = (ic, name) => all ? `<${el}${live ? ` type="button" aria-pressed="false" aria-label="${name}"` : ''} class="n-more" data-mode>${icon(ic)}</${el}>` : ''; return `<span class="n-keys">${more('shuffle', 'Shuffle')}<${el}${a('Previous song')} data-song="-1">${icon('skip-back', 'full')}</${el}><${el}${a('Pause')} class="n-play" data-play>${icon('pause', 'full')}${icon('play', 'full')}</${el}><${el}${a('Next song')} data-song="1">${icon('skip-forward', 'full')}</${el}>${more('repeat', 'Repeat')}</span>`; };
const music = live => `<div class="n-tile n-music"><i class="n-art"></i><span class="n-say"><b data-now="song">Paper Boats</b><small data-now="artist">Nora Lind</small></span>${player(live)}</div>`;
const pills = (names, on) => `<div class="n-seg">${names.map((n, i) => `<span${i === on ? ' class="a"' : ''}>${n}</span>`).join('')}</div>`;
const slider = (kind, name, ic, value, live) => `<div class="n-slide" data-slide="${kind}" style="--v:${value}%"${live ? ` role="slider" tabindex="0" aria-label="${name}" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${value}" aria-orientation="vertical"` : ''}><i></i>${icon(ic)}</div>`;
const FILES = [['image', 'sun', 'beach.jpg', '2.4 MB'], ['folder', 'sky', 'School', '12 files'], ['music', 'plum', 'demo.mp3', '4.1 MB'], ['file-text', 'ink', 'ticket.pdf', '180 KB']];
export const fileIcon = i => `<i class="app g-${FILES[i][1]}">${icon(FILES[i][0])}</i>`;
export const fileName = i => FILES[i][2];
const HOURS = [['Now', 'cloud-sun', 17], ['10', 'sun', 18], ['11', 'sun', 20], ['12', 'sun', 21], ['1', 'cloud-sun', 20], ['2', 'cloud-sun', 19], ['3', 'cloud-sun', 18]];
export const hours = n => `<div class="n-hours">${HOURS.slice(0, n).map(([h, i, t]) => `<span><small>${h}</small>${icon(i)}<b>${t}°</b></span>`).join('')}</div>`;
// December 2026; top.js draws the visitor's own month
export const month = (first = 2, days = 31, today = 26) => `${['S', 'M', 'T', 'W', 'T', 'F', 'S'].map(d => `<small>${d}</small>`).join('')}${'<span></span>'.repeat(first)}${Array.from({ length: days }, (_, i) => `<span${i + 1 === today ? ' class="a"' : ''}>${i + 1}</span>`).join('')}`;

const body = {
  home: live => `${tabs('home', live, false)}<div class="n-row n-two"><div class="n-tile n-clock"><strong data-now="time">8:41</strong><small data-now="date">Saturday, December 26</small></div><div class="n-tile n-now"><strong>17°</strong>${icon('cloud-sun')}<b>Partly cloudy</b><small>Sunset 4:53 PM</small></div></div>${music(live)}`,
  player: live => `${tabs('player', live)}<div class="n-row n-song"><i class="n-art"></i><div><b data-now="song">Paper Boats</b><span data-now="artist">Nora Lind</span>${player(live, true)}</div></div><div class="n-line"><i></i></div><div class="n-ends"><span data-now="gone">1:24</span><span data-now="left">-1:56</span></div><p class="n-was">Played before</p><div class="n-row n-past">${[['sun', 'Slow Sunday', 'Ida Moss'], ['plum', 'Night Bus', 'The Harbors']].map(([c, a, b]) => `<div class="n-tile"><i class="app g-${c}">${icon('music')}</i><span class="n-say"><b>${a}</b><small>${b}</small></span></div>`).join('')}</div>`,
  controls: live => { const el = live ? 'button' : 'div'; return `${tabs('controls', live)}<div class="n-row n-deck"><div class="n-tile n-links">${[['wifi', 'Wi-Fi', 'Home', ''], ['bluetooth', 'Bluetooth', 'Buds, 80%', ''], ['moon', 'Focus', 'Until 10:00', ' v']].map(([i, a, b, c]) => `<${el}${live ? ' type="button" aria-pressed="true"' : ''} class="n-link on${c}"><i>${icon(i)}</i><span class="n-say"><b>${a}</b><small data-on="${b}">${b}</small></span></${el}>`).join('')}</div>${slider('light', 'Brightness', 'sun', 60, live)}${slider('sound', 'Volume', 'volume-2', 72, live)}</div>${music(live)}<div class="n-row n-five">${[['mic-off', 'Mute mic'], ['camera', 'Screenshot'], ['video', 'Record'], ['coffee', 'Awake'], ['lock', 'Lock']].map(([i, n]) => `<${el}${live ? ' type="button" aria-pressed="false"' : ''} class="n-tile n-key">${icon(i)}<small>${n}</small></${el}>`).join('')}</div>`; },
  tray: live => `${tabs('tray', live)}${pills(['Files', 'Copied', 'Note'], 0)}<div class="n-row n-files">${FILES.map((f, i) => `<div class="n-tile n-file" data-file="${i}">${fileIcon(i)}<b>${f[2]}</b><small>${f[3]}</small></div>`).join('')}</div><div class="n-row n-two n-send"><div class="n-tile">${icon('smartphone')}<b>Send to phone</b></div><div class="n-tile">${icon('file-archive')}<b>Zip</b></div></div>`,
  calendar: live => `${tabs('calendar', live)}<div class="n-row n-cal"><div class="n-tile"><b data-now="month">December</b><div class="n-month" data-month>${month()}</div></div><div class="n-events">${[['sky', 'Physics review', '10:00 to 11:00'], ['rose', 'Lunch with Anna', '12:30, Cafe Nord'], ['leaf', 'Football', '5:00 to 6:30']].map(([c, a, b]) => `<div class="n-tile"><i class="g-${c}"></i><span class="n-say"><b>${a}</b><small>${b}</small></span></div>`).join('')}</div></div>`,
  claude: () => `${tabs('claude')}<div class="n-tile n-ask"><b>website wants to run a command</b><code>npm run build</code><div class="n-row"><span class="yes4">Allow</span><span>Deny</span></div></div><div class="n-row n-jobs">${[['blue', 'shop', 'Running the tests'], ['green', 'photos', 'Finished']].map(([c, a, b]) => `<div class="n-tile"><i class="${c}"></i><span class="n-say"><b>${a}</b><small>${b}</small></span></div>`).join('')}</div>`,
  // two pages of the settings window, which has no tabs
  walls: () => `<div class="n-title">Wallpaper</div><div class="n-walls">${[['Live', 'clouds', 1], ['Anime', 'lake'], ['Calm', 'sakura'], ['Space', 'lights'], ['Cars', 'tunnel'], ['Gradients', '']].map(([n, w, moves]) => `<div${w ? ` style="background-image:url(images/walls/${w}-s.webp)"` : ' class="blend"'}><b>${n}</b>${moves ? icon('play', 'full') : ''}</div>`).join('')}</div>`,
  widgets: () => `<div class="n-title">Widgets</div><div class="n-picks">${[['Clock', '<strong data-now="time">8:41</strong>'], ['Weather', `<strong>17°</strong>${icon('cloud-sun')}`], ['Batteries', '<svg viewBox="0 0 50 50" class="n-ring"><circle cx="25" cy="25" r="20"/><circle cx="25" cy="25" r="20" pathLength="100" stroke-dasharray="80 100"/></svg>'], ['Performance', '<span class="n-bars"><i style="--v:62%"></i><i style="--v:38%"></i><i style="--v:51%"></i></span>'], ['Record', '<i class="n-disc"><i class="n-art"></i></i>'], ['Big date', '<strong class="day">26</strong>'], ['Sun', '<svg viewBox="0 0 60 34" class="n-arc"><path d="M4 30A26 26 0 0 1 56 30"/><circle cx="41" cy="9.500" r="4.500"/></svg>'], ['World clock', '<span class="n-zones"><b>Tokyo</b><b>1:41</b><b>Paris</b><b>17:41</b></span>']].map(([n, b]) => `<div><div class="n-tile">${b}</div><small>${n}</small></div>`).join('')}</div>`,
  weather: live => `${tabs('weather', live)}<div class="n-tile n-sky"><div><b>Home</b><strong>17°</strong></div><div>${icon('cloud-sun')}<b>Partly cloudy</b><small>H 21° L 12° Rain 10%</small></div>${hours(7)}</div>`,
};
export const tall = { home: 262, player: 340, controls: 384, tray: 276, calendar: 290, weather: 304, claude: 270, walls: 296, widgets: 296 };
export const page = (name, live) => `<div class="pg" data-p="${name}"><div class="n-page">${body[name](live)}</div></div>`;

const small = {
  volume: `${icon('volume-2')}<span class="n-level" style="--v:72%"></span><b>72</b>`,
  light: `${icon('sun')}<span class="n-level warm" style="--v:60%"></span><b>60</b>`,
  buds: `${icon('headphones')}<b>Buds</b><b class="good">80%</b>`,
};
/* the unlock sign: the lock Sudhendu picked. top.js moves it, sizes and springs are the app's (design-4.0/unlock-sign) */
export const lock = id => `<svg class="lock" viewBox="-44 -44 88 88" aria-hidden="true"><defs><linearGradient id="${id}" x2="0" y2="1"><stop stop-color="#fff"/><stop offset="1" stop-color="#dde0e8"/></linearGradient><linearGradient id="${id}s" gradientUnits="userSpaceOnUse" x2="0" y1="-16" y2="16"><stop stop-color="#141828" stop-opacity="0"/><stop offset=".5" stop-color="#141828" stop-opacity=".16"/><stop offset="1" stop-color="#141828" stop-opacity="0"/></linearGradient></defs><g><path class="k-bow" d="M-14.500 2V-17A14.500 14.500 0 0 1 14.500-17V2"/><path class="k-body" fill="url(#${id})" fill-rule="evenodd" d="M-13.500-7H13.500A11.500 11.500 0 0 1 25 4.500V21.500A11.500 11.500 0 0 1 13.500 33H-13.500A11.500 11.500 0 0 1-25 21.500V4.500A11.500 11.500 0 0 1-13.500-7Z"/><path class="k-light" fill="url(#${id}s)" d="M-25-7H25V33H-25Z" opacity="0"/><path class="k-tick" pathLength="1" d="M-10.500 .8-3.400 8 11-7.400"/></g></svg>`;
const scan = id => `<div class="scan">${lock(id)}</div>`;
/* a still picture of the notch on a wallpaper: name of the page or pop-up, surface, wallpaper */
let n = 0;
export const still = (name, surface, wall, words = '') => {
  const look = name === 'scan', card = name === 'walls' || name === 'widgets', w = small[name] ? 300 : look ? 176 : 496, h = small[name] ? 38 : look ? 142 : tall[name], p = card ? `M28 0H${w - 28}A28 28 0 0 1 ${w} 28V${h - 28}A28 28 0 0 1 ${w - 28} ${h}H28A28 28 0 0 1 0 ${h - 28}V28A28 28 0 0 1 28 0Z` : small[name] ? shape(w, h, 17, 8) : shape(w, h, 46, 14), id = 'r' + n++;
  return `<div class="still" role="img" aria-label="${words}"><img src="images/walls/${wall}.webp" width="2200" height="1375" loading="lazy" alt=""><div class="st${card ? ' set' : ''}" style="width:${w}px;height:${h}px;--cp:path('${p}')"><i class="nt-sh"><i></i></i><i class="nt-bg s-${surface}"></i><svg class="nt-rim" viewBox="0 0 ${w} ${h}" aria-hidden="true"><defs><linearGradient id="${id}" x2="0" y2="1"><stop offset=".1" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#fff" stop-opacity="${/black|graphite/.test(surface) ? .14 : .42}"/></linearGradient></defs><path d="${p}" fill="none" stroke="url(#${id})"/></svg><div class="nt-in">${look ? scan(id + "k") : small[name] ? `<div class="n-pop">${small[name]}</div>` : `<div class="n-page">${body[name](false)}</div>`}</div></div></div>`;
};
