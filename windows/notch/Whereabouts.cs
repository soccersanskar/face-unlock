using Windows.Devices.Geolocation;

namespace FaceUnlock.Notch;

/// <summary>Asks Windows where this PC is, for the weather. Windows asks the person first.</summary>
static class Whereabouts
{
    /// <summary>Rounded to about ten kilometres, which is plenty for the weather. Null when it isn't allowed. Throws when Windows doesn't know.</summary>
    public static async Task<(double Lat, double Lon)?> Find()
    {
        if (await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed) return null;
        var at = await new Geolocator { DesiredAccuracyInMeters = 5000 }.GetGeopositionAsync(TimeSpan.FromHours(6), TimeSpan.FromSeconds(8));
        var p = at.Coordinate.Point.Position;
        return (Math.Round(p.Latitude, 1), Math.Round(p.Longitude, 1));
    }
}
