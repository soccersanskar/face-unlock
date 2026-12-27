namespace FaceUnlock.Notch;

/// <summary>What went wrong, in crash.txt beside the settings, so that it can be found and mended.</summary>
static class Crash
{
    static readonly object Lock = new();
    static string FileName => Path.Combine(Settings.Folder, "crash.txt");

    public static void Note(object error)
    {
        try
        {
            lock (Lock)
            {
                var file = new FileInfo(FileName);
                // The latest ones are enough.
                if (file.Exists && file.Length > 100_000) file.Delete();
                Directory.CreateDirectory(Settings.Folder); // it may be the very first start
                File.AppendAllText(FileName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {typeof(Crash).Assembly.GetName().Version} {error}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
