using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SenkifyMH.Core;

namespace SenkifyMH.App;

internal sealed partial class Controller
{
    internal async Task Smoke(string folder)
    {
        var checks = new List<string>();
        var report = new Dictionary<string, object>();
        var process = Process.GetCurrentProcess();
        void Check(string name, bool pass)
        {
            if (!pass) throw new InvalidOperationException(name + " failed. " + Status);
            checks.Add(name);
        }
        async Task Sample(string label, int milliseconds)
        {
            process.Refresh();
            var before = process.TotalProcessorTime;
            var timer = Stopwatch.StartNew();
            await Task.Delay(milliseconds);
            process.Refresh();
            report[label] = new
            {
                CpuMs = (process.TotalProcessorTime - before).TotalMilliseconds,
                WallMs = timer.Elapsed.TotalMilliseconds,
                LogicalCores = Environment.ProcessorCount,
                WorkingSetMiB = Math.Round(process.WorkingSet64 / 1048576d, 1),
                PrivateMiB = Math.Round(process.PrivateMemorySize64 / 1048576d, 1)
            };
        }

        await Task.Delay(350);
        if (State.Tracks.Count > 0)
        {
            Check("Restart loaded last track and retained playlist/favorites", Current is { Title: "Low Orbit" } &&
                State.Lists.ContainsKey("Night Signals") && State.Favorites.Count >= 2 && !Playing &&
                Math.Abs(Settings.Volume - .31) < .02 && Settings.Language == "ru" && Position > 3);
            Check("Appearance persisted after restart", Settings.Appearance is { Wallpaper: true, WallpaperFit: "Fit", SidebarCompact: true, Waves: false }
                && Math.Abs(Settings.Appearance.ContentOpacity - .72) < .001 && File.Exists(Path.Combine(DataFolder, "wallpaper.png")));
            main.ResetAppearance();
            Save();
            Check("Reset restored monochrome defaults", Settings.Theme == "Monochrome" && Settings.Appearance is { Waves: true, Wallpaper: false, SidebarCompact: false });
            File.WriteAllText(Path.Combine(folder, "reopen.json"), JsonSerializer.Serialize(checks));
            main.AllowExit(); Application.Current.Shutdown();
            return;
        }

        Check("Empty first launch", State.Tracks.Count == 0 && Current is null && main.IsVisible && overlay.IsVisible);
        Capture(main, Path.Combine(folder, "empty.png"));
        main.CloseForSmoke();
        await Task.Delay(1500);
        await Sample("Idle", 12000);
        OpenMain();
        var codecFolder = Path.Combine(folder, "Codecs");
        if (Directory.Exists(codecFolder))
        {
            foreach (var codec in Directory.GetFiles(codecFolder).Order())
            {
                var format = Path.GetExtension(codec);
                Check($"Read metadata for {format}", MediaIndex.Read(codec) is { Seconds: > 20 });
                audio.Open(codec, 0, Settings.Device, true);
                await Task.Delay(750);
                Check($"Decode and play {format}", audio.Playing && audio.Position > .25 && audio.Duration > 20);
                audio.Dispose();
            }
        }
        var audioPath = Settings.MusicFolder;
        var seed = Path.Combine(folder, "Fixtures");
        var paths = Directory.GetFiles(seed, "*.wav").Order().ToArray();
        await ImportFiles(paths, false);
        Check("Imported three original PCM WAV files", State.Tracks.Count == 3);
        var ordered = State.Tracks.OrderBy(track => track.Title).ToArray();
        Check("Metadata and duration", ordered.Any(track => track.Title == "Low Orbit" && track.Artist == "Signal Room" && track.Seconds > 20));
        AddToPlaylist("Night Signals", ordered);
        State.Pinned.Add("Night Signals");
        Favorite(ordered.Take(2));
        StartTrack(ordered[0], ordered);
        await Task.Delay(820);
        Check("PCM playback advances", Playing && Position > .2 && Duration > 20);
        Move(1);
        Check("Next audio track", Current?.Path == ordered[1].Path && Playing);
        await Task.Delay(250);
        Move(-1);
        Check("Previous audio track", Current?.Path == ordered[0].Path && Playing);
        Seek(9);
        Check("Seek", Position is >= 8.5 and < 11);
        SetVolume(.31);
        Check("Volume setting", Math.Abs(audio.Volume - .31) < .001);
        main.CloseForSmoke();
        Check("Player closes while overlay and playback remain", !main.IsVisible && overlay.IsVisible && Playing);
        overlay.InvokeOpenPlayerForSmoke();
        await Task.Delay(150);
        Check("Overlay button opens the player", main.IsVisible);
        var overlayHwnd = new System.Windows.Interop.WindowInteropHelper(overlay).Handle;
        Check("Overlay is topmost and non-activating", (Native.GetWindowLong(overlayHwnd, -20) & 0x08000008) == 0x08000008);
        Settings.Size = "Minimal";
        ApplyOverlaySettings();
        Check("Minimal overlay geometry", Math.Abs(overlay.Width - 190) < 2 && Math.Abs(overlay.Height - 32) < 2);
        Settings.Size = "Compact";
        Settings.Language = "en";
        SettingsChanged(true);
        main.Go("library");
        await Task.Delay(300);
        Capture(main, Path.Combine(folder, "player-en.png"));
        Capture(overlay, Path.Combine(folder, "overlay.png"));
        overlay.SetExpanded(true);
        await Task.Delay(300);
        Capture(overlay, Path.Combine(folder, "overlay-expanded.png"));
        overlay.SetExpanded(false);
        var newAudio = Path.Combine(audioPath, "watcher.wav");
        File.Copy(paths[0], newAudio);
        var due = DateTime.UtcNow.AddSeconds(12);
        while (Find(newAudio) is null && DateTime.UtcNow < due) await Task.Delay(200);
        Check("Folder watcher indexes added file", Find(newAudio) is not null);
        main.CloseForSmoke();
        await Sample("Playing", 12000);
        OpenMain();
        var wanted = ordered.Single(track => track.Title == "Low Orbit");
        StartTrack(wanted, ordered);
        Seek(7);
        TogglePlay();
        Settings.Language = "ru";
        SettingsChanged(true);
        Check("Russian and English resources switched", Visual.Russian);
        main.Go("settings");
        await Task.Delay(250);
        Capture(main, Path.Combine(folder, "settings-ru.png"));
        foreach (var section in new[] { "home", "library", "favorites", "playlists", "vk", "import", "settings" })
        {
            main.Go(section);
            await Task.Delay(170);
            Check($"Opened {section}", main.IsVisible && main.Content is FrameworkElement);
        }
        main.Go("home");
        await Task.Delay(240);
        Capture(main, Path.Combine(folder, "home-ru.png"));
        main.WindowState = WindowState.Maximized;
        await Task.Delay(220);
        Check("Maximized custom window", main.WindowState == WindowState.Maximized && main.ActualWidth >= main.MinWidth);
        main.WindowState = WindowState.Normal;
        main.Width = main.MinWidth;
        main.Height = main.MinHeight;
        Settings.Appearance.SidebarCompact = true;
        SettingsChanged(true);
        await Task.Delay(250);
        Check("Compact navigation at minimum size", main.ActualWidth >= main.MinWidth && Settings.Appearance.SidebarCompact);
        Capture(main, Path.Combine(folder, "compact-ru.png"));
        var imagePath = Path.Combine(folder, "wallpaper-fixture.png");
        using (var file = File.Create(imagePath))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null,
                new byte[] { 70, 165, 238, 0, 159, 200, 80, 0, 199, 98, 97, 0, 70, 75, 120, 0 }, 8)));
            encoder.Save(file);
        }
        Settings.Appearance.ContentOpacity = .72;
        Settings.Appearance.SidebarOpacity = .7;
        Settings.Appearance.Waves = false;
        Settings.Appearance.WallpaperFit = "Fit";
        main.ApplyWallpaper(imagePath);
        await Task.Delay(250);
        Check("Wallpaper copied into the isolated profile", Settings.Appearance.Wallpaper && File.Exists(Path.Combine(DataFolder, "wallpaper.png")));
        Capture(main, Path.Combine(folder, "wallpaper-preview.png"));
        Save();
        report["Checks"] = checks;
        report["OsBuild"] = Environment.OSVersion.Version.ToString();
        File.WriteAllText(Path.Combine(folder, "smoke.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        main.AllowExit(); Application.Current.Shutdown();
    }

    private static void Capture(Window window, string output)
    {
        window.UpdateLayout();
        var screen = VisualTreeHelper.GetDpi(window);
        var representation = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * screen.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight * screen.DpiScaleY), screen.PixelsPerInchX, screen.PixelsPerInchY, PixelFormats.Pbgra32);
        var content = new DrawingVisual();
        using (var context = content.RenderOpen())
            context.DrawRectangle(new VisualBrush((FrameworkElement)window.Content) { Stretch = Stretch.Fill }, null,
                new Rect(0, 0, window.ActualWidth, window.ActualHeight));
        representation.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(representation));
        using var file = File.Create(output);
        encoder.Save(file);
    }
}
