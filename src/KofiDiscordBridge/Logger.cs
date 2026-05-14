namespace KofiDiscordBridge;

// File+Console-Logger mit täglicher Rotation.
// Aktive Datei heißt wie konfiguriert (z.B. "kofibridge.log"), beim Tageswechsel
// wird sie in "kofibridge.log.YYYY-MM-DD" umbenannt. Tools die das aktive File
// watchen (IPBan, tail -f) folgen so automatisch dem neuen Tag.
internal static class Logger
{
    private static string? _logFile;
    private static DateOnly _currentDay;
    private static readonly object _lock = new();

    public static void Init(string logFile)
    {
        if (string.IsNullOrWhiteSpace(logFile))
        {
            _logFile = null;
            return;
        }
        _logFile = Path.IsPathRooted(logFile) ? logFile : Path.Combine(AppContext.BaseDirectory, logFile);
        var dir = Path.GetDirectoryName(_logFile);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        _currentDay = DateOnly.FromDateTime(DateTime.Now);
    }

    public static void Info(string msg)  => Write("INFO ", msg);
    public static void Warn(string msg)  => Write("WARN ", msg);
    public static void Error(string msg) => Write("ERROR", msg);

    private static void Write(string level, string msg)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}";
        Console.WriteLine(line);
        if (_logFile == null) return;
        lock (_lock)
        {
            try
            {
                LogRotation.RotateIfDayChanged(_logFile, ref _currentDay);
                File.AppendAllText(_logFile, line + Environment.NewLine);
            }
            catch { /* Logging darf nichts kaputt machen */ }
        }
    }
}
