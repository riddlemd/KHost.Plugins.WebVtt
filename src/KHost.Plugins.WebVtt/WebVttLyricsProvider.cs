using KHost.Abstractions.Models;
using KHost.Abstractions.Services;
using KHost.Common.Lyrics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KHost.Plugins.WebVtt;

/// <summary>Hands KHost the words from a .vtt file sitting beside a song (<c>song.mp4</c> +
/// <c>song.vtt</c>).</summary>
/// <remarks>Only plain audio and video files are claimed. A CD+G song's words are its picture, so
/// a .vtt beside one (or beside the audio half of an MP3+G pair) is left alone rather than drawn
/// over it. Finding, size-capping and decoding the file follow KHost.Common's
/// <see cref="LyricSidecar"/> and <see cref="LyricText"/>, the rules every lyrics-file plugin shares.</remarks>
public sealed class WebVttLyricsProvider : ITimedLyricsProvider
{
    internal const string Extension = ".vtt";

    private readonly ILogger<WebVttLyricsProvider> _logger;

    /// <param name="plugin">Unused. Taken so an older host, which always hands an extension its
    /// plugin's context, can build this; a current host hands it only to a constructor that asks.</param>
    /// <param name="logger">Where a file that cannot be read is reported.</param>
    public WebVttLyricsProvider(IPluginContext plugin, ILogger<WebVttLyricsProvider> logger)
    {
        _logger = logger;
    }

    /// <summary>For tests: the context is never read and nothing is logged.</summary>
    internal WebVttLyricsProvider() : this(null!, NullLogger<WebVttLyricsProvider>.Instance)
    {
    }

    /// <inheritdoc />
    public bool CanProvide(string filePath) => LyricSidecar.Find(filePath, Extension) is not null;

    /// <inheritdoc />
    /// <remarks>Never throws for what is in the file, or for a file that cannot be read: the song
    /// plays without words, and the reason is logged as a warning. Cancellation is passed on.</remarks>
    public async Task<TimedLyrics?> GetTimedLyricsAsync(string filePath, CancellationToken cancellationToken = default)
    {
        try
        {
            if (LyricSidecar.Find(filePath, Extension) is not { } vtt) return null;

            var bytes = await LyricSidecar.ReadAsync(vtt, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (bytes is null) return null;

            return VttParser.Parse(LyricText.Decode(bytes)) is { } document ? VttLayout.Lay(document) : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read the WebVTT lyrics for '{FilePath}'", filePath);
            return null;
        }
    }
}
