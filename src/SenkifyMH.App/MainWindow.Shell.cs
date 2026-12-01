using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.IO;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class MainWindow
{
    private Border chrome = null!, tint = null!, sidebar = null!;
    private Image wallpaper = null!;
    private BitmapImage? wallpaperSource;
    private FrameworkElement waves = null!;
    private Button maximize = null!;
    private ScrollViewer? settingsScroll;
    private string WallpaperPath => Path.Combine(model.DataFolder, "wallpaper.png");

    private void InstallChrome()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 42,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });
        SourceInitialized += (_, _) => SetChromeColors(this);
        StateChanged += (_, _) => SyncChrome();
    }

    private static void SetChromeColors(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        var hwnd = new WindowInteropHelper(window).Handle;
        int round = 2, noBorder = unchecked((int)0xfffffffe);
        int caption = ColorRef((SolidColorBrush)Visual.Background), text = ColorRef((SolidColorBrush)Ink);
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));

        static int ColorRef(SolidColorBrush brush) => brush.Color.R | brush.Color.G << 8 | brush.Color.B << 16;
    }

    private static void StyleDialog(Window window)
    {
        window.Background = Visual.Background;
        window.Foreground = Ink;
        ApplyControls(window.Resources);
        window.SourceInitialized += (_, _) => SetChromeColors(window);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private FrameworkElement CaptionBar()
    {
        var row = new DockPanel { Height = 42, Background = Brushes.Transparent };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 5, 0) };
        controls.Children.Add(CaptionButton("−", Caption("Minimize", "Свернуть"), () => SystemCommands.MinimizeWindow(this)));
        maximize = CaptionButton("□", "", () =>
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        });
        controls.Children.Add(maximize);
        controls.Children.Add(CaptionButton("×", Caption("Close", "Закрыть"), () => SystemCommands.CloseWindow(this)));
        Put(row, controls, Dock.Right);
        row.Children.Add(new Border { Background = Brushes.Transparent });
        return row;

        Button CaptionButton(string glyph, string name, Action action)
        {
            var button = Visual.Button(glyph, action, name);
            button.Width = 36;
            button.MinHeight = 29;
            button.FontSize = 17;
            button.Margin = new Thickness(1, 0, 1, 0);
            button.Padding = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            return button;
        }
    }

    private void SyncChrome()
    {
        if (chrome is null || maximize is null) return;
        bool full = WindowState == WindowState.Maximized;
        chrome.Margin = full ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        maximize.Content = full ? "❐" : "□";
        var label = full ? Caption("Restore", "Восстановить") : Caption("Maximize", "Развернуть");
        maximize.ToolTip = label;
        AutomationProperties.SetName(maximize, label);
    }

    private Border Sidebar()
    {
        var compact = model.Settings.Appearance.SidebarCompact;
        var list = new StackPanel();
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(5, 5, 0, 18) };
        brand.Children.Add(Mark(32));
        if (!compact)
        {
            var name = Text("SenkifyMH", 18, Ink, true);
            name.Margin = new Thickness(7, 0, 0, 0);
            brand.Children.Add(name);
        }
        list.Children.Add(brand);
        Tab("home", "Home", "Главная", "M2,8 L8,2 14,8 M4,7 L4,14 12,14 12,7 M7,14 L7,10 9,10 9,14");
        Tab("library", "Library", "Музыка", "M6,12 L6,4 14,2 14,10 M6,12 A2,2 0 1 1 2,12 A2,2 0 1 1 6,12 M14,10 A2,2 0 1 1 10,10 A2,2 0 1 1 14,10");
        Tab("favorites", "Favorites", "Любимые", "M8,13 C4,10 1,7 1.5,4.7 C2,1.5 6,1.1 8,4 C10,1.1 14,1.5 14.5,4.7 C15,7 12,10 8,13 Z");
        Tab("playlists", "Playlists", "Плейлисты", "M2,4 L14,4 M2,8 L11,8 M2,12 L8,12");
        Tab("vk", "VK Music", "VK Музыка", "M3,7 L5,7 8,4 8,12 5,9 3,9 Z M11,5 Q15,8 11,11");
        Tab("import", "Import", "Импорт", "M8,1 L8,10 M5,7 L8,10 11,7 M3,10 L3,14 13,14 13,10");
        Tab("settings", "Settings", "Настройки", "M2,4 L14,4 M2,8 L14,8 M2,12 L14,12 M5,2 L5,6 M10,6 L10,10 M7,10 L7,14");
        var collapseLabel = compact ? Caption("Expand sidebar", "Развернуть меню") : Caption("Collapse sidebar", "Свернуть меню");
        var collapse = Visual.Button(compact ? "»" : "«", () =>
        {
            model.Settings.Appearance.SidebarCompact = !compact;
            model.MarkDirty();
            Rebuild();
        }, collapseLabel);
        collapse.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        collapse.Width = 33;
        collapse.Margin = new Thickness(1, 8, 0, 0);
        var nav = new DockPanel();
        Put(nav, collapse, Dock.Bottom);
        nav.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return new Border
        {
            Width = compact ? 62 : 174,
            Margin = new Thickness(12, 0, 4, 8),
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(compact ? 8 : 10),
            Child = nav
        };

        void Tab(string key, string en, string ru, string geometry)
        {
            var caption = Caption(en, ru);
            var button = Visual.Button(caption, () => Go(key), caption);
            button.HorizontalContentAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            button.MinHeight = 38;
            button.Margin = new Thickness(0, 1, 0, 3);
            button.Padding = new Thickness(compact ? 4 : 10, 5, compact ? 4 : 10, 5);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(geometry),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.35,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children[0].SetValue(System.Windows.Shapes.Shape.StrokeProperty, Ink);
            if (!compact)
                content.Children.Add(new TextBlock { Text = caption, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            button.Content = content;
            navigation[key] = button;
            list.Children.Add(button);
        }
    }

    private Grid Backdrop()
    {
        var layered = new Grid { ClipToBounds = true, Background = Background, };
        wallpaper = new Image { IsHitTestVisible = false };
        layered.Children.Add(wallpaper);
        tint = new Border { IsHitTestVisible = false };
        layered.Children.Add(tint);
        waves = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,203 C182,70 257,337 440,160 C623,-17 701,41 950,156 M0,223 C192,91 267,357 450,180 C633,3 711,61 950,176 M0,243 C202,112 277,377 460,200 C643,23 721,81 950,196"),
            Stretch = Stretch.Fill,
            Width = 940,
            Height = 237,
            StrokeThickness = 1.05,
            Stroke = Ink,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 83, -82, 0),
            IsHitTestVisible = false
        };
        layered.Children.Add(waves);
        return layered;
    }

    private void UpdateBackdrop()
    {
        var look = model.Settings.Appearance;
        sidebar.Background = Fade(SidebarInk, Math.Clamp(look.SidebarOpacity, .68, 1));
        if (look.Wallpaper && wallpaperSource is null && File.Exists(WallpaperPath))
        {
            try
            {
                using var input = File.OpenRead(WallpaperPath);
                wallpaperSource = new BitmapImage();
                wallpaperSource.BeginInit();
                wallpaperSource.StreamSource = input;
                wallpaperSource.CacheOption = BitmapCacheOption.OnLoad;
                wallpaperSource.EndInit();
                wallpaperSource.Freeze();
            }
            catch (Exception ex) when (IsInputError(ex) || ex is NotSupportedException) { wallpaperSource = null; }
        }
        wallpaper.Source = look.Wallpaper ? wallpaperSource : null;
        wallpaper.Opacity = Math.Clamp(look.WallpaperOpacity, 0, .85);
        var blur = Math.Clamp(look.WallpaperBlur, 0, 24);
        wallpaper.Effect = wallpaper.Source is not null && blur > 0 ? new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance } : null;
        wallpaper.Stretch = look.WallpaperFit switch { "Fit" => Stretch.Uniform, "Stretch" => Stretch.Fill, _ => Stretch.UniformToFill };
        wallpaper.HorizontalAlignment = look.WallpaperPosition switch { "Left" => HorizontalAlignment.Left, "Right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
        wallpaper.VerticalAlignment = look.WallpaperPosition switch { "Top" => VerticalAlignment.Top, "Bottom" => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        tint.Background = Fade(Background, wallpaper.Source is null ? 1 : Math.Clamp(look.ContentOpacity, .63, 1));
        waves.Visibility = look.Waves ? Visibility.Visible : Visibility.Collapsed;
        waves.Opacity = Math.Clamp(look.WaveIntensity, 0, 1) * .17;
    }

    private static Brush Fade(Brush brush, double opacity)
    {
        var tinted = brush.Clone();
        tinted.Opacity = opacity;
        return tinted;
    }
}
