using NAudio.Wave;

namespace SenkifyMH.Core;

public static class MediaIndex
{
    private static readonly HashSet<string> Formats = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".flac", ".m4a", ".ogg", ".wav" };
    public static bool IsLocalPath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        Path.IsPathFullyQualified(path) && !path.AsSpan(2).Contains(':') && !path.Any(char.IsControl);

    public static bool IsMedia(string path) => IsLocalPath(path) && Formats.Contains(Path.GetExtension(path));

    public static Track? Read(string path, Track? existing = null)
    {
        if (!IsMedia(path)) return null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is 0 or > 2_147_483_648 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            if (existing is not null && existing.ModifiedTicks == info.LastWriteTimeUtc.Ticks && existing.Length == info.Length)
                return existing;
            using var file = TagLib.File.Create(info.FullName);
            var duration = file.Properties.Duration.TotalSeconds;
            if (info.Extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase)) duration = Mp3Duration(info.FullName, duration);
            if (duration <= 0 || !double.IsFinite(duration)) return null;
            var track = new Track(info.FullName, Clean(file.Tag.Title, Path.GetFileNameWithoutExtension(path)),
                Clean(file.Tag.JoinedPerformers, ""), Clean(file.Tag.Album, ""), duration)
            {
                AddedUtc = existing?.AddedUtc ?? DateTime.UtcNow,
                ModifiedTicks = info.LastWriteTimeUtc.Ticks,
                Length = info.Length
            };
            return existing?.Edited == true ? track with { Title = existing.Title, Artist = existing.Artist, Album = existing.Album, Edited = true } : track;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            TagLib.CorruptFileException or TagLib.UnsupportedFormatException or OverflowException)
        { return null; }
    }

    public static IEnumerable<string> Enumerate(string folder) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            MaxRecursionDepth = 32,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        }).Where(IsMedia)
        : [];


    private static double Mp3Duration(string path, double fallback)
    {
        using var stream = File.OpenRead(path);
        Span<byte> tag = stackalloc byte[10];
        var read = stream.ReadAtLeast(tag, tag.Length, throwOnEndOfStream: false);
        if (read != tag.Length) return fallback;
        var startsWithId3 = tag[..3].SequenceEqual("ID3"u8) && (tag[6] | tag[7] | tag[8] | tag[9]) < 128;
        var offset = startsWithId3 ? 10L + (tag[6] << 21) + (tag[7] << 14) + (tag[8] << 7) + tag[9] : 0L;
        if (startsWithId3 && tag[3] == 4 && (tag[5] & 16) != 0) offset += 10;
        if (offset >= stream.Length) return fallback;
        stream.Position = offset;
        var scan = new byte[(int)Math.Min(8192, stream.Length - offset)];
        read = stream.ReadAtLeast(scan, scan.Length, throwOnEndOfStream: false);
        using var header = new MemoryStream(scan, 0, read, writable: false);
        try
        {
            var frame = Mp3Frame.LoadFromStream(header);
            if (frame is not null && XingHeader.LoadXingHeader(frame) is { Frames: > 0 } xing && xing.Frames <= stream.Length / 4)
                return (double)xing.Frames * frame.SampleCount / frame.SampleRate;
        }
        catch (Exception ex) when (ex is IOException or IndexOutOfRangeException) { }
        return fallback;
    }

    private static string Clean(string? value, string fallback)
    {
        var text = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return new string(text.Where(c => !char.IsControl(c)).Take(500).ToArray());
    }
}
