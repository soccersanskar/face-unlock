namespace FaceUnlock.Notch;

/// <summary>What the search panel finds besides apps and files, and how it puts them in order.</summary>
public static class Searching
{
    /// <summary>Pages of Windows' settings: name, what opens it, other words for it.</summary>
    static readonly (string Name, string Open, string Words)[] Pages =
    [
        ("Settings", "ms-settings:", "preferences options"),
        ("Display", "ms-settings:display", "screen monitor resolution scale brightness"),
        ("Night light", "ms-settings:nightlight", "blue light warm"),
        ("Sound", "ms-settings:sound", "audio volume speakers microphone output input"),
        ("Volume mixer", "ms-settings:apps-volume", "sound per app"),
        ("Notifications", "ms-settings:notifications", "pop-ups do not disturb"),
        ("Focus", "ms-settings:quiethours", "do not disturb quiet"),
        ("Power and battery", "ms-settings:powersleep", "sleep screen off energy saver"),
        ("Storage", "ms-settings:storagesense", "disk space cleanup"),
        ("Multitasking", "ms-settings:multitasking", "snap windows desktops"),
        ("Clipboard", "ms-settings:clipboard", "copy history"),
        ("About this PC", "ms-settings:about", "system info specs processor ram version name"),
        ("Bluetooth and devices", "ms-settings:bluetooth", "pair headphones"),
        ("Printers and scanners", "ms-settings:printers", "print"),
        ("Mouse", "ms-settings:mousetouchpad", "pointer speed scroll"),
        ("Touchpad", "ms-settings:devices-touchpad", "trackpad gestures"),
        ("Typing", "ms-settings:typing", "keyboard autocorrect suggestions"),
        ("Wi-Fi", "ms-settings:network-wifi", "wireless internet network password"),
        ("Network and internet", "ms-settings:network", "ethernet connection"),
        ("VPN", "ms-settings:network-vpn", "private network"),
        ("Mobile hotspot", "ms-settings:network-mobilehotspot", "share internet tethering"),
        ("Airplane mode", "ms-settings:network-airplanemode", "flight"),
        ("Background", "ms-settings:personalization-background", "wallpaper desktop picture"),
        ("Colors", "ms-settings:personalization-colors", "dark mode light mode accent theme"),
        ("Themes", "ms-settings:themes", "cursor sounds"),
        ("Lock screen", "ms-settings:lockscreen", "screensaver"),
        ("Taskbar", "ms-settings:taskbar", "system tray"),
        ("Fonts", "ms-settings:fonts", "typeface"),
        ("Installed apps", "ms-settings:appsfeatures", "uninstall programs remove add"),
        ("Default apps", "ms-settings:defaultapps", "browser open with"),
        ("Startup apps", "ms-settings:startupapps", "autostart sign in boot"),
        ("Accounts", "ms-settings:yourinfo", "profile picture email microsoft"),
        ("Sign-in options", "ms-settings:signinoptions", "password pin hello fingerprint face"),
        ("Other users", "ms-settings:otherusers", "family add account"),
        ("Date and time", "ms-settings:dateandtime", "clock timezone"),
        ("Language and region", "ms-settings:regionlanguage", "keyboard layout country"),
        ("Game Mode", "ms-settings:gaming-gamemode", "gaming performance"),
        ("Captures", "ms-settings:gaming-gamedvr", "game bar record"),
        ("Accessibility", "ms-settings:easeofaccess", "ease of access magnifier contrast narrator"),
        ("Privacy and security", "ms-settings:privacy", "permissions"),
        ("Camera access", "ms-settings:privacy-webcam", "webcam permission"),
        ("Microphone access", "ms-settings:privacy-microphone", "mic permission"),
        ("Location", "ms-settings:privacy-location", "gps permission"),
        ("Windows Update", "ms-settings:windowsupdate", "updates upgrade"),
        ("Windows Security", "windowsdefender:", "antivirus defender virus firewall scan"),
        ("Recovery", "ms-settings:recovery", "reset this pc"),
        ("Activation", "ms-settings:activation", "license product key"),
        ("Device Manager", "devmgmt.msc", "drivers hardware"),
        ("Disk Management", "diskmgmt.msc", "partition drive"),
        ("Task Manager", "taskmgr.exe", "processes memory cpu end task"),
        ("Control Panel", "control.exe", "classic"),
    ];

    /// <summary>How well a setting fits. Its other words count for less than its name.</summary>
    public static double Fit(string name, string words, string typed) => Math.Max(Finder.Fit(name, typed), typed.Trim().Length > 2 ? Finder.Fit(words, typed) * 0.6 : 0);

    public static List<Found> Settings(string typed, int most = 4) =>
        [.. Pages.Select(p => (p, Fit: Fit(p.Name, p.Words, typed))).Where(x => x.Fit > 0).OrderByDescending(x => x.Fit).ThenBy(x => x.p.Name.Length).Take(most).Select(x => new Found("setting", x.p.Name, "Setting", x.p.Open))];

    public static readonly string[] Sections = ["Games", "Internet", "Chat", "Music and video", "Create", "Code", "Work", "Tools", "More"];

    /// <summary>The words that put an app in each section, in the order in which they are tried. Words are whole, so that "code" isn't found in "barcode".</summary>
    static readonly (string Section, string Words)[] Kinds =
    [
        ("Code", "visual studio|vs code|roblox studio|terminal|powershell|command prompt|git|github|python|node.js|android studio|intellij|pycharm|docker|cursor|sublime|notepad++|wsl|ubuntu|claude|postman|developer"),
        ("Games", "steam|epic games|xbox|roblox player|roblox|minecraft|lunar client|fishstrap|bloxstrap|riot|valorant|league of legends|rocket league|fortnite|battle.net|ubisoft|ea app|gog galaxy|game|games|solitaire|curseforge|modrinth|prism launcher|geforce now"),
        ("Create", "blender|bambu studio|orcaslicer|cura|figma|photoshop|illustrator|premiere|after effects|davinci|resolve|gimp|krita|paint|paint 3d|audacity|fl studio|ableton|canva|clipchamp|capcut|fusion|autocad|sketchup|unity|unreal|video editor|obs studio|obs"),
        ("Internet", "edge|chrome|firefox|brave|opera|opera gx|vivaldi|browser|comet|shift|arc|safari|tor|warp|vpn|cloudflare|nordvpn|expressvpn|qbittorrent"),
        ("Chat", "discord|teams|zoom|slack|whatsapp|telegram|signal|messenger|skype|mail|outlook|thunderbird|phone link"),
        ("Music and video", "spotify|apple music|apple tv|itunes|vlc|media player|netflix|disney|prime video|youtube|twitch|photos|camera|films|movies|tv|sound recorder|music"),
        ("Work", "word|excel|powerpoint|onenote|office|microsoft 365|notion|obsidian|acrobat|pdf|libreoffice|onedrive|dropbox|google drive|calendar|to do|sticky notes|copilot"),
        ("Tools", "settings|control panel|calculator|notepad|snipping tool|task manager|file explorer|explorer|clock|weather|maps|store|security|backup|lenovo|vantage|nvidia|amd|intel|logitech|razer|corsair|armoury|7-zip|winrar|powertoys|registry|disk|device|remote desktop|magnifier|narrator|character map|recovery|feedback|help|tips|quick assist|facenotch|face unlock"),
    ];

    /// <summary>Which section an app belongs to, told from its name on this PC. Nothing is sent anywhere.</summary>
    public static string Section(string name, string open)
    {
        var padded = " " + string.Join(' ', name.ToLowerInvariant().Split([' ', '-', '_', '(', ')'], StringSplitOptions.RemoveEmptyEntries)) + " ";
        var link = open.ToLowerInvariant();
        if (link.Contains("steam://") || link.Contains("steamapps") || link.Contains("com.epicgames") || link.Contains("\\riot games\\")) return "Games";
        foreach (var (section, words) in Kinds)
            if (words.Split('|').Any(w => padded.Contains(" " + w + " "))) return section;
        return "More";
    }

    /// <summary>The apps by section and then by name. A section of one isn't worth a heading, so that one goes under "More".</summary>
    public static (List<Found> Apps, List<(string Name, int Count)> Parts) Sorted(IEnumerable<Found> apps)
    {
        var groups = apps.GroupBy(a => Section(a.Name, a.Open)).ToDictionary(g => g.Key, g => g.ToList());
        var more = groups.GetValueOrDefault("More") ?? [];
        foreach (var lone in groups.Where(g => g.Key != "More" && g.Value.Count == 1).Select(g => g.Key).ToArray()) { more.AddRange(groups[lone]); groups.Remove(lone); }
        if (more.Count > 0) groups["More"] = more;
        List<Found> all = [];
        List<(string, int)> parts = [];
        foreach (var name in Sections)
            if (groups.TryGetValue(name, out var here)) { all.AddRange(here.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)); parts.Add((name, here.Count)); }
        return (all, parts);
    }

    /// <summary>The page on the web with what was typed.</summary>
    public static Found Web(string typed) => new("web", $"Search the web for \"{typed}\"", "Web", "https://www.google.com/search?q=" + Uri.EscapeDataString(typed));
}
