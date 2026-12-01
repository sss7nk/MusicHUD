using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Path = System.Windows.Shapes.Path;
using System.Windows.Threading;
using SenkifyMH.Core;
using Forms = System.Windows.Forms;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed class Overlay : Window
{
    private readonly Controller model;
    private readonly DispatcherTimer collapseTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Slider progress = null!, volume = null!;
    private TextBlock trackText = null!, artistText = null!, detail = null!, empty = null!;
    private Border art = null!;
    private Button play = null!, expansion = null!, openPlayer = null!, mix = null!, repeat = null!;
    private ComboBox playlist = null!;
    private ListBox tracks = null!;
    private TextBox search = null!;
    private ScaleTransform scale = null!;
    private Border popup = null!;
    private UIElement layout = null!;
    private ImageSource? shownArt;
    private Track[] displayed = [];
    private bool expanded, syncing, fullscreen, arranging;
    private int fullscreenChecks;
    private double width, rowHeight;
    private IntPtr hwnd;
    private (int X, int Y)? draggedFrom;
    private (int X, int Y) dragWindow;
    public bool DraggingProgress => progress.IsMouseCaptureWithin;

    public Overlay(Controller model)
    {
        this.model = model;
        Title = "SenkifyMH Overlay"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        FontFamily = new FontFamily("Segoe UI");
        SourceInitialized += (_, _) => { hwnd = new WindowInteropHelper(this).Handle; ApplyStyle(false); ArrangeOverlay(); };
        IsVisibleChanged += (_, _) => { if (IsVisible && !fullscreen) ArrangeOverlay(); };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(ArrangeOverlay);
        MouseEnter += (_, _) => collapseTimer.Stop();
        MouseLeave += (_, _) => { if (expanded && model.Settings.AutoCollapse) collapseTimer.Start(); };
        collapseTimer.Tick += (_, _) =>
        {
            collapseTimer.Stop();
            if (!IsMouseOver && !search.IsKeyboardFocusWithin) SetExpanded(false);
        };
        Rebuild();
    }

    protected override void OnClosing(CancelEventArgs e) { collapseTimer.Stop(); base.OnClosing(e); }

    private Button Tiny(string glyph, string en, string ru, Action action)
    {
        var item = Visual.Button(glyph, action, Caption(en, ru));
        item.FontSize = 12; item.Width = width <= 190 ? 22 : 25; item.MinHeight = 24;
        item.Padding = new Thickness(0); item.Margin = new Thickness(0); item.BorderThickness = new Thickness(1);
        item.Background = Brushes.Transparent; item.BorderBrush = Brushes.Transparent;
        return item;
    }

    public void Rebuild()
    {
        (width, rowHeight) = model.Settings.Size switch { "Minimal" => (190, 32), "Expanded" => (310, 48), _ => (245, 38) };
        ApplyControls(Resources);
        var body = new StackPanel { Width = width };
        scale = new ScaleTransform();
        body.LayoutTransform = scale;
        var header = new Grid { Height = rowHeight };
        header.Children.Add(new Border
        {
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            IsHitTestVisible = false
        });
        var content = new DockPanel { Margin = new Thickness(14, 0, 14, 5) };
        var dims = Math.Min(29, rowHeight - 12);
        art = new Border { Width = dims, Height = dims, Child = Mark(dims), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        DockPanel.SetDock(art, Dock.Left); content.Children.Add(art);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(buttons, Dock.Right);
        buttons.Children.Add(Tiny("⏮", "Previous track", "Предыдущий трек", () => model.MoveTransport(-1)));
        play = Tiny("▶", "Play / pause", "Воспроизвести / пауза", model.ToggleTransport);
        buttons.Children.Add(play);
        buttons.Children.Add(Tiny("⏭", "Next track", "Следующий трек", () => model.MoveTransport(1)));
        expansion = Tiny("⌄", "Quick list", "Быстрый список", () => SetExpanded(!expanded));
        buttons.Children.Add(expansion);
        openPlayer = Tiny("↗", "Open player", "Открыть плеер", model.OpenMain); buttons.Children.Add(openPlayer);
        content.Children.Add(buttons);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        trackText = Text("", rowHeight > 40 ? 13 : 11, Ink, true);
        artistText = Text("", rowHeight > 40 ? 11 : 9, Muted);
        if (width <= 190) artistText.Visibility = Visibility.Collapsed;
        labels.Children.Add(trackText); labels.Children.Add(artistText); content.Children.Add(labels);
        labels.MouseLeftButtonDown += StartDrag; labels.MouseMove += MoveDrag; labels.MouseLeftButtonUp += EndDrag;
        header.Children.Add(content);
        progress = MainWindow.Slider(1, Caption("Playback position", "Позиция воспроизведения"));
        progress.HorizontalAlignment = HorizontalAlignment.Stretch;
        progress.VerticalAlignment = VerticalAlignment.Bottom;
        progress.Margin = new Thickness(19, 0, 19, 0); progress.Height = 6;
        progress.IsMoveToPointEnabled = true;
        progress.ValueChanged += (_, e) => { if (!syncing && model.TransportCanSeek) model.SeekTransport(e.NewValue); };
        header.Children.Add(progress);
        body.Children.Add(header);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 3) };
        mix = Tiny("⤨", "Shuffle", "Перемешать", model.ToggleShuffle);
        repeat = Tiny("↻", "Repeat mode", "Режим повтора", model.CycleRepeat);
        actions.Children.Add(mix); actions.Children.Add(repeat);
        volume = MainWindow.Slider(1, Caption("Volume", "Громкость"));
        volume.Width = width - 86;
        volume.ValueChanged += (_, e) => { if (!syncing) model.SetVolume(e.NewValue); };
        actions.Children.Add(volume);
        var listPanel = new DockPanel();
        search = MainWindow.Input(); search.MinHeight = 27; search.Margin = new Thickness(0, 0, 0, 4);
        AutomationProperties.SetName(search, Caption("Search quick list", "Поиск в быстром списке"));
        search.ToolTip = AutomationProperties.GetName(search);
        var searchCaption = Text(Caption("Search quick list", "Поиск в списке"), 10, Muted);
        DockPanel.SetDock(searchCaption, Dock.Top); listPanel.Children.Add(searchCaption);
        search.PreviewMouseDown += (_, _) => { ApplyStyle(true); Activate(); };
        search.LostKeyboardFocus += (_, _) => { ApplyStyle(false); if (model.Settings.AutoCollapse && !IsMouseOver) collapseTimer.Start(); };
        search.TextChanged += (_, _) => RefreshRows();
        DockPanel.SetDock(search, Dock.Top); listPanel.Children.Add(search);
        playlist = new ComboBox { FontSize = 11, MaxDropDownHeight = 175 };
        StyleChoice(playlist);
        playlist.SelectionChanged += (_, _) => RefreshRows();
        DockPanel.SetDock(playlist, Dock.Top); listPanel.Children.Add(playlist);
        DockPanel.SetDock(actions, Dock.Bottom); listPanel.Children.Add(actions);
        detail = Text("", 10, Muted); DockPanel.SetDock(detail, Dock.Bottom); listPanel.Children.Add(detail);
        empty = Text("", 11, Muted); DockPanel.SetDock(empty, Dock.Bottom); listPanel.Children.Add(empty);
        tracks = new ListBox
        {
            Height = 142,
            Background = Visual.Background,
            Foreground = Ink,
            BorderBrush = Line,
            Margin = new Thickness(0, 5, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            DisplayMemberPath = "Label",
            SelectedValuePath = "Track.Path"
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(tracks, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetVirtualizationMode(tracks, VirtualizationMode.Recycling);
        tracks.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origin && ItemsControl.ContainerFromElement(tracks, origin) is ListBoxItem) PlaySelected();
        };
        tracks.KeyDown += (_, e) => { if (e.Key == Key.Enter) PlaySelected(); };
        listPanel.Children.Add(tracks);
        popup = new Border
        {
            Child = listPanel,
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(1, 0, 1, 1),
            Margin = new Thickness(13, 0, 13, 0),
            Padding = new Thickness(8, 6, 8, 5)
        };
        body.Children.Add(popup);
        layout = body; Content = body;
        shownArt = null;
        ApplySettings();
        UpdatePlayback(); UpdateVolume();
    }

    private static ControlTemplate? sliderTemplate;
    internal static ControlTemplate ProgressTemplate() => sliderTemplate ??= (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
          <Grid Background="Transparent">
            <Track x:Name="PART_Track">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="Slider.DecreaseLarge">
                  <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="2" VerticalAlignment="Center" Background="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}"/></ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width="6">
                  <Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}"/></ControlTemplate></Thumb.Template>
                </Thumb>
              </Track.Thumb>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="Slider.IncreaseLarge">
                  <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="2" VerticalAlignment="Center" Background="{Binding Background, RelativeSource={RelativeSource AncestorType=Slider}}"/></ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
            </Track>
          </Grid>
        </ControlTemplate>
        """);

    private sealed record Choice(string Name, string Label) { public override string ToString() => Label; }
    private sealed record QuickTrack(Track Track) { public string Label => $"{Track.Title} · {Track.Artist}"; }

    public void RefreshRows()
    {
        if (!expanded || tracks is null) return;
        var choices = new[]
        {
            new Choice("@favorites", Caption("Favorites", "Любимые треки")),
            new Choice("@queue", Caption("Queue", "Очередь")),
            new Choice("@library", Caption("Library", "Музыка"))
        }.Concat(model.State.Lists.Keys.Order().Select(name => new Choice("playlist:" + name, name))).ToArray();
        if (playlist.ItemsSource is not Choice[] existing || !existing.SequenceEqual(choices))
        {
            var key = (playlist.SelectedItem as Choice)?.Name ?? "@favorites";
            playlist.DisplayMemberPath = nameof(Choice.Label); playlist.SelectedValuePath = nameof(Choice.Name);
            playlist.ItemsSource = choices; playlist.SelectedValue = key;
            if (playlist.SelectedIndex < 0) playlist.SelectedIndex = 0;
        }
        var filter = search.Text.Trim();
        var chosen = (playlist.SelectedItem as Choice)?.Name;
        var source = chosen switch
        {
            "@queue" => model.Upcoming,
            "@library" => model.State.Tracks,
            not null when chosen.StartsWith("playlist:", StringComparison.Ordinal) => model.Playlist(chosen[9..]),
            _ => model.State.Tracks.Where(track => model.State.Favorites.Contains(track.Path))
        };
        var rows = source.Where(track => $"{track.Title} {track.Artist} {track.Album}".Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        if (tracks.ItemsSource is null || !displayed.SequenceEqual(rows)) { displayed = rows; tracks.ItemsSource = rows.Select(track => new QuickTrack(track)).ToArray(); }
        if (model.Current is not null) tracks.SelectedValue = model.Current.Path;
        empty.Text = rows.Length == 0 ? Caption("No tracks", "Нет треков") : "";
        empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PlaySelected()
    {
        if (tracks.SelectedItem is QuickTrack option) model.StartTrack(option.Track, displayed);
    }

    public void SetExpanded(bool requested)
    {
        expanded = requested;
        SetGlyph(expansion, expanded ? "⌃" : "⌄");
        if (!expanded && search.IsKeyboardFocusWithin) { Keyboard.ClearFocus(); ApplyStyle(false); }
        popup.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (expanded && model.Settings.Animations)
        {
            popup.RenderTransformOrigin = new Point(.5, 0);
            var transform = new ScaleTransform(1, 1); popup.RenderTransform = transform;
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(155)));
            popup.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(155)));
        }
        RefreshRows();
        Measure();
    }
    internal void InvokeOpenPlayerForSmoke() => ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(openPlayer)).Invoke();

    public void ToggleExpanded() => SetExpanded(!expanded);

    public void UpdatePlayback()
    {
        trackText.Text = model.TransportTitle ?? "SenkifyMH"; trackText.ToolTip = model.TransportTitle;
        artistText.Text = model.TransportArtist ?? Caption("Local music", "Локальная музыка"); artistText.ToolTip = model.TransportArtist;
        SetGlyph(play, model.TransportPlaying ? "Ⅱ" : "▶"); play.Foreground = Accent;
        mix.IsEnabled = repeat.IsEnabled = volume.IsEnabled = !model.VkActive;
        mix.Foreground = model.Settings.Shuffle ? Accent : Muted;
        repeat.Foreground = model.Settings.Repeat == RepeatMode.Off ? Muted : Accent;
        SetGlyph(repeat, model.Settings.Repeat == RepeatMode.One ? "↻¹" : "↻");
        if (!ReferenceEquals(shownArt, model.TransportArt)) { shownArt = model.TransportArt; art.Child = Cover(shownArt, art.Width); }
        UpdatePosition();
    }

    public void UpdatePosition()
    {
        var label = $"{Clock(model.TransportPosition)} / {(model.VkActive && model.TransportDuration <= 0 ? "—" : Clock(model.TransportDuration))}";
        progress.ToolTip = label; detail.Text = label;
        if (DraggingProgress) return;
        syncing = true;
        progress.Maximum = Math.Max(1, model.TransportDuration); progress.Value = model.TransportPosition; progress.IsEnabled = model.TransportCanSeek;
        syncing = false;
    }

    public void UpdateVolume() { syncing = true; volume.Value = model.Settings.Volume; syncing = false; }

    public void ApplySettings()
    {
        scale.ScaleX = scale.ScaleY = Math.Clamp(model.Settings.Scale, .8, 1.6);
        Opacity = Math.Clamp(model.Settings.Opacity, .45, 1);
        ApplyStyle(false);
        SetExpanded(expanded);
        ArrangeOverlay();
    }

    private void ApplyStyle(bool activate)
    {
        if (hwnd == IntPtr.Zero) return;
        var style = Native.GetWindowLong(hwnd, -20);
        style |= 0x80;
        if (activate) style &= ~0x08000000; else style |= 0x08000000;
        if (model.Settings.ClickThrough) style |= 0x20; else style &= ~0x20;
        Native.SetWindowLong(hwnd, -20, style);
    }

    private void Measure()
    {
        layout.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Width = Math.Ceiling(layout.DesiredSize.Width);
        Height = Math.Ceiling(layout.DesiredSize.Height);
    }

    private void ArrangeOverlay()
    {
        if (hwnd == IntPtr.Zero || arranging) return;
        arranging = true;
        try
        {
            var preferred = Forms.Screen.AllScreens.FirstOrDefault(item => item.DeviceName == model.Settings.Monitor) ?? Forms.Screen.PrimaryScreen;
            if (preferred is null) return;
            var bounds = preferred.WorkingArea;
            var settings = model.Settings;
            var free = settings.Dock == "Free" && settings.Left.HasValue && settings.Top.HasValue;
            if (free) bounds = Forms.Screen.FromPoint(new System.Drawing.Point((int)settings.Left!.Value, (int)settings.Top!.Value)).WorkingArea;
            var dpi = Native.GetDpiForWindow(hwnd);
            var pixels = (int)Math.Ceiling(Width * (dpi == 0 ? 1 : dpi / 96d));
            var x = settings.Dock switch
            {
                "Left" => bounds.Left + 8,
                "Right" => bounds.Right - 8 - pixels,
                "Free" when free => (int)settings.Left!.Value,
                _ => bounds.Left + (bounds.Width - pixels) / 2
            };
            var y = free ? (int)settings.Top!.Value : bounds.Top;
            Native.SetWindowPos(hwnd, IntPtr.Zero, Math.Clamp(x, bounds.Left, Math.Max(bounds.Left, bounds.Right - pixels)),
                Math.Clamp(y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - (int)(rowHeight * scale.ScaleY))), 0, 0, 0x0015);
        }
        finally { arranging = false; }
    }

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        if (!Native.GetCursorPos(out var pointer) || !Native.GetWindowRect(hwnd, out var rect)) return;
        draggedFrom = (pointer.X, pointer.Y); dragWindow = (rect.Left, rect.Top);
        Mouse.Capture((IInputElement)sender);
    }

    private void MoveDrag(object sender, MouseEventArgs e)
    {
        if (draggedFrom is not { } start || e.LeftButton != MouseButtonState.Pressed || !Native.GetCursorPos(out var cursor)) return;
        var x = dragWindow.X + cursor.X - start.X;
        var y = dragWindow.Y + cursor.Y - start.Y;
        if (Math.Abs(x - dragWindow.X) + Math.Abs(y - dragWindow.Y) < 3) return;
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0015);
        model.Settings.Dock = "Free"; model.Settings.Left = x; model.Settings.Top = y;
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    { if (draggedFrom is null) return; draggedFrom = null; Mouse.Capture(null); model.MarkDirty(); ArrangeOverlay(); }

    public void CheckFullscreen()
    {
        if (++fullscreenChecks % 3 != 0 || !model.OverlayShown) return;
        var foreground = Native.GetForegroundWindow();
        var detected = false;
        if (model.Settings.HideFullscreen && foreground != hwnd && foreground != IntPtr.Zero && Native.GetWindowRect(foreground, out var rect))
        {
            Native.GetWindowThreadProcessId(foreground, out var pid);
            var bounds = Forms.Screen.FromHandle(foreground).Bounds;
            detected = pid != Environment.ProcessId && (Native.GetWindowLong(foreground, -16) & 0x00C00000) == 0 &&
                rect.Left <= bounds.Left && rect.Top <= bounds.Top && rect.Right >= bounds.Right && rect.Bottom >= bounds.Bottom;
        }
        if (detected == fullscreen) return;
        fullscreen = detected;
        if (fullscreen) Hide(); else Show();
    }
}
