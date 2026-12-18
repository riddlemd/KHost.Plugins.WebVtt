using KHost.Abstractions.Models;

namespace KHost.Plugins.WebVtt.Tests;

/// <summary>Real files, read the way KHost reads them: beside a song, through the provider. See
/// Fixtures/README.md for where each comes from.</summary>
public sealed class FixtureTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("khost-vtt-fixture-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    public static TheoryData<string> Fixtures()
        => [.. Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*.vtt").Select(f => Path.GetFileName(f)).Order()];

    private async Task<TimedLyrics?> ReadAsync(string fixture)
    {
        var song = Path.Combine(_dir, "song.mp4");
        File.WriteAllBytes(song, [0]);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), Path.Combine(_dir, "song.vtt"), overwrite: true);

        return await new WebVttLyricsProvider().GetTimedLyricsAsync(song);
    }

    private static string Words(LyricLine line) => string.Concat(line.Syllables.Select(s => s.Text));

    private static List<string> Texts(TimedLyrics lyrics) => [.. lyrics.Pages.Select(p => Words(p.Lines[0]))];

    [Fact]
    public void TheFixtures_AreThere()
        => Assert.True(Fixtures().Count >= 12);

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task NoLine_IsTakenOffBeforeItsLastSyllable(string fixture)
    {
        var lyrics = await ReadAsync(fixture);
        if (lyrics is null) return;

        foreach (var page in lyrics.Pages)
        {
            Assert.True(page.ShowFromSeconds <= page.ShowUntilSeconds);
            Assert.True(page.ShowUntilSeconds >= page.Lines.SelectMany(l => l.Syllables).Max(s => s.EndSeconds), fixture);
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task EveryLine_IsCentredInAFullWidthBox_AndHasWords(string fixture)
    {
        var lyrics = await ReadAsync(fixture);
        if (lyrics is null) return;

        foreach (var line in lyrics.Pages.SelectMany(p => p.Lines))
        {
            Assert.Equal(LyricAlignment.Center, line.Alignment);
            Assert.Equal(lyrics.Bounds.Width - line.Position!.X, line.Position.X + line.Position.Width, 6);
            Assert.All(line.Syllables, s => Assert.False(string.IsNullOrWhiteSpace(s.Text)));
        }
    }

    // ---- YouTube rolling auto-captions ----

    [Fact]
    public async Task YouTubeRollingCaptions_ShowEachLineOnce_WithoutSoundTagsOrSpeakerMarkers()
    {
        var lyrics = (await ReadAsync("youtube-rolling-battle-hymn.vtt"))!;

        Assert.Equal(
        [
            "Mine eyes have seen the glory",
            "of the coming of the Lord;",
            "He is trampling out the vintage",
            "where the grapes of wrath are stored;",
            "He hath loosed",
            "the fateful lightning",
            "of His terrible swift sword:",
            "His",
            "truth is marching on.",
            // Sung three times, and shown three times: twice in cues of its own, once as the timed
            // line under a carried-over copy of itself.
            "Glory, glory, hallelujah!",
            "Glory, glory, hallelujah!",
            "Glory, glory, hallelujah!",
            "His truth is marching on.",
        ], Texts(lyrics));
    }

    [Fact]
    public async Task YouTubeRollingCaptions_KeepEachLinesOwnWordTiming()
    {
        var lyrics = (await ReadAsync("youtube-rolling-battle-hymn.vtt"))!;

        var first = lyrics.Pages[0].Lines[0].Syllables;
        Assert.Equal([9.01, 9.542, 10.073, 10.605, 11.137, 11.668], first.Select(s => s.StartSeconds));
        Assert.Equal(12.5, first[^1].EndSeconds);

        // The line under a carried-over copy starts with its own cue, not after the copy.
        Assert.Equal(26.01, lyrics.Pages[5].Lines[0].Syllables[0].StartSeconds);

        // Nothing is squeezed into a 10 ms hold.
        Assert.All(lyrics.Pages.SelectMany(p => p.Lines).SelectMany(l => l.Syllables),
            s => Assert.True(s.EndSeconds - s.StartSeconds > RollingCaptions.HoldSeconds));
    }

    // ---- MDN ----

    [Fact]
    public async Task MdnVoiceLang_NamesTheSingerOfTheLineWhoseVoiceSpanStartsPartWay()
    {
        var lyrics = (await ReadAsync("mdn-voice-lang.vtt"))!;

        Assert.Equal(["Yellow!", "Cyan!", "I like lime."], Texts(lyrics));
        Assert.Equal([null, null, "Salame"], lyrics.Pages.Select(p => p.Voice));
    }

    [Fact]
    public async Task MdnCueClasses_ReadEveryTagsText_DropTheRubyAnnotation_AndKeepTheVoice()
    {
        var lyrics = (await ReadAsync("mdn-cue-classes-voice.vtt"))!;

        Assert.Equal(Enumerable.Repeat("Yellow!", 8), Texts(lyrics));
        Assert.Equal("Kathryn", lyrics.Pages[6].Voice);
    }

    [Fact]
    public async Task MdnStyleBlock_IsNotRead_AsWords()
        => Assert.Equal(["- Hello world."], Texts((await ReadAsync("mdn-style-block.vtt"))!));

    // ---- web-platform-tests ----

    [Fact]
    public async Task WptNewlines_ReadsCrLfAndCrlfAlike()
        => Assert.Equal(["text0", "text1", "text2", "text3"], Texts((await ReadAsync("wpt-newlines.vtt"))!));

    [Fact]
    public async Task WptCommentInCueText_KeepsBothLinesOfTheSecondCue()
        => Assert.Equal(["NOTE text", "NOTE text", "NOTE text2"], Texts((await ReadAsync("wpt-comment-in-cue-text.vtt"))!));

    [Fact]
    public async Task WptSignatureBom_IsAHeaderWithNoCues()
        => Assert.Null(await ReadAsync("wpt-signature-bom.vtt"));

    [Theory]
    [InlineData("wpt-settings-multiple.vtt", new[] { "text0", "text1" })]
    [InlineData("wpt-whitespace-chars.vtt", new[] { "text0", "text1" })]
    [InlineData("wpt-timings-omitted-hours.vtt", new[] { "text0", "text1", "text2" })]
    public async Task WptCueSyntax_IsRead(string fixture, string[] texts)
        => Assert.Equal(texts, Texts((await ReadAsync(fixture))!));
}
