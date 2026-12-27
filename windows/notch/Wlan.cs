using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>The Wi-Fi networks in reach, straight from Windows. Newer versions of it only tell apps that may know the location.</summary>
static unsafe class Wlan
{
    [DllImport("wlanapi")] static extern int WlanOpenHandle(uint version, nint none, out uint its, out nint handle);
    [DllImport("wlanapi")] static extern int WlanCloseHandle(nint handle, nint none);
    [DllImport("wlanapi")] static extern int WlanEnumInterfaces(nint handle, nint none, out nint list);
    [DllImport("wlanapi")] static extern int WlanScan(nint handle, in Guid card, nint name, nint data, nint none);
    [DllImport("wlanapi")] static extern int WlanGetAvailableNetworkList(nint handle, in Guid card, uint flags, nint none, out nint list);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanConnect(nint handle, in Guid card, in Way way, nint none);
    [DllImport("wlanapi")] static extern void WlanFreeMemory(nint memory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Way { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public nint Name, Stations; public int Kind; public uint Flags; }

    // WLAN_AVAILABLE_NETWORK: the profile's name (256 letters), then the network's (its length and 32 bytes), then the numbers.
    const int One = 628, NameAt = 512, NumbersAt = 548;

    /// <summary>The nearest first, each name once. Null when Windows doesn't tell.</summary>
    public static List<Net>? Near(bool look)
    {
        try
        {
            if (WlanOpenHandle(2, 0, out _, out var h) != 0) return null;
            try
            {
                if (Card(h) is not { } card) return null;
                if (look) WlanScan(h, card, 0, 0, 0);
                if (WlanGetAvailableNetworkList(h, card, 0, 0, out var list) != 0) return null;
                try
                {
                    var found = new Dictionary<string, Net>();
                    for (int i = 0, n = Marshal.ReadInt32(list); i < n; i++)
                    {
                        byte* at = (byte*)list + 8 + i * One;
                        int length = Math.Clamp(*(int*)(at + NameAt), 0, 32);
                        var name = System.Text.Encoding.UTF8.GetString(at + NameAt + 4, length);
                        if (name.Trim('\0', ' ') == "") continue;
                        // Kind, stations, connectable, reason, count of types, eight types, more types, then the signal and whether it's locked.
                        int* numbers = (int*)(at + NumbersAt);
                        int signal = numbers[14];
                        bool locked = numbers[15] != 0, known = Profile(at) != "";
                        var net = new Net(name, Math.Clamp((signal + 12) / 25, 0, 4), locked, known);
                        if (!found.TryGetValue(name, out var had)) found[name] = net;
                        else found[name] = had with { Bars = Math.Max(had.Bars, net.Bars), Known = had.Known || known };
                    }
                    return [.. found.Values.OrderByDescending(x => x.Known).ThenByDescending(x => x.Bars)];
                }
                finally { WlanFreeMemory(list); }
            }
            finally { WlanCloseHandle(h, 0); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    static string Profile(byte* at) => new string((char*)at, 0, 256).Split('\0')[0];

    static Guid? Card(nint h)
    {
        if (WlanEnumInterfaces(h, 0, out var list) != 0) return null;
        try { return Marshal.ReadInt32(list) > 0 ? *(Guid*)(list + 8) : null; } finally { WlanFreeMemory(list); }
    }

    /// <summary>Only for a network that Windows already has the password of. That one's profile carries its name.</summary>
    public static bool Join(string name)
    {
        if (WlanOpenHandle(2, 0, out _, out var h) != 0) return false;
        try { return Card(h) is { } card && WlanConnect(h, card, new Way { Mode = 0, Profile = name, Kind = 3 }, 0) == 0; }
        finally { WlanCloseHandle(h, 0); }
    }
}
