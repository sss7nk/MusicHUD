using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using SenkifyMH.Core;
using Track = SenkifyMH.Core.Track;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class MainWindow : Window
{
    private readonly Controller model;
    private readonly Dictionary<string, Button> navigation = new();
    private DockPanel shell = null!;
    private ContentControl body = null!;
    private TextBlock status = null!, title = null!, subtitle = null!, timing = null!;
    private Border art = null!;
    private Button play = null!, shuffle = null!, repeat = null!, favorite = null!;
    private Slider progress = null!, volume = null!;
    private DataGrid? grid;
    private TextBox? search;
    private ComboBox? group;
    private string page = "home", playlist = "", query = "";
    private bool syncing, closingForReal;
    private ImageSource? shownArt;
    private Track[] rows = [];
    public bool DraggingProgress => progress.IsMouseCaptureWithin;
    public bool IsShowingHistory => page is "home" or "recent" or "queue";
    public MainWindow(Controller model)
    {
        this.model = model;
        Title = "SenkifyMH"; Width = 1060; Height = 725;
        MinWidth = 760; MinHeight = 510;
        InstallChrome();
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/SenkifyMH.ico"));
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            foreach (var path in paths.Where(Directory.Exists)) model.AddFolder(path);
            await model.ImportFiles(paths.Where(File.Exists), false);
        };
        Rebuild();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closingForReal && !System.Windows.Application.Current.Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true; Hide();
        }
        base.OnClosing(e);
    }

    public void CloseForSmoke() => Close();
    public void AllowExit() => closingForReal = true;

    private static void Put(DockPanel panel, UIElement element, Dock dock)
    { DockPanel.SetDock(element, dock); panel.Children.Add(element); }

    public void Rebuild()
    {
        var offset = settingsScroll?.VerticalOffset ?? 0;
        Background = Visual.Background;
        Foreground = Ink;
        ApplyControls(Resources);
        shell = new DockPanel();
        navigation.Clear();
        Put(shell, CaptionBar(), Dock.Top);
        sidebar = Sidebar();
        Put(shell, sidebar, Dock.Left);
        Put(shell, new Border
        {
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 10, 14, 8),
            Margin = new Thickness(8, 0, 12, 8),
            Child = Player()
        }, Dock.Bottom);
        status = Text("", 12, Muted);
        status.Margin = new Thickness(16, 1, 14, 6);
        Put(shell, status, Dock.Bottom);
        body = new ContentControl { Margin = new Thickness(15, 5, 16, 10) };
        shell.Children.Add(body);

        var layers = Backdrop();
        layers.Children.Add(shell);
        chrome = new Border { Background = Background, Child = layers };
        Content = chrome;
        SyncChrome();
        UpdateBackdrop();
        shownArt = null;
        Display();
        settingsScroll?.ScrollToVerticalOffset(offset);
        UpdatePlayback(); UpdatePosition(); UpdateVolume();
    }

    private FrameworkElement Player()
    {
        var outer = new DockPanel();
        var actions = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        favorite = Visual.Button("♡", () => { if (model.Current is { } track) model.Favorite([track]); }, Caption("Toggle favorite", "Добавить или убрать из любимых"));
        right.Children.Add(favorite);
        right.Children.Add(Visual.Button(Caption("Queue", "Очередь"), () => Go("queue")));
        var volumeName = Caption("Volume", "Громкость");
        volume = Slider(1, volumeName); volume.Width = 76; volume.Margin = new Thickness(6, 0, 0, 0);
        volume.ValueChanged += (_, e) => { if (!syncing) model.SetVolume(e.NewValue); };
        right.Children.Add(volume);
        Put(actions, right, Dock.Right);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        shuffle = Visual.Button("⤨", model.ToggleShuffle, Caption("Shuffle", "Перемешать"));
        controls.Children.Add(shuffle);
        controls.Children.Add(Visual.Button("⏮", () => model.MoveTransport(-1), Caption("Previous track", "Предыдущий трек")));
        play = Visual.Button("▶", model.ToggleTransport, Caption("Play / pause", "Воспроизвести / пауза"), true);
        controls.Children.Add(play);
        controls.Children.Add(Visual.Button("⏭", () => model.MoveTransport(1), Caption("Next track", "Следующий трек")));
        repeat = Visual.Button("↻", model.CycleRepeat, Caption("Repeat mode", "Режим повтора"));
        controls.Children.Add(repeat);
        Put(actions, controls, Dock.Right);

        var info = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        art = new Border { Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0), Child = Mark(44) };
        Put(info, art, Dock.Left);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        title = Text("", 15, Ink, true); subtitle = Text("", 12, Muted);
        names.Children.Add(title); names.Children.Add(subtitle);
        info.Children.Add(names); actions.Children.Add(info);
        Put(outer, actions, Dock.Top);

        var timeline = new DockPanel();
        timing = Text("0:00 / 0:00", 11, Muted); timing.Margin = new Thickness(10, 0, 0, 0);
        Put(timeline, timing, Dock.Right);
        progress = Slider(1, Caption("Playback position", "Позиция воспроизведения"));
        progress.IsMoveToPointEnabled = true;
        progress.ValueChanged += (_, e) => { if (!syncing && model.TransportCanSeek) model.SeekTransport(e.NewValue); };
        timeline.Children.Add(progress); outer.Children.Add(timeline);
        return outer;
    }

    internal static Slider Slider(double maximum, string name)
    {
        var result = new Slider
        {
            Maximum = maximum,
            SmallChange = maximum == 1 ? .025 : 5,
            LargeChange = maximum == 1 ? .1 : 15,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Accent,
            Background = Line,
            Height = 14,
            ToolTip = name,
            Template = Overlay.ProgressTemplate()
        };
        AutomationProperties.SetName(result, name);
        return result;
    }

    public void UpdateVolume() { syncing = true; volume.Value = model.Settings.Volume; syncing = false; }

    public void UpdatePlayback()
    {
        var track = model.Current;
        title.Text = model.TransportTitle ?? Caption("Nothing playing", "Музыка на паузе");
        subtitle.Text = model.TransportArtist ?? Caption("Select a track from your library", "Выберите трек из библиотеки");
        SetGlyph(play, model.TransportPlaying ? "Ⅱ" : "▶");
        shuffle.IsEnabled = repeat.IsEnabled = favorite.IsEnabled = volume.IsEnabled = !model.VkActive;
        shuffle.Foreground = model.Settings.Shuffle ? Accent : Muted;
        repeat.Foreground = model.Settings.Repeat == RepeatMode.Off ? Muted : Accent;
        SetGlyph(repeat, model.Settings.Repeat == RepeatMode.One ? "↻¹" : "↻");
        SetGlyph(favorite, track is not null && model.State.Favorites.Contains(track.Path) ? "♥" : "♡");
        if (!ReferenceEquals(shownArt, model.TransportArt))
        {
            shownArt = model.TransportArt; art.Child = Cover(shownArt, 44);
            if (model.Settings.Animations) art.BeginAnimation(OpacityProperty, new DoubleAnimation(.5, 1, TimeSpan.FromMilliseconds(160)));
        }
        status.Text = model.Status;
        status.Visibility = model.Status.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public void UpdatePosition()
    {
        var duration = model.TransportDuration;
        timing.Text = $"{Clock(model.TransportPosition)} / {(model.VkActive && duration <= 0 ? "—" : Clock(duration))}";
        if (DraggingProgress) return;
        syncing = true;
        progress.Maximum = Math.Max(1, duration); progress.Value = model.TransportPosition; progress.IsEnabled = model.TransportCanSeek;
        syncing = false;
    }

    internal void Go(string target)
    {
        page = target; query = ""; Display();
        if (target != "vk" && model.Settings.Animations) body.BeginAnimation(OpacityProperty, new DoubleAnimation(.65, 1, TimeSpan.FromMilliseconds(150)));
    }

    private void Display()
    {
        foreach (var (key, button) in navigation)
        {
            var active = key == page || key == "library" && page is "artists" or "albums" or "recent";
            button.BorderBrush = active ? Accent : Brushes.Transparent;
            button.Background = active ? Surface : Brushes.Transparent;
        }
        DetachVk();
        grid = null; search = null; group = null; settingsScroll = null; homeShelves = null;
        body.Content = page switch { "home" => Home(), "import" => ImportPage(), "settings" => SettingsPage(), "vk" => VkPage(), _ => TracksPage() };
        RefreshRows();
    }

    private FrameworkElement TracksPage()
    {
        var panel = new DockPanel();
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(Text(page switch
        {
            "favorites" => Caption("Favorites", "Любимые треки"),
            "playlists" => Caption("Playlists", "Плейлисты"),
            "artists" => Caption("Artists", "Исполнители"),
            "albums" => Caption("Albums", "Альбомы"),
            "recent" => Caption("Listening history", "История прослушивания"),
            "queue" => Caption("Up next", "Очередь"),
            _ => Caption("Music library", "Музыкальная библиотека")
        }, 30, Ink, true));
        var filters = new WrapPanel { Margin = new Thickness(0, 11, 0, 0) };
        search = Input(query); search.Width = 224; search.Margin = new Thickness(0, 0, 8, 0);
        AutomationProperties.SetName(search, Caption("Search title, artist or album", "Поиск по треку, исполнителю или альбому"));
        search.ToolTip = AutomationProperties.GetName(search);
        search.TextChanged += (_, _) => { query = search.Text; RefreshRows(); };
        var searchLabel = Text(Caption("Search", "Поиск"), 13, Muted); searchLabel.Margin = new Thickness(0, 0, 9, 0); filters.Children.Add(searchLabel);
        filters.Children.Add(search);
        if (page is "library" or "artists" or "albums")
        {
            filters.Children.Add(Visual.Button(Caption("Tracks", "Треки"), () => Go("library")));
            filters.Children.Add(Visual.Button(Caption("Artists", "Исполнители"), () => Go("artists")));
            filters.Children.Add(Visual.Button(Caption("Albums", "Альбомы"), () => Go("albums")));
        }
        if (page is "artists" or "albums" or "playlists")
        {
            group = new ComboBox { MinWidth = 140, Margin = new Thickness(4, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center };
            var names = page switch
            {
                "artists" => model.State.Tracks.Select(track => track.Artist).Where(name => name.Length > 0),
                "albums" => model.State.Tracks.Select(track => track.Album).Where(name => name.Length > 0),
                _ => model.State.Lists.Keys
            };
            group.ItemsSource = (page == "playlists" ? names : names.Prepend(Caption("All", "Все"))).Distinct().Order().ToArray();
            group.SelectedItem = page == "playlists" ? (object)playlist : Caption("All", "Все");
            if (group.SelectedIndex < 0 && group.Items.Count > 0) group.SelectedIndex = 0;
            group.SelectionChanged += (_, _) =>
            {
                if (page == "playlists") playlist = (string?)group.SelectedItem ?? "";
                RefreshRows();
            };
            if (page == "playlists") playlist = (string?)group.SelectedItem ?? "";
            StyleChoice(group);
            AutomationProperties.SetName(group, Caption("Collection", "Коллекция"));
            filters.Children.Add(group);
        }
        if (page == "playlists")
        {
            filters.Children.Add(Visual.Button(Caption("New", "Создать"), CreatePlaylist));
            filters.Children.Add(Visual.Button(Caption("Rename", "Переименовать"), RenamePlaylist));
            filters.Children.Add(Visual.Button(Caption("Pin / unpin", "Закрепить / открепить"), () =>
            {
                if (playlist.Length == 0) return;
                if (!model.State.Pinned.Remove(playlist)) model.State.Pinned.Add(playlist);
                model.MarkDirty();
                model.Report(Caption("Home shortcuts updated.", "Список на главной обновлён."));
            }));
            filters.Children.Add(Visual.Button("M3U8", ExportM3u, Caption("Export playlist", "Экспорт плейлиста")));
        }
        header.Children.Add(filters); Put(panel, header, Dock.Top);
        grid = TracksGrid(); panel.Children.Add(new Border { CornerRadius = new CornerRadius(13), BorderBrush = Line, BorderThickness = new Thickness(1), Padding = new Thickness(5), Background = Surface, Child = grid });
        return panel;
    }

    private DataGrid TracksGrid()
    {
        var result = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            Background = Visual.Background,
            RowBackground = Surface,
            AlternatingRowBackground = Visual.Background,
            Foreground = Ink,
            BorderBrush = Line,
            BorderThickness = new Thickness(0),
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = Line,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            RowHeight = 36,
            ColumnHeaderHeight = 34,
            CanUserAddRows = false,
            CanUserDeleteRows = false
        };
        VirtualizingPanel.SetVirtualizationMode(result, VirtualizationMode.Recycling);
        var heading = new Style(typeof(DataGridColumnHeader));
        heading.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
        heading.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
        heading.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(11, 0, 0, 0)));
        result.ColumnHeaderStyle = heading;
        var cell = new Style(typeof(DataGridCell));
        cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        var textStyle = new Style(typeof(TextBlock));
        textStyle.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(11, 0, 8, 0)));
        textStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
        textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        result.CellStyle = cell;
        result.Columns.Add(new DataGridTemplateColumn { Width = 39, CellTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(TrackImage)) }, CanUserSort = false });
        Column(Caption("Track", "Трек"), nameof(Track.Title), 2.4);
        Column(Caption("Artist", "Исполнитель"), nameof(Track.Artist), 1.25);
        Column(Caption("Album", "Альбом"), nameof(Track.Album), 1.3);
        result.Columns.Add(new DataGridTextColumn
        {
            Header = Caption("Time", "Время"),
            Width = 70,
            Binding = new System.Windows.Data.Binding(nameof(Track.Time)),
            SortMemberPath = nameof(Track.Seconds),
            ElementStyle = textStyle
        });
        void Column(string name, string member, double width) => result.Columns.Add(new DataGridTextColumn
        { Header = name, Width = new DataGridLength(width, DataGridLengthUnitType.Star), Binding = new System.Windows.Data.Binding(member), ElementStyle = textStyle });
        result.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origin && ItemsControl.ContainerFromElement(result, origin) is DataGridRow row && row.Item is Track track)
                model.StartTrack(track, result.Items.OfType<Track>());
        };
        result.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && result.SelectedItem is Track track) { model.StartTrack(track, result.Items.OfType<Track>()); e.Handled = true; }
        };
        result.ContextMenu = new ContextMenu();
        result.ContextMenuOpening += (_, e) =>
        {
            var selected = result.SelectedItems.OfType<Track>().ToArray();
            if (selected.Length == 0) { e.Handled = true; return; }
            var menu = result.ContextMenu;
            menu.Items.Clear();
            Item(Caption("Play", "Воспроизвести"), () => model.StartTrack(selected[0], result.Items.OfType<Track>()));
            Item(Caption("Add to queue", "Добавить в очередь"), () => model.Enqueue(selected));
            Item(Caption("Toggle favorites", "Добавить или убрать из любимых"), () => model.Favorite(selected));
            Item(Caption("Add to playlist…", "Добавить в плейлист…"), () =>
            {
                var name = Ask(Caption("Playlist name", "Название плейлиста"), playlist);
                if (name is not null) { model.AddToPlaylist(name, selected); if (page == "playlists") Display(); }
            });
            if (page == "playlists")
                Item(Caption("Remove from playlist", "Убрать из плейлиста"), () =>
                {
                    if (model.State.Lists.TryGetValue(playlist, out var tracks))
                    { tracks.RemoveAll(path => selected.Any(track => track.Path == path)); model.MarkDirty(); RefreshRows(); }
                });
            if (selected.Length == 1) Item(Caption("Edit metadata…", "Изменить метаданные…"), () => EditMetadata(selected[0]));
            Item(Caption("Remove from library", "Убрать из библиотеки"), () => model.RemoveTracks(selected));
            void Item(string label, Action action)
            {
                var item = new MenuItem { Header = label };
                item.Click += (_, _) => action(); menu.Items.Add(item);
            }
        };
        return result;
    }

    public void RefreshRows()
    {
        if (homeShelves is not null) RefreshHome();
        if (grid is null) return;
        var all = Caption("All", "Все");
        var selection = (string?)group?.SelectedItem ?? all;
        var state = model.State;
        IEnumerable<Track> source = page switch
        {
            "favorites" => state.Tracks.Where(track => state.Favorites.Contains(track.Path)),
            "recent" => state.History.Select(model.Find).OfType<Track>(),
            "queue" => model.Upcoming,
            "playlists" => model.Playlist(playlist),
            "artists" when selection != all => state.Tracks.Where(track => track.Artist == selection),
            "albums" when selection != all => state.Tracks.Where(track => track.Album == selection),
            _ => state.Tracks
        };
        if (!string.IsNullOrWhiteSpace(query)) source = source.Where(track =>
            track.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) || track.Artist.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            track.Album.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        var next = source.ToArray();
        if (grid.ItemsSource is not null && rows.SequenceEqual(next)) return;
        rows = next; grid.ItemsSource = rows;
    }

    internal static TextBox Input(string value = "")
    {
        var input = new TextBox
        {
            Text = value,
            MinHeight = 32,
            Padding = new Thickness(8, 5, 8, 5),
            Background = Surface,
            Foreground = Ink,
            CaretBrush = Ink,
            BorderBrush = Line,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        StyleInput(input);
        return input;
    }
}
