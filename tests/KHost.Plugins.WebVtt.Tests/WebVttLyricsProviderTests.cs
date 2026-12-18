using System.Text;
using Microsoft.Extensions.Logging;

namespace KHost.Plugins.WebVtt.Tests;

public sealed class WebVttLyricsProviderTests : IDisposable
{
    private const string Vtt = "WEBVTT\n\n00:01.000 --> 00:03.000\nHello <00:02.000>world";

    private readonly string _dir = Directory.CreateTempSubdirectory("khost-vtt-test-").FullName;
    private readonly WebVttLyricsProvider _provider = new();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Touch(string name, string content = "")
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void AVideoSongWithAVttBesideIt_IsClaimed()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", Vtt);

        Assert.True(_provider.CanProvide(song));
    }

    [Fact]
    public void ASongWithNoVtt_IsNotClaimed()
        => Assert.False(_provider.CanProvide(Touch("Song.mp4")));

    [Fact]
    public void AnotherFormatsLyricsFile_IsNotClaimed()
    {
        Touch("Song.lrc", "[00:01.00]Hello");

        Assert.False(_provider.CanProvide(Touch("Song.mp4")));
    }

    // A CD+G song's words are its picture; drawing a .vtt over it would show them twice.
    [Fact]
    public void TheAudioHalfOfAnMp3PlusG_IsNotClaimed()
    {
        var song = Touch("Song.mp3");
        Touch("Song.cdg");
        Touch("Song.vtt", Vtt);

        Assert.False(_provider.CanProvide(song));
    }

    [Fact]
    public async Task TheWordsComeFromTheVtt()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", Vtt);

        var lyrics = await _provider.GetTimedLyricsAsync(song);

        Assert.NotNull(lyrics);
        Assert.Equal("Hello world", string.Concat(lyrics.Pages[0].Lines[0].Syllables.Select(s => s.Text)));
    }

    [Fact]
    public async Task AFileNotStartingWithWebvtt_GivesNull()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", "00:01.000 --> 00:03.000\nHello");

        Assert.Null(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task AVttWithNoCues_GivesNull()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", "WEBVTT\n\nNOTE nothing sung");

        Assert.Null(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task ASongWithNoVtt_GivesNull()
        => Assert.Null(await _provider.GetTimedLyricsAsync(Touch("Song.mp4")));

    [Fact]
    public async Task ABomOnTheFile_IsStripped()
    {
        var song = Touch("Song.mp4");
        File.WriteAllBytes(Path.Combine(_dir, "Song.vtt"), [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Vtt)]);

        Assert.NotNull(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task AUtf16File_IsRead()
    {
        var song = Touch("Song.mp4");
        File.WriteAllBytes(Path.Combine(_dir, "Song.vtt"), [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Vtt)]);

        var lyrics = await _provider.GetTimedLyricsAsync(song);

        Assert.Equal("Hello world", string.Concat(lyrics!.Pages[0].Lines[0].Syllables.Select(s => s.Text)));
    }

    [Fact]
    public async Task AFileThatCannotBeRead_GivesNull_AndLogsAWarning()
    {
        // Another program holding the file open with no sharing: the read fails.
        if (!OperatingSystem.IsWindows()) return;

        var song = Touch("Song.mp4");
        var vtt = Touch("Song.vtt", Vtt);
        var log = new ListLogger<WebVttLyricsProvider>();
        var provider = new WebVttLyricsProvider(null!, log);

        using (new FileStream(vtt, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Null(await provider.GetTimedLyricsAsync(song));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(song, entry.Message);
    }

    [Fact]
    public async Task ACancelledRead_IsNotSwallowed()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", Vtt);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _provider.GetTimedLyricsAsync(song, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task NonAsciiText_SurvivesTheRoundTrip()
    {
        var song = Touch("Song.mp4");
        File.WriteAllBytes(Path.Combine(_dir, "Song.vtt"), Encoding.UTF8.GetBytes("WEBVTT\n\n00:01.000 --> 00:02.000\nCafé 日本語 🎤"));

        var lyrics = await _provider.GetTimedLyricsAsync(song);

        Assert.Equal("Café 日本語 🎤", string.Concat(lyrics!.Pages[0].Lines[0].Syllables.Select(s => s.Text)));
    }
}
