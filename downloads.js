// Every download on the site comes from here.
// The page asks GitHub which files are published and links to the newest ones.
// If GitHub can't be reached, it uses the links below.
window.FaceNotchDownloads = (() => {
  const repo = 'soccersanskar/face-unlock';
  const releases = `https://github.com/${repo}/releases`;
  const win = `${releases}/latest/download/`;
  const mac = `${releases}/download/mac-v4.2.4/`; // only used when GitHub can't be asked: change it with each Mac release
  const files = {
    windows: {
      full: { name: /^FaceUnlockSetup\.exe$/, url: win + 'FaceUnlockSetup.exe' },
      noai: { name: /^FaceUnlockSetup-NoAI\.exe$/, url: win + 'FaceUnlockSetup-NoAI.exe' },
      notch: { name: /^FaceNotchSetup-NotchOnly\.exe$/, url: win + 'FaceNotchSetup-NotchOnly.exe' },
      notchnoai: { name: /^FaceNotchSetup-NotchOnly-NoAI\.exe$/, url: win + 'FaceNotchSetup-NotchOnly-NoAI.exe' },
      face: { name: /^FaceNotchSetup-FaceOnly\.exe$/, url: win + 'FaceNotchSetup-FaceOnly.exe' },
    },
    mac: {
      full: { name: /^Face(Notch|Unlock)-Mac\.dmg$/, url: mac + 'FaceNotch-Mac.dmg' },
      noai: { name: /^Face(Notch|Unlock)-Mac-NoAI\.dmg$/, url: mac + 'FaceNotch-Mac-NoAI.dmg' },
      notch: { name: /^FaceNotch-Mac-NotchOnly\.dmg$/, url: mac + 'FaceNotch-Mac-NotchOnly.dmg' },
      notchnoai: { name: /^FaceNotch-Mac-NotchOnly-NoAI\.dmg$/, url: mac + 'FaceNotch-Mac-NotchOnly-NoAI.dmg' },
      face: { name: /^FaceNotch-Mac-FaceOnly\.dmg$/, url: mac + 'FaceNotch-Mac-FaceOnly.dmg' },
    },
  };
  async function refresh() {
    const answer = await fetch(`https://api.github.com/repos/${repo}/releases?per_page=60`, { headers: { Accept: 'application/vnd.github+json' } });
    if (!answer.ok) throw new Error('GitHub answered ' + answer.status);
    const list = (await answer.json()).filter(r => !r.draft && !r.prerelease);
    for (const [system, tag] of [['windows', /^v\d/], ['mac', /^mac-v\d/]]) {
      for (const file of Object.values(files[system])) {
        for (const release of list.filter(r => tag.test(r.tag_name))) {
          const asset = release.assets.find(a => file.name.test(a.name));
          if (!asset || !asset.browser_download_url.startsWith(releases)) continue;
          Object.assign(file, { url: asset.browser_download_url, version: release.tag_name.replace(/^(mac-)?v/, '').replace(/^(\d+\.\d+)\.0$/, '$1'), size: Math.round(asset.size / 1048576) + ' MB' });
          break;
        }
      }
    }
  }
  return { repo, releases, files, refresh };
})();
