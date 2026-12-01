using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SenkifyMH.Core;

namespace SenkifyMH.App;

internal static class Visual
{
    public static bool Russian;
    public static string Caption(string en, string ru) => Russian ? ru : en;
    public static Brush Background = Brush("#111111");
    public static Brush Surface = Brush("#202020");
    public static Brush SidebarInk = Brush("#292929");
    public static Brush Ink = Brush("#F2F2F2");
    public static Brush Muted = Brush("#BCBCBC");
    public static Brush Line = Brush("#383838");
    public static Brush Accent = Brush("#F2F2F2");
    public static Brush OnAccent = Brushes.Black;
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    public static bool IsHexColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color[1..].All(Uri.IsHexDigit);

    public static void SetTheme(Preferences settings, Color? adaptive)
    {
        var palette = settings.Theme switch
        {
            "Midnight" => ("#101726", "#1A2740", "#263653"),
            "Slate" => ("#202327", "#2B3036", "#39434D"),
            "Graphite" => ("#13171E", "#1B222C", "#2C3745"),
            _ => ("#111111", "#202020", "#292929")
        };
        var appearance = settings.Appearance;
        Color Pick(string value, string fallback) => Brush(IsHexColor(value) ? value : fallback).Color;
        var text = Pick(appearance.Text, "#F2F2F2");
        var background = Readable(Pick(appearance.Background, palette.Item1), text, 7);
        var surface = Readable(Pick(appearance.Surface, palette.Item2), text, 5);
        var sidebar = Readable(Pick(appearance.Sidebar, palette.Item3), text, 6);
        var accent = adaptive is { } color && settings.Adaptive ? color : Pick(settings.Accent, "#F2F2F2");
        Accent = new SolidColorBrush(Readable(accent, background, 3));
        OnAccent = Ratio(((SolidColorBrush)Accent).Color, Colors.Black) >= 4.5 ? Brushes.Black : Brushes.White;
        Background = new SolidColorBrush(background);
        Surface = new SolidColorBrush(surface);
        SidebarInk = new SolidColorBrush(sidebar);
        Ink = new SolidColorBrush(text);
        Line = new SolidColorBrush(Mix(background, text, .17));
        Muted = new SolidColorBrush(Readable(Mix(text, background, .26), background, 4.5));
    }

    private static Color Readable(Color color, Color text, double minimum)
    {
        var toward = Ratio(Colors.Black, text) > Ratio(Colors.White, text) ? Colors.Black : Colors.White;
        if (Ratio(toward, text) < minimum) return toward;
        for (var i = 0; i < 16 && Ratio(color, text) < minimum; i++)
            color = Mix(color, toward, .24);
        return color;
    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    private static double Ratio(Color a, Color b)
    {
        static double Linear(byte channel)
        {
            var v = channel / 255.0;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Luminance(Color color) => .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        var x = Luminance(a);
        var y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    public static TextBlock Text(string text, double size = 14, Brush? foreground = null, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = foreground ?? Ink,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    public static Button Button(string text, Action? action = null, string? tooltip = null, bool accent = false)
    {
        var result = new Button
        {
            Content = text,
            Foreground = accent ? OnAccent : Ink,
            Background = accent ? Accent : Surface,
            BorderBrush = accent ? Accent : Line,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 6, 11, 6),
            Margin = new Thickness(0, 0, 5, 0),
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = tooltip ?? text
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
        template.Triggers.Add(hover);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
        template.Triggers.Add(focus);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45));
        template.Triggers.Add(disabled);
        var pressed = new Trigger { Property = System.Windows.Controls.Button.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, .65));
        template.Triggers.Add(pressed);
        result.Template = template;
        AutomationProperties.SetName(result, tooltip ?? text);
        SetGlyph(result, text);
        if (action is not null) result.Click += (_, _) => action();
        return result;
    }


    public static void SetGlyph(Button button, string glyph)
    {
        var geometry = glyph switch
        {
            "▶" => "M 3,1 L 13,7 3,13 Z",
            "Ⅱ" => "M 3,1 L 5.5,1 5.5,13 3,13 Z M 8.5,1 L 11,1 11,13 8.5,13 Z",
            "⏮" => "M 2,1 L 4,1 4,13 2,13 Z M 12,1 L 4,7 12,13 Z",
            "⏭" => "M 10,1 L 12,1 12,13 10,13 Z M 2,1 L 10,7 2,13 Z",
            "↗" => "M 4,3 L 11,3 11,10 M 11,3 L 3,11",
            "⌄" => "M 2,4 L 7,9 12,4",
            "⌃" => "M 2,9 L 7,4 12,9",
            "⤨" => "M 1,3 C 5,3 6,11 11,11 L 13,11 M 11,9 L 13,11 11,13 M 1,11 C 5,11 6,3 11,3 L 13,3 M 11,1 L 13,3 11,5",
            "↻" or "↻¹" => "M 2,5 L 2,4 Q 2,2 4,2 L 12,2 M 10,0 L 12,2 10,4 M 12,9 L 12,10 Q 12,12 10,12 L 2,12 M 4,10 L 2,12 4,14",
            "♡" or "♥" => "M 7,12 C 6,11 1,7.5 1,4.2 C 1,1 5.1,0 7,3 C 8.9,0 13,1 13,4.2 C 13,7.5 8,11 7,12 Z",
            _ => null
        };
        if (geometry is null) { button.Content = glyph; return; }
        var filled = glyph is "▶" or "Ⅱ" or "⏮" or "⏭" or "♥";
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Width = 13,
            Height = 13
        };
        icon.SetBinding(filled ? System.Windows.Shapes.Shape.FillProperty : System.Windows.Shapes.Shape.StrokeProperty,
            new System.Windows.Data.Binding(nameof(button.Foreground)) { Source = button });
        if (glyph != "↻¹") { button.Content = icon; return; }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon); row.Children.Add(Text("1", 9, Accent)); button.Content = row;
    }


    private static ControlTemplate? choiceTemplate;
    public static void StyleChoice(ComboBox choice)
    {
        choice.Background = Surface;
        choice.Foreground = Ink;
        choice.BorderBrush = Line;
        choice.BorderThickness = new Thickness(1);
        choice.MinHeight = 24;
        choice.Padding = new Thickness(7, 2, 20, 2);
        choice.Template = choiceTemplate ??= (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
              <Grid>
                <ToggleButton IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}" Focusable="False"
                              Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
                  <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border CornerRadius="7" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" /></ControlTemplate></ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                                  Margin="{TemplateBinding Padding}" IsHitTestVisible="False" VerticalAlignment="Center" />
                <Path Data="M 0,0 L 4,4 8,0" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.2" HorizontalAlignment="Right"
                      VerticalAlignment="Center" Margin="0,0,8,0" IsHitTestVisible="False" />
                <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False">
                  <Border CornerRadius="7" Padding="2" MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="{TemplateBinding Background}"
                          BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
                    <ScrollViewer><ItemsPresenter /></ScrollViewer>
                  </Border>
                </Popup>
              </Grid>
            </ControlTemplate>
            """);
        var item = new Style(typeof(ComboBoxItem));
        item.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        item.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        choice.ItemContainerStyle = item;
    }

    public static Grid Mark(double size)
    {
        var result = new Grid { Width = size, Height = size };
        result.Children.Add(new Border { Background = Surface, CornerRadius = new CornerRadius(size * .26) });
        result.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M2,5 C5,1 9,1 13,4 M2,8 C5,4 9,11 14,7 M3,11 C7,14 11,14 14,10"),
            Stroke = Accent,
            StrokeThickness = Math.Max(1.15, size * .055),
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(size * .19)
        });
        return result;
    }

    public static UIElement Cover(ImageSource? image, double size) => image is null ? Mark(size) : new Border
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size * .22),
        Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill }
    };

    public static void StyleInput(TextBox input)
    {
        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        frame.AppendChild(host);
        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = frame };
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
        template.Triggers.Add(focus);
        input.Template = template;
    }

    public static void ApplyControls(ResourceDictionary resources)
    {
        var menu = new Style(typeof(ContextMenu));
        menu.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
        menu.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        menu.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
        resources[typeof(ContextMenu)] = menu;
        var item = new Style(typeof(MenuItem));
        item.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        item.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 6, 12, 6)));
        resources[typeof(MenuItem)] = item;
        resources[SystemColors.HighlightBrushKey] = Accent;
        resources[SystemColors.HighlightTextBrushKey] = OnAccent;
        resources[SystemColors.WindowBrushKey] = Surface;
        resources[SystemColors.WindowTextBrushKey] = Ink;
        var check = new Style(typeof(CheckBox));
        check.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        resources[typeof(CheckBox)] = check;
        var scrollbar = new Style(typeof(ScrollBar));
        scrollbar.Setters.Add(new Setter(Control.ForegroundProperty, FadeBrush(Ink, .43)));
        scrollbar.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
              <Grid Background="Transparent">
                <Track x:Name="PART_Track" IsDirectionReversed="true">
                  <Track.Thumb>
                    <Thumb Background="{TemplateBinding Foreground}" MinWidth="8" MinHeight="16">
                      <Thumb.Template>
                        <ControlTemplate TargetType="Thumb">
                          <Border Margin="1" CornerRadius="4" Background="{TemplateBinding Background}" />
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton x:Name="Decrease" Command="ScrollBar.PageUpCommand" Background="Transparent" BorderThickness="0" Opacity="0" Focusable="False" />
                  </Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton x:Name="Increase" Command="ScrollBar.PageDownCommand" Background="Transparent" BorderThickness="0" Opacity="0" Focusable="False" />
                  </Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property="Orientation" Value="Horizontal">
                  <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False" />
                  <Setter TargetName="Decrease" Property="Command" Value="ScrollBar.PageLeftCommand" />
                  <Setter TargetName="Increase" Property="Command" Value="ScrollBar.PageRightCommand" />
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """)));
        resources[typeof(ScrollBar)] = scrollbar;

        static Brush FadeBrush(Brush color, double opacity)
        {
            var result = color.Clone();
            result.Opacity = opacity;
            return result;
        }
    }

    public static BitmapSource? LoadCover(Track? track)
    {
        if (track is null) return null;
        try
        {
            using var media = TagLib.File.Create(track.Path);
            var data = media.Tag.Pictures.FirstOrDefault()?.Data;
            if (data is null || data.Count > 6_000_000) return null;
            using var stream = new MemoryStream(data.Data);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 140;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or
            InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        { return null; }
    }

    public static Color? CoverAccent(BitmapSource? image)
    {
        if (image is null) return null;
        var scale = new TransformedBitmap(image, new ScaleTransform(1d / image.PixelWidth, 1d / image.PixelHeight));
        var rgb = new FormatConvertedBitmap(scale, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[4];
        rgb.CopyPixels(new Int32Rect(0, 0, 1, 1), pixels, 4, 0);
        return Color.FromRgb((byte)(135 + pixels[2] * .47), (byte)(135 + pixels[1] * .47), (byte)(135 + pixels[0] * .47));
    }

    public static string Clock(double seconds) => TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 3_600_000))
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
}
