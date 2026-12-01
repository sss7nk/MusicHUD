using System.Text.Json;

namespace SenkifyMH.Core;

public sealed record VkPlayback(string Title, string Artist, bool Playing, double Position, double Duration, bool CanSeek, Uri? Cover)
{
    public static VkPlayback? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var state = document.RootElement;
            if (state.ValueKind != JsonValueKind.Object || Text("title") is not { Length: > 0 } title) return null;
            var duration = Seconds("duration");
            var position = Seconds("position");
            if (duration > 0) position = Math.Min(duration, position);
            return new VkPlayback(title, Text("artist"), state.TryGetProperty("playing", out var playing) && playing.ValueKind == JsonValueKind.True,
                position, duration, state.TryGetProperty("canSeek", out var seek) && seek.ValueKind == JsonValueKind.True, CoverUri(Text("cover")));

            string Text(string name)
            {
                if (!state.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String) return "";
                var value = (item.GetString() ?? "").Trim();
                return value[..Math.Min(420, value.Length)];
            }
            double Seconds(string name) => state.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
                item.TryGetDouble(out var value) && double.IsFinite(value) ? Math.Clamp(value, 0, 360000) : 0;
        }
        catch (JsonException) { return null; }
    }

    private static Uri? CoverUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 &&
        uri.IsDefaultPort && (uri.Host.EndsWith(".vkuserphoto.ru", StringComparison.Ordinal) ||
        uri.Host.EndsWith(".userapi.com", StringComparison.Ordinal) || uri.Host.EndsWith(".vkcdn.ru", StringComparison.Ordinal)) ? uri : null;
}
