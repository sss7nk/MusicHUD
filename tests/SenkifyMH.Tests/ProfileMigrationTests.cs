using SenkifyMH.Core;
using Xunit;

public sealed class ProfileMigrationTests
{
    [Fact]
    public void CopiesBackupAndPreservesLibraryAndExternalTracks()
    {
        var root = Directory.CreateTempSubdirectory("SenkifyMH-migration-");
        try
        {
            var oldProfile = Path.Combine(root.FullName, "old");
            var newProfile = Path.Combine(root.FullName, "new");
            var oldMusic = Directory.CreateDirectory(Path.Combine(root.FullName, "oldMusic")).FullName;
            var newMusic = Path.Combine(root.FullName, "newMusic");
            var oldTrack = Path.Combine(oldMusic, "song.mp3");
            var outside = Path.Combine(root.FullName, "external.flac");
            File.WriteAllText(oldTrack, "fixture");
            var previous = new Store(oldProfile);
            previous.Save(new LibraryState
            {
                Settings = new Preferences { MusicFolder = oldMusic, Theme = "Midnight", Volume = .29 },
                Tracks = [new Track(oldTrack, "Song", "Artist", "", 123), new Track(outside, "External", "", "", 234)],
                Favorites = [oldTrack],
                Lists = new() { ["Playlist"] = [oldTrack, outside] },
                History = [oldTrack],
                LastTrack = oldTrack,
                Position = 44
            });
            var backups = Path.Combine(root.FullName, "backups");
            ProfileMigration.Run(oldProfile, newProfile, oldMusic, newMusic, backups);
            ProfileMigration.Run(oldProfile, newProfile, oldMusic, newMusic, backups);
            var file = Path.Combine(newMusic, "song.mp3");
            var current = new Store(newProfile).Load();
            Assert.Equal(newMusic, current.Settings.MusicFolder);
            Assert.Equal(.29, current.Settings.Volume);
            Assert.Equal("Midnight", current.Settings.Theme);
            Assert.Equal([file, outside], current.Lists["Playlist"]);
            Assert.Equal([file], current.Favorites);
            Assert.Equal([file], current.History);
            Assert.Equal(file, current.LastTrack);
            Assert.Equal(44, current.Position);
            Assert.Equal("fixture", File.ReadAllText(file));
            Assert.Equal(oldTrack, new Store(Assert.Single(Directory.GetDirectories(backups))).Load().LastTrack);
            Assert.True(File.Exists(oldTrack));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ExistingDestinationIsKept()
    {
        var root = Directory.CreateTempSubdirectory("SenkifyMH-existing-");
        try
        {
            var previous = new Store(Path.Combine(root.FullName, "old"));
            previous.Save(new LibraryState { Position = 12 });
            var destination = new Store(Path.Combine(root.FullName, "new"));
            destination.Save(new LibraryState { Position = 31 });
            ProfileMigration.Run(Path.Combine(root.FullName, "old"), Path.Combine(root.FullName, "new"),
                Path.Combine(root.FullName, "old-audio"), Path.Combine(root.FullName, "new-audio"), Path.Combine(root.FullName, "backups"));
            Assert.Equal(31, destination.Load().Position);
            Assert.False(Directory.Exists(Path.Combine(root.FullName, "backups")));
        }
        finally { root.Delete(true); }
    }
}
