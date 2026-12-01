using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SenkifyMH.Core;
using NAudio.Wave;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class MainWindow
{
    private static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private static string MediaFilter => Caption("Audio files", "Аудиофайлы") + "|*.mp3;*.flac;*.wav;*.ogg;*.m4a";

    private async Task PickAudio(bool copy)
    {
        var dialog = new OpenFileDialog { Filter = MediaFilter, Multiselect = true };
        if (dialog.ShowDialog(this) == true) await model.ImportFiles(dialog.FileNames, copy);
    }

    private void PickFolder()
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) model.AddFolder(dialog.FolderName);
    }

    private void CreatePlaylist()
    {
        var name = Ask(Caption("Playlist name", "Название плейлиста"), "");
        if (name is null) return;
        model.AddToPlaylist(name, []);
        playlist = name; Display();
    }

    private void RenamePlaylist()
    {
        if (playlist.Length == 0) return;
        var name = Ask(Caption("Rename playlist", "Переименовать плейлист"), playlist);
        if (name is null || model.State.Lists.ContainsKey(name)) return;
        model.RenamePlaylist(playlist, name); playlist = name; Display();
    }

    private void ExportM3u()
    {
        if (playlist.Length == 0) return;
        var dialog = new SaveFileDialog { Filter = "M3U8|*.m3u8", FileName = "SenkifyMH.m3u8" };
        if (dialog.ShowDialog(this) == true) RunFile(() => model.ExportM3u(playlist, dialog.FileName));
    }

    private void EditMetadata(Track track)
    {
        var fields = new[]
        {
            (Caption("Title", "Название"), track.Title), (Caption("Artist", "Исполнитель"), track.Artist), (Caption("Album", "Альбом"), track.Album)
        };
        var result = Fields(Caption("Edit library metadata", "Метаданные в библиотеке"), fields);
        if (result is not null && result[0].Length > 0) model.EditTrack(track, result[0], result[1], result[2]);
    }

    private string? Ask(string label, string value)
    {
        var result = Fields(label, [(label, value)]);
        return result is { Length: > 0 } && result[0].Length > 0 ? result[0] : null;
    }

    private string[]? Fields(string heading, (string Label, string Value)[] fields)
    {
        var dialog = new Window
        {
            Title = heading,
            Owner = this,
            ShowInTaskbar = false,
            Width = 395,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Visual.Background,
            Foreground = Ink,
            ResizeMode = ResizeMode.NoResize
        };
        StyleDialog(dialog);
        var panel = new StackPanel { Margin = new Thickness(18) };
        var inputs = new List<TextBox>();
        foreach (var (label, value) in fields)
        {
            panel.Children.Add(Text(label, 13, Muted));
            var input = Input(value); input.MaxLength = 200; input.Margin = new Thickness(0, 3, 0, 10);
            AutomationProperties.SetName(input, label);
            panel.Children.Add(input); inputs.Add(input);
        }
        var accept = Visual.Button(Caption("Save", "Сохранить"), () => dialog.DialogResult = true, accent: true);
        accept.IsDefault = true; panel.Children.Add(accept);
        dialog.Content = panel;
        dialog.Loaded += (_, _) => { inputs[0].Focus(); inputs[0].SelectAll(); };
        return dialog.ShowDialog() == true ? inputs.Select(input => input.Text.Trim()).ToArray() : null;
    }

    private FrameworkElement ImportPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(Caption("Import", "Импорт"), 30, Ink, true));
        Section(panel, Caption("Local audio", "Локальное аудио"));
        var actions = new WrapPanel();
        panel.Children.Add(actions);
        actions.Children.Add(Visual.Button(Caption("Add files", "Добавить файлы"), () => _ = PickAudio(false), accent: true));
        actions.Children.Add(Visual.Button(Caption("Copy to music folder", "Копировать в папку музыки"), () => _ = PickAudio(true)));
        actions.Children.Add(Visual.Button(Caption("Watch a folder", "Отслеживать папку"), PickFolder));
        actions.Children.Add(Visual.Button(Caption("Rescan folders", "Сканировать папки"), () => _ = model.ScanAll()));
        Section(panel, Caption("Playlists & Spotify lists", "Плейлисты и списки Spotify"));
        var hint = Text(Caption("Spotify export matches a list against your files. Add any missing audio separately.",
            "SenkifyMH сопоставляет экспорт Spotify с вашими файлами. Недостающее аудио можно добавить отдельно."), 14, Muted);
        hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 0, 0, 9); panel.Children.Add(hint);
        var lists = new WrapPanel(); panel.Children.Add(lists);
        lists.Children.Add(Visual.Button("Spotify CSV / JSON", () => _ = ImportSpotify()));
        lists.Children.Add(Visual.Button("M3U / M3U8", () => _ = PickM3u()));
        lists.Children.Add(Visual.Button(Caption("Unresolved tracks", "Несопоставленные треки"), ShowUnresolved));
        return Scroll(panel);
    }

    private async Task PickM3u()
    {
        var dialog = new OpenFileDialog { Filter = "M3U|*.m3u;*.m3u8" };
        if (dialog.ShowDialog(this) != true) return;
        try { await model.ImportM3u(dialog.FileName); }
        catch (Exception ex) when (IsInputError(ex)) { InputError(); }
    }

    private async Task ImportSpotify()
    {
        var dialog = new OpenFileDialog { Filter = "Spotify CSV / JSON|*.csv;*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var results = await model.PreviewSpotify(dialog.FileName);
            if (results.Count == 0) { model.Report(Caption("This file contains no recognized tracks.", "В файле нет распознанных треков.")); return; }
            var name = Ask(Caption("Destination playlist", "Целевой плейлист"), Path.GetFileNameWithoutExtension(dialog.FileName));
            if (name is null) return;
            ReviewWindow(results, name);
        }
        catch (Exception ex) when (IsInputError(ex)) { InputError(); }
    }

    private void ShowUnresolved()
    {
        var results = ImportList.MatchAll(model.State.Missing, model.State.Tracks);
        if (results.Count == 0) { model.Report(Caption("No unresolved tracks.", "Все треки сопоставлены.")); return; }
        var name = Ask(Caption("Destination playlist for resolved tracks", "Плейлист для сопоставленных треков"), "Spotify");
        if (name is not null) ReviewWindow(results, name);
    }

    private void ReviewWindow(List<ImportMatch> results, string name)
    {
        var dialog = new Window
        {
            Title = Caption("Review Spotify import", "Проверка импорта Spotify"),
            Owner = this,
            Width = 720,
            Height = 470,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Visual.Background,
            Foreground = Ink
        };
        StyleDialog(dialog);
        var panel = new DockPanel { Margin = new Thickness(16) };
        var summary = Text("", 14, Ink, true); Put(panel, summary, Dock.Top);
        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; Put(panel, buttons, Dock.Bottom);
        var list = new ListBox { DisplayMemberPath = "Label", Background = Surface, Foreground = Ink, BorderBrush = Line };
        void Update(int selected = -1)
        {
            var found = results.Count(result => result.Kind == MatchKind.Found);
            var missing = results.Count(result => result.Kind == MatchKind.Missing);
            summary.Text = Caption($"{found} matched · {missing} missing · {results.Count - found - missing} to review",
                $"Найдено {found} · отсутствует {missing} · проверить {results.Count - found - missing}");
            list.ItemsSource = results.Select(result => new
            {
                Label = $"{(result.Kind == MatchKind.Found ? "✓" : result.Kind == MatchKind.Review ? "?" : "–")}  {result.Entry.Artist} — {result.Entry.Title}    {result.Entry.Album}"
            }).ToArray();
            list.SelectedIndex = selected;
        }
        buttons.Children.Add(Visual.Button(Caption("Save playlist", "Сохранить плейлист"), () => { model.CommitSpotify(name, results); dialog.DialogResult = true; }, accent: true));
        buttons.Children.Add(Visual.Button(Caption("Match manually", "Сопоставить вручную"), () =>
        {
            var selected = list.SelectedIndex;
            if (selected < 0) return;
            var row = results[selected];
            var source = row.Candidates.Count > 0 ? row.Candidates.AsEnumerable() : model.State.Tracks;
            var picker = new Window { Owner = dialog, Title = row.Entry.Title, Width = 510, Height = 330, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            StyleDialog(picker);
            var stacked = new DockPanel { Margin = new Thickness(12) };
            var input = Input(); Put(stacked, input, Dock.Top);
            var options = new ListBox { DisplayMemberPath = "Label", Background = Surface, Foreground = Ink, BorderBrush = Line };
            void Filter() => options.ItemsSource = source.Where(track => (track.Title + " " + track.Artist + " " + track.Album)
                .Contains(input.Text, StringComparison.CurrentCultureIgnoreCase)).Take(300).Select(track => new TrackOption(track)).ToArray();
            input.TextChanged += (_, _) => Filter();
            var choose = Visual.Button(Caption("Select track", "Выбрать трек"), () => { if (options.SelectedItem is TrackOption) picker.DialogResult = true; });
            Put(stacked, choose, Dock.Bottom); stacked.Children.Add(options); picker.Content = stacked; Filter();
            if (picker.ShowDialog() == true && options.SelectedItem is TrackOption option)
            { results[selected] = new(row.Entry, MatchKind.Found, option.Track, [option.Track]); Update(selected); }
        }));
        buttons.Children.Add(Visual.Button(Caption("Search Bandcamp", "Найти на Bandcamp"), () =>
        {
            if (list.SelectedIndex < 0) return;
            var row = results[list.SelectedIndex].Entry;
            Controller.Browse("https://bandcamp.com/search?q=" + Uri.EscapeDataString(row.Artist + " " + row.Title));
        }));
        panel.Children.Add(list); dialog.Content = panel;
        Update(); dialog.ShowDialog();
    }

    private sealed record TrackOption(Track Track) { public string Label => $"{Track.Title} — {Track.Artist} · {Track.Album}"; }

    private FrameworkElement SettingsPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(Caption("Settings", "Настройки"), 30, Ink, true));
        var settings = model.Settings;
        Section(panel, Caption("Appearance", "Внешний вид"));
        Choice(Caption("Language", "Язык"), new[] { "", "en", "ru" }, settings.Language,
            code => code switch { "ru" => "Русский", "en" => "English", _ => Caption("System", "Системный") },
            code => { settings.Language = code; model.SettingsChanged(true); });
        Choice(Caption("Overlay size", "Размер оверлея"), new[] { "Minimal", "Compact", "Expanded" }, settings.Size,
            size => size switch { "Minimal" => Caption("Minimal", "Минимальный"), "Expanded" => Caption("Expanded", "Расширенный"), _ => Caption("Compact", "Компактный") },
            value => { settings.Size = value; model.ApplyOverlaySettings(); });
        var look = settings.Appearance;
        Choice(Caption("Theme", "Тема"), new[] { "Monochrome", "Graphite", "Midnight", "Slate" }, settings.Theme,
            theme => theme switch
            {
                "Midnight" => Caption("Midnight", "Полночь"),
                "Slate" => Caption("Slate", "Сланец"),
                "Graphite" => Caption("Graphite", "Графит"),
                _ => Caption("Monochrome", "Чёрно-белая")
            },
            value => { settings.Theme = value; model.SettingsChanged(true); });
        ColorField(Caption("Background color", "Цвет фона"), look.Background, Visual.Background, v => look.Background = v);
        ColorField(Caption("Control color", "Цвет элементов"), look.Surface, Surface, v => look.Surface = v);
        ColorField(Caption("Sidebar color", "Цвет меню"), look.Sidebar, SidebarInk, v => look.Sidebar = v);
        ColorField(Caption("Text color", "Цвет текста"), look.Text, Ink, v => look.Text = v);
        ColorField(Caption("Accent color", "Цвет акцента"), settings.Accent, Accent, v => settings.Accent = v);
        SliderSetting(Caption("Sidebar opacity", "Непрозрачность меню"), .68, 1, look.SidebarOpacity, v => Preview(() => look.SidebarOpacity = v));
        SliderSetting(Caption("Content background opacity", "Непрозрачность области"), .63, 1, look.ContentOpacity, v => Preview(() => look.ContentOpacity = v));
        Check(Caption("Accent from cover art", "Акцент по обложке"), settings.Adaptive, value => { settings.Adaptive = value; model.SettingsChanged(true); });
        Check(Caption("Animations", "Анимации"), settings.Animations, value => { settings.Animations = value; model.MarkDirty(); });
        Section(panel, Caption("Background", "Оформление фона"));
        var imageActions = new WrapPanel();
        imageActions.Children.Add(Visual.Button(Caption("Choose image", "Выбрать изображение"), () => { if (ChooseWallpaper()) Rebuild(); }));
        imageActions.Children.Add(Visual.Button(Caption("Reset appearance", "Сбросить оформление"), ResetAppearance));
        panel.Children.Add(imageActions);
        Check(Caption("Show background image", "Показывать фоновое изображение"), look.Wallpaper, v => Preview(() => look.Wallpaper = v));
        SliderSetting(Caption("Image opacity", "Непрозрачность изображения"), 0, .85, look.WallpaperOpacity, v => Preview(() => look.WallpaperOpacity = v));
        SliderSetting(Caption("Image blur", "Размытие изображения"), 0, 24, look.WallpaperBlur, v => Preview(() => look.WallpaperBlur = v));
        Choice(Caption("Image scaling", "Масштабирование фона"), new[] { "Fill", "Fit", "Stretch" }, look.WallpaperFit,
            value => value switch { "Fit" => Caption("Fit", "Вписать"), "Stretch" => Caption("Stretch", "Растянуть"), _ => Caption("Fill", "Заполнить") },
            v => Preview(() => look.WallpaperFit = v));
        Choice(Caption("Image placement", "Расположение фона"), new[] { "Center", "Top", "Bottom", "Left", "Right" }, look.WallpaperPosition,
            value => value switch
            {
                "Top" => Caption("Top", "Сверху"),
                "Bottom" => Caption("Bottom", "Снизу"),
                "Left" => Caption("Left", "Слева"),
                "Right" => Caption("Right", "Справа"),
                _ => Caption("Center", "По центру")
            },
            v => Preview(() => look.WallpaperPosition = v));
        Check(Caption("Show background waves", "Показывать волны"), look.Waves, v => Preview(() => look.Waves = v));
        SliderSetting(Caption("Wave intensity", "Выраженность волн"), 0, 1, look.WaveIntensity, v => Preview(() => look.WaveIntensity = v));

        Section(panel, Caption("Compact overlay", "Компактный оверлей"));
        SliderSetting(Caption("Overlay scale", "Масштаб оверлея"), .8, 1.6, settings.Scale, value => { settings.Scale = value; model.ApplyOverlaySettings(); });
        SliderSetting(Caption("Overlay opacity", "Прозрачность оверлея"), .45, 1, settings.Opacity, value => { settings.Opacity = value; model.ApplyOverlaySettings(); });
        Section(panel, Caption("Windows & overlay", "Windows и оверлей"));
        Choice(Caption("Dock to", "Привязка"), new[] { "Top", "Left", "Right", "Free" }, settings.Dock, dock => dock switch
        { "Left" => Caption("Top left", "Слева сверху"), "Right" => Caption("Top right", "Справа сверху"), "Free" => Caption("Free", "Свободно"), _ => Caption("Top center", "Сверху по центру") },
            value => { settings.Dock = value; model.ApplyOverlaySettings(); });
        Choice(Caption("Monitor", "Монитор"), System.Windows.Forms.Screen.AllScreens.Select(screen => screen.DeviceName).Prepend("").ToArray(), settings.Monitor,
            device => device.Length == 0 ? Caption("Primary monitor", "Основной монитор") : device,
            value => { settings.Monitor = value; model.ApplyOverlaySettings(); });
        Check(Caption("Collapse when pointer leaves", "Свернуть, когда курсор уходит"), settings.AutoCollapse, value => { settings.AutoCollapse = value; model.MarkDirty(); });
        Check(Caption("Pass clicks through (Ctrl+Alt+L to undo)", "Пропускать клики (Ctrl+Alt+L для отмены)"), settings.ClickThrough,
            value => { settings.ClickThrough = value; model.SettingsChanged(true); });
        Check(Caption("Hide overlay over fullscreen windows", "Скрывать оверлей в полноэкранных окнах"), settings.HideFullscreen,
            value => { settings.HideFullscreen = value; model.MarkDirty(); });
        if (model.CanStartWithWindows)
            Check(Caption("Start with Windows", "Запускать вместе с Windows"), model.AutoStart, value => model.SetAutoStart(value));

        Section(panel, Caption("Audio", "Аудио"));
        var devices = Enumerable.Range(0, WaveOut.DeviceCount).Select(id => (Id: id, Name: WaveOut.GetCapabilities(id).ProductName))
            .Prepend((Id: -1, Name: Caption("Windows default", "Системное устройство"))).ToArray();
        Choice(Caption("Output device", "Устройство вывода"), devices.Select(device => device.Id.ToString()).ToArray(), settings.Device.ToString(),
            id => devices.First(device => device.Id.ToString() == id).Name, id => model.SetDevice(int.Parse(id)));
        Check(Caption("Restore the last track paused", "Восстанавливать последний трек на паузе"), settings.RestorePlayback,
            value => { settings.RestorePlayback = value; model.MarkDirty(); });

        Section(panel, Caption("Music folders & backup", "Папки с музыкой и копии"));
        panel.Children.Add(Text(settings.MusicFolder, 13, Muted));
        var folders = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; panel.Children.Add(folders);
        folders.Children.Add(Visual.Button(Caption("Change music folder", "Изменить папку музыки"), () =>
        {
            var dialog = new OpenFolderDialog(); if (dialog.ShowDialog(this) != true) return;
            settings.MusicFolder = dialog.FolderName; model.MarkDirty(); model.ConfigureWatchers(); _ = model.ScanAll(); Display();
        }));
        folders.Children.Add(Visual.Button(Caption("Add watched folder", "Добавить отслеживаемую папку"), () => { PickFolder(); Display(); }));
        foreach (var path in model.State.Folders)
        {
            var folder = new DockPanel { Margin = new Thickness(0, 3, 0, 0) }; panel.Children.Add(folder);
            Put(folder, Visual.Button(Caption("Stop watching", "Прекратить отслеживание"), () => { model.RemoveFolder(path); Display(); }), Dock.Right);
            folder.Children.Add(Text(path, 13, Muted));
        }
        Check(Caption("Watch music folders", "Отслеживать папки"), settings.WatchFolders,
            value => { settings.WatchFolders = value; model.ConfigureWatchers(); model.MarkDirty(); });
        var backup = new WrapPanel(); panel.Children.Add(backup);
        backup.Children.Add(Visual.Button(Caption("Export private backup", "Экспорт приватной копии"), () =>
        {
            var dialog = new SaveFileDialog { Filter = "JSON|*.json", FileName = "SenkifyMH-private-backup.json" };
            if (dialog.ShowDialog(this) == true) RunFile(() => model.ExportData(dialog.FileName));
        }));
        backup.Children.Add(Visual.Button(Caption("Restore private backup", "Восстановить приватную копию"), () =>
        {
            var dialog = new OpenFileDialog { Filter = "JSON|*.json" };
            if (dialog.ShowDialog(this) == true && MessageBox.Show(this, Caption("Replace the current library, history and settings with this backup?",
                "Заменить текущую библиотеку, историю и настройки данными из этой копии?"), "SenkifyMH", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                RunFile(() => model.ImportData(dialog.FileName));
        }));

        Section(panel, Caption("Global shortcuts", "Глобальные клавиши"));
        panel.Children.Add(Text(Caption("Ctrl+Alt+Space play · ← previous · → next · H overlay · D expand · M player · L click-through",
            "Ctrl+Alt+Пробел — пауза · ← назад · → далее · H оверлей · D раскрыть · M окно · L пропуск кликов"), 13, Muted));
        Section(panel, Caption("Updates & about", "Обновления и сведения"));
        panel.Children.Add(Text($"SenkifyMH {model.LocalVersion} · MIT", 13, Muted));
        Check(Caption("Check for updates at launch", "Проверять обновления при запуске"), settings.CheckUpdates, value => { settings.CheckUpdates = value; model.MarkDirty(); });
        Check(Caption("Include pre-releases", "Искать предварительные версии"), settings.Previews, value => { settings.Previews = value; model.MarkDirty(); });
        var updates = new WrapPanel { Margin = new Thickness(0, 5, 0, 15) };
        updates.Children.Add(Visual.Button(Caption("Check now", "Проверить"), () => _ = model.CheckUpdates(), accent: true));
        updates.Children.Add(Visual.Button("GitHub", () => Controller.Browse($"https://github.com/{Controller.Repository}")));
        updates.Children.Add(Visual.Button(Caption("Release notes", "История изменений"), () => Controller.Browse($"https://github.com/{Controller.Repository}/releases")));
        updates.Children.Add(Visual.Button(Caption("Report an issue", "Сообщить об ошибке"), () => Controller.Browse($"https://github.com/{Controller.Repository}/issues/new/choose")));
        panel.Children.Add(updates);
        settingsScroll = Scroll(panel);
        return settingsScroll;

        void Preview(Action change)
        {
            change();
            UpdateBackdrop();
            model.MarkDirty();
        }
        void ColorField(string label, string value, Brush current, Action<string> change)
        {
            var field = SettingInput(label, Visual.IsHexColor(value) ? value : "#" + ((SolidColorBrush)current).Color.ToString()[3..], v =>
            {
                if (!Visual.IsHexColor(v)) { InputError(); return; }
                change(v);
                model.SettingsChanged(true);
            });
            field.MaxLength = 7;
            field.ToolTip = Caption("Enter a color as #RRGGBB", "Введите цвет в формате #RRGGBB");
        }
        void Choice(string label, string[] ids, string current, Func<string, string> display, Action<string> change)
        {
            var combo = new ComboBox { Width = 168, ItemsSource = ids.Select(display).ToArray(), SelectedIndex = Math.Max(0, Array.IndexOf(ids, current)) };
            StyleChoice(combo);
            combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) change(ids[combo.SelectedIndex]); };
            AddSetting(label, combo);
        }
        void Check(string name, bool enabled, Action<bool> change)
        {
            var tick = new CheckBox { Content = name, IsChecked = enabled, Foreground = Ink, Margin = new Thickness(0, 6, 0, 3) };
            tick.Click += (_, _) => change(tick.IsChecked == true); panel.Children.Add(tick);
        }
        void SliderSetting(string label, double min, double max, double value, Action<double> change)
        {
            var slider = Slider(max, label); slider.Minimum = min; slider.Value = value; slider.Width = 168;
            slider.ValueChanged += (_, e) => change(e.NewValue); AddSetting(label, slider);
        }
        TextBox SettingInput(string label, string value, Action<string> change)
        {
            var field = Input(value); field.Width = 168;
            field.LostKeyboardFocus += (_, _) => { if (field.Text != value) change(field.Text); };
            field.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && field.Text != value) change(field.Text); };
            AddSetting(label, field); return field;
        }
        void AddSetting(string label, FrameworkElement control)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            var text = Text(label, 13, Muted); text.Width = 220; row.Children.Add(text); row.Children.Add(control);
            AutomationProperties.SetName(control, label); panel.Children.Add(row);
        }
    }

    private static void Section(Panel panel, string title)
    {
        var heading = Text(title, 19, Ink, true); heading.Margin = new Thickness(0, 19, 0, 8); panel.Children.Add(heading);
    }

    private void RunFile(Action action) { try { action(); } catch (Exception ex) when (IsInputError(ex)) { InputError(); } }
    private static bool IsInputError(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or
        Microsoft.VisualBasic.FileIO.MalformedLineException or ArgumentException or InvalidOperationException or NullReferenceException or Microsoft.Data.Sqlite.SqliteException;
    private void InputError() => model.Report(Caption("The file could not be read or written.", "Не удалось прочитать или записать файл."));
}
