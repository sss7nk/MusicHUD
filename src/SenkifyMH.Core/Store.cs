using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SenkifyMH.Core;

public sealed record Track(string Path, string Title, string Artist, string Album, double Seconds)
{
    public DateTime AddedUtc { get; init; } = DateTime.UtcNow;
    public long ModifiedTicks { get; init; }
    public long Length { get; init; }
    public bool Edited { get; init; }
    public string Time => TimeSpan.FromSeconds(Math.Clamp(Seconds, 0, 3_600_000)).ToString(Seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
}

public sealed class Preferences
{
    public string Language { get; set; } = "";
    public string VkPlaylistUrl { get; set; } = "";
    public List<VkBookmark> VkPlaylists { get; set; } = [];
    public string MusicFolder { get; set; } = AppPaths.DefaultMusic;
    public string Size { get; set; } = "Compact";
    public string Theme { get; set; } = "Monochrome";
    public string Accent { get; set; } = "#F2F2F2";
    public Appearance Appearance { get; set; } = new();
    public string Dock { get; set; } = "Top";
    public string Monitor { get; set; } = "";
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Scale { get; set; } = 1;
    public double Opacity { get; set; } = 1;
    public double Volume { get; set; } = .7;
    public int Device { get; set; } = -1;
    public bool Animations { get; set; } = true;
    public bool Adaptive { get; set; }
    public bool AutoCollapse { get; set; } = true;
    public bool ClickThrough { get; set; }
    public bool HideFullscreen { get; set; }
    public bool WatchFolders { get; set; } = true;
    public bool RestorePlayback { get; set; } = true;
    public bool Previews { get; set; }
    public bool CheckUpdates { get; set; }
    public bool Shuffle { get; set; }
    public RepeatMode Repeat { get; set; }
}

public sealed class LibraryState
{
    public Preferences Settings { get; set; } = new();
    public List<string> Folders { get; set; } = [];
    public List<Track> Tracks { get; set; } = [];
    public HashSet<string> Favorites { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<string>> Lists { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Pinned { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> History { get; set; } = [];
    public List<ImportEntry> Missing { get; set; } = [];
    public List<string> Excluded { get; set; } = [];
    public string? LastTrack { get; set; }
    public double Position { get; set; }
}

public static class AppPaths
{
    public static string DefaultData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SenkifyMH");
    public static string DefaultMusic => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "SenkifyMH");
}

public sealed class Store
{
    static Store() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    private readonly string connectionString;

    public Store(string folder)
    {
        Directory.CreateDirectory(folder);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "library.sqlite"),
            Pooling = false
        }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        var schema = (long)command.ExecuteScalar()!;
        if (schema > 1) throw new InvalidDataException("This data requires a newer SenkifyMH version.");
        if (schema == 1) return;
        using var transaction = connection.BeginTransaction();
        command.Transaction = transaction;
        command.CommandText = "CREATE TABLE IF NOT EXISTS state (id INTEGER PRIMARY KEY CHECK(id=1), payload TEXT NOT NULL); PRAGMA user_version=1;";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    public LibraryState Load()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM state WHERE id=1";
        return command.ExecuteScalar() is string json ? Deserialize(json) : new();
    }

    public static LibraryState Deserialize(string json)
    {
        var state = JsonSerializer.Deserialize<LibraryState>(json) ?? throw new InvalidDataException();
        state.Settings.Appearance ??= new();
        state.Settings.VkPlaylists ??= [];
        state.Favorites = new HashSet<string>(state.Favorites, StringComparer.OrdinalIgnoreCase);
        state.Pinned = new HashSet<string>(state.Pinned, StringComparer.OrdinalIgnoreCase);
        state.Lists = new Dictionary<string, List<string>>(state.Lists, StringComparer.OrdinalIgnoreCase);
        return state;
    }

    public void Save(LibraryState state)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO state (id,payload) VALUES(1,$payload) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload";
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(state));
        command.ExecuteNonQuery();
    }
}
