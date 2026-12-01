using System.Text.RegularExpressions;

namespace SenkifyMH.Core;

public sealed record VkBookmark(string Url, string Name)
{
    public override string ToString() => Name;
}

public sealed class VkPlaylist
{
    private static readonly Regex PlaylistPath = new(
        @"\A/music/playlist/(?<owner>-?[1-9][0-9]{0,18})_(?<id>[1-9][0-9]{0,18})(?:_(?<key>[A-Za-z0-9_-]{1,128}))?/?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public Uri FullUrl { get; }
    public Uri WidgetUrl { get; }

    private VkPlaylist(string owner, string id, string key)
    {
        FullUrl = new Uri($"https://vk.ru/music/playlist/{owner}_{id}{(key.Length == 0 ? "" : "_" + key)}");
        WidgetUrl = new Uri($"https://vk.ru/widget_playlist.php?oid={owner}&pid={id}&hash={key}");
    }

    public static bool TryParse(string? input, out VkPlaylist? playlist)
    {
        playlist = null;
        if (!TryHttps(input, out var uri) || uri!.Host is not ("vk.ru" or "vk.com" or "m.vk.ru" or "m.vk.com"))
            return false;
        var match = PlaylistPath.Match(uri.AbsolutePath);
        if (!match.Success) return false;

        playlist = new VkPlaylist(match.Groups["owner"].Value, match.Groups["id"].Value, match.Groups["key"].Value);
        return true;
    }

    public static bool IsOfficialNavigation(string input) =>
        TryHttps(input, out var uri) && uri!.Host is "vk.ru" or "vk.com" or "m.vk.ru" or "m.vk.com"
            or "music.vk.ru" or "music.vk.com" or "id.vk.com" or "id.vk.ru" or "login.vk.ru" or "login.vk.com"
            or "oauth.vk.ru" or "oauth.vk.com";

    private static bool TryHttps(string? input, out Uri? uri) =>
        Uri.TryCreate(input?.Trim(), UriKind.Absolute, out uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0;
}
