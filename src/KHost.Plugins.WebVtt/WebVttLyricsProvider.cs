using System.Text;
using KHost.Abstractions.Models;
using KHost.Abstractions.Services;
using KHost.Common.Media;

namespace KHost.Plugins.WebVtt;

/// <summary>Hands KHost the words from a .vtt file sitting beside a song (<c>song.mp4</c> +
/// <c>song.vtt</c>).</summary>
/// <remarks>Only plain audio and video files are claimed. A CD+G song's words are its picture, so
/// a .vtt beside one (or beside the audio half of an MP3+G pair) is left alone rather than drawn
/// over it.</remarks>
public sealed class WebVttLyricsProvider : ITimedLyricsProvider
{
    /// <summary>A captions file is a few kilobytes; anything past this is not one.</summary>
    internal const long LargestFile = 1024 * 1024;

    private static readonly HashSet<string> PlainMedia = new(
        MediaFormats.AudioExtensions.Concat(MediaFormats.VideoExtensions),
        StringComparer.OrdinalIgnoreCase);

    /// <param name="plugin">Unused. Taken so an older host, which always hands an extension its
    /// plugin's context, can build this; a current host hands it only to a constructor that asks.</param>
    public WebVttLyricsProvider(IPluginContext plugin)
    {
    }

    /// <summary>For tests: the context is never read.</summary>
    internal WebVttLyricsProvider()
    {
    }

    /// <inheritdoc />
    public bool CanProvide(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !PlainMedia.Contains(Path.GetExtension(filePath)))
            return false;

        if (MediaFormats.FindKaraokeGraphics(filePath) is not null)
            return false;

        return FindVtt(filePath) is not null;
    }

    /// <inheritdoc />
    public async Task<TimedLyrics?> GetTimedLyricsAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (FindVtt(filePath) is not { } vtt) return null;

        var info = new FileInfo(vtt);
        if (info.Length is 0 or > LargestFile) return null;

        var bytes = await File.ReadAllBytesAsync(vtt, cancellationToken).ConfigureAwait(false);
        return VttParser.Parse(Decode(bytes)) is { } document ? VttLayout.Lay(document) : null;
    }

    /// <summary>The .vtt beside <paramref name="mediaPath"/>, matching its name in any case.</summary>
    internal static string? FindVtt(string mediaPath)
    {
        var exact = Path.ChangeExtension(mediaPath, ".vtt");
        if (File.Exists(exact)) return exact;

        // Windows and macOS disks already match names in any case. Only a case-sensitive one
        // (Linux) can hold Song.VTT beside Song.mp4, and only there is the folder listed.
        if (!OperatingSystem.IsLinux()) return null;

        var directory = Path.GetDirectoryName(mediaPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return null;

        var stem = Path.GetFileNameWithoutExtension(mediaPath);
        return Directory.EnumerateFiles(directory, stem + ".*", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            .FirstOrDefault(f => string.Equals(Path.GetExtension(f), ".vtt", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>WebVTT is UTF-8 by definition: read as such, minus a byte-order mark. A byte that is
    /// not valid UTF-8 shows as a replacement character rather than failing the file.</summary>
    internal static string Decode(byte[] bytes)
    {
        var skip = bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip);
    }
}
