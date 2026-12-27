using System.Buffers.Binary;

namespace FaceUnlock.Notch;

/// <summary>A saved voice note.</summary>
/// <param name="At">When it was recorded, in local time.</param>
public sealed record Memo(string Path, DateTime At, double Seconds);

/// <summary>Voice notes as files on this PC: plain .wav, one channel, 16 bits. Nothing here is Windows'.</summary>
public static class VoiceFile
{
    /// <summary>Not among the documents, which may be synced elsewhere.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FaceUnlock", "Voice notes");
    const int Header = 44, Shown = 100;
    /// <summary>What was deleted waits here as long as it can be brought back.</summary>
    static string Bin(string folder) => Path.Combine(folder, ".deleted");

    public static string NewPath(string folder, DateTime now)
    {
        var name = $"Voice note {now.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture)}";
        var path = Path.Combine(folder, name + ".wav");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}).wav");
        return path;
    }

    /// <summary>The newest first.</summary>
    /// <param name="but">The one that is being written.</param>
    public static List<Memo> List(string folder, string? but = null)
    {
        var all = new List<Memo>();
        try
        {
            if (!Directory.Exists(folder)) return all;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).Take(Shown))
            {
                if (string.Equals(file.FullName, but, StringComparison.OrdinalIgnoreCase) || Seconds(file.FullName) is not { } seconds) continue;
                all.Add(new(file.FullName, file.LastWriteTime.AddSeconds(-seconds), seconds));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return all;
    }

    static double? Seconds(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> head = stackalloc byte[Header];
            if (f.ReadAtLeast(head, Header, false) < Header || !head[..4].SequenceEqual("RIFF"u8)) return null;
            int perSecond = BinaryPrimitives.ReadInt32LittleEndian(head[28..]);
            return perSecond > 0 ? (double)(f.Length - Header) / perSecond : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Puts it aside. What comes back brings it back, and is null if it couldn't be moved.</summary>
    public static Action? Delete(string path)
    {
        try
        {
            var bin = Directory.CreateDirectory(Bin(Path.GetDirectoryName(path)!)).FullName;
            var aside = Path.Combine(bin, Path.GetFileName(path));
            File.Move(path, aside, true);
            return () => { try { File.Move(aside, path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Lets go of what was deleted.</summary>
    public static void Purge(string folder)
    {
        try { if (Directory.Exists(Bin(folder))) Directory.Delete(Bin(folder), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Writes a note while it is recorded. Its header is brought up to date every second, so that it plays even if the PC stops halfway.</summary>
    public sealed class Writer : IDisposable
    {
        readonly FileStream _file;
        readonly int _rate, _thin;
        long _bytes, _told;
        double _sum;
        int _count;
        byte[] _out = new byte[4096];

        /// <param name="rate">Of what comes in. High rates are thinned to about 24 kHz, plenty for a voice.</param>
        public Writer(string path, int rate)
        {
            _thin = Math.Max(1, rate / 24000);
            _rate = rate / _thin;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            _file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            Head();
        }

        public double Seconds => _bytes / 2.0 / _rate;

        /// <summary>Takes what the microphone gave, all channels together as one, and tells the loudest of it from 0 to 1.</summary>
        /// <param name="bytes">The size of one sample: 2, 3 or 4.</param>
        /// <param name="frames">How many there are. Silence may come as no data at all.</param>
        public float Add(ReadOnlySpan<byte> data, int frames, int channels, int bytes, bool isFloat)
        {
            if (_out.Length < frames * 2) _out = new byte[frames * 2];
            int made = 0;
            float peak = 0;
            for (int n = 0; n < frames; n++)
            {
                float sum = 0;
                if (!data.IsEmpty)
                    for (int c = 0; c < channels; c++)
                    {
                        var s = data[((n * channels + c) * bytes)..];
                        sum += isFloat ? BinaryPrimitives.ReadSingleLittleEndian(s) : bytes switch
                        {
                            2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                            3 => (s[0] << 8 | s[1] << 16 | s[2] << 24) / 2147483648f,
                            _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                        };
                    }
                float one = float.IsFinite(sum) ? Math.Clamp(sum / channels, -1, 1) : 0;
                peak = Math.Max(peak, Math.Abs(one));
                _sum += one;
                if (++_count < _thin) continue;
                BinaryPrimitives.WriteInt16LittleEndian(_out.AsSpan(made), (short)Math.Round(_sum / _count * 32767));
                made += 2;
                (_sum, _count) = (0, 0);
            }
            _file.Write(_out, 0, made);
            _bytes += made;
            if (_bytes - _told >= _rate * 2) Head();
            return peak;
        }

        void Head()
        {
            Span<byte> h = stackalloc byte[Header];
            "RIFF"u8.CopyTo(h);
            BinaryPrimitives.WriteInt32LittleEndian(h[4..], (int)(_bytes + Header - 8));
            "WAVEfmt "u8.CopyTo(h[8..]);
            BinaryPrimitives.WriteInt32LittleEndian(h[16..], 16);
            BinaryPrimitives.WriteInt16LittleEndian(h[20..], 1);
            BinaryPrimitives.WriteInt16LittleEndian(h[22..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(h[24..], _rate);
            BinaryPrimitives.WriteInt32LittleEndian(h[28..], _rate * 2);
            BinaryPrimitives.WriteInt16LittleEndian(h[32..], 2);
            BinaryPrimitives.WriteInt16LittleEndian(h[34..], 16);
            "data"u8.CopyTo(h[36..]);
            BinaryPrimitives.WriteInt32LittleEndian(h[40..], (int)_bytes);
            _file.Position = 0;
            _file.Write(h);
            _file.Position = _file.Length;
            _file.Flush();
            _told = _bytes;
        }

        public void Dispose()
        {
            try { Head(); } catch (IOException) { } // a full disk: what is there stays
            try { _file.Dispose(); } catch (IOException) { }
        }
    }
}
