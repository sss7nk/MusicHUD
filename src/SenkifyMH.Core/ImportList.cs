using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace SenkifyMH.Core;

public sealed record ImportEntry(string Title, string Artist, string Album, string Id, int DurationMs);
public enum MatchKind { Found, Missing, Review }
public sealed record ImportMatch(ImportEntry Entry, MatchKind Kind, Track? Track, IReadOnlyList<Track> Candidates);

public static class ImportList
{
    public const long MaxImportBytes = 32 * 1024 * 1024;

    public static List<ImportEntry> Read(string path)
    {
        if (new FileInfo(path).Length > MaxImportBytes) throw new InvalidDataException("Import file exceeds 32 MiB.");
        if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)) return ReadJson(File.ReadAllText(path));
        using var reader = File.OpenText(path);
        return ReadCsv(reader);
    }

    private static HashSet<string> Keys() => new(StringComparer.OrdinalIgnoreCase);
    private static bool Add(ImportEntry entry, HashSet<string> keys) => entry.Title.Length > 0 &&
        keys.Add(entry.Id.Length > 0 ? entry.Id : $"{Normalize(entry.Title)}|{Normalize(entry.Artist)}|{Normalize(entry.Album)}|{entry.DurationMs}");
    private static int Millis(string value) => int.TryParse(value, CultureInfo.InvariantCulture, out var duration) ? Math.Max(0, duration) : 0;

    public static List<ImportEntry> ReadCsv(TextReader reader)
    {
        using var parser = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var header = parser.ReadFields() ?? [];
        var entries = new List<ImportEntry>();
        var keys = Keys();
        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields() ?? [];
            string Read(params string[] labels)
            {
                var index = Array.FindIndex(header, item => labels.Contains(item.Trim('\uFEFF', ' '), StringComparer.OrdinalIgnoreCase));
                return index >= 0 && index < fields.Length ? fields[index].Trim() : "";
            }
            var entry = new ImportEntry(Read("Track Name", "Name", "track", "title"), Read("Artist Name(s)", "Artist Name", "artist"),
                Read("Album Name", "album"), Read("Track URI", "uri", "id"), Millis(Read("Duration (ms)", "duration_ms")));
            if (Add(entry, keys)) entries.Add(entry);
        }
        return entries;
    }

    public static List<ImportEntry> ReadJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var entries = new List<ImportEntry>();
        var keys = Keys();
        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray()) Visit(item);
                return;
            }
            if (element.ValueKind != JsonValueKind.Object) return;
            var nested = Property(element, "track");
            var itemObject = nested.ValueKind == JsonValueKind.Object ? nested : element;
            var title = String(itemObject, "name", "trackName", "track", "master_metadata_track_name", "title");
            var artist = String(itemObject, "artist", "artistName", "master_metadata_album_artist_name");
            var artists = Property(itemObject, "artists");
            if (artists.ValueKind == JsonValueKind.Array)
                artist = string.Join("; ", artists.EnumerateArray().Select(value => value.ValueKind == JsonValueKind.String ? value.GetString() : String(value, "name")));
            var album = String(itemObject, "album", "albumName", "master_metadata_album_album_name");
            var nestedAlbum = Property(itemObject, "album");
            if (nestedAlbum.ValueKind == JsonValueKind.Object) album = String(nestedAlbum, "name");
            var entry = new ImportEntry(title, artist, album, String(itemObject, "uri", "spotify_track_uri", "id"),
                Millis(String(itemObject, "duration_ms", "durationMs")));
            if (Add(entry, keys)) entries.Add(entry);
            if (title.Length == 0)
                foreach (var property in element.EnumerateObject()) Visit(property.Value);
        }
        Visit(document.RootElement);
        return entries;
    }

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var result) ? result : default;
    private static string String(JsonElement value, params string[] names)
    {
        foreach (var name in names)
        {
            var item = Property(value, name);
            if (item.ValueKind is JsonValueKind.String or JsonValueKind.Number) return item.ToString().Trim();
        }
        return "";
    }

    public static string Normalize(string value) =>
        Regex.Replace(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    public static ImportMatch Match(ImportEntry entry, IEnumerable<Track> source)
    {
        var title = Normalize(entry.Title);
        return MatchTitle(entry, source.Where(track => Normalize(track.Title) == title));
    }

    public static List<ImportMatch> MatchAll(IEnumerable<ImportEntry> entries, IEnumerable<Track> tracks)
    {
        var index = tracks.ToLookup(track => Normalize(track.Title));
        return entries.Select(entry => MatchTitle(entry, index[Normalize(entry.Title)])).ToList();
    }

    private static ImportMatch MatchTitle(ImportEntry entry, IEnumerable<Track> titleMatches)
    {
        var artist = Normalize(entry.Artist.Split(';')[0]);
        var plausible = titleMatches.Where(track => artist.Length == 0 || Normalize(track.Artist.Split(';')[0]) == artist).ToArray();
        if (plausible.Length == 0) return new(entry, MatchKind.Missing, null, []);
        var album = Normalize(entry.Album);
        var exact = plausible.Where(track => (album.Length == 0 || Normalize(track.Album) == album) &&
            (entry.DurationMs <= 0 || Math.Abs(entry.DurationMs - track.Seconds * 1000) <= 3000)).ToArray();
        return exact.Length == 1 ? new(entry, MatchKind.Found, exact[0], exact) : new(entry, MatchKind.Review, null, plausible);
    }
}
