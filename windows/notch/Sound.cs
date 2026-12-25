using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>The PC's main volume. Calls back when anything changes it, such as the keys on the keyboard.</summary>
sealed class Sound(Action<double, bool> changed) : Sound.ICallback
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class Enumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevice
    {
        [PreserveSig] int Activate(in Guid iid, int context, nint p, [MarshalAs(UnmanagedType.Interface)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out nint store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(ICallback callback);
        [PreserveSig] int UnregisterControlChangeNotify(ICallback callback);
        [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, nint context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int n, float db, nint context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int n, float level, nint context);
        [PreserveSig] int GetChannelVolumeLevel(int n, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int n, out float level);
        [PreserveSig] int SetMute(int mute, nint context);
        [PreserveSig] int GetMute(out int mute);
    }
    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICallback { [PreserveSig] int OnNotify(nint data); }

    [StructLayout(LayoutKind.Sequential)] struct Data { public Guid Context; public int Muted; public float Level; }

    IEnumerator? _all;
    IVolume? _volume;
    string? _id;

    public int OnNotify(nint data)
    {
        var d = Marshal.PtrToStructure<Data>(data);
        changed(d.Level, d.Muted != 0);
        return 0;
    }

    /// <summary>Follows the speakers or headphones in use now. True if they changed since last time.</summary>
    public bool Follow()
    {
        try
        {
            _all ??= (IEnumerator)new Enumerator();
            if (_all.GetDefaultAudioEndpoint(0, 1, out var device) != 0) { Drop(); return false; }
            device.GetId(out var id);
            if (id == _id) { Marshal.ReleaseComObject(device); return false; }
            Drop();
            if (device.Activate(typeof(IVolume).GUID, 23, 0, out var o) != 0) return false;
            _volume = (IVolume)o;
            _volume.RegisterControlChangeNotify(this);
            _id = id;
            return true;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { Drop(); return false; }
    }

    void Drop() { _volume?.UnregisterControlChangeNotify(this); _volume = null; _id = null; }

    public (double, bool)? Now => _volume != null && _volume.GetMasterVolumeLevelScalar(out var level) == 0 && _volume.GetMute(out int mute) == 0 ? (level, mute != 0) : null;
    public void Set(double level) => _volume?.SetMasterVolumeLevelScalar((float)level, 0);
    public void Mute(bool on) => _volume?.SetMute(on ? 1 : 0, 0);
}
