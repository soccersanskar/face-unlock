using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>
/// How bright the screen is. A laptop's own screen is set through Windows. Without one, the monitors are asked over their
/// cable (DDC/CI), which many but not all of them understand, and which takes about a tenth of a second each time.
/// </summary>
sealed class Brightness(Action<double?> changed)
{
    readonly object _gate = new();
    double? _wanted;
    bool _asked, _running;

    /// <summary>Reads it in the background, then calls changed with 0 to 1, or null if no screen can be set.</summary>
    public void Follow() { lock (_gate) { _asked = true; Wake(); } }

    /// <summary>Can be called as often as a slider moves. Only the newest level is applied.</summary>
    public void Set(double level)
    {
        if (double.IsNaN(level)) return;
        lock (_gate) { _wanted = Math.Clamp(level, 0, 1); Wake(); }
    }

    void Wake()
    {
        if (_running) { Monitor.Pulse(_gate); return; }
        try
        {
            var t = new Thread(Work) { IsBackground = true, Name = "Brightness" };
            t.TrySetApartmentState(ApartmentState.MTA);
            t.Start();
            _running = true;
        }
        catch (Exception) { } // tried again at the next call
    }

    /// <summary>Does one thing at a time, and lets go of the screens after a moment without anything to do.</summary>
    void Work()
    {
        IScreens? screens = null;
        while (true)
        {
            double? level;
            lock (_gate)
            {
                while (_wanted == null && !_asked)
                    if (!Monitor.Wait(_gate, 1500) && _wanted == null && !_asked) { _running = false; break; }
                if (!_running) break;
                level = _wanted;
                _wanted = null;
                if (level == null) _asked = false;
            }
            try
            {
                if (level is { } l)
                {
                    bool fresh = screens == null;
                    screens ??= Open();
                    // A screen may have come or gone since.
                    if (!screens.Set(l) && !fresh) { Close(ref screens); (screens = Open()).Set(l); }
                    continue;
                }
                Close(ref screens);
                screens = Open();
                var now = screens.Level;
                // An old value must not pull back a slider that is being dragged.
                lock (_gate) if (_wanted != null) { _asked = true; continue; }
                changed(now);
            }
            catch (Exception) { Close(ref screens); }
        }
        Close(ref screens);
    }

    static void Close(ref IScreens? screens)
    {
        try { screens?.Dispose(); } catch (Exception) { }
        screens = null;
    }

    static IScreens Open()
    {
        var panels = new Panels();
        if (panels.Level != null) return panels;
        panels.Dispose();
        return new Monitors();
    }

    interface IScreens : IDisposable
    {
        /// <summary>How bright it was when opened, or null if nothing here can be set.</summary>
        double? Level { get; }
        bool Set(double level);
    }

    /// <summary>The screens that are part of the PC, through WMI. Windows lets everyone who is signed in set these.</summary>
    sealed class Panels : IScreens
    {
        readonly List<(string Path, byte[] Levels)> _all = [];
        IServices? _wmi;
        IObject? _method;
        public double? Level { get; }

        public Panels()
        {
            object? locator = null;
            try
            {
                locator = new Locator();
                if (((ILocator)locator).ConnectServer(@"ROOT\WMI", null, null, null, 0x80, null, 0, out _wmi) != 0 || _wmi == null) return;
                Trust(_wmi);

                var found = new Dictionary<string, (byte Now, byte[] Levels)>(StringComparer.OrdinalIgnoreCase);
                Each("SELECT * FROM WmiMonitorBrightness", o =>
                {
                    if (Get(o, "Active") is false || Get(o, "InstanceName") is not string name || Get(o, "CurrentBrightness") is not byte now) return;
                    var levels = Get(o, "Level") as byte[] ?? [];
                    if (Get(o, "Levels") is int n && n >= 0 && n < levels.Length) levels = levels[..n];
                    found[name] = (now, levels);
                });
                if (found.Count == 0) return;

                double? level = null;
                Each("SELECT * FROM WmiMonitorBrightnessMethods", o =>
                {
                    if (Get(o, "InstanceName") is not string name || Get(o, "__PATH") is not string path || !found.TryGetValue(name, out var f)) return;
                    _all.Add((path, f.Levels));
                    level ??= Math.Clamp(f.Now / 100.0, 0, 1);
                });
                if (_all.Count == 0 || _wmi.GetObject("WmiMonitorBrightnessMethods", 0, 0, out var kind, 0) != 0 || kind == null) return;
                int failed = kind.GetMethod("WmiSetBrightness", 0, out _method, 0);
                Release(kind);
                if (failed == 0 && _method != null) Level = level;
            }
            catch (Exception) { } // no WMI, or not on this PC
            finally { Release(locator); }
        }

        public bool Set(double level)
        {
            if (Level == null || _wmi == null || _method == null) return false;
            bool any = false;
            foreach (var (path, levels) in _all)
            {
                IObject? values = null;
                try
                {
                    byte percent = (byte)Math.Round(level * 100);
                    // Some screens only know a few steps.
                    if (levels.Length > 1) percent = levels.MinBy(l => Math.Abs(l - percent));
                    if (_method.SpawnInstance(0, out values) != 0 || values == null) continue;
                    // In WMI, a uint32 travels as an int. The first is a time limit in seconds.
                    if (values.Put("Timeout", 0, 1, 0) != 0 || values.Put("Brightness", 0, percent, 0) != 0) continue;
                    any |= _wmi.ExecMethod(path, "WmiSetBrightness", 0, 0, values, 0, 0) >= 0;
                }
                catch (Exception) { }
                finally { Release(values); }
            }
            return any;
        }

        void Each(string query, Action<IObject> what)
        {
            // Forward only, and without waiting for all of it.
            if (_wmi!.ExecQuery("WQL", query, 0x20 | 0x10, 0, out var list) != 0 || list == null) return;
            try
            {
                Trust(list);
                while (list.Next(5000, 1, out var o, out uint n) == 0 && n == 1 && o != null)
                    try { what(o); } finally { Release(o); }
            }
            finally { Release(list); }
        }

        static object? Get(IObject o, string name) => o.Get(name, 0, out var value, 0, 0) == 0 ? value : null;

        /// <summary>WMI asks the driver in the name of the user, which it has to be allowed to do. Default security, but with impersonation.</summary>
        static void Trust(IServices proxy) => CoSetProxyBlanket(proxy, 10, 0, 0, 3, 3, 0, 0);
        static void Trust(IList proxy) => CoSetProxyBlanket(proxy, 10, 0, 0, 3, 3, 0, 0);

        static void Release(object? o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

        public void Dispose() { Release(_method); Release(_wmi); _method = null; _wmi = null; }
    }

    /// <summary>Monitors on a cable. Their handles stay open until this is disposed.</summary>
    sealed unsafe class Monitors : IScreens
    {
        readonly List<nint> _handles = [];
        readonly List<(nint Handle, uint Min, uint Max)> _all = [];
        public double? Level { get; }

        public Monitors()
        {
            try
            {
                var physical = stackalloc Physical[16]; // one HMONITOR has several when they show the same
                var screens = new List<nint>();
                EnumDisplayMonitors(0, 0, (m, _, _, _) => { screens.Add(m); return true; }, 0);
                foreach (var screen in screens.OrderByDescending(IsMain))
                {
                    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out uint n) || n is 0 or > 16) continue;
                    if (!GetPhysicalMonitorsFromHMONITOR(screen, n, physical)) continue;
                    for (int i = 0; i < n; i++) _handles.Add(physical[i].Handle); // 0 is a real one too
                }
                foreach (var h in _handles)
                {
                    uint min = 0, now = 0, max = 0;
                    if (!Twice(() => GetMonitorBrightness(h, out min, out now, out max)) || max <= min) continue;
                    _all.Add((h, min, max));
                    Level ??= Math.Clamp((now - (double)min) / (max - min), 0, 1);
                }
            }
            catch (Exception) { }
        }

        static bool IsMain(nint screen)
        {
            var info = new Native.Monitor { Size = sizeof(Native.Monitor) };
            return Native.GetMonitorInfoW(screen, ref info) && (info.Flags & 1) != 0;
        }

        public bool Set(double level)
        {
            bool any = false;
            foreach (var (h, min, max) in _all) any |= Twice(() => SetMonitorBrightness(h, min + (uint)Math.Round(level * (max - min))));
            return any;
        }

        /// <summary>Messages on this cable get lost now and then.</summary>
        static bool Twice(Func<bool> what)
        {
            if (what()) return true;
            Thread.Sleep(50);
            return what();
        }

        public void Dispose()
        {
            foreach (var h in _handles) DestroyPhysicalMonitor(h);
            _handles.Clear();
            _all.Clear();
        }
    }

    // PhysicalMonitorEnumerationAPI.h packs this one.
    [StructLayout(LayoutKind.Sequential, Pack = 1)] unsafe struct Physical { public nint Handle; public fixed char Description[128]; }
    delegate bool MonitorProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc each, nint data);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint n);
    [DllImport("dxva2.dll")] static extern unsafe bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint n, Physical* all);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(nint handle);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(nint handle, out uint min, out uint now, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(nint handle, uint level);

    // The security belongs to one interface of a proxy, so each is passed as what it is, not as IUnknown.
    [DllImport("ole32.dll")] static extern int CoSetProxyBlanket([MarshalAs(UnmanagedType.Interface)] IServices proxy, uint authentication, uint authorization, nint name, uint level, uint impersonation, nint identity, uint capabilities);
    [DllImport("ole32.dll")] static extern int CoSetProxyBlanket([MarshalAs(UnmanagedType.Interface)] IList proxy, uint authentication, uint authorization, nint name, uint level, uint impersonation, nint identity, uint capabilities);

    // From wbemcli.h. The methods that aren't used only keep the others in their place.
    [ComImport, Guid("4590F811-1D3A-11D0-891F-00AA004B2E24")] class Locator;

    [ComImport, Guid("DC12A687-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILocator
    {
        [PreserveSig] int ConnectServer([MarshalAs(UnmanagedType.BStr)] string space, [MarshalAs(UnmanagedType.BStr)] string? user, [MarshalAs(UnmanagedType.BStr)] string? password,
            [MarshalAs(UnmanagedType.BStr)] string? locale, int flags, [MarshalAs(UnmanagedType.BStr)] string? authority, nint context, out IServices? services);
    }

    [ComImport, Guid("9556DC99-828C-11CF-A37E-00AA003240C7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServices
    {
        void OpenNamespace();
        void CancelAsyncCall();
        void QueryObjectSink();
        [PreserveSig] int GetObject([MarshalAs(UnmanagedType.BStr)] string path, int flags, nint context, out IObject? result, nint call);
        void GetObjectAsync();
        void PutClass();
        void PutClassAsync();
        void DeleteClass();
        void DeleteClassAsync();
        void CreateClassEnum();
        void CreateClassEnumAsync();
        void PutInstance();
        void PutInstanceAsync();
        void DeleteInstance();
        void DeleteInstanceAsync();
        void CreateInstanceEnum();
        void CreateInstanceEnumAsync();
        [PreserveSig] int ExecQuery([MarshalAs(UnmanagedType.BStr)] string language, [MarshalAs(UnmanagedType.BStr)] string query, int flags, nint context, out IList? list);
        void ExecQueryAsync();
        void ExecNotificationQuery();
        void ExecNotificationQueryAsync();
        [PreserveSig] int ExecMethod([MarshalAs(UnmanagedType.BStr)] string path, [MarshalAs(UnmanagedType.BStr)] string method, int flags, nint context, IObject? values, nint result, nint call);
    }

    [ComImport, Guid("DC12A681-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObject
    {
        void GetQualifierSet();
        [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, [MarshalAs(UnmanagedType.Struct)] out object? value, nint type, nint flavor);
        [PreserveSig] int Put([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, [In, MarshalAs(UnmanagedType.Struct)] in object value, int type);
        void Delete();
        void GetNames();
        void BeginEnumeration();
        void Next();
        void EndEnumeration();
        void GetPropertyQualifierSet();
        void Clone();
        void GetObjectText();
        void SpawnDerivedClass();
        [PreserveSig] int SpawnInstance(int flags, out IObject? instance);
        void CompareTo();
        void GetPropertyOrigin();
        void InheritsFrom();
        [PreserveSig] int GetMethod([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, out IObject? values, nint results);
    }

    [ComImport, Guid("027947E1-D731-11CE-A357-000000000001"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IList
    {
        void Reset();
        [PreserveSig] int Next(int ms, uint count, out IObject? item, out uint returned);
    }
}
