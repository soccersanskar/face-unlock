using System.Globalization;
using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>
/// Disconnects a Bluetooth device without forgetting it. Headphones and speakers are asked through Windows' sound, as its
/// own settings do, and then the connection itself is ended, which is all that others have. Low energy devices, such as
/// many mice, have no such thing in Windows.
/// </summary>
static class Unlink
{
    /// <param name="address">As in aa:bb:cc:dd:ee:ff.</param>
    /// <returns>Whether Windows accepted it. The device goes a moment later.</returns>
    public static bool Go(string address)
    {
        var bare = address.Replace(":", "");
        if (!ulong.TryParse(bare, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)) return false;
        bool any = false;
        try { any = Sounds(bare); } catch (Exception e) when (e is COMException or InvalidCastException) { }
        if (any) Thread.Sleep(700);
        return End(number) || any;
    }

    /// <summary>The device's sound lets go by itself, so that Windows moves on to the other speakers and doesn't fetch it back.</summary>
    static bool Sounds(string bare)
    {
        var all = (Sound.IEnumerator)new Sound.Enumerator();
        if (all.EnumAudioEndpoints(2, 1, out nint list) != 0) return false; // speakers and microphones that are there
        var ends = (ICollection)Marshal.GetObjectForIUnknown(list);
        Marshal.Release(list);
        bool any = false;
        ends.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (ends.Item(i, out var end) != 0 || end.Activate(typeof(ITopology).GUID, 23, 0, out var o) != 0) continue;
            if (((ITopology)o).GetConnector(0, out var plug) != 0 || plug.GetDeviceIdConnectedTo(out var behind) != 0) continue;
            if (!behind.Contains(bare, StringComparison.OrdinalIgnoreCase) || all.GetDevice(behind, out var device) != 0) continue;
            if (device.Activate(typeof(IControl).GUID, 23, 0, out var c) != 0) continue;
            var ask = new Property { Set = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = 1, Flags = 1 }; // Bluetooth sound, disconnect once
            any |= ((IControl)c).KsProperty(ref ask, 24, 0, 0, out _) >= 0;
        }
        return any;
    }

    static bool End(ulong address)
    {
        int size = 4;
        nint look = BluetoothFindFirstRadio(ref size, out nint radio);
        if (look == 0) return false;
        bool any = false;
        do { any |= DeviceIoControl(radio, 0x41000C, ref address, 8, 0, 0, out _, 0); CloseHandle(radio); }
        while (BluetoothFindNextRadio(look, out radio));
        BluetoothFindRadioClose(look);
        return any;
    }

    [StructLayout(LayoutKind.Sequential)] struct Property { public Guid Set; public int Id, Flags; }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int Item(int i, out Sound.IDevice device);
    }
    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITopology
    {
        [PreserveSig] int GetConnectorCount(out int n);
        [PreserveSig] int GetConnector(int i, out IPlug plug);
    }
    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPlug
    {
        [PreserveSig] int GetType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(nint to);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected(out int yes);
        [PreserveSig] int GetConnectedTo(out nint to);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl
    {
        [PreserveSig] int KsProperty(ref Property property, int length, nint data, int dataLength, out int returned);
    }
    [DllImport("bthprops.cpl")] static extern nint BluetoothFindFirstRadio(ref int size, out nint radio);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindNextRadio(nint look, out nint radio);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindRadioClose(nint look);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(nint device, uint code, ref ulong address, int size, nint back, int backSize, out int got, nint overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
}
