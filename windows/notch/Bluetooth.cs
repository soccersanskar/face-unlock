using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace FaceUnlock.Notch;

/// <summary>
/// Which Bluetooth devices are connected, and how full their batteries are. Windows only knows the battery of a
/// device that shares it. Everything is told through changed: all devices, and the one that just came or went.
/// </summary>
sealed class Bluetooth(Action<IReadOnlyList<Gadget>, Gadget?, bool> changed)
{
    // The battery as Windows' own settings show it.
    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", Container = "System.Devices.Aep.ContainerId", Category = "System.Devices.Aep.Category";
    static readonly string[] Asked = [Container, Category];

    sealed class Known { public string Name = "", Kind = ""; public readonly HashSet<string> Ends = []; public int? Battery; public bool Told, Gone; }
    readonly Dictionary<string, Known> _all = [];
    readonly Dictionary<string, string> _owner = []; // which device an end belongs to
    readonly List<DeviceWatcher> _watchers = [];
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    Timer? _timer;

    public void Start()
    {
        try
        {
            // Older devices, and the low energy ones. Many are both, which is why they're put together by container.
            foreach (var which in new[] { BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) })
            {
                bool started = false;
                var w = DeviceInformation.CreateWatcher(which, Asked, DeviceInformationKind.AssociationEndpoint);
                w.Added += (_, d) => Came(d, !started);
                w.Removed += (_, d) => Went(d.Id);
                w.Updated += (_, _) => { };
                w.EnumerationCompleted += (_, _) => started = true;
                w.Start();
                _watchers.Add(w);
            }
            _timer = new(_ => _ = Refresh(), null, 60_000, 60_000);
        }
        catch (Exception) { } // no Bluetooth on this PC
    }

    async void Came(DeviceInformation d, bool early)
    {
        try
        {
            string key = d.Properties.GetValueOrDefault(Container) is Guid g && g != Guid.Empty ? g.ToString("B") : d.Id;
            Known k;
            bool first;
            // Known at once, so that it can also leave again while its name is being looked up.
            lock (_all)
            {
                if (!_all.TryGetValue(key, out k!)) _all[key] = k = new();
                _owner[d.Id] = key;
                k.Ends.Add(d.Id);
                k.Gone = false;
            }
            // Some come without a name at first.
            var name = d.Name;
            if (name == "") name = await NameOf(d.Id);
            bool better = false;
            lock (_all)
            {
                if (k.Gone || !_all.TryGetValue(key, out var still) || still != k) return;
                if (name.Length > k.Name.Length) { k.Name = name; better = true; }
                if (k.Kind is "" or "bluetooth" && KindOf(d.Properties.GetValueOrDefault(Category) as string[] ?? [], name) is var kind && kind != k.Kind) { k.Kind = kind; better = true; }
                first = !k.Told;
                k.Told = true;
            }
            // Its other half may know the name better.
            if (!first) { if (better) Tell(null, true); return; }
            // It shows at once. Its battery can take a while, or never come.
            if (early) { Tell(null, true); await ReadBattery(key, k); if (k.Battery != null && !k.Gone) Tell(null, true); return; }
            // The battery often follows a few seconds after the connection.
            await Task.Delay(700);
            await ReadBattery(key, k);
            if (k.Gone) return;
            Tell(k, true);
            foreach (int wait in new[] { 1500, 4000, 10000 })
            {
                if (k.Battery != null || k.Gone) break;
                await Task.Delay(wait);
                await ReadBattery(key, k);
                if (k.Battery != null) Tell(null, true);
            }
        }
        catch (Exception) { }
    }

    async void Went(string id)
    {
        try
        {
            Known? k;
            string? key;
            lock (_all)
            {
                if (!_owner.Remove(id, out key) || !_all.TryGetValue(key, out k)) return;
                k.Ends.Remove(id);
                if (k.Ends.Count > 0) return;
                k.Gone = true;
            }
            // Some let go for a moment and come straight back.
            await Task.Delay(1500);
            lock (_all) { if (!k.Gone) return; k.Told = false; _all.Remove(key); }
            Tell(k, false);
        }
        catch (Exception) { }
    }

    /// <summary>A device that keeps coming and going is only mentioned a few times.</summary>
    readonly Dictionary<string, List<double>> _told = [];
    void Tell(Known? k, bool came)
    {
        IReadOnlyList<Gadget> all;
        lock (_all)
        {
            all = [.. _all.Values.Where(d => d.Told && !d.Gone).OrderBy(d => d.Kind switch { "headphones" => 0, "gamepad" => 1, _ => 2 }).ThenBy(d => d.Name).Select(As)];
            if (k != null)
            {
                if (!_told.TryGetValue(k.Name, out var times)) _told[k.Name] = times = [];
                double now = _clock.Elapsed.TotalMinutes;
                times.RemoveAll(t => now - t > 10);
                times.Add(now);
                if (times.Count > 6) k = null;
            }
        }
        changed(all, k == null ? null : As(k), came);
    }
    static Gadget As(Known k) => new(k.Name == "" ? "Bluetooth device" : k.Name, k.Kind, k.Battery) { Address = k.Ends.FirstOrDefault(e => e.StartsWith("Bluetooth#", StringComparison.OrdinalIgnoreCase) && e.Length > 17) is { } end ? end[^17..] : "" };

    async Task Refresh()
    {
        try
        {
            KeyValuePair<string, Known>[] all;
            lock (_all) all = [.. _all];
            bool new_ = false;
            foreach (var (key, k) in all) { var was = k.Battery; await ReadBattery(key, k); new_ |= was != k.Battery; }
            if (new_) Tell(null, true);
        }
        catch (Exception) { }
    }

    static async Task<string> NameOf(string id)
    {
        try
        {
            if (id.Contains("BluetoothLE", StringComparison.OrdinalIgnoreCase)) { using var le = await BluetoothLEDevice.FromIdAsync(id).AsTask().WaitAsync(TimeSpan.FromSeconds(3)); return le?.Name ?? ""; }
            using var d = await BluetoothDevice.FromIdAsync(id).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            return d?.Name ?? "";
        }
        catch (Exception) { return ""; }
    }

    /// <summary>A device that doesn't answer can't hold up the others.</summary>
    async Task ReadBattery(string key, Known k)
    {
        try { await AskBattery(key, k).WaitAsync(TimeSpan.FromSeconds(12)); } catch (Exception) { }
    }

    async Task AskBattery(string key, Known k)
    {
        try
        {
            if (Guid.TryParse(key, out _))
                foreach (var part in await DeviceInformation.FindAllAsync($"System.Devices.ContainerId:=\"{key}\"", [BatteryKey], DeviceInformationKind.Device))
                    if (part.Properties.GetValueOrDefault(BatteryKey) is { } v && Convert.ToInt32(v) is >= 0 and <= 100 and var percent) { k.Battery = percent; return; }
        }
        catch (Exception) { }
        string[] ends;
        lock (_all) ends = [.. k.Ends];
        try { foreach (var e in ends) if (Batteries.ByAddress(e) is { } percent) { k.Battery = percent; return; } } catch (Exception) { }
        try { if (new[] { "AirPods", "Beats", "Powerbeats" }.Any(a => k.Name.Contains(a, StringComparison.OrdinalIgnoreCase)) && await Batteries.Apple() is { } percent) { k.Battery = percent; return; } } catch (Exception) { }
        // Low energy devices can also be asked themselves.
        string? end = ends.FirstOrDefault(e => e.Contains("BluetoothLE", StringComparison.OrdinalIgnoreCase));
        if (end == null) return;
        try
        {
            using var le = await BluetoothLEDevice.FromIdAsync(end);
            if (le is not { ConnectionStatus: BluetoothConnectionStatus.Connected }) return;
            var services = await le.GetGattServicesForUuidAsync(GattServiceUuids.Battery);
            foreach (var s in services.Services)
                using (s)
                    foreach (var c in (await s.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel)).Characteristics)
                        if (await c.ReadValueAsync() is { Status: GattCommunicationStatus.Success, Value: { Length: > 0 } value } && DataReader.FromBuffer(value).ReadByte() is <= 100 and var percent) { k.Battery = percent; return; }
        }
        catch (Exception) { }
    }

    static string KindOf(string[] category, string name) => Gadget.KindOf(string.Join(' ', category), name);
}
