// Copies the icons we use out of Lucide: node icons.mjs <folder of lucide-static>
import fs from 'fs';
import path from 'path';
const here = path.dirname(new URL(import.meta.url).pathname);
const use = 'shuffle repeat house sliders-horizontal inbox calendar monitor cloud-sun sun moon skip-back skip-forward pause play wifi bluetooth volume-2 mic-off camera video coffee lock smartphone file-archive image folder music file-text headphones laptop keyboard layout-grid globe mail message-circle terminal gamepad-2 battery-full download check chevron-right'.split(' ');
const out = Object.fromEntries(use.map(n => [n, fs.readFileSync(path.join(process.argv[2], 'icons', n + '.svg'), 'utf8').replace(/<!--.*?-->/gs, '').replace(/^[\s\S]*?<svg[\s\S]*?>|<\/svg>\s*$/g, '').replace(/\s+/g, ' ').replaceAll(' />', '/>').replaceAll('> <', '><').trim()]));
fs.writeFileSync(path.join(here, 'icons.json'), JSON.stringify(out, null, 1));
