using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

namespace FaceUnlock.Notch;

/// <summary>Other ways to learn how full a Bluetooth device's battery is, for when Windows' usual list doesn't say.</summary>
static partial class Batteries
{
    /// <summary>Headsets tell it to their hands-free part, which is a device of its own. It has the same address in its name.</summary>
    /// <param name="end">Windows' name for the connection. It ends with the address, as in ...-aa:bb:cc:dd:ee:ff.</param>
    public static unsafe int? ByAddress(string end)
    {
        if (end.Length < 17) return null;
        var address = end[^17..].Replace(":", "").ToUpperInvariant();
        if (address.Length != 12 || !address.All(char.IsAsciiHexDigit)) return null;
        var key = new Key { Set = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), Id = 2 };
        foreach (var bus in new[] { "BTHENUM", "BTHLE", "BTHLEDevice", "BTHHFENUM" })
        {
            if (CM_Get_Device_ID_List_SizeW(out uint size, bus, 1) != 0 || size < 2) continue;
            var names = new char[size];
            if (CM_Get_Device_ID_ListW(bus, names, size, 1) != 0) continue;
            foreach (var name in new string(names).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!name.Contains(address, StringComparison.OrdinalIgnoreCase) || CM_Locate_DevNodeW(out uint node, name, 0) != 0) continue;
                byte value = 0;
                uint length = 1;
                if (CM_Get_DevNode_PropertyW(node, key, out uint type, &value, ref length, 0) == 0 && type == 3 && value <= 100) return value; // 3 is a byte
            }
        }
        return null;
    }

    /// <summary>
    /// AirPods and Beats don't tell Windows. They do say it to everything around them, in steps of ten, so this listens for
    /// a few seconds and takes the nearest. It's the emptier of the two.
    /// </summary>
    public static async Task<int?> Apple()
    {
        int? found = null;
        int nearest = -75; // anything weaker may be someone else's
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
        watcher.AdvertisementFilter.Advertisement.ManufacturerData.Add(new BluetoothLEManufacturerData { CompanyId = 0x004C });
        watcher.Received += (_, a) =>
        {
            if (a.RawSignalStrengthInDBm <= nearest) return;
            foreach (var m in a.Advertisement.ManufacturerData)
            {
                var data = new byte[m.Data.Length];
                DataReader.FromBuffer(m.Data).ReadBytes(data);
                if (AppleBattery.Read(data) is not { } percent) continue;
                (found, nearest) = (percent, a.RawSignalStrengthInDBm);
            }
        };
        watcher.Start();
        try { await Task.Delay(6000); } finally { watcher.Stop(); }
        return found;
    }

    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Set; public uint Id; }
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] into, uint size, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")] static extern unsafe int CM_Get_DevNode_PropertyW(uint node, in Key key, out uint type, byte* into, ref uint size, uint flags);
}
