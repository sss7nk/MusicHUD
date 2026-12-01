using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MusicHUD.Core;

namespace MusicHUD.App;

internal static class Visual
{
    public static bool Russian;
    public static string Caption(string en, string ru) => Russian ? ru : en;
    public static Brush Background = Brush("#13171E");
    public static Brush Surface = Brush("#1B222C");
    public static Brush Ink = Brush("#EFF4F9");
    public static Brush Muted = Brush("#A0B1C4");
    public static Brush Line = Brush("#333F4C");
    public static Brush Accent = Brush("#83E3F2");
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    public static void SetTheme(Preferences settings, Color? adaptive)
    {
        (Background, Surface, Line) = settings.Theme switch
        {
            "Midnight" => (Brush("#101726"), Brush("#1A2740"), Brush("#33445F")),
            "Slate" => (Brush("#202327"), Brush("#2B3036"), Brush("#484F57")),
            _ => (Brush("#13171E"), Brush("#1B222C"), Brush("#333F4C"))
        };
        try { Accent = adaptive is { } color && settings.Adaptive ? new SolidColorBrush(color) : Brush(settings.Accent); }
        catch (FormatException) { Accent = Brush("#83E3F2"); }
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

    public static Button Button(string text, Action action, string? tooltip = null, bool accent = false)
    {
        var result = new Button
        {
            Content = text,
            Foreground = accent ? Background : Ink,
            Background = accent ? Accent : Surface,
            BorderBrush = accent ? Accent : Line,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 6, 11, 6),
            Margin = new Thickness(0, 0, 5, 0),
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = tooltip ?? text
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = System.Windows.Controls.Button.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, .65));
        template.Triggers.Add(pressed);
        result.Template = template;
        AutomationProperties.SetName(result, tooltip ?? text);
        SetGlyph(result, text);
        result.Click += (_, _) => action();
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
                  <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" /></ControlTemplate></ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                                  Margin="{TemplateBinding Padding}" IsHitTestVisible="False" VerticalAlignment="Center" />
                <Path Data="M 0,0 L 4,4 8,0" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.2" HorizontalAlignment="Right"
                      VerticalAlignment="Center" Margin="0,0,8,0" IsHitTestVisible="False" />
                <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False">
                  <Border MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="{TemplateBinding Background}"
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
        var result = new Grid { Width = size, Height = size, Background = Surface };
        result.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 0,8 L 4,8 7,1 11,15 14,6 18,6"),
            Stroke = Accent,
            StrokeThickness = 2,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(size * .2)
        });
        return result;
    }

    public static UIElement Cover(ImageSource? image, double size)
    {
        if (image is null) return Mark(size);
        return new Image { Source = image, Width = size, Height = size, Stretch = Stretch.UniformToFill };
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
