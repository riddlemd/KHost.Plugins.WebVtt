using KHost.Abstractions.Models;

namespace KHost.Plugins.WebVtt.Tests;

public class VttLayoutTests
{
    private static TimedLyrics? Lay(string cues) => VttLayout.Lay(VttParser.Parse("WEBVTT\n\n" + cues)!);

    private static string Words(LyricPage page) => string.Concat(page.Lines[0].Syllables.Select(s => s.Text));

    [Fact]
    public void NoCues_GiveNoTiming()
    {
        Assert.Null(Lay(""));
        Assert.Null(Lay("NOTE nothing here"));
    }

    [Fact]
    public void Lines_TakeTheTopAndBottomSlotsInTurn()
    {
        var lyrics = Lay("00:01.000 --> 00:02.000\nOne\n\n00:03.000 --> 00:04.000\nTwo\n\n00:05.000 --> 00:06.000\nThree")!;

        var ys = lyrics.Pages.Select(p => p.Lines[0].Position!.Y).ToList();
        Assert.Equal(ys[0], ys[2]);
        Assert.True(ys[1] > ys[0]);
    }

    [Fact]
    public void ALine_AppearsOnlyOnceTheLineTwoBeforeItHasGone()
    {
        var lyrics = Lay("00:01.000 --> 00:02.000\nOne\n\n00:02.000 --> 00:03.000\nTwo\n\n00:03.000 --> 00:04.000\nThree\n\n00:04.000 --> 00:05.000\nFour")!;

        var pages = lyrics.Pages;
        Assert.True(pages[2].ShowFromSeconds >= pages[0].ShowUntilSeconds);
        Assert.True(pages[3].ShowFromSeconds >= pages[1].ShowUntilSeconds);
    }

    [Fact]
    public void EveryLine_IsOnScreenBeforeItsFirstWord_AndUntilItsLast()
    {
        var lyrics = Lay("00:01.000 --> 00:02.000\nOne\n\n00:02.000 --> 00:03.000\nTwo\n\n00:03.000 --> 00:04.000\nThree\n\n00:04.000 --> 00:05.000\nFour\n\n00:20.000 --> 00:21.000\nFive")!;

        foreach (var page in lyrics.Pages)
        {
            var syllables = page.Lines[0].Syllables;
            Assert.True(page.ShowFromSeconds <= syllables[0].StartSeconds);
            Assert.True(page.ShowUntilSeconds >= syllables[^1].EndSeconds);
        }
    }

    [Fact]
    public void ALineIsShownNoMoreThanAFewSecondsEarly()
    {
        var page = Lay("00:30.000 --> 00:31.000\nLate")!.Pages[0];

        Assert.Equal(30 - VttLayout.ShowAheadSeconds, page.ShowFromSeconds);
    }

    [Fact]
    public void OverlappingCues_ShowTogether_InBothSlots()
    {
        var lyrics = Lay("00:01.000 --> 00:09.000\nTop\n\n00:03.000 --> 00:07.000\nBottom")!;

        var (a, b) = (lyrics.Pages[0], lyrics.Pages[1]);
        Assert.NotEqual(a.Lines[0].Position!.Y, b.Lines[0].Position!.Y);
        Assert.True(a.ShowUntilSeconds >= 9 && b.ShowFromSeconds <= 3);
    }

    [Fact]
    public void ThreeOverlappingCues_NeverCutOffALineBeforeItsLastWord()
    {
        var lyrics = Lay("00:01.000 --> 00:09.000\nOne\n\n00:02.000 --> 00:08.000\nTwo\n\n00:03.000 --> 00:07.000\nThree")!;

        foreach (var page in lyrics.Pages)
        {
            Assert.True(page.ShowUntilSeconds >= page.Lines[0].Syllables[^1].EndSeconds);
            Assert.True(page.ShowUntilSeconds >= page.ShowFromSeconds);
        }
    }

    [Fact]
    public void HoweverCuesOverlap_NoLineIsTakenOffBeforeItsLastWord()
    {
        var random = new Random(2026);

        for (var n = 0; n < 500; n++)
        {
            var cues = Enumerable.Range(0, random.Next(1, 10)).Select(_ =>
            {
                var start = random.Next(0, 4000) / 100.0;
                var end = start + random.Next(1, 1500) / 100.0;
                var middle = (start + end) / 2;
                var payload = random.Next(3) == 0 ? $"one <{Stamp(middle)}>two" : random.Next(2) == 0 ? "one two\nthree" : "one";
                return $"{Stamp(start)} --> {Stamp(end)}\n{payload}";
            });

            var lyrics = Lay(string.Join("\n\n", cues))!;

            foreach (var page in lyrics.Pages)
            {
                Assert.True(page.ShowUntilSeconds >= page.Lines[0].Syllables[^1].EndSeconds);
                Assert.True(page.ShowUntilSeconds >= page.ShowFromSeconds);
            }
        }

        static string Stamp(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss\.fff", System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void LinesAreLaidOutByWhenTheyAreSung_NotByCue()
    {
        // A cue that starts first but whose second line is sung after the next cue's line.
        var lyrics = Lay("00:00.000 --> 00:10.000\nfirst\nsecond\n\n00:02.000 --> 00:03.000\nmid")!;

        Assert.Equal(["first", "mid", "second"], lyrics.Pages.Select(Words));
    }

    [Fact]
    public void ACuesLines_AreEachAPage_InTheirOwnSlots()
    {
        var lyrics = Lay("00:00.000 --> 00:06.000\none\ntwo")!;

        Assert.Equal(2, lyrics.Pages.Count);
        Assert.NotEqual(lyrics.Pages[0].Lines[0].Position!.Y, lyrics.Pages[1].Lines[0].Position!.Y);
    }

    [Fact]
    public void AVoice_IsOnItsPage()
    {
        var lyrics = Lay("00:00.000 --> 00:05.000\n<v Ann>One</v>\n<v Bo>Two</v>\n\n00:06.000 --> 00:07.000\nThree")!;

        Assert.Equal(["Ann", "Bo", null], lyrics.Pages.Select(p => p.Voice));
    }

    [Fact]
    public void EveryLine_GetsAFullWidthBoxInsideTheMargins_AndIsCentredInIt()
    {
        // The width the words draw at is the display's to know; the box is the room they have.
        var lyrics = Lay("00:01.000 --> 00:02.000\nHi\n\n00:03.000 --> 00:04.000\nA much longer line of lyrics that is quite wide indeed, and then some more words after it")!;

        foreach (var page in lyrics.Pages)
        {
            var line = page.Lines[0];
            var box = line.Position!;
            Assert.Equal(LyricAlignment.Center, line.Alignment);
            Assert.True(box.X > 0);
            Assert.Equal(lyrics.Bounds.Width - box.X, box.X + box.Width, 6);
        }

        Assert.Equal(lyrics.Pages[0].Lines[0].Position!.Width, lyrics.Pages[1].Lines[0].Position!.Width);
    }

    [Fact]
    public void TheSyllables_CarryTheirOwnSpacing()
    {
        var lyrics = Lay("00:00.000 --> 00:05.000\nHello <00:01.000>big <00:02.000>wor<00:03.000>ld")!;

        Assert.Equal("Hello big world", Words(lyrics.Pages[0]));
    }

    [Fact]
    public void ALongSilence_GetsACountIn_AndAShortOneDoesNot()
    {
        var lyrics = Lay("00:01.000 --> 00:02.000\nOne\n\n00:04.000 --> 00:05.000\nTwo\n\n00:30.000 --> 00:31.000\nThree")!;

        var bar = Assert.Single(lyrics.CountIns);
        Assert.Equal(27, bar.StartSeconds);
        Assert.Equal(30, bar.EndSeconds);
    }

    [Fact]
    public void AnOverlappingCue_DoesNotMakeASilenceInsideAnother()
    {
        var lyrics = Lay("00:01.000 --> 00:30.000\nLong\n\n00:20.000 --> 00:21.000\nInside")!;

        Assert.DoesNotContain(lyrics.CountIns, bar => bar.EndSeconds == 20);
    }

    [Fact]
    public void TheDuration_RunsAMomentPastTheLastWord()
        => Assert.Equal(6 + VttLayout.TailSeconds, Lay("00:01.000 --> 00:06.000\nWords")!.DurationSeconds);

    [Fact]
    public void BoundsAreThe640By360Page()
        => Assert.Equal(new LyricBox(0, 0, 640, 360), Lay("00:01.000 --> 00:02.000\nWords")!.Bounds);

    [Fact]
    public void HebrewOrArabic_IsRightToLeft_AndLatinIsNot()
    {
        Assert.True(Lay("00:01.000 --> 00:02.000\nשלום עולם")!.IsRightToLeft);
        Assert.True(Lay("00:01.000 --> 00:02.000\nمرحبا")!.IsRightToLeft);
        Assert.False(Lay("00:01.000 --> 00:02.000\nHello")!.IsRightToLeft);
    }
}
