using System.Text.Json;
using System.Text.RegularExpressions;

namespace SenkifyMH.Core;

public sealed record ReleaseInfo(Uri Page, string Version, string Notes, long? DownloadBytes);

public static partial class Updates
{
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}$")]
    private static partial Regex RepositoryPattern();

    [GeneratedRegex(@"^v?(?<n>\d{1,8}\.\d{1,8}\.\d{1,8})(?:-(?<pre>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$")]
    private static partial Regex VersionPattern();

    public static bool IsRepository(string value) => RepositoryPattern().IsMatch(value);

    private static (Version Number, string Pre)? Parse(string text)
    {
        var match = VersionPattern().Match(text);
        return match.Success ? (Version.Parse(match.Groups["n"].Value), match.Groups["pre"].Value) : null;
    }

    private static int Compare((Version Number, string Pre) left, (Version Number, string Pre) right)
    {
        var order = left.Number.CompareTo(right.Number);
        if (order != 0) return order;
        if (left.Pre.Length == 0 || right.Pre.Length == 0) return right.Pre.Length.CompareTo(left.Pre.Length);
        var a = left.Pre.Split('.');
        var b = right.Pre.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var an = a[i].All(char.IsAsciiDigit);
            var bn = b[i].All(char.IsAsciiDigit);
            if (an != bn) return an ? -1 : 1;
            if (an && a[i].Length != b[i].Length) return a[i].Length.CompareTo(b[i].Length);
            order = string.CompareOrdinal(a[i], b[i]);
            if (order != 0) return order;
        }
        return a.Length.CompareTo(b.Length);
    }

    public static Uri? Select(string json, string repository, string current, bool previews) => ReadRelease(json, repository, current, previews)?.Page;

    public static ReleaseInfo? ReadRelease(string json, string repository, string current, bool previews)
    {
        if (!IsRepository(repository) || Parse(current) is not { } latest) return null;
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return null;
        ReleaseInfo? selected = null;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (item.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (!item.TryGetProperty("tag_name", out var tagValue) || tagValue.ValueKind != JsonValueKind.String || tagValue.GetString() is not { } tag || Parse(tag) is not { } next) continue;
            var pre = item.TryGetProperty("prerelease", out var flag) && flag.ValueKind == JsonValueKind.True;
            if (!previews && (pre || next.Pre.Length > 0)) continue;
            if (Compare(next, latest) <= 0) continue;
            latest = next;
            var notes = item.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "";
            if (notes.Length > 1200) notes = notes[..1200] + "…";
            long? downloadBytes = null;
            if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    if (asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("name", out var name) &&
                        name.ValueKind == JsonValueKind.String && name.GetString() is { } assetName && (assetName == $"SenkifyMH-{tag}-win-x64-portable.zip" ||
                        assetName == $"MusicHUD-{tag}-win-x64-portable.zip") &&
                        asset.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var bytes) && bytes > 0) downloadBytes = bytes;
                }
            }
            selected = new(new Uri($"https://github.com/{repository}/releases/tag/{tag}"), tag, notes, downloadBytes);
        }
        return selected;
    }
}
