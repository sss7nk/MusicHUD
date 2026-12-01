namespace SenkifyMH.Core;

public sealed class Appearance
{
    public string Background { get; set; } = "";
    public string Surface { get; set; } = "";
    public string Sidebar { get; set; } = "";
    public string Text { get; set; } = "";
    public bool SidebarCompact { get; set; }
    public double SidebarOpacity { get; set; } = .98;
    public double ContentOpacity { get; set; } = .88;
    public bool Wallpaper { get; set; }
    public double WallpaperOpacity { get; set; } = .42;
    public double WallpaperBlur { get; set; } = 8;
    public string WallpaperFit { get; set; } = "Fill";
    public string WallpaperPosition { get; set; } = "Center";
    public bool Waves { get; set; } = true;
    public double WaveIntensity { get; set; } = .45;
}
