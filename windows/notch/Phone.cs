using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace FaceUnlock.Notch;

/// <summary>Makes QR codes: bytes, error level M, versions 1 to 10.</summary>
public static class Qr
{
    // By version, from 1.
    static readonly int[] Codewords = [26, 44, 70, 100, 134, 172, 196, 242, 292, 346], Checks = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26], Blocks = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
    static readonly int[][] Marks = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];

    /// <summary>The code as [row, column], where true is dark. The light edge around it isn't included. Throws ArgumentException for more than 213 bytes.</summary>
    public static bool[,] Make(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        int version = 1;
        while (version <= 10 && bytes.Length > Room(version) - (version < 10 ? 2 : 3)) version++; // the kind and the length take 12 or 20 bits
        if (version > 10) throw new ArgumentException("Too long for a QR code", nameof(text));

        int size = 17 + 4 * version;
        bool[,] dark = new bool[size, size], kept = new bool[size, size];
        Frame(dark, kept, version);
        Fill(dark, kept, Protect(Data(bytes, version), version));

        bool[,]? best = null;
        int least = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            var one = (bool[,])dark.Clone();
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) one[y, x] ^= !kept[y, x] && Flips(mask, x, y);
            Format(one, mask);
            if (Penalty(one) is var p && p < least) (best, least) = (one, p);
        }
        return best!;
    }

    static int Room(int version) => Codewords[version - 1] - Checks[version - 1] * Blocks[version - 1];

    static byte[] Data(byte[] bytes, int version)
    {
        var data = new byte[Room(version)];
        int at = 0;
        Put(4, 4);
        Put(bytes.Length, version < 10 ? 8 : 16);
        foreach (var b in bytes) Put(b, 8);
        at = (Math.Min(at + 4, data.Length * 8) + 7) / 8;
        for (bool odd = false; at < data.Length; odd = !odd) data[at++] = (byte)(odd ? 0x11 : 0xEC);
        return data;

        void Put(int value, int bits) { while (bits-- > 0) { data[at / 8] |= (byte)((value >> bits & 1) << (7 - at % 8)); at++; } }
    }

    /// <summary>Splits the data into blocks, works out the check bytes of each, and weaves them together.</summary>
    static byte[] Protect(byte[] data, int version)
    {
        int count = Blocks[version - 1], checks = Checks[version - 1], small = data.Length / count, larger = data.Length % count;
        var parts = new byte[count][];
        for (int i = 0, from = 0; i < count; i++) { int n = small + (i >= count - larger ? 1 : 0); parts[i] = data[from..(from += n)]; }
        var ends = parts.Select(p => Remainder(p, checks)).ToArray();
        var all = new List<byte>();
        for (int i = 0; i <= small; i++) foreach (var p in parts) if (i < p.Length) all.Add(p[i]);
        for (int i = 0; i < checks; i++) foreach (var e in ends) all.Add(e[i]);
        return [.. all];
    }

    /// <summary>Reed-Solomon: what is left after dividing by (x - 1)(x - 2)(x - 4)...</summary>
    static byte[] Remainder(byte[] data, int checks)
    {
        var by = new byte[checks];
        by[^1] = 1;
        for (int i = 0, root = 1; i < checks; i++, root = Times(root, 2))
            for (int j = 0; j < checks; j++) by[j] = (byte)(Times(by[j], root) ^ (j + 1 < checks ? by[j + 1] : 0));
        var left = new byte[checks];
        foreach (var b in data)
        {
            int first = b ^ left[0];
            for (int i = 0; i < checks; i++) left[i] = (byte)((i + 1 < checks ? left[i + 1] : 0) ^ Times(by[i], first));
        }
        return left;
    }

    static int Times(int a, int b)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--) z = z << 1 ^ (z >> 7) * 0x11D ^ (b >> i & 1) * a;
        return z;
    }

    /// <summary>Draws everything that isn't data, and keeps the places for it.</summary>
    static void Frame(bool[,] dark, bool[,] kept, int version)
    {
        int size = dark.GetLength(0);
        for (int i = 0; i < size; i++) { Set(i, 6, i % 2 == 0); Set(6, i, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (size - 4, 3), (3, size - 4) })
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                if (cx + dx >= 0 && cx + dx < size && cy + dy >= 0 && cy + dy < size) Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not 2 and not 4);
        var marks = Marks[version - 1];
        foreach (int cx in marks) foreach (int cy in marks)
            if (!(cx == 6 && cy == 6 || cx == 6 && cy == marks[^1] || cx == marks[^1] && cy == 6))
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        for (int i = 0; i < 9; i++) { kept[8, i] = kept[i, 8] = true; if (i < 8) kept[8, size - 1 - i] = kept[size - 1 - i, 8] = true; }
        if (version < 7) return;
        int bits = version << 12 | Rest(version, 12, 0x1F25);
        for (int i = 0; i < 18; i++) { int a = size - 11 + i % 3, b = i / 3; Set(a, b, (bits >> i & 1) != 0); Set(b, a, (bits >> i & 1) != 0); }

        void Set(int x, int y, bool on) { dark[y, x] = on; kept[y, x] = true; }
    }

    static int Rest(int value, int bits, int by)
    {
        for (int i = 0; i < bits; i++) value = value << 1 ^ (value >> bits - 1) * by;
        return value;
    }

    /// <summary>Up and down in columns of two, from the right.</summary>
    static void Fill(bool[,] dark, bool[,] kept, byte[] all)
    {
        int size = dark.GetLength(0), at = 0;
        bool up = true;
        for (int right = size - 1; right > 0; right -= 2, up = !up)
        {
            if (right == 6) right--;
            for (int i = 0; i < size; i++) for (int x = right; x > right - 2; x--)
            {
                int y = up ? size - 1 - i : i;
                if (!kept[y, x] && at < all.Length * 8) { dark[y, x] = (all[at / 8] >> (7 - at % 8) & 1) != 0; at++; }
            }
        }
    }

    static bool Flips(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
    };

    /// <summary>Level M is 00, so only the mask is in it. It is there twice.</summary>
    static void Format(bool[,] dark, int mask)
    {
        int size = dark.GetLength(0), bits = (mask << 10 | Rest(mask, 10, 0x537)) ^ 0x5412;
        for (int i = 0; i < 15; i++)
        {
            bool on = (bits >> i & 1) != 0;
            if (i < 8) { dark[i < 6 ? i : i + 1, 8] = on; dark[8, size - 1 - i] = on; }
            else { dark[8, i == 8 ? 7 : 14 - i] = on; dark[size - 15 + i, 8] = on; }
        }
        dark[size - 8, 8] = true;
    }

    /// <summary>How hard it would be to read, by the four rules of the standard.</summary>
    static int Penalty(bool[,] dark)
    {
        int size = dark.GetLength(0), sum = 0, count = 0;
        for (int a = 0; a < size; a++) foreach (bool across in new[] { true, false })
        {
            int run = 0, last = 0;
            for (int b = 0; b < size; b++)
            {
                bool on = At(b);
                run = b > 0 && on == At(b - 1) ? run + 1 : 1;
                if (run == 5) sum += 3; else if (run > 5) sum++;
                last = (last << 1 | (on ? 1 : 0)) & 0x7FF;
                if (b >= 10 && last is 0b10111010000 or 0b00001011101) sum += 40; // looks like a corner
            }
            bool At(int b) => across ? dark[a, b] : dark[b, a];
        }
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            if (dark[y, x]) count++;
            if (y > 0 && x > 0 && dark[y, x] == dark[y - 1, x] && dark[y, x] == dark[y, x - 1] && dark[y, x] == dark[y - 1, x - 1]) sum += 3;
        }
        return sum + Math.Abs(count * 20 - size * size * 10) / (size * size) * 10;
    }
}

/// <summary>Lets a phone on the same network get one file from this PC, for ten minutes.</summary>
public sealed class PhoneLink : IDisposable
{
    const int FirstPort = 47820, LastPort = 47829, MostAtOnce = 8, MostHead = 8192;
    static readonly TimeSpan Stalled = TimeSpan.FromSeconds(60);

    readonly TcpListener _listener;
    readonly CancellationTokenSource _stop = new();
    readonly string _path;
    readonly byte[] _token;
    readonly Action<string> _told;
    readonly List<(long From, long To)> _gone = [];
    string _mark = "";
    int _open;

    /// <summary>What goes into the QR code.</summary>
    public string Address { get; }
    /// <summary>When it stops by itself, in UTC.</summary>
    public DateTime Until { get; }
    /// <summary>The file's name.</summary>
    public string Name { get; }

    /// <summary>Starts sharing a file. Null if it isn't a file, or if this PC isn't on a home or office network.</summary>
    /// <param name="told">Hears "opened" when the phone shows the page and "sent" when it has the whole file. Called on another thread.</param>
    public static PhoneLink? Share(string path, Action<string> told) => Mine() is { } address ? On(address, path, told, TimeSpan.FromMinutes(10)) : null;

    /// <summary>The same on an address of choice, which may be this PC's own 127.0.0.1.</summary>
    internal static PhoneLink? On(IPAddress address, string path, Action<string> told, TimeSpan lasts)
    {
        if (!File.Exists(path) || !IPAddress.IsLoopback(address) && !Private(address)) return null;
        for (int port = FirstPort; port <= LastPort; port++)
        {
            var listener = new TcpListener(address, port);
            try
            {
                if (OperatingSystem.IsWindows()) listener.ExclusiveAddressUse = true; // so no other program can listen in
                listener.Start(MostAtOnce);
                return new(listener, address, port, Path.GetFullPath(path), told, lasts);
            }
            catch (SocketException) { listener.Dispose(); }
        }
        return null;
    }

    PhoneLink(TcpListener listener, IPAddress address, int port, string path, Action<string> told, TimeSpan lasts)
    {
        (_listener, _path, _told, Name) = (listener, path, told, Path.GetFileName(path));
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        _token = Encoding.ASCII.GetBytes(token);
        Address = $"http://{address}:{port}/{token}";
        Until = DateTime.UtcNow + lasts;
        _stop.Token.Register(listener.Stop);
        _stop.CancelAfter(lasts);
        _ = Task.Run(Listen);
    }

    /// <summary>Stops sharing, also in the middle of a download.</summary>
    public void Dispose() => _stop.Cancel();

    // ---- the network ----

    /// <summary>This PC's address on the home or office network. Wi-Fi goes first, as that is where the phone is.</summary>
    static IPAddress? Mine()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp) && !Virtual(n))
                .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .Select(n => n.GetIPProperties())
                .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(p => p.UnicastAddresses).Select(u => u.Address).FirstOrDefault(Private);
        }
        catch (NetworkInformationException) { return null; }
    }

    static bool Virtual(NetworkInterface n) =>
        new[] { "virtual", "vethernet", "hyper-v", "vmware", "vbox", "virbr", "docker", "veth", "wsl", "tap-", "tunnel", "vpn", "wireguard", "wintun", "tailscale", "zerotier", "bluetooth" }
            .Any(w => n.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || n.Description.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether an address belongs to a home or office network: 10/8, 172.16/12 or 192.168/16.</summary>
    internal static bool Private(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is [10, ..] or [172, >= 16 and < 32, ..] or [192, 168, ..];
    }

    async Task Listen()
    {
        bool here = IPAddress.IsLoopback(((IPEndPoint)_listener.LocalEndpoint).Address);
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var phone = await _listener.AcceptSocketAsync(_stop.Token);
                // The clock is looked at as well, because the timer stands still while the PC sleeps.
                if (DateTime.UtcNow >= Until) { phone.Close(0); Dispose(); return; }
                var from = (phone.RemoteEndPoint as IPEndPoint)?.Address;
                if (from == null || !Private(from) && !(here && IPAddress.IsLoopback(from)) || Volatile.Read(ref _open) >= MostAtOnce) { phone.Close(0); continue; }
                Interlocked.Increment(ref _open);
                _ = Serve(phone);
            }
            catch (SocketException) when (!_stop.IsCancellationRequested) { await Task.Delay(100); }
            catch (Exception e) when (e is SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { return; }
        }
    }

    async Task Serve(Socket phone)
    {
        bool well = false;
        try
        {
            phone.NoDelay = true;
            await Answer(phone, await Head(phone));
            well = true;
        }
        catch (Exception) { } // the phone went away, was too slow, or sharing stopped
        finally
        {
            try { if (well) phone.Close(); else phone.Close(0); } catch (SocketException) { }
            Interlocked.Decrement(ref _open);
        }
    }

    // ---- questions and answers ----

    /// <summary>The first lines of what the phone asks. Empty if they're too long.</summary>
    async Task<string[]> Head(Socket phone)
    {
        using var late = Within(TimeSpan.FromSeconds(10));
        var head = new byte[MostHead];
        for (int n, got = 0; got < head.Length;)
        {
            if ((n = await phone.ReceiveAsync(head.AsMemory(got), late.Token)) == 0) throw new IOException("Gone");
            got += n;
            if (head.AsSpan(0, got).IndexOf("\r\n\r\n"u8) is >= 0 and var end) return Encoding.Latin1.GetString(head, 0, end).Split("\r\n");
        }
        return [];
    }

    async Task Answer(Socket phone, string[] head)
    {
        var first = head.Length > 0 ? head[0].Split(' ') : [];
        bool get = first is ["GET", ..], page = false, file = false;
        // A page from elsewhere that was led to this address would name another place here.
        bool here = head.Skip(1).FirstOrDefault(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))?[5..].Trim() == _listener.LocalEndpoint.ToString();
        if (here && first is ["GET" or "HEAD", ['/', ..] asked, "HTTP/1.1" or "HTTP/1.0"] && asked.Length > _token.Length)
        {
            bool right = CryptographicOperations.FixedTimeEquals(Encoding.Latin1.GetBytes(asked[1..(_token.Length + 1)]), _token);
            var rest = asked[(_token.Length + 1)..];
            (page, file) = (right && rest == "", right && rest == "/file");
        }
        if (!page && !file) { await Say(phone, "404 Not Found"); return; }

        FileStream open;
        try { open = new(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { await Say(phone, "404 Not Found"); return; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Say(phone, "409 Conflict"); return; }
        await using (open)
        {
            if (page)
            {
                var html = Encoding.UTF8.GetBytes(Page(open.Length));
                await Say(phone, "200 OK", $"Content-Type: text/html; charset=utf-8\r\nContent-Length: {html.Length}\r\n", get ? html : null);
                if (get) Tell("opened");
            }
            else await Send(phone, head, get, open);
        }
    }

    async Task Send(Socket phone, string[] head, bool get, FileStream open)
    {
        long size = open.Length;
        var mark = $"\"{size:x}-{File.GetLastWriteTimeUtc(open.SafeFileHandle).Ticks:x}\"";
        var part = get && (Line("If-Range") is not { } same || same == mark) ? Line("Range") : null;
        var (from, to, code) = Part(part, size);
        if (code == "416 Range Not Satisfiable") { await Say(phone, code, $"Content-Range: bytes */{size}\r\nContent-Length: 0\r\n"); return; }

        var plain = string.Concat(Name.Select(c => c is >= ' ' and <= '~' and not ('"' or '\\' or '%') ? c : '_'));
        var about = $"Content-Type: {Kind()}\r\nContent-Length: {to - from}\r\nAccept-Ranges: bytes\r\nETag: {mark}\r\n" +
            $"Content-Disposition: attachment; filename=\"{plain}\"; filename*=UTF-8''{Uri.EscapeDataString(Name)}\r\n" +
            (code[..3] == "206" ? $"Content-Range: bytes {from}-{to - 1}/{size}\r\n" : "");
        if (!get) { await Say(phone, code, about); return; }

        long at = from;
        try
        {
            await Write(phone, Top(code, about));
            var some = new byte[1 << 17];
            open.Position = from;
            while (at < to)
            {
                int n = await open.ReadAsync(some.AsMemory(0, (int)Math.Min(some.Length, to - at)), _stop.Token);
                if (n == 0) throw new IOException("The file became shorter");
                await Write(phone, some.AsMemory(0, n));
                at += n;
            }
            await Finish(phone, Stalled);
        }
        // The phone may ask for the rest later. The last byte counts only once the phone has taken it all.
        catch { if (at > from) Count(from, Math.Min(at, to - 1), size, mark); throw; }
        Count(from, to, size, mark);

        string? Line(string name) => head.Skip(1).FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();
    }

    /// <summary>Which bytes are asked for, up to but not including To. Anything odd means the whole file.</summary>
    static (long From, long To, string Code) Part(string? asked, long size)
    {
        (long, long, string) whole = (0, size, "200 OK"), none = (0, 0, "416 Range Not Satisfiable");
        if (asked == null || !asked.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) || asked[6..].Split('-') is not [var a, var b]) return whole;
        long from = 0, last = size - 1;
        if (a != "" && !Number(a, out from) || b != "" && !Number(b, out last) || a == "" && b == "") return whole;
        if (a == "") return last == 0 || size == 0 ? none : (Math.Max(0, size - last), size, "206 Partial Content");
        if (from >= size) return none;
        return last < from ? whole : (from, Math.Min(last, size - 1) + 1, "206 Partial Content");

        static bool Number(string s, out long n) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
    }

    /// <summary>Phones may get a file in pieces, so it's sent once every byte has gone out.</summary>
    void Count(long from, long to, long size, string mark)
    {
        lock (_gone)
        {
            if (mark != _mark) { _gone.Clear(); _mark = mark; }
            _gone.Add((from, to));
            _gone.Sort();
            long reach = 0;
            foreach (var (a, b) in _gone) if (a <= reach) reach = Math.Max(reach, b);
            if (reach < size) return;
            _gone.Clear();
        }
        Tell("sent");
    }

    void Tell(string what) { if (!_stop.IsCancellationRequested) _told(what); }

    /// <summary>A whole answer. The body is left out for a phone that only wants to know about it.</summary>
    async Task Say(Socket phone, string code, string about = "Content-Length: 0\r\n", byte[]? body = null)
    {
        await Write(phone, (byte[])[.. Top(code, about), .. body ?? []]);
        await Finish(phone, TimeSpan.FromSeconds(3));
    }

    static byte[] Top(string code, string about) => Encoding.ASCII.GetBytes($"HTTP/1.1 {code}\r\n{about}Connection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n" +
        "Referrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'\r\n\r\n");

    async Task Write(Socket phone, ReadOnlyMemory<byte> what)
    {
        using var late = Within(Stalled);
        while (what.Length > 0) what = what[await phone.SendAsync(what, late.Token)..];
    }

    /// <summary>Waits until the phone has taken everything and hangs up. Throws if it breaks off.</summary>
    async Task Finish(Socket phone, TimeSpan most)
    {
        phone.Shutdown(SocketShutdown.Send);
        using var late = Within(most);
        var rest = new byte[1024];
        while (await phone.ReceiveAsync(rest, late.Token) > 0) { }
    }

    CancellationTokenSource Within(TimeSpan time)
    {
        var late = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        late.CancelAfter(time);
        return late;
    }

    // ---- what the phone shows ----

    string Kind() => Path.GetExtension(Name).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".gif" => "image/gif", ".webp" => "image/webp", ".heic" => "image/heic",
        ".mp4" or ".m4v" => "video/mp4", ".mov" => "video/quicktime", ".webm" => "video/webm", ".mp3" => "audio/mpeg", ".m4a" => "audio/mp4", ".wav" => "audio/wav",
        ".pdf" => "application/pdf", ".zip" => "application/zip", _ => "application/octet-stream",
    };

    static string Size(long bytes)
    {
        double n = bytes;
        int unit = 0;
        while (n >= 1000 && unit < 4) { n /= 1024; unit++; }
        return n.ToString(unit > 0 && n < 100 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + (unit == 0 && bytes == 1 ? "byte" : new[] { "bytes", "KB", "MB", "GB", "TB" }[unit]);
    }

    string Page(long size) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
        <meta name="color-scheme" content="dark">
        <meta name="theme-color" content="#0b0b0d">
        <title>{{WebUtility.HtmlEncode(Name)}}</title>
        <style>
        * { box-sizing: border-box; margin: 0 }
        body { min-height: 100vh; min-height: 100dvh; display: flex; flex-direction: column; align-items: center; padding: 28px 24px 36px; background: radial-gradient(120% 60% at 50% 0, #1d1d24, #0b0b0d 70%) #0b0b0d; color: #fff; font: 17px/1.45 system-ui, -apple-system, Roboto, sans-serif; text-align: center }
        header { padding: 8px 20px; border-radius: 99px; background: #000; font-size: 15px; font-weight: 600 }
        main { flex: 1; width: 100%; max-width: 400px; display: flex; flex-direction: column; justify-content: center }
        h1 { font-size: 26px; line-height: 1.25; font-weight: 650; overflow-wrap: anywhere }
        p { margin-top: 10px; color: #a1a1aa }
        a { display: block; margin-top: 36px; padding: 19px; border-radius: 99px; background: #fff; color: #000; font-size: 19px; font-weight: 650; text-decoration: none }
        a:active { opacity: .75 }
        footer { color: #85858f; font-size: 14px }
        </style>
        </head>
        <body>
        <header>FaceNotch</header>
        <main>
        <h1 dir="auto">{{WebUtility.HtmlEncode(Name)}}</h1>
        <p>{{Size(size)}}</p>
        <a href="{{new Uri(Address).AbsolutePath}}/file" download>Download</a>
        </main>
        <footer>Straight from your PC, over your own network.</footer>
        </body>
        </html>
        """;
}
