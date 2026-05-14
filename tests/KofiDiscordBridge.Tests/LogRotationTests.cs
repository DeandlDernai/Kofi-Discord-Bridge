using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

// Tageswechsel wird durch direkte Manipulation der currentDay-Variable simuliert,
// damit die Tests nicht 24h warten müssen.
public class LogRotationTests
{
    [Fact]
    public void Same_day_does_not_rotate()
    {
        using var tmp = new TempFile();
        File.WriteAllText(tmp.Path, "hello");

        var today = DateOnly.FromDateTime(DateTime.Now);
        var day = today;
        LogRotation.RotateIfDayChanged(tmp.Path, ref day);

        Assert.True(File.Exists(tmp.Path));
        Assert.Equal("hello", File.ReadAllText(tmp.Path));
        Assert.Equal(today, day);
    }

    [Fact]
    public void Day_change_renames_active_to_archive()
    {
        using var tmp = new TempFile();
        File.WriteAllText(tmp.Path, "yesterday");

        var yesterday = DateOnly.FromDateTime(DateTime.Now).AddDays(-1);
        var day = yesterday;
        LogRotation.RotateIfDayChanged(tmp.Path, ref day);

        Assert.False(File.Exists(tmp.Path));

        string archived = $"{tmp.Path}.{yesterday:yyyy-MM-dd}";
        Assert.True(File.Exists(archived));
        Assert.Equal("yesterday", File.ReadAllText(archived));

        File.Delete(archived);
    }

    [Fact]
    public void Day_change_with_existing_archive_uses_numeric_suffix()
    {
        using var tmp = new TempFile();
        File.WriteAllText(tmp.Path, "today");

        var yesterday = DateOnly.FromDateTime(DateTime.Now).AddDays(-1);
        string existingArchive = $"{tmp.Path}.{yesterday:yyyy-MM-dd}";
        File.WriteAllText(existingArchive, "alt");

        var day = yesterday;
        LogRotation.RotateIfDayChanged(tmp.Path, ref day);

        string secondArchive = $"{existingArchive}.1";
        Assert.True(File.Exists(existingArchive));
        Assert.Equal("alt", File.ReadAllText(existingArchive));
        Assert.True(File.Exists(secondArchive));
        Assert.Equal("today", File.ReadAllText(secondArchive));

        File.Delete(existingArchive);
        File.Delete(secondArchive);
    }

    [Fact]
    public void Day_change_without_active_file_just_updates_day()
    {
        using var tmp = new TempFile();
        var yesterday = DateOnly.FromDateTime(DateTime.Now).AddDays(-1);
        var day = yesterday;
        LogRotation.RotateIfDayChanged(tmp.Path, ref day);

        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), day);
    }

    private sealed class TempFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"kofibridge-test-{Guid.NewGuid():N}.log");
        public void Dispose()
        {
            try { if (File.Exists(Path)) File.Delete(Path); } catch { }
        }
    }
}
