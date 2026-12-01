using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using SenkifyMH.Core;

namespace SenkifyMH.App;

internal sealed class TrackImage : ContentControl
{
    private static readonly SemaphoreSlim DecodeSlots = new(2);
    private static readonly Dictionary<(string Path, long Modified), BitmapSource?> Cache = new();
    private const int CacheSize = 128;
    private Track? requested;

    public TrackImage()
    {
        Width = Height = 26;
        Margin = new Thickness(5, 0, 0, 0);
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        Loaded += (_, _) => RenderTrack();
        DataContextChanged += (_, _) => { if (IsLoaded) RenderTrack(); };
    }

    private async void RenderTrack()
    {
        requested = DataContext as Track;
        var size = Math.Min(Width, Height);
        Content = Visual.Mark(size);
        if (requested is not { } track) return;
        var key = (track.Path, track.ModifiedTicks);
        if (Cache.TryGetValue(key, out var cached))
        {
            if (cached is not null) Content = Visual.Cover(cached, size);
            return;
        }

        await DecodeSlots.WaitAsync();
        try
        {
            if (!ReferenceEquals(requested, track) || !IsLoaded) return;
            if (!Cache.TryGetValue(key, out var image))
            {
                image = await Task.Run(() => Visual.LoadCover(track));
                if (Cache.Count >= CacheSize) Cache.Clear();
                Cache[key] = image;
            }
            if (image is not null && ReferenceEquals(requested, track) && IsLoaded) Content = Visual.Cover(image, size);
        }
        finally { DecodeSlots.Release(); }
    }
}
