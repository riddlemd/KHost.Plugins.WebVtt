using System.Text;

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
    public void AnAudioSong_IsClaimedToo()
    {
        var song = Touch("Song.mp3");
        Touch("Song.vtt", Vtt);

        Assert.True(_provider.CanProvide(song));
    }

    [Fact]
    public void ASongWithNoVtt_IsNotClaimed()
        => Assert.False(_provider.CanProvide(Touch("Song.mp4")));

    [Fact]
    public void AVttForAnotherSong_IsNotClaimed()
    {
        Touch("Other.vtt", Vtt);

        Assert.False(_provider.CanProvide(Touch("Song.mp4")));
    }

    [Fact]
    public void ABlankOrNullPath_IsNotClaimed()
    {
        Assert.False(_provider.CanProvide(""));
        Assert.False(_provider.CanProvide(null!));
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
    public void ACdgOrZip_IsNotClaimed()
    {
        Touch("Song.vtt", Vtt);

        Assert.False(_provider.CanProvide(Touch("Song.cdg")));
        Assert.False(_provider.CanProvide(Touch("Song.zip")));
    }

    [Fact]
    public void AnotherPluginsContainer_IsNotClaimed()
    {
        Touch("Song.vtt", Vtt);

        Assert.False(_provider.CanProvide(Touch("Song.kfn")));
    }

    [Fact]
    public void TheVttItself_IsNotClaimedAsASong()
    {
        Touch("Song.vtt", Vtt);

        Assert.False(_provider.CanProvide(Path.Combine(_dir, "Song.vtt")));
    }

    [Fact]
    public void ADifferentCaseOfTheExtension_IsClaimed()
    {
        // Windows and macOS match names in any case; Linux lists the folder to do the same.
        Touch("Song.VTT", Vtt);

        Assert.True(_provider.CanProvide(Touch("Song.MP4")));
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
    public async Task AnEmptyVtt_GivesNull()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt");

        Assert.Null(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task ASongWithNoVtt_GivesNull()
        => Assert.Null(await _provider.GetTimedLyricsAsync(Touch("Song.mp4")));

    [Fact]
    public async Task AFileOverTheSizeCap_GivesNull()
    {
        var song = Touch("Song.mp4");
        Touch("Song.vtt", Vtt + "\n\nNOTE " + new string('x', (int)WebVttLyricsProvider.LargestFile));

        Assert.Null(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task ABomOnTheFile_IsStripped()
    {
        var song = Touch("Song.mp4");
        File.WriteAllBytes(Path.Combine(_dir, "Song.vtt"), [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Vtt)]);

        Assert.NotNull(await _provider.GetTimedLyricsAsync(song));
    }

    [Fact]
    public async Task NonAsciiText_SurvivesTheRoundTrip()
    {
        var song = Touch("Song.mp4");
        File.WriteAllBytes(Path.Combine(_dir, "Song.vtt"), Encoding.UTF8.GetBytes("WEBVTT\n\n00:01.000 --> 00:02.000\nCafé 日本語 🎤"));

        var lyrics = await _provider.GetTimedLyricsAsync(song);

        Assert.Equal("Café 日本語 🎤", string.Concat(lyrics!.Pages[0].Lines[0].Syllables.Select(s => s.Text)));
    }

    [Fact]
    public void Decode_ReadsUtf8_WithOrWithoutAMark()
    {
        var text = "WEBVTT Café";
        Assert.Equal(text, WebVttLyricsProvider.Decode(Encoding.UTF8.GetBytes(text)));
        Assert.Equal(text, WebVttLyricsProvider.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]));
    }

    [Fact]
    public void Decode_DoesNotThrow_OnBytesThatAreNotUtf8()
        => Assert.Contains("\uFFFD", WebVttLyricsProvider.Decode([0x57, 0xE9, 0x20]));
}
