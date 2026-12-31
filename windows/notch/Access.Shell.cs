using Microsoft.Win32;
#if WINDOWS
using Windows.Devices.Geolocation;
using Windows.Media.Capture;
using Windows.Security.Authorization.AppCapabilityAccess;
using Windows.UI.Notifications.Management;
#endif

namespace FaceUnlock.Notch;

/// <summary>
/// What Windows lets a normal program ask for. A program without a package has no list of what it needs, so Windows asks
/// for the location and the notifications when they're asked for here, and for the camera only in its newest versions. Before,
/// "Let desktop apps access your camera" was one switch for all of them, and on from the start.
/// </summary>
static class Access
{
    /// <summary>The page of Windows' settings with the switch.</summary>
    public static string PageOf(string key) => key switch
    {
        Permissions.Camera => "ms-settings:privacy-webcam", Permissions.Notifications => "ms-settings:privacy-notifications", _ => "ms-settings:privacy-location"
    };

    /// <summary>
    /// The switches as Windows keeps them: for the whole PC, for this person's apps, and for all desktop apps. Only read. One that's off
    /// is off whatever the program itself was told before.
    /// </summary>
    internal static bool SwitchedOff(string what)
    {
        const string Store = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        static bool Denied(RegistryHive hive, string path)
        {
            try { using var all = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64); using var k = all.OpenSubKey(path); return k?.GetValue("Value") is "Deny"; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        }
        return Denied(RegistryHive.LocalMachine, Store + what) || Denied(RegistryHive.CurrentUser, Store + what) || Denied(RegistryHive.CurrentUser, Store + what + @"\NonPackaged");
    }

    /// <summary>How it stands, without asking anyone. Takes a few milliseconds, so not on the window's own thread.</summary>
    public static Grant Read(string key)
    {
#if WINDOWS
        try
        {
            if (key == Permissions.Notifications)
                return UserNotificationListener.Current.GetAccessStatus() switch
                {
                    UserNotificationListenerAccessStatus.Allowed => Grant.Given, UserNotificationListenerAccessStatus.Denied => Grant.Refused, _ => Grant.NotYet
                };
        }
        catch (Exception) { return Grant.Refused; }
        bool camera = key == Permissions.Camera;
        if (SwitchedOff(camera ? "webcam" : "location"))
            // With the location switched off for the whole PC, the newest Windows asks whether to switch it on. Once it was asked, that's a no.
            return !camera && Capability("location") is AppCapabilityAccessStatus.UserPromptRequired ? Grant.NotYet : Grant.Refused;
        var said = Capability(camera ? "webcam" : "location");
        // With Windows' switches on there is nothing left to turn on: FaceNotch has none of its own for the location.
        if (!camera && said is AppCapabilityAccessStatus.DeniedByUser or AppCapabilityAccessStatus.DeniedBySystem) return Grant.Given;
        return said switch
        {
            AppCapabilityAccessStatus.Allowed => Grant.Given,
            AppCapabilityAccessStatus.UserPromptRequired => Grant.NotYet,
            AppCapabilityAccessStatus.DeniedByUser or AppCapabilityAccessStatus.DeniedBySystem => Grant.Refused,
            // An older Windows can't say it for a program without a package. Its switches are on, and it asks nobody.
            _ => camera ? Grant.Given : Grant.NotYet
        };
#else
        return SwitchedOff(key) ? Grant.Refused : Grant.NotYet;
#endif
    }

    /// <summary>Whether Windows can say how it stands without being asked for it.</summary>
    public static bool Tells(string key)
#if WINDOWS
        => key == Permissions.Notifications || Capability(key == Permissions.Camera ? "webcam" : "location") is not (null or AppCapabilityAccessStatus.NotDeclaredByApp);
#else
        => true;
#endif

#if WINDOWS
    static AppCapabilityAccessStatus? Capability(string name)
    {
        try { return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362) ? AppCapability.Create(name).CheckAccess() : null; }
        catch (Exception) { return null; }
    }
#endif

    /// <summary>Shows Windows' own question. Call it from the thread of the window that is in front, which Windows wants for this.</summary>
    public static async Task<Grant> Ask(string key)
    {
#if WINDOWS
        try
        {
            switch (key)
            {
                case Permissions.Notifications:
                    return await UserNotificationListener.Current.RequestAccessAsync() switch
                    {
                        UserNotificationListenerAccessStatus.Allowed => Grant.Given, UserNotificationListenerAccessStatus.Denied => Grant.Refused, _ => Grant.NotYet
                    };
                case Permissions.Location:
                    // A no with every switch on still leaves the weather working, so it isn't sent to a page with nothing to do.
                    return await Geolocator.RequestAccessAsync() == GeolocationAccessStatus.Allowed || !SwitchedOff("location") ? Grant.Given : Grant.Refused;
                default:
                    if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362))
                        try { if (await AppCapability.Create("webcam").RequestAccessAsync() == AppCapabilityAccessStatus.Allowed) return Grant.Given; }
                        catch (Exception) { }
                    if (Read(key) is not Grant.NotYet and var now) return now;
                    // Then it asks when the camera is opened, so it's opened for a moment, without the microphone.
                    try { using var look = new MediaCapture(); await look.InitializeAsync(new() { StreamingCaptureMode = StreamingCaptureMode.Video }); return Grant.Given; }
                    catch (UnauthorizedAccessException) { return Grant.Refused; }
                    catch (Exception) { return Read(key); } // no camera, or it's in use
            }
        }
        catch (Exception) { return Read(key) is Grant.Given ? Grant.Given : Grant.Refused; }
#else
        await Task.Delay(1500);
        return Grant.Refused;
#endif
    }

    /// <summary>Where this PC is, once that's allowed: from Windows, or else about, by internet address. Null when neither knows.</summary>
    public static async Task<(double Lat, double Lon, string Name)?> Where()
    {
#if WINDOWS
        try { if (await Whereabouts.Find() is { } at) return (at.Lat, at.Lon, ""); } catch (Exception) { }
#endif
        try { return await Weather.ByInternet(); } catch (Exception) { return null; }
    }
}
