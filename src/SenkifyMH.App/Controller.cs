using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SenkifyMH.Core;
using Forms = System.Windows.Forms;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class Controller : IDisposable
{
    private readonly Store store;
    private readonly Audio audio;
    private readonly bool portable;
    private readonly bool smoke;
    private readonly DispatcherTimer pulse = new() { Interval = TimeSpan.FromMilliseconds(330) };
    private readonly DispatcherTimer watcherDebounce = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer saveDebounce = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly PlaybackQueue queue = new();
    private readonly Forms.NotifyIcon tray = new();
    private Dictionary<string, Track> index = new(StringComparer.OrdinalIgnoreCase);
    private MainWindow main = null!;
    private Overlay overlay = null!;
    private DateTime lastCheckpoint = DateTime.UtcNow;
    private bool pendingScan;
    private bool scanning;
    private bool dirty;
    private bool exiting;
    public LibraryState State { get; private set; }
    public Preferences Settings => State.Settings;
    public string DataFolder { get; }
    public Track? Current { get; private set; }
    public BitmapSource? Art { get; private set; }
    public double Position => audio.Position;
    public double Duration => audio.Duration;
    public bool Playing => audio.Playing;
    public bool OverlayShown { get; private set; } = true;
    public string Status { get; private set; } = "";
    public string LocalVersion { get; } = typeof(Controller).Assembly.GetName().Version!.ToString(3);
    public IEnumerable<Track> Upcoming => queue.Upcoming.Select(Find).OfType<Track>();
    public const string Repository = "sss7nk/SenkifyMH";

    public Controller(string folder, bool portable, bool smoke)
    {
        this.portable = portable;
        this.smoke = smoke;
        DataFolder = folder;
        store = new Store(folder);
        State = store.Load();
        if (smoke) Settings.MusicFolder = Path.Combine(Path.GetDirectoryName(folder)!, "Audio");
        Index();
        ApplyLanguage();
        SetTheme(Settings, null);
        audio = new Audio(Application.Current.Dispatcher) { Volume = Settings.Volume };
        queue.Repeat = Settings.Repeat;
        queue.Shuffle = Settings.Shuffle;
        audio.Finished += failure =>
        {
            if (failure is null) Move(1, true);
            else { Status = Caption("Playback interrupted. Check the output device.", "Воспроизведение прервано. Проверьте устройство вывода."); Refresh(false); }
        };
        watcherDebounce.Tick += async (_, _) => { watcherDebounce.Stop(); await ScanAll(); };
        saveDebounce.Tick += (_, _) => { saveDebounce.Stop(); Save(); };
        pulse.Tick += (_, _) =>
        {
            _ = main.PollVk();
            if (Playing || main.DraggingProgress || overlay.DraggingProgress) RefreshPosition();
            overlay.CheckFullscreen();
            if (Playing && DateTime.UtcNow - lastCheckpoint > TimeSpan.FromSeconds(15)) Save();
        };
    }

    private void ApplyLanguage() => Russian = Settings.Language == "ru" ||
        (Settings.Language.Length == 0 && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru");

    public void Start(bool background)
    {
        main = new MainWindow(this);
        overlay = new Overlay(this);
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.Text = "SenkifyMH";
        tray.DoubleClick += (_, _) => OpenMain();
        UpdateTray();
        tray.Visible = !smoke;
        if (!smoke) RegisterHotkeys();
        overlay.Show();
        if (!background || State.Tracks.Count == 0) OpenMain();
        if (Settings.RestorePlayback && Find(State.LastTrack) is { } last)
            StartTrack(last, State.Tracks, false, State.Position);
        else Refresh();
        ConfigureWatchers();
        pulse.Start();
        if (!smoke)
        {
            _ = ScanAll();
            if (Settings.CheckUpdates) _ = CheckUpdates(true);
        }
    }

    private void UpdateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Caption("Open player", "Открыть плеер"), null, (_, _) => OpenMain());
        menu.Items.Add(Caption("Show / hide overlay", "Показать / скрыть оверлей"), null, (_, _) => ToggleOverlay());
        menu.Items.Add(Caption("Play / pause", "Воспроизвести / пауза"), null, (_, _) => ToggleTransport());
        var click = menu.Items.Add(Caption("Pass clicks through", "Пропускать клики"), null, (_, _) =>
        {
            Settings.ClickThrough = !Settings.ClickThrough; SettingsChanged(true);
        });
        if (click is Forms.ToolStripMenuItem item) item.Checked = Settings.ClickThrough;
        menu.Items.Add(Caption("Exit", "Выход"), null, (_, _) => Application.Current.Shutdown());
        var previous = tray.ContextMenuStrip;
        tray.ContextMenuStrip = menu;
        previous?.Dispose();
    }

    public void OpenMain()
    {
        if (!main.IsVisible) main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
        Refresh();
    }

    public void ToggleOverlay()
    {
        OverlayShown = !OverlayShown;
        if (OverlayShown) overlay.Show(); else overlay.Hide();
    }

    public void SettingsChanged(bool redesign = false)
    {
        MarkDirty();
        if (!redesign) return;
        ApplyLanguage();
        SetTheme(Settings, CoverAccent(Art));
        main.Rebuild();
        overlay.Rebuild();
        UpdateTray();
        Refresh();
    }

    private void Index() => index = State.Tracks.GroupBy(track => track.Path, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

    public Track? Find(string? path) => path is not null ? index.GetValueOrDefault(path) : null;

    public void StartTrack(Track track, IEnumerable<Track> from, bool play = true, double position = 0)
    {
        var paths = from.Select(item => item.Path).ToArray();
        queue.Start(paths, track.Path);
        if (!Load(track, position, play))
        {
            Current = null; Art = null;
            if (play) Move(1, false); else Refresh(false);
        }
    }

    private bool Load(Track track, double position, bool play)
    {
        try
        {
            audio.Open(track.Path, position, Settings.Device, play);
            Status = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or FormatException or IndexOutOfRangeException or NotSupportedException or System.Runtime.InteropServices.COMException or NAudio.MmException)
        {
            Status = Caption("This file is unavailable or cannot be decoded.", "Файл недоступен или не удалось его декодировать.");
            return false;
        }
        if (play) LeaveVkForLocal();
        Current = track;
        Art = LoadCover(track);
        if (Settings.Adaptive) SetTheme(Settings, CoverAccent(Art));
        if (play) RecordPlay(track);
        MarkDirty();
        Refresh(false);
        return true;
    }

    private void RecordPlay(Track track)
    {
        State.History.RemoveAll(path => path.Equals(track.Path, StringComparison.OrdinalIgnoreCase));
        State.History.Insert(0, track.Path);
        if (State.History.Count > 500) State.History.RemoveAt(500);
    }

    public void TogglePlay()
    {
        if (Current is null)
        {
            if (queue.Move(1, false) is { } explicitPath && Find(explicitPath) is { } enqueued)
                Load(enqueued, 0, true);
            else if (State.Tracks.FirstOrDefault() is { } first) StartTrack(first, State.Tracks);
            return;
        }

        try
        {
            if (Playing) audio.Pause();
            else
            {
                if (Duration - Position < .2) audio.Seek(0);
                audio.Play();
                LeaveVkForLocal();
                RecordPlay(Current);
            }
            MarkDirty();
            Refresh(false);
        }
        catch (NAudio.MmException) { Report(Caption("Audio device unavailable.", "Устройство вывода недоступно.")); }
    }

    public void Move(int direction, bool automatic = false)
    {
        if (direction < 0 && Position > 3) { Seek(0); return; }
        var attempts = State.Tracks.Count + queue.Upcoming.Count() + 1;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (attempts-- > 0 && queue.Move(direction, automatic) is { } path && seen.Add(path))
        {
            if (Find(path) is { } track && Load(track, 0, true)) return;
        }
        if (automatic) audio.Pause();
        if (Duration == 0) { Current = null; Art = null; }
        Refresh(false);
    }

    public void Seek(double value)
    {
        try { audio.Seek(value); }
        catch (Exception ex) when (ex is IOException or NAudio.MmException or System.Runtime.InteropServices.COMException)
        { Report(Caption("Cannot seek in this file.", "Не удалось изменить позицию в файле.")); }
        MarkDirty();
        RefreshPosition();
    }

    public void SetDevice(int value)
    {
        var previous = Settings.Device;
        var wasPlaying = Playing;
        var position = Position;
        Settings.Device = value;
        if (Current is { } track && !Load(track, position, wasPlaying))
        {
            Settings.Device = previous;
            Load(track, position, wasPlaying);
            Report(Caption("Could not switch devices.", "Не удалось переключить устройство."));
        }
        MarkDirty();
    }

    public void SetVolume(double value)
    {
        var safe = Math.Clamp(value, 0, 1);
        if (Math.Abs(Settings.Volume - safe) < .001) return;
        Settings.Volume = safe;
        audio.Volume = safe;
        MarkDirty();
        main.UpdateVolume();
        overlay.UpdateVolume();
    }

    public void ToggleShuffle()
    {
        Settings.Shuffle = !Settings.Shuffle;
        queue.Shuffle = Settings.Shuffle;
        MarkDirty();
        Refresh(false);
    }

    public void CycleRepeat()
    {
        Settings.Repeat = Settings.Repeat switch { RepeatMode.Off => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.Off };
        queue.Repeat = Settings.Repeat;
        MarkDirty();
        Refresh(false);
    }

    public void Favorite(IEnumerable<Track> tracks)
    {
        var entries = tracks.ToArray();
        var remove = entries.Length > 0 && entries.All(track => State.Favorites.Contains(track.Path));
        foreach (var track in entries)
            if (remove) State.Favorites.Remove(track.Path); else State.Favorites.Add(track.Path);
        MarkDirty();
        Refresh();
    }

    public void Enqueue(IEnumerable<Track> tracks)
    {
        foreach (var track in tracks) queue.Enqueue(track.Path);
        Refresh(false);
    }

    public void Report(string message)
    {
        Status = message;
        main.UpdatePlayback();
        overlay.UpdatePlayback();
    }

    public void Refresh(bool rows = true)
    {
        if (exiting) return;
        if (rows || main.IsShowingHistory) main.RefreshRows();
        overlay.RefreshRows();
        main.UpdatePlayback();
        overlay.UpdatePlayback();
        RefreshPosition();
    }

    private void RefreshPosition()
    {
        if (main.IsVisible) main.UpdatePosition();
        if (OverlayShown) overlay.UpdatePosition();
    }

    public void MarkDirty()
    {
        dirty = true;
        saveDebounce.Stop();
        saveDebounce.Start();
    }

    private void Save()
    {
        if (!dirty && !Playing && !exiting) return;
        if (Current is not null) { State.LastTrack = Current.Path; State.Position = Position; }
        try { store.Save(State); dirty = false; lastCheckpoint = DateTime.UtcNow; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            dirty = true;
            if (!exiting) Report(Caption("Could not save your library. Check available disk space.", "Не удалось сохранить библиотеку. Проверьте свободное место."));
        }
    }

    public void Dispose()
    {
        exiting = true;
        pulse.Stop();
        watcherDebounce.Stop();
        saveDebounce.Stop();
        Save();
        foreach (var watcher in watchers) watcher.Dispose();
        RemoveHotkeys();
        var menu = tray.ContextMenuStrip;
        tray.Visible = false;
        tray.Dispose();
        menu?.Dispose();
        main?.DisposeVk();
        audio.Dispose();
    }
}
