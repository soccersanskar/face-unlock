using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace FaceUnlock.Notch;

/// <summary>
/// The weather for a town that was typed in the settings, from open-meteo.com. It only goes online once
/// there is a town, or the person let Windows tell where this PC is.
/// </summary>
public static class Weather
{
    static readonly HttpClient Web = Client();

    static HttpClient Client()
    {
        var all = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(12), PooledConnectionLifetime = TimeSpan.FromMinutes(10) };
        // Some home networks promise IPv6 and then lose it. A browser quietly takes IPv4 then, and this has to do that itself.
        all.ConnectCallback = async (to, stop) =>
        {
            var there = await Dns.GetHostAddressesAsync(to.DnsEndPoint.Host, stop);
            Exception? wrong = null;
            foreach (var at in there.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(4))
            {
                var line = new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                using var soon = CancellationTokenSource.CreateLinkedTokenSource(stop);
                soon.CancelAfter(3500);
                try { await line.ConnectAsync(at, to.DnsEndPoint.Port, soon.Token); return new NetworkStream(line, true); }
                catch (Exception e) when (e is SocketException or OperationCanceledException && !stop.IsCancellationRequested) { line.Dispose(); wrong = e; }
                catch { line.Dispose(); throw; }
            }
            throw new HttpRequestException("No address answered", wrong);
        };
        var web = new HttpClient(all) { Timeout = TimeSpan.FromSeconds(8) };
        // The second weather service wants to know which app is asking. This says nothing about the person.
        web.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Named);
        return web;
    }

    /// <summary>Where a typed town is, or null for one nobody knows. Throws when it can't get through.</summary>
    public static async Task<(double Lat, double Lon, string Name)?> Find(string town)
    {
        foreach (var (name, region) in Ways(town))
            if (Place(await Web.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=10&format=json&name=" + Uri.EscapeDataString(name)), region) is { } at) return at;
        return null;
    }

    /// <summary>The town as it was typed, then without its state or country, which only helps to choose. "Springfield IL" and "Springfield, Illinois, USA" both have to work.</summary>
    public static IEnumerable<(string Name, string Region)> Ways(string town)
    {
        town = string.Join(' ', town.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var parts = town.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) yield break;
        if (parts.Length > 1) { yield return (parts[0], parts[1]); yield break; }
        yield return (parts[0], "");
        var words = parts[0].Split(' ');
        for (int n = words.Length - 1; n > 0 && n >= words.Length - 2; n--) yield return (string.Join(' ', words[..n]), string.Join(' ', words[n..]));
    }

    /// <summary>The weather at a place. When the first service is down or has had enough questions, the second one tells.</summary>
    public static async Task<WeatherNow> At(double lat, double lon, string name, bool fahrenheit)
    {
        try
        {
            return Now(await Web.GetStringAsync(string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={lat:0.##}&longitude={lon:0.##}&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day&minutely_15=precipitation&forecast_minutely_15=12") +
                "&hourly=temperature_2m,weather_code,is_day,precipitation_probability&forecast_hours=24&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset&forecast_days=5" +
                "&timezone=auto&timeformat=unixtime" + (fahrenheit ? "&temperature_unit=fahrenheit&wind_speed_unit=mph" : "")), name, fahrenheit);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Second(await Norwegian(Web, string.Create(CultureInfo.InvariantCulture, $"https://api.met.no/weatherapi/locationforecast/2.0/compact?lat={lat:0.##}&lon={lon:0.##}"), DateTimeOffset.UtcNow), name, fahrenheit, DateTime.UtcNow);
        }
    }

    /// <summary>What the Norwegian service said last, until when that holds, and from when it is.</summary>
    static (string Page, string Said, DateTimeOffset Until, DateTimeOffset? From)? _norwegian;

    /// <summary>That service asks apps to keep a forecast until it expires, and then to ask only whether there is a newer one.</summary>
    public static async Task<string> Norwegian(HttpClient web, string page, DateTimeOffset now)
    {
        var had = _norwegian is { } h && h.Page == page ? _norwegian : null;
        if (had is { } still && now < still.Until) return still.Said;
        using var ask = new HttpRequestMessage(HttpMethod.Get, page);
        ask.Headers.IfModifiedSince = had?.From;
        using var answer = await web.SendAsync(ask);
        string said = had is { } same && answer.StatusCode == HttpStatusCode.NotModified ? same.Said : await answer.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        _norwegian = (page, said, answer.Content.Headers.Expires ?? now.AddMinutes(30), answer.Content.Headers.LastModified ?? had?.From);
        return said;
    }

    /// <summary>Reads the answer of the Norwegian weather service, which goes by the hour and writes the weather in words.</summary>
    public static WeatherNow Second(string json, string place, bool fahrenheit, DateTime now)
    {
        using var d = JsonDocument.Parse(json);
        var hours = d.RootElement.GetProperty("properties").GetProperty("timeseries").EnumerateArray().Select(h => (At: h.GetProperty("time").GetDateTime().ToUniversalTime(), Data: h.GetProperty("data"))).ToList();
        int i = Math.Max(0, hours.FindLastIndex(h => h.At <= now));
        double degrees = hours[i].Data.GetProperty("instant").GetProperty("details").GetProperty("air_temperature").GetDouble();
        var symbol = hours[i].Data.TryGetProperty("next_1_hours", out var next) ? next.GetProperty("summary").GetProperty("symbol_code").GetString() ?? "" : "";
        DateTime? rain = null;
        if (Wet(i) < 0.1) for (int n = i + 1; n < Math.Min(i + 4, hours.Count); n++) if (Wet(n) >= 0.1) { rain = hours[n].At; break; }
        // It doesn't know the time there, so the hours and days are those of this PC.
        var ahead = TimeZoneInfo.Local.GetUtcOffset(now);
        var days = hours.Skip(i).GroupBy(h => DateOnly.FromDateTime(h.At + ahead)).Where(g => g.Count() > 3 || g.Key == DateOnly.FromDateTime(now + ahead)).Take(5).Select(g =>
        {
            var noon = g.FirstOrDefault(h => (h.At + ahead).Hour >= 12 && Symbol(h.Data) != "", g.First());
            return new WeatherDay(g.Key, Code(Symbol(noon.Data)), g.Min(h => Degrees(h.Data)), g.Max(h => Degrees(h.Data)), null);
        });
        var details = hours[i].Data.GetProperty("instant").GetProperty("details");
        return new(Own(degrees), Code(symbol), !symbol.EndsWith("_night"), place)
        {
            Rain = rain, Offset = ahead, Days = [.. days],
            Hours = [.. hours.Skip(i).Take(24).Where(h => h.Data.TryGetProperty("next_1_hours", out _)).Select(h => new WeatherHour(h.At + ahead, Degrees(h.Data), Code(Symbol(h.Data)), !Symbol(h.Data).EndsWith("_night"), null))],
            Damp = details.TryGetProperty("relative_humidity", out var damp) ? damp.GetDouble() : null,
            Wind = details.TryGetProperty("wind_speed", out var wind) ? Blows(wind.GetDouble() * (fahrenheit ? 2.237 : 3.6), fahrenheit) : ""
        };

        double Own(double celsius) => fahrenheit ? celsius * 9 / 5 + 32 : celsius;
        double Degrees(JsonElement data) => Own(data.GetProperty("instant").GetProperty("details").GetProperty("air_temperature").GetDouble());
        static string Symbol(JsonElement data)
        {
            foreach (var span in new[] { "next_1_hours", "next_6_hours" }) if (data.TryGetProperty(span, out var s) && s.TryGetProperty("summary", out var all) && all.TryGetProperty("symbol_code", out var code)) return code.GetString() ?? "";
            return "";
        }

        double Wet(int n) => hours[n].Data.TryGetProperty("next_1_hours", out var h) && h.TryGetProperty("details", out var m) && m.TryGetProperty("precipitation_amount", out var w) ? w.GetDouble() : 0;
    }

    /// <summary>Its word for the weather, as the number that the first service uses.</summary>
    static int Code(string symbol) => symbol.Split('_')[0] switch
    {
        "clearsky" => 0, "fair" => 1, "partlycloudy" => 2, "fog" => 45,
        var s when s.Contains("thunder") => 95,
        var s when s.Contains("snow") => s.Contains("showers") ? 85 : 73,
        var s when s.Contains("sleet") => 66,
        var s when s.Contains("showers") => 80,
        var s when s.Contains("rain") => 63,
        _ => 3
    };

    /// <summary>The first town in the answer, or the first one in the state or country that was typed with it.</summary>
    public static (double Lat, double Lon, string Name)? Place(string json, string region = "")
    {
        using var d = JsonDocument.Parse(json);
        if (!d.RootElement.TryGetProperty("results", out var all) || all.GetArrayLength() == 0) return null;
        var towns = all.EnumerateArray().ToList();
        var r = towns.FirstOrDefault(t => region != "" && In(t, region), towns[0]);
        string name = Word(r, "name"), around = Word(r, "admin1") is { Length: > 0 } a ? a : Word(r, "country");
        return (r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble(), around == "" || around == name ? name : name + ", " + around);

        static string Word(JsonElement e, string what) => e.TryGetProperty(what, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool In(JsonElement t, string region)
        {
            string state = Word(t, "admin1"), code = Word(t, "country_code");
            return state.StartsWith(region, StringComparison.OrdinalIgnoreCase) || Word(t, "country").StartsWith(region, StringComparison.OrdinalIgnoreCase) || code.Equals(region, StringComparison.OrdinalIgnoreCase)
                || code == "US" && States.TryGetValue(region.ToUpperInvariant(), out var full) && full == state;
        }
    }

    static readonly Dictionary<string, string> States = "AL Alabama,AK Alaska,AZ Arizona,AR Arkansas,CA California,CO Colorado,CT Connecticut,DE Delaware,DC District of Columbia,FL Florida,GA Georgia,HI Hawaii,ID Idaho,IL Illinois,IN Indiana,IA Iowa,KS Kansas,KY Kentucky,LA Louisiana,ME Maine,MD Maryland,MA Massachusetts,MI Michigan,MN Minnesota,MS Mississippi,MO Missouri,MT Montana,NE Nebraska,NV Nevada,NH New Hampshire,NJ New Jersey,NM New Mexico,NY New York,NC North Carolina,ND North Dakota,OH Ohio,OK Oklahoma,OR Oregon,PA Pennsylvania,RI Rhode Island,SC South Carolina,SD South Dakota,TN Tennessee,TX Texas,UT Utah,VT Vermont,VA Virginia,WA Washington,WV West Virginia,WI Wisconsin,WY Wyoming"
        .Split(',').ToDictionary(s => s[..2], s => s[3..]);

    /// <summary>
    /// Roughly where this PC is on the internet, for when Windows doesn't know. Only asked when the person chooses Find me.
    /// The second service is for when the first can't tell. Null when neither can. Rounded to about ten kilometres.
    /// </summary>
    public static async Task<(double Lat, double Lon, string Name)?> ByInternet()
    {
        foreach (var service in new[] { "https://ipwho.is/", "https://get.geojs.io/v1/ip/geo.json" })
            try { if (Spot(await Web.GetStringAsync(service)) is { } at) return at; }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { }
        return null;
    }

    /// <summary>Reads either service's answer. One writes the numbers as text.</summary>
    public static (double Lat, double Lon, string Name)? Spot(string json)
    {
        using var d = JsonDocument.Parse(json);
        return Number("latitude") is { } lat && Number("longitude") is { } lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 && (lat, lon) != (0, 0)
            ? (Math.Round(lat, 1), Math.Round(lon, 1), Word("city") ?? Word("region") ?? Word("country") ?? "") : null;

        string? Word(string name) => d.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
        double? Number(string name) => d.RootElement.TryGetProperty(name, out var v) && double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    static string Blows(double wind, bool miles) => $"{wind:0} {(miles ? "mph" : "km/h")}";

    public static WeatherNow Now(string json, string place, bool miles = false)
    {
        using var d = JsonDocument.Parse(json);
        var c = d.RootElement.GetProperty("current");
        var ahead = TimeSpan.FromSeconds(One(d.RootElement, "utc_offset_seconds") ?? 0);
        return new(c.GetProperty("temperature_2m").GetDouble(), (int)c.GetProperty("weather_code").GetDouble(), c.GetProperty("is_day").GetDouble() != 0, place)
        {
            Rain = Rain(d.RootElement), Offset = ahead, Feels = One(c, "apparent_temperature"), Damp = One(c, "relative_humidity_2m"), Wind = One(c, "wind_speed_10m") is { } wind ? Blows(wind, miles) : "",
            Hours = [.. Rows("hourly").Where(r => r("temperature_2m") != null && r("weather_code") != null).Select(r => new WeatherHour(At(r("time"))!.Value, r("temperature_2m")!.Value, (int)r("weather_code")!, r("is_day") != 0, (int?)r("precipitation_probability")))],
            Days = [.. Rows("daily").Where(r => r("temperature_2m_max") != null && r("temperature_2m_min") != null && r("weather_code") != null).Select(r => new WeatherDay(DateOnly.FromDateTime(At(r("time"))!.Value), (int)r("weather_code")!, r("temperature_2m_min")!.Value, r("temperature_2m_max")!.Value, (int?)r("precipitation_probability_max")))],
            Rises = Rows("daily").FirstOrDefault() is { } today ? At(today("sunrise")) : null, Sets = Rows("daily").FirstOrDefault() is { } same ? At(same("sunset")) : null
        };

        DateTime? At(double? seconds) => seconds is { } s ? DateTimeOffset.FromUnixTimeSeconds((long)s).UtcDateTime + ahead : null;
        static double? One(JsonElement of, string what) => of.TryGetProperty(what, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
        // Each thing it tells is a list of its own. This gives them row by row.
        List<Func<string, double?>> Rows(string which)
        {
            if (!d.RootElement.TryGetProperty(which, out var all) || !all.TryGetProperty("time", out var times)) return [];
            return [.. Enumerable.Range(0, times.GetArrayLength()).Select(i => (Func<string, double?>)(what => all.TryGetProperty(what, out var list) && i < list.GetArrayLength() && list[i].ValueKind == JsonValueKind.Number ? list[i].GetDouble() : null))];
        }
    }

    /// <summary>When it starts to rain or snow within three hours, or null if it does so already or stays dry.</summary>
    static DateTime? Rain(JsonElement all)
    {
        if (!all.TryGetProperty("minutely_15", out var m) || !m.TryGetProperty("precipitation", out var wet) || !m.TryGetProperty("time", out var at)) return null;
        for (int i = 0; i < Math.Min(wet.GetArrayLength(), at.GetArrayLength()); i++)
            if (wet[i].ValueKind == JsonValueKind.Number && wet[i].GetDouble() >= 0.1) return i == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(at[i].GetInt64()).UtcDateTime;
        return null;
    }
}
