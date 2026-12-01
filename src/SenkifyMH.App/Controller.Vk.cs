using System;
using System.Windows.Media.Imaging;
using SenkifyMH.Core;

namespace SenkifyMH.App;

internal sealed partial class Controller
{
    private VkPlayback? vk;
    private BitmapImage? vkArt;
    private bool switchingToLocal;

    public bool VkActive => vk is not null;
    public string? TransportTitle => vk?.Title ?? Current?.Title;
    public string? TransportArtist => vk is null ? Current?.Artist : $"{vk.Artist}{(vk.Artist.Length > 0 ? " · " : "")}VK";
    public bool TransportPlaying => vk?.Playing ?? Playing;
    public double TransportPosition => vk?.Position ?? Position;
    public double TransportDuration => vk?.Duration ?? Duration;
    public bool TransportCanSeek => TransportDuration > 0 && (vk?.CanSeek ?? true);
    public BitmapSource? TransportArt => vk is null ? Art : vkArt;

    public void ToggleTransport()
    {
        if (VkActive) _ = main.ControlVk("toggle");
        else TogglePlay();
    }

    public void MoveTransport(int direction)
    {
        if (VkActive) _ = main.ControlVk(direction < 0 ? "previous" : "next");
        else Move(direction);
    }

    public void SeekTransport(double value)
    {
        if (!VkActive) Seek(value);
        else if (TransportCanSeek) _ = main.SeekVk(Math.Clamp(value / TransportDuration, 0, 1));
    }

    internal void UpdateVk(VkPlayback? snapshot)
    {
        if (exiting) return;
        if (switchingToLocal)
        {
            if (snapshot?.Playing == true) return;
            switchingToLocal = false;
        }
        if (snapshot?.Playing != true && vk is null) return;
        bool repaint = vk?.Title != snapshot?.Title || vk?.Artist != snapshot?.Artist ||
            vk?.Playing != snapshot?.Playing || vk?.Cover != snapshot?.Cover;
        if (vk?.Cover != snapshot?.Cover) vkArt = LoadVkCover(snapshot?.Cover);
        vk = snapshot;

        if (vk?.Playing == true && Playing)
        {
            audio.Pause();
            MarkDirty();
        }
        if (repaint)
        {
            main.UpdatePlayback();
            overlay.UpdatePlayback();
        }
        RefreshPosition();
    }

    private void LeaveVkForLocal()
    {
        if (vk is null) return;
        switchingToLocal = vk.Playing;
        vk = null;
        vkArt = null;
        if (switchingToLocal) _ = main.ControlVk("pause");
    }

    private static BitmapImage? LoadVkCover(Uri? cover)
    {
        if (cover is null) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = cover;
            image.DecodePixelWidth = 144;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.EndInit();
            return image;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.IO.IOException)
        { return null; }
    }
}
