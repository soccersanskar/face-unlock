using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace FaceUnlock;

/// <summary>
/// The PC's cameras by name. Windows lists them to DirectShow in the order OpenCV counts them, so a place in this list
/// is the number to open. The number can change when a camera is plugged in or out, so the name is what's kept.
/// </summary>
public static class Cameras
{
    /// <summary>Lets tests name cameras that aren't there.</summary>
    public static Func<IReadOnlyList<string>>? TestNames;

    public static IReadOnlyList<string> Names()
    {
        if (TestNames != null) return TestNames();
        if (!OperatingSystem.IsWindows()) return [];
        try { return Ask(); }
        // A camera's own driver can fail in any way it likes; the first camera that opens is used then.
        catch (Exception) { return []; }
    }

    /// <summary>Where the chosen camera is now. One that isn't plugged in stays as it was saved.</summary>
    public static CameraChoice Find(CameraChoice saved) => Find(saved, saved.Name == null ? [] : Names());

    public static CameraChoice Find(CameraChoice saved, IReadOnlyList<string> names)
    {
        if (saved.Name == null || (saved.Index < names.Count && names[saved.Index] == saved.Name)) return saved;
        for (int i = 0; i < names.Count; i++)
            if (names[i] == saved.Name) return new(i, "DSHOW", saved.Name);
        return saved;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static List<string> Ask()
    {
        List<string> names = [];
        var all = (ICreateDevEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("62BE5D10-60EB-11d0-BD3B-00A0C911CE86"))!)!;
        var videoInputs = new Guid("860BB310-5D01-11d0-BD3B-00A0C911CE86");
        if (all.CreateClassEnumerator(ref videoInputs, out var list, 0) != 0 || list == null) return names; // none at all
        var one = new IMoniker[1];
        while (list.Next(1, one, IntPtr.Zero) == 0)
        {
            string name = "";
            try
            {
                var bagId = typeof(IPropertyBag).GUID;
                one[0].BindToStorage(null!, null, ref bagId, out var bag);
                if (((IPropertyBag)bag).Read("FriendlyName", out var value, IntPtr.Zero) == 0) name = value as string ?? "";
            }
            catch (Exception) { }
            // Kept in the list even without a name, so that the numbers behind it stay right.
            names.Add(name == "" ? $"Camera {names.Count + 1}" : name);
        }
        return names;
    }

    [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICreateDevEnum
    {
        [PreserveSig] int CreateClassEnumerator(ref Guid category, out IEnumMoniker? list, int flags);
    }

    [ComImport, Guid("55272A00-42CB-11CE-8135-00AA004BB851"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyBag
    {
        [PreserveSig] int Read([MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.Struct)] out object value, IntPtr log);
    }
}
