using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using SenkifyMH.Core;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class Controller
{
    public void AddFolder(string path)
    {
        if (!MediaIndex.IsLocalPath(path) || !Directory.Exists(path) || State.Folders.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
        State.Folders.Add(path);
        MarkDirty();
        ConfigureWatchers();
        _ = ScanAll();
    }

    public void RemoveFolder(string folder)
    {
        State.Folders.Remove(folder);
        ConfigureWatchers();
        MarkDirty();
        Refresh();
    }

    public void ConfigureWatchers()
    {
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
        if (!Settings.WatchFolders) return;
        foreach (var path in ScanFolders().Where(Directory.Exists))
        {
            try
            {
                var watcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
                FileSystemEventHandler changed = (_, _) => ScheduleScan();
                watcher.Created += changed; watcher.Deleted += changed; watcher.Changed += changed; watcher.Renamed += (_, _) => ScheduleScan();
                watcher.Error += (_, _) => ScheduleScan();
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        }
    }

    private void ScheduleScan() => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        if (exiting) return;
        watcherDebounce.Stop(); watcherDebounce.Start();
    });

    private string[] ScanFolders() => State.Folders.Append(Settings.MusicFolder).Where(MediaIndex.IsLocalPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public async Task ScanAll()
    {
        if (scanning) { pendingScan = true; return; }
        scanning = true;
        try
        {
            do
            {
                pendingScan = false;
                var folders = ScanFolders();
                var known = new Dictionary<string, Track>(index, StringComparer.OrdinalIgnoreCase);
                var result = await Task.Run(() =>
                {
                    var found = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
                    foreach (var folder in folders)
                    {
                        try
                        {
                            foreach (var path in MediaIndex.Enumerate(folder))
                                if (MediaIndex.Read(path, known.GetValueOrDefault(path)) is { } track) found.TryAdd(track.Path, track);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
                    }
                    return found.Values.ToArray();
                });
                if (exiting) return;
                Merge(result);
            } while (pendingScan);
        }
        finally { scanning = false; }
    }

    private int Merge(IEnumerable<Track> incoming)
    {
        var excluded = State.Excluded.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = 0;
        foreach (var track in incoming)
        {
            if (excluded.Contains(track.Path)) continue;
            if (index.TryGetValue(track.Path, out var old) && (track == old || old.Edited && !track.Edited)) continue;
            index[track.Path] = track;
            changed++;
        }
        if (changed > 0)
        {
            State.Tracks = index.Values.ToList();
            MarkDirty(); Refresh();
        }
        return changed;
    }

    public async Task ImportFiles(IEnumerable<string> paths, bool copy)
    {
        var requested = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (requested.Length == 0) return;
        Report(Caption("Reading audio files…", "Читаю аудиофайлы…"));
        var destination = Settings.MusicFolder;
        if (copy && !MediaIndex.IsLocalPath(destination)) { Report(Caption("Choose a local music folder.", "Выберите локальную папку для музыки.")); return; }
        var known = new Dictionary<string, Track>(index, StringComparer.OrdinalIgnoreCase);
        try
        {
            var results = await Task.Run(() =>
            {
                var tracks = new List<Track>();
                if (copy) Directory.CreateDirectory(destination);
                foreach (var path in requested)
                {
                    if (MediaIndex.Read(path, known.GetValueOrDefault(path)) is not { } track) continue;
                    if (copy && !Path.GetFullPath(track.Path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        using var input = File.OpenRead(track.Path);
                        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
                        var stem = Path.GetFileNameWithoutExtension(track.Path);
                        var copied = Path.Combine(destination, stem[..Math.Min(stem.Length, 90)] + "-" + hash[..16] + Path.GetExtension(track.Path));
                        if (!File.Exists(copied))
                        {
                            var temporary = Path.Combine(destination, Guid.NewGuid().ToString("N") + ".part");
                            try
                            {
                                File.Copy(track.Path, temporary);
                                try { File.Move(temporary, copied); }
                                catch (IOException) when (File.Exists(copied)) { }
                            }
                            finally { File.Delete(temporary); }
                        }
                        if (MediaIndex.Read(copied, known.GetValueOrDefault(copied)) is not { } copiedTrack) continue;
                        track = copiedTrack;
                    }
                    tracks.Add(track);
                }
                return tracks;
            });
            if (exiting) return;
            foreach (var track in results) State.Excluded.RemoveAll(path => path.Equals(track.Path, StringComparison.OrdinalIgnoreCase));
            var changed = Merge(results);
            Report(Caption($"{changed} added or updated · {results.Count} readable", $"{changed} добавлено или обновлено · прочитано {results.Count}"));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        { Report(Caption("Could not complete the import. Check file permissions and free space.", "Не удалось завершить импорт. Проверьте права доступа и свободное место.")); }
    }

    public IEnumerable<Track> Playlist(string name) => State.Lists.TryGetValue(name, out var items) ? items.Select(Find).OfType<Track>() : [];
    public void AddToPlaylist(string name, IEnumerable<Track> tracks)
    {
        if (!State.Lists.TryGetValue(name, out var existing)) State.Lists[name] = existing = [];
        var paths = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var track in tracks)
            if (paths.Add(track.Path)) existing.Add(track.Path);
        MarkDirty();
        Refresh();
    }

    public void RenamePlaylist(string original, string name)
    {
        if (State.Lists.ContainsKey(name) || !State.Lists.Remove(original, out var tracks)) return;
        State.Lists[name] = tracks;
        if (State.Pinned.Remove(original)) State.Pinned.Add(name);
        MarkDirty(); Refresh();
    }

    public void EditTrack(Track track, string title, string artist, string album)
    {
        var replacement = track with { Title = title, Artist = artist, Album = album, Edited = true };
        index[track.Path] = replacement;
        State.Tracks = index.Values.ToList();
        if (Current?.Path == track.Path) Current = replacement;
        MarkDirty(); Refresh();
    }

    public void RemoveTracks(IEnumerable<Track> tracks)
    {
        var paths = tracks.Select(track => track.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        State.Excluded.AddRange(paths.Except(State.Excluded, StringComparer.OrdinalIgnoreCase));
        State.Tracks.RemoveAll(track => paths.Contains(track.Path));
        State.Favorites.ExceptWith(paths);
        State.History.RemoveAll(paths.Contains);
        foreach (var list in State.Lists.Values) list.RemoveAll(paths.Contains);
        Index(); MarkDirty(); Refresh();
    }

    public async Task<List<ImportMatch>> PreviewSpotify(string file)
    {
        var snapshot = State.Tracks.ToArray();
        return await Task.Run(() => ImportList.MatchAll(ImportList.Read(file), snapshot));
    }

    public void CommitSpotify(string name, IEnumerable<ImportMatch> matches)
    {
        var rows = matches.ToArray();
        AddToPlaylist(name, rows.Where(row => row.Kind == MatchKind.Found).Select(row => row.Track).OfType<Track>());
        var missing = rows.Where(row => row.Kind != MatchKind.Found).Select(row => row.Entry);
        var resolved = rows.Where(row => row.Kind == MatchKind.Found).Select(row => row.Entry).ToHashSet();
        State.Missing = State.Missing.Where(entry => !resolved.Contains(entry)).Concat(missing).Distinct().ToList();
        MarkDirty(); Refresh();
    }

    public async Task ImportM3u(string path)
    {
        if (new FileInfo(path).Length > ImportList.MaxImportBytes) throw new InvalidDataException();
        var directory = Path.GetDirectoryName(path)!;
        var candidates = File.ReadLines(path).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#') && !line.Contains("://"))
            .Select(line => Path.GetFullPath(line, directory)).Where(MediaIndex.IsMedia).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        await ImportFiles(candidates, false);
        AddToPlaylist(Path.GetFileNameWithoutExtension(path), candidates.Select(Find).OfType<Track>());
    }

    public void ExportM3u(string name, string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        File.WriteAllLines(path, new[] { "#EXTM3U" }.Concat(Playlist(name).Select(track => Path.GetRelativePath(directory, track.Path))));
    }

    public void ExportData(string path) => File.WriteAllText(path, JsonSerializer.Serialize(State, new JsonSerializerOptions { WriteIndented = true }));
    public void ImportData(string path)
    {
        if (new FileInfo(path).Length > 128 * 1024 * 1024) throw new InvalidDataException();
        var imported = Store.Deserialize(File.ReadAllText(path));
        imported.Tracks = imported.Tracks.Where(track => MediaIndex.IsMedia(track.Path) && File.Exists(track.Path)).ToList();
        store.Save(imported);
        State = imported;
        Current = null; Art = null; audio.Dispose(); audio.Volume = Settings.Volume;
        queue.Repeat = Settings.Repeat; queue.Shuffle = Settings.Shuffle;
        Index(); SettingsChanged(true); ConfigureWatchers();
        if (Settings.RestorePlayback && Find(State.LastTrack) is { } last) StartTrack(last, State.Tracks, false, State.Position);
    }

    private static readonly HttpClient Releases = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };

    public async Task CheckUpdates(bool silent = false)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repositories/1479739675/releases?per_page=50");
            request.Headers.UserAgent.ParseAdd($"SenkifyMH/{LocalVersion}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Releases.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            var release = Updates.ReadRelease(json, Repository, LocalVersion, Settings.Previews);
            if (release is null)
            {
                if (!silent) Report(Caption("You have the latest version for this channel.", "Установлена последняя версия для этого канала."));
                return;
            }
            var prompt = Caption($"SenkifyMH {release.Version} is available.", $"Доступна SenkifyMH {release.Version}.");
            if (release.DownloadBytes is { } bytes) prompt += "\n" + Caption($"Portable ZIP: {bytes / 1048576d:0.0} MiB", $"Portable ZIP: {bytes / 1048576d:0.0} МиБ");
            if (release.Notes.Length > 0) prompt += "\n\n" + release.Notes;
            prompt += "\n\n" + Caption("Open the official release page?", "Открыть официальную страницу релиза?");
            if (MessageBox.Show(prompt, "SenkifyMH", MessageBoxButton.YesNo) == MessageBoxResult.Yes) Browse(release.Page.AbsoluteUri);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        { if (!silent) Report(Caption("Could not reach published GitHub releases.", "Не удалось получить список опубликованных релизов GitHub.")); }
    }

    public static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
