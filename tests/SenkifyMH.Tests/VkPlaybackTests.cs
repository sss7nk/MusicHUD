using SenkifyMH.Core;
using Xunit;

public sealed class VkPlaybackTests
{
    [Fact]
    public void MultipleVkBookmarksAndLastSelectionRoundTrip()
    {
        var old = Store.Deserialize("""{"Settings":{"VkPlaylistUrl":"https://vk.ru/music/playlist/1_2"}}""");
        Assert.Empty(old.Settings.VkPlaylists);
        var a = new VkBookmark(old.Settings.VkPlaylistUrl, "First");
        var b = new VkBookmark("https://vk.ru/music/playlist/3_4", "Second");
        old.Settings.VkPlaylists.AddRange([a, b]);
        old.Settings.VkPlaylistUrl = b.Url;
        var copy = Store.Deserialize(System.Text.Json.JsonSerializer.Serialize(old));
        Assert.Equal(new[] { a, b }, copy.Settings.VkPlaylists);
        Assert.Equal(b.Url, copy.Settings.VkPlaylistUrl);
        Assert.Equal("Second", b.ToString());
    }

    [Fact]
    public void ReadsGuestPlaybackAndBoundsTimeline()
    {
        var state = VkPlayback.Parse("""{"title":"  Track  ","artist":"Artist","playing":true,"position":8.5,"duration":188}""");
        Assert.NotNull(state);
        Assert.Equal("Track", state.Title);
        Assert.Equal("Artist", state.Artist);
        Assert.True(state.Playing);
        Assert.Equal(8.5, state.Position);
        Assert.Equal(188, state.Duration);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"title\":\" \"}")]
    [InlineData("{bad")]
    public void InvalidOrInactiveSnapshotDoesNotReplaceLocalPlayback(string json) => Assert.Null(VkPlayback.Parse(json));

    [Fact]
    public void UnknownDurationPreservesElapsedTimeAndDisablesSeeking()
    {
        var state = VkPlayback.Parse("""{"title":"Track","position":600,"duration":-5}""");
        Assert.NotNull(state);
        Assert.Equal(600, state.Position);
        Assert.Equal(0, state.Duration);
        Assert.False(state.Playing);
    }
}
