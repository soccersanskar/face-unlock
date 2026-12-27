using System.Xml;
using System.Xml.Linq;

namespace FaceUnlock.Notch;

/// <summary>
/// Where a click on a notification of another app leads: what Windows itself would tell that app. Kind is the pop-up's
/// kind of activation, Site the web page it names, if it names one.
/// </summary>
public sealed record Landing(string App, string Launch, string Kind, string Site)
{
    /// <summary>The one of these pop-ups that has these words. They are as Windows keeps them, the newest first.</summary>
    public static Landing? Find(string app, IEnumerable<string> payloads, IReadOnlyList<string> words)
    {
        if (words.Count == 0) return null;
        foreach (var payload in payloads)
        {
            XElement toast;
            try { toast = XElement.Parse(payload.Trim('\0', '\uFEFF', ' ', '\r', '\n')); }
            catch (XmlException) { continue; }
            var texts = toast.Descendants("text").Select(t => t.Value.Trim()).ToList();
            if (!words.All(texts.Contains)) continue;
            string launch = (string?)toast.Attribute("launch") ?? "";
            var said = toast.Descendants("text").FirstOrDefault(t => (string?)t.Attribute("placement") == "attribution")?.Value.Trim() ?? "";
            return new(app, launch, (string?)toast.Attribute("activationType") ?? "foreground", SiteOf(launch, said));
        }
        return null;
    }

    /// <summary>Browsers write the page into what they are told on a click, and under the words.</summary>
    static string SiteOf(string launch, string said)
    {
        var at = launch.Split('|').FirstOrDefault(p => p.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) ?? (said.Contains('.') && !said.Contains(' ') ? said.Contains("://") ? said : "https://" + said : "");
        return Uri.TryCreate(at, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.UserInfo == "" ? u.GetLeftPart(UriPartial.Authority) + "/" : "";
    }

    /// <summary>A link of an app or a web page. Nothing that opens a file or runs a script.</summary>
    public static bool IsLink(string launch) => Uri.TryCreate(launch, UriKind.Absolute, out var u) && u.Scheme.Length > 1
        && u.Scheme is not ("file" or "javascript" or "vbscript" or "data" or "ms-msdt" or "search-ms" or "search" or "ms-officecmd" or "shell");
}
