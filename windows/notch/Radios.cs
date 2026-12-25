using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace FaceUnlock.Notch;

/// <summary>
/// Turns Wi-Fi and Bluetooth on and off, and says which network the PC is on. It never scans for networks or asks for
/// their addresses, so Windows needs no permission for the location. Only a 64-bit process sees the radios of 64-bit Windows.
/// </summary>
static class Radios
{
    /// <summary>Null means that the PC has no such radio. Network is empty without a Wi-Fi connection. Bars go from 0 to 4.</summary>
    public readonly record struct State(bool? Wifi, string Network, int Bars, bool? Bluetooth);

    static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    public static async Task<State> Read()
    {
        bool? wifi = null, bluetooth = null;
        try
        {
            foreach (var r in await Radio.GetRadiosAsync().AsTask().WaitAsync(Patience).ConfigureAwait(false))
            {
                bool on = r.State == RadioState.On;
                if (r.Kind == RadioKind.WiFi) wifi = on || wifi == true;
                else if (r.Kind == RadioKind.Bluetooth) bluetooth = on || bluetooth == true;
            }
        }
        catch (Exception) { }
        if (wifi == false) return new(wifi, "", 0, bluetooth);
        // Windows takes a while for this at times, so not on the caller's thread.
        try { if (await Task.Run(Joined).WaitAsync(Patience).ConfigureAwait(false) is var (name, bars)) return new(true, name, bars, bluetooth); }
        catch (Exception) { }
        return new(wifi, "", 0, bluetooth);
    }

    /// <summary>The Wi-Fi network in use, also when the internet comes through a cable.</summary>
    static (string, int)? Joined()
    {
        var p = NetworkInformation.GetInternetConnectionProfile();
        if (p is not { IsWlanConnectionProfile: true })
            // This list has every network that the PC knows, so only one that is connected counts.
            p = NetworkInformation.GetConnectionProfiles().FirstOrDefault(c => c.IsWlanConnectionProfile && c.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None);
        if (p == null) return null;
        int bars = p.GetSignalBars() ?? 0; // 0 to 5
        return (p.ProfileName ?? "", Math.Clamp((bars * 4 + 2) / 5, 0, 4));
    }

    static bool _allowed;

    /// <summary>True if Windows accepted it. The radio itself can take a few seconds more.</summary>
    public static async Task<bool> Turn(bool bluetooth, bool on)
    {
        try
        {
            if (!_allowed)
            {
                if (await Radio.RequestAccessAsync().AsTask().ConfigureAwait(false) != RadioAccessStatus.Allowed) return false;
                _allowed = true;
            }
            bool any = false, all = true;
            foreach (var r in await Radio.GetRadiosAsync().AsTask().WaitAsync(Patience).ConfigureAwait(false))
            {
                if (r.Kind != (bluetooth ? RadioKind.Bluetooth : RadioKind.WiFi)) continue;
                any = true;
                all &= await r.SetStateAsync(on ? RadioState.On : RadioState.Off).AsTask().WaitAsync(Patience).ConfigureAwait(false) == RadioAccessStatus.Allowed;
            }
            return any && all;
        }
        catch (Exception) { return false; }
    }
}
