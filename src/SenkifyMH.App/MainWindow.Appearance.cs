using System;
using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SenkifyMH.App;

internal sealed partial class MainWindow
{
    private bool ChooseWallpaper()
    {
        var dialog = new OpenFileDialog { Filter = "PNG, JPEG, BMP, GIF, TIFF|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog(this) != true) return false;
        try { ApplyWallpaper(dialog.FileName); return true; }
        catch (Exception ex) when (IsInputError(ex) || ex is NotSupportedException)
        {
            InputError();
            return false;
        }
    }

    internal void ApplyWallpaper(string path)
    {
        var stage = WallpaperPath + ".tmp";
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > 40 * 1024 * 1024) throw new InvalidDataException();
            var dimensions = BitmapDecoder.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            var portrait = dimensions.PixelHeight > dimensions.PixelWidth;
            if (Math.Max(dimensions.PixelWidth, dimensions.PixelHeight) > 16000) throw new InvalidDataException();
            input.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = input;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (portrait) bitmap.DecodePixelHeight = Math.Min(1920, dimensions.PixelHeight);
            else bitmap.DecodePixelWidth = Math.Min(1920, dimensions.PixelWidth);
            bitmap.EndInit();
            bitmap.Freeze();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = File.Create(stage)) encoder.Save(output);
            File.Move(stage, WallpaperPath, true);
            wallpaperSource = bitmap;
            model.Settings.Appearance.Wallpaper = true;
            model.MarkDirty();
            UpdateBackdrop();
        }
        finally
        {
            try { File.Delete(stage); } catch (IOException) { }
        }
    }

    internal void ResetAppearance()
    {
        var settings = model.Settings;
        settings.Theme = "Monochrome";
        settings.Accent = "#F2F2F2";
        settings.Adaptive = false;
        settings.Animations = true;
        settings.Appearance = new();
        model.SettingsChanged(true);
    }
}
