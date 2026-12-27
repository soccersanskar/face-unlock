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

    /// <summary>The page on the web with what was typed.</summary>
    public static Found Web(string typed) => new("web", $"Search the web for \"{typed}\"", "Web", "https://www.google.com/search?q=" + Uri.EscapeDataString(typed));
}
