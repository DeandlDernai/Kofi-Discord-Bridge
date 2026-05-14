namespace KofiDiscordBridge;

// Muss innerhalb des Locks des jeweiligen Loggers aufgerufen werden.
internal static class LogRotation
{
    public static void RotateIfDayChanged(string activeFile, ref DateOnly currentDay)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today == currentDay) return;

        if (File.Exists(activeFile))
        {
            string archived = $"{activeFile}.{currentDay:yyyy-MM-dd}";
            // Falls schon eine Archiv-Datei existiert (Doppelstart o.ä.): numerischen
            // Suffix anhängen statt zu überschreiben.
            if (File.Exists(archived))
            {
                string baseArchive = archived;
                int n = 1;
                while (File.Exists(archived))
                {
                    archived = $"{baseArchive}.{n}";
                    n++;
                }
            }
            try
            {
                File.Move(activeFile, archived);
            }
            catch
            {
                // Anderer Prozess hat die Datei offen? Nicht crashen, beim nächsten Mal nochmal.
                return;
            }
        }
        currentDay = today;
    }
}
