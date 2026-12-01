using Xunit;
using SenkifyMH.Core;
public sealed class CoreTests
{
    [Fact]
    public void QueueConsumesNextAndSupportsPreviousAndRepeat()
    {
        var queue = new PlaybackQueue();
        queue.Start(["a", "b"], "a");
        queue.Enqueue("c");
        Assert.Equal("c", queue.Move(1, false));
        Assert.Equal("a", queue.Move(-1, false));
        Assert.Equal("b", queue.Move(1, false));
        Assert.Null(queue.Move(1, false));
        queue.Repeat = RepeatMode.All;
        Assert.Equal("a", queue.Move(1, false));
        queue.Repeat = RepeatMode.One;
        Assert.Equal("a", queue.Move(1, true));
    }

    [Fact]
    public void ShuffleVisitsEveryItemOnce()
    {
        var queue = new PlaybackQueue { Shuffle = true };
        queue.Start(["a", "b", "c"], "a");
        var first = queue.Move(1, false);
        var second = queue.Move(1, false);
        Assert.Equal(new[] { "b", "c" }, new[] { first, second }.Order());
        Assert.Null(queue.Move(1, false));
    }

    [Fact]
    public void CsvPreservesQuotedCommasAndDeduplicates()
    {
        var rows = ImportList.ReadCsv(new StringReader("Track URI,Track Name,Artist Name(s),Album Name,Duration (ms)\r\nspotify:track:1,\"One, Two\",Artist,Album,144000\r\nspotify:track:1,duplicate,Artist,Album,144000"));
        var entry = Assert.Single(rows);
        Assert.Equal("One, Two", entry.Title);
        Assert.Equal(144000, entry.DurationMs);
    }

    [Fact]
    public void SpotifyJsonLibraryAndVersionMatching()
    {
        var row = Assert.Single(ImportList.ReadJson("""{"tracks":[{"artist":"Lumen","album":"Night","track":"Edge","uri":"spotify:track:1"}]}"""));
        Assert.Null(ImportList.Match(row, [new Track("a", "Edge - Live", "Lumen", "Night", 111)]).Track);
        Assert.Equal("a", ImportList.Match(row, [new Track("a", "Edge", "Lumen", "Night", 111)]).Track!.Path);
        Assert.Equal(MatchKind.Review, ImportList.Match(row with { Album = "" }, [
            new Track("a", "Edge", "Lumen", "Night", 111), new Track("b", "Edge", "Lumen", "Day", 115)]).Kind);
    }

    [Fact]
    public void StoreCreatesAndReopensVersionedDatabase()
    {
        var folder = Directory.CreateTempSubdirectory("SenkifyMH-test-");
        try
        {
            var store = new Store(folder.FullName);
            var state = store.Load();
            state.Settings.Volume = 0.25;
            state.Tracks.Add(new Track("a", "Edge", "Lumen", "Night", 111));
            store.Save(state);
            var restored = new Store(folder.FullName).Load();
            Assert.Equal(0.25, restored.Settings.Volume);
            Assert.Equal("Edge", Assert.Single(restored.Tracks).Title);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("https://example.invalid/file.mp3")]
    [InlineData("file:///C:/Windows/test.mp3")]
    [InlineData("missing.wav")]
    [InlineData(@"\\example.invalid\share\external.mp3")]
    [InlineData(@"C:\external.wav:track.mp3")]
    public void UnsupportedOrMissingMediaIsNotIndexed(string path) => Assert.Null(MediaIndex.Read(path));

    [Fact]
    public void DefaultPathsArePhysicallySeparated()
    {
        Assert.False(Path.GetFullPath(AppPaths.DefaultData).StartsWith(Path.GetFullPath(AppPaths.DefaultMusic) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UpdatesUseExpectedRepositoryAndReleaseChannel()
    {
        const string release = """[{"tag_name":"v1.1.0-preview.1","prerelease":true},{"tag_name":"v1.0.0","prerelease":false},{"tag_name":"v9.0.0","draft":true}]""";
        Assert.Equal("https://github.com/example/SenkifyMH/releases/tag/v1.0.0", Updates.Select(release, "example/SenkifyMH", "0.1.0", false)?.AbsoluteUri);
        Assert.EndsWith("v1.1.0-preview.1", Updates.Select(release, "example/SenkifyMH", "0.1.0", true)?.AbsoluteUri);
        Assert.Null(Updates.Select(release, "example/SenkifyMH", "1.1.0", true));
    }

    [Fact]
    public void ReadsOriginalPcmAndKeepsChangedMetadataOnRefresh()
    {
        var folder = Directory.CreateTempSubdirectory("SenkifyMH-metadata-");
        try
        {
            var path = Path.Combine(folder.FullName, "Тест.wav");
            using (var stream = new BinaryWriter(File.Create(path)))
            {
                stream.Write("RIFF"u8.ToArray()); stream.Write(16036); stream.Write("WAVEfmt "u8.ToArray()); stream.Write(16);
                stream.Write((short)1); stream.Write((short)1); stream.Write(8000); stream.Write(16000);
                stream.Write((short)2); stream.Write((short)16); stream.Write("data"u8.ToArray()); stream.Write(16000);
                stream.Write(new byte[16000]);
            }
            var raw = Assert.IsType<Track>(MediaIndex.Read(path));
            Assert.Equal("Тест", raw.Title);
            Assert.Equal(1d, raw.Seconds, 2);
            var custom = raw with { Title = "Оригинал", Edited = true, ModifiedTicks = 1 };
            Assert.Equal("Оригинал", MediaIndex.Read(path, custom)?.Title);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void RejectsUnknownFutureDatabaseSchema()
    {
        var folder = Directory.CreateTempSubdirectory("SenkifyMH-migration-");
        try
        {
            _ = new Store(folder.FullName);
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(folder.FullName, "library.sqlite")};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA user_version=9";
                command.ExecuteNonQuery();
            }
            Assert.Throws<InvalidDataException>(() => new Store(folder.FullName));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void UpdateSummaryUsesPortableAssetSizeAndOwnTrustedPage()
    {
        const string data = """[{"tag_name":"v0.2.0","html_url":"https://example.invalid","body":"New codec checks","assets":[{"name":"other.zip","size":91},{"name":"SenkifyMH-v0.2.0-win-x64-portable.zip","size":42}]}]""";
        var release = Assert.IsType<ReleaseInfo>(Updates.ReadRelease(data, "example/SenkifyMH", "0.1.0", false));
        Assert.Equal("New codec checks", release.Notes);
        Assert.Equal(42L, release.DownloadBytes);
        Assert.Equal("github.com", release.Page.Host);
    }
}
