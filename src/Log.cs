namespace DebrisSweep;

/// <summary>The mod's log: My Games/Kitten Space Agency/logs/DebrisSweep.log, one line per event.</summary>
internal static class Log
{
    private static readonly object Gate = new();
    public static readonly string UserDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Kitten Space Agency");
    public static readonly string FilePath = Path.Combine(UserDir, "logs", "DebrisSweep.log");
    private static readonly HashSet<string> Once = new();

    public static void Info(string m) => Write("info", m);
    public static void Error(string m) => Write("ERROR", m);

    /// <summary>An error from code that runs every frame: written the first time under its key, quiet after.</summary>
    public static void ErrorOnce(string key, Exception e)
    {
        lock (Gate) { if (!Once.Add(key)) return; }
        Write("ERROR", $"{key}: {e}");
    }

    private static void Write(string level, string m)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {m}{Environment.NewLine}");
            }
        }
        catch { /* a log that cannot be written must not stop the game */ }
    }
}
