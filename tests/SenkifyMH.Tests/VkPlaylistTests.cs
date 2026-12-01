using SenkifyMH.Core;
using Xunit;

public sealed class VkPlaylistTests
{
    [Theory]
    [InlineData("https://vk.com/music/playlist/42_81", "https://vk.ru/music/playlist/42_81", "https://vk.ru/widget_playlist.php?oid=42&pid=81&hash=")]
    [InlineData("https://vk.ru/music/playlist/-42_81_Key-198", "https://vk.ru/music/playlist/-42_81_Key-198", "https://vk.ru/widget_playlist.php?oid=-42&pid=81&hash=Key-198")]
    public void BuildOnlyOfficialPlaylistUrls(string input, string full, string widget)
    {
        Assert.True(VkPlaylist.TryParse(input, out var playlist));
        Assert.Equal(full, playlist!.FullUrl.AbsoluteUri);
        Assert.Equal(widget, playlist.WidgetUrl.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://vk.ru/music/playlist/42_81")]
    [InlineData("https://vk.ru.evil.example/music/playlist/42_81")]
    [InlineData("https://fake@vk.ru/music/playlist/42_81")]
    [InlineData("https://vk.ru:1234/music/playlist/42_81")]
    [InlineData("https://vk.ru/music/playlist/42_81/%2f")]
    [InlineData("https://vk.ru/music/playlist/0_81")]
    [InlineData("https://vk.ru/music/playlist/42_0")]
    public void RejectUnsupportedPlaylistInput(string input)
        => Assert.False(VkPlaylist.TryParse(input, out _));

    [Theory]
    [InlineData("https://id.vk.com/auth", true)]
    [InlineData("https://vk.ru/music", true)]
    [InlineData("https://vk.com.evil.example/", false)]
    [InlineData("file:///C:/test", false)]
    [InlineData("https://vk.ru:444/", false)]
    public void KeepWebViewOnOfficialHttps(string input, bool expected)
        => Assert.Equal(expected, VkPlaylist.IsOfficialNavigation(input));
}
