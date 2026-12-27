using SkiaSharp;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace FaceUnlock.Notch;

/// <summary>
/// The notifications of other apps, once the person has allowed that in Windows. It only reads them: Windows has no
/// way to replace its own pop-ups, but it can keep them back while these still arrive, see Hush.
/// </summary>
sealed class Alerts(Action<Alert> came)
{
    HashSet<uint>? _seen;
    readonly Dictionary<string, SKImage?> _logos = [];
    bool _busy;

    /// <summary>Asks Windows. Call it from the window's own thread, which Windows needs for its question.</summary>
    public static async Task<bool> Allowed()
    {
        try
        {
            var listener = UserNotificationListener.Current;
            var now = listener.GetAccessStatus();
            if (now != UserNotificationListenerAccessStatus.Allowed) now = await listener.RequestAccessAsync();
            return now == UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Whether it was allowed, without asking.</summary>
    public static bool IsAllowed
    {
        get { try { return UserNotificationListener.Current.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed; } catch (Exception) { return false; } }
    }

    public void Forget() => _seen = null;
    /// <summary>A notification that is really a mail gets a mail card.</summary>
    public bool MailCards { get; set; } = true;

    /// <summary>Looks for new ones. Windows can tell by itself only to apps from its store, so this is asked now and then.</summary>
    public async Task Look()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var all = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            var before = _seen;
            _seen = [.. all.Select(n => n.Id)];
            if (before == null) return; // what was there already is no news
            foreach (var n in all.Where(n => !before.Contains(n.Id)).OrderBy(n => n.CreationTime).TakeLast(3))
            {
                var words = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t != "").ToArray() ?? [];
                string app = "", id = "";
                SKImage? logo = null;
                try { app = n.AppInfo.DisplayInfo.DisplayName; id = n.AppInfo.AppUserModelId; logo = await Logo(id, n.AppInfo); } catch (Exception) { }
                if (words.Length == 0 && app == "") continue;
                // Looked up now: once it is cleared away in Windows, it can't be found any more.
                var lands = id == "" ? null : await Task.Run(() => Lander.Of(n.Id, id, words));
                var open = id == "" ? "" : @"shell:AppsFolder\" + id;
                came(MailCards && Mail.FromNotification(id, app, words) is { } m
                    ? new(m.From, m.Title, m.Body, open, logo, "mail", true, Lands: lands)
                    : new(app, words.FirstOrDefault() ?? app, string.Join(" ", words.Skip(1)), open, logo, "bell", true, Lands: lands));
            }
        }
        catch (Exception) { }
        finally { _busy = false; }
    }

    async Task<SKImage?> Logo(string id, Windows.ApplicationModel.AppInfo app)
    {
        if (_logos.TryGetValue(id, out var known)) return known;
        SKImage? made = null;
        try
        {
            using var from = await app.DisplayInfo.GetLogo(new(64, 64)).OpenReadAsync();
            if (from.Size is > 0 and < 4_000_000)
            {
                using var reader = new DataReader(from);
                await reader.LoadAsync((uint)from.Size);
                var bytes = new byte[from.Size];
                reader.ReadBytes(bytes);
                made = SKImage.FromEncodedData(bytes);
            }
        }
        catch (Exception) { }
        return _logos[id] = made;
    }
}
