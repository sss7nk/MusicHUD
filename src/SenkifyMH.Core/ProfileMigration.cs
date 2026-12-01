namespace SenkifyMH.Core;

public static class ProfileMigration
{
    public static void RunDefault()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        Run(Path.Combine(local, "MusicHUD"), AppPaths.DefaultData,
            Path.Combine(music, "MusicHUD"), AppPaths.DefaultMusic, Path.Combine(local, "SenkifyMH-backups"));
    }

    public static void Run(string source, string destination, string oldMusic, string newMusic, string backups)
    {
        if (Directory.Exists(destination) || !Directory.Exists(source)) return;

        var backup = Path.Combine(backups, $"MusicHUD-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        CopyTree(source, backup);
        var stage = destination + $".migration-{Guid.NewGuid():N}";
        try
        {
            CopyTree(backup, stage);
            var store = new Store(stage);
            var state = store.Load();
            var copied = false;
            if (Directory.Exists(oldMusic) && !Directory.Exists(newMusic))
            {
                var musicStage = newMusic + $".migration-{Guid.NewGuid():N}";
                try
                {
                    CopyTree(oldMusic, musicStage);
                    Directory.Move(musicStage, newMusic);
                    copied = true;
                }
                finally { if (Directory.Exists(musicStage)) Directory.Delete(musicStage, true); }
            }

            string Map(string path)
            {
                if (!Path.IsPathFullyQualified(path)) return path;
                var relative = Path.GetRelativePath(oldMusic, path);
                if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    || Path.IsPathFullyQualified(relative)) return path;
                var next = Path.GetFullPath(relative, newMusic);
                return Directory.Exists(newMusic) && (relative == "." || File.Exists(next) && (copied || Equivalent(path, next)) ||
                    Directory.Exists(path) && Directory.Exists(next)) ? next : path;
            }

            var settings = state.Settings;
            settings.MusicFolder = Directory.Exists(oldMusic) ? (copied ? Map(settings.MusicFolder) : settings.MusicFolder) :
                string.Equals(settings.MusicFolder, oldMusic, StringComparison.OrdinalIgnoreCase) ? newMusic : settings.MusicFolder;
            if (settings.Theme == "Graphite" && settings.Accent == "#83E3F2" && settings.Adaptive)
            {
                settings.Theme = "Monochrome";
                settings.Accent = "#F2F2F2";
                settings.Adaptive = false;
            }
            state.Tracks = state.Tracks.Select(track => track with { Path = Map(track.Path) }).ToList();
            state.Folders = state.Folders.Select(Map).ToList();
            state.Favorites = new HashSet<string>(state.Favorites.Select(Map), StringComparer.OrdinalIgnoreCase);
            foreach (var list in state.Lists.Values)
                for (var i = 0; i < list.Count; i++) list[i] = Map(list[i]);
            state.History = state.History.Select(Map).ToList();
            state.Excluded = state.Excluded.Select(Map).ToList();
            if (state.LastTrack is { } last) state.LastTrack = Map(last);
            store.Save(state);
            Directory.Move(stage, destination);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static bool Equivalent(string source, string destination)
    {
        if (!File.Exists(source)) return false;
        using var a = File.OpenRead(source);
        using var b = File.OpenRead(destination);
        return a.Length == b.Length &&
            System.Security.Cryptography.SHA256.HashData(a).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(b));
    }

    private static void CopyTree(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Migration cannot copy a linked profile directory.");
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Migration cannot copy a linked profile file.");
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
        foreach (var folder in Directory.EnumerateDirectories(source))
            CopyTree(folder, Path.Combine(destination, Path.GetFileName(folder)));
    }
}
