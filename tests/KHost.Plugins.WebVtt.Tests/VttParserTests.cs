namespace KHost.Plugins.WebVtt.Tests;

public class VttParserTests
{
    private static VttDocument Doc(string vtt) => VttParser.Parse(vtt)!;

    private static string Text(VttLine line) => string.Concat(line.Words.Select(w => w.Text));

    private static List<string> Texts(VttDocument doc) => [.. doc.Cues.SelectMany(c => c.Lines).Select(Text)];

    // ---- header ----

    [Fact]
    public void AFileNotStartingWithWebvtt_IsNotWebVtt()
    {
        Assert.Null(VttParser.Parse("00:00.000 --> 00:01.000\nHello"));
        Assert.Null(VttParser.Parse(""));
        Assert.Null(VttParser.Parse("\nWEBVTT\n\n00:00.000 --> 00:01.000\nHello"));
        Assert.Null(VttParser.Parse("webvtt\n\n00:00.000 --> 00:01.000\nHello"));
        Assert.Null(VttParser.Parse("WEBVTTX\n\n00:00.000 --> 00:01.000\nHello"));
    }

    [Theory]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\nHi")]
    [InlineData("\uFEFFWEBVTT\n\n00:00.000 --> 00:01.000\nHi")]
    [InlineData("WEBVTT - a title\n\n00:00.000 --> 00:01.000\nHi")]
    [InlineData("WEBVTT\tfoo\r\n\r\n00:00.000 --> 00:01.000\r\nHi")]
    [InlineData("WEBVTT\rKind: captions\rLanguage: en\r\r00:00.000 --> 00:01.000\rHi")]
    public void TheHeader_MayHaveABomTextAndAnyLineEnding(string vtt)
        => Assert.Equal(["Hi"], Texts(Doc(vtt)));

    [Fact]
    public void HeaderText_IsNotACue()
        => Assert.Empty(Doc("WEBVTT\nKind: captions\nLanguage: en\n").Cues);

    [Fact]
    public void ACueRightAfterTheHeader_WithNoBlankLine_IsStillRead()
        => Assert.Equal(["Hi"], Texts(Doc("WEBVTT\n00:00.000 --> 00:01.000\nHi")));

    // ---- blocks ----

    [Fact]
    public void NoteStyleAndRegionBlocks_AreSkipped()
    {
        var doc = Doc("""
            WEBVTT

            NOTE this is a comment
            that runs on

            STYLE
            ::cue { color: red }

            REGION
            id:fred
            width:40%

            00:01.000 --> 00:02.000
            Real
            """);

        Assert.Equal(["Real"], Texts(doc));
    }

    [Fact]
    public void ACueIdentifier_IsNotShown()
        => Assert.Equal(["Words"], Texts(Doc("WEBVTT\n\nintro-1\n00:01.000 --> 00:02.000\nWords")));

    [Fact]
    public void ABlockWithNoTimingLine_IsNotACue()
        => Assert.Equal(["Real"], Texts(Doc("WEBVTT\n\njust some text\nmore\n\n00:01.000 --> 00:02.000\nReal")));

    [Fact]
    public void ManyBlankLines_BetweenBlocks_AreFine()
        => Assert.Equal(["A", "B"], Texts(Doc("WEBVTT\n\n\n\n00:01.000 --> 00:02.000\nA\n\n\n\n00:03.000 --> 00:04.000\nB\n\n\n")));

    // ---- timing lines ----

    [Theory]
    [InlineData("00:01.500", 1.5)]
    [InlineData("01:02.250", 62.25)]
    [InlineData("00:00:01.500", 1.5)]
    [InlineData("01:02:03.004", 3723.004)]
    [InlineData("100:00:00.000", 360000)]
    [InlineData("00:59.999", 59.999)]
    [InlineData("00:01,500", 1.5)]
    [InlineData("00:01.5", 1.5)]
    [InlineData("00:01.05", 1.05)]
    public void ATimestamp_WithOrWithoutHours_IsRead(string text, double seconds)
    {
        Assert.True(VttParser.TryTimestamp(text, out var read));
        Assert.Equal(seconds, read, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.500")]
    [InlineData("00:01")]
    [InlineData("0:01.500")]
    [InlineData("00:1.500")]
    [InlineData("00:60.000")]
    [InlineData("60:00.000")]
    [InlineData("00:00:00:01.000")]
    [InlineData("aa:bb.ccc")]
    [InlineData("00:01.5000")]
    [InlineData("00:01.")]
    [InlineData("-00:01.000")]
    [InlineData(":00:01.000")]
    public void ABadTimestamp_IsRefused(string text)
        => Assert.False(VttParser.TryTimestamp(text, out _));

    [Fact]
    public void TheTimingLine_IsReadWithSettingsIgnored()
    {
        var doc = Doc("WEBVTT\n\n00:01.000 --> 00:03.500 line:90% position:10% align:start size:50% vertical:rl\nHi");

        var cue = Assert.Single(doc.Cues);
        Assert.Equal(1, cue.StartSeconds);
        Assert.Equal(3.5, cue.EndSeconds);
        Assert.Equal("Hi", Text(cue.Lines[0]));
    }

    [Fact]
    public void TheTimingLine_MayHaveHoursOnOneSideOnly()
    {
        var cue = Assert.Single(Doc("WEBVTT\n\n00:01.000 --> 01:00:00.000\nLong").Cues);

        Assert.Equal(3600, cue.EndSeconds);
    }

    [Theory]
    [InlineData("00:01.000 -> 00:02.000")]
    [InlineData("00:01.000 --> ")]
    [InlineData("--> 00:02.000")]
    [InlineData("00:01.000 --> soon")]
    [InlineData("later --> 00:02.000")]
    [InlineData("00:05.000 --> 00:02.000")]
    [InlineData("00:02.000 --> 00:02.000")]
    [InlineData("00:01.000 --> 00:02.000x")]
    public void ABadTimingLine_SkipsThatCue_AndOnlyThat(string timing)
    {
        var doc = Doc($"WEBVTT\n\n{timing}\nBroken\n\n00:10.000 --> 00:11.000\nFine");

        Assert.Equal(["Fine"], Texts(doc));
    }

    [Fact]
    public void ACueWithNoPayload_IsSkipped()
        => Assert.Empty(Doc("WEBVTT\n\n00:01.000 --> 00:02.000\n").Cues);

    [Fact]
    public void ACueOfOnlyTagsAndSpace_IsSkipped()
        => Assert.Empty(Doc("WEBVTT\n\n00:01.000 --> 00:02.000\n  <b></b> \n<00:01.500>").Cues);

    [Fact]
    public void Cues_AreInStartOrder_AndTiedOnesKeepTheFilesOrder()
    {
        var doc = Doc("WEBVTT\n\n00:05.000 --> 00:06.000\nLate\n\n00:01.000 --> 00:02.000\nFirst\n\n00:01.000 --> 00:02.000\nSecond");

        Assert.Equal(["First", "Second", "Late"], Texts(doc));
    }

    // ---- words without inline timing ----

    [Fact]
    public void ACueWithNoTimestamps_SpreadsItsWordsAcrossItByLength()
    {
        var line = Assert.Single(Doc("WEBVTT\n\n00:10.000 --> 00:20.000\naa bbbb cc").Cues[0].Lines);

        Assert.Equal(["aa", " bbbb", " cc"], line.Words.Select(w => w.Text));
        Assert.Equal(10, line.Words[0].StartSeconds, 6);
        Assert.Equal(12.5, line.Words[0].EndSeconds, 6);
        Assert.Equal(12.5, line.Words[1].StartSeconds, 6);
        Assert.Equal(17.5, line.Words[1].EndSeconds, 6);
        Assert.Equal(20, line.Words[^1].EndSeconds, 6);
    }

    [Fact]
    public void SpreadWords_AreContiguous()
    {
        var words = Doc("WEBVTT\n\n00:00.000 --> 00:07.000\nthe quick brown fox jumps").Cues[0].Lines[0].Words;

        for (var i = 1; i < words.Count; i++)
            Assert.Equal(words[i - 1].EndSeconds, words[i].StartSeconds, 9);
    }

    [Fact]
    public void RunsOfSpace_AreKeptToOne_AndTheEndsTrimmed()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:02.000\n   two   spaces \t here  ").Cues[0].Lines[0];

        Assert.Equal("two spaces here", Text(line));
    }

    // ---- inline timestamps ----

    [Fact]
    public void InlineTimestamps_TimeTheWords_EachRunningToTheNext()
    {
        var line = Doc("WEBVTT\n\n00:01.000 --> 00:05.000\nHello <00:02.000>big <00:03.500>world").Cues[0].Lines[0];

        Assert.Equal(["Hello", " big", " world"], line.Words.Select(w => w.Text));
        Assert.Equal([1.0, 2.0, 3.5], line.Words.Select(w => w.StartSeconds));
        Assert.Equal([2.0, 3.5, 5.0], line.Words.Select(w => w.EndSeconds));
    }

    [Fact]
    public void TextBeforeTheFirstTimestamp_StartsWithTheCue()
    {
        var line = Doc("WEBVTT\n\n00:01.000 --> 00:05.000\nA<00:02.000>B").Cues[0].Lines[0];

        Assert.Equal(1, line.Words[0].StartSeconds);
        Assert.Equal(2, line.Words[0].EndSeconds);
    }

    [Fact]
    public void ALeadingTimestamp_LeavesNoEmptyWord()
    {
        var line = Doc("WEBVTT\n\n00:01.000 --> 00:05.000\n<00:01.000>One <00:02.000>two").Cues[0].Lines[0];

        Assert.Equal(["One", " two"], line.Words.Select(w => w.Text));
        Assert.Equal(1, line.Words[0].StartSeconds);
    }

    [Fact]
    public void TimestampsWithHours_AreRead()
    {
        var line = Doc("WEBVTT\n\n01:00:00.000 --> 01:00:05.000\nA <01:00:02.500>B").Cues[0].Lines[0];

        Assert.Equal(3602.5, line.Words[1].StartSeconds);
    }

    [Fact]
    public void ASpaceOnEitherSideOfATimestamp_BecomesTheSpaceBeforeTheNextWord()
    {
        Assert.Equal(" w", Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nHello <00:01.000>w").Cues[0].Lines[0].Words[1].Text);
        Assert.Equal(" w", Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nHello<00:01.000> w").Cues[0].Lines[0].Words[1].Text);
        Assert.Equal(" w", Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nHello <00:01.000> w").Cues[0].Lines[0].Words[1].Text);
    }

    [Fact]
    public void ASplitWord_KeepsNoSpaceInsideIt()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<00:00.000>Ka<00:01.000>ra<00:02.000>o<00:03.000>ke <00:04.000>time").Cues[0].Lines[0];

        Assert.Equal("Karaoke time", Text(line));
        Assert.Equal(5, line.Words.Count);
    }

    [Fact]
    public void ASpaceOnlySegment_IsNotASyllable()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nA<00:01.000> <00:02.000>B").Cues[0].Lines[0];

        Assert.Equal(["A", " B"], line.Words.Select(w => w.Text));
        Assert.Equal(2, line.Words[1].StartSeconds);
    }

    [Fact]
    public void ATrailingTimestamp_AddsNoWord_AndTheLastWordRunsToTheCueEnd()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nA <00:01.000>B<00:04.000>").Cues[0].Lines[0];

        Assert.Equal(["A", " B"], line.Words.Select(w => w.Text));
        Assert.Equal(4, line.Words[1].EndSeconds);
    }

    [Fact]
    public void TimestampsGoingBackwards_OrPastTheCue_AreHeldInsideIt()
    {
        var line = Doc("WEBVTT\n\n00:02.000 --> 00:04.000\nA <00:03.000>B <00:01.000>C <00:09.000>D").Cues[0].Lines[0];

        var words = line.Words;
        for (var i = 0; i < words.Count; i++)
        {
            Assert.InRange(words[i].StartSeconds, 2, 4);
            Assert.InRange(words[i].EndSeconds, words[i].StartSeconds, 4);
            if (i > 0) Assert.True(words[i].StartSeconds >= words[i - 1].StartSeconds);
        }
    }

    [Fact]
    public void ACueWithTimestamps_IsNotSpreadByLength()
    {
        var doc = Doc("WEBVTT\n\n00:00.000 --> 00:10.000\nlong words here <00:09.000>x");

        Assert.Equal(["long words here", " x"], doc.Cues[0].Lines[0].Words.Select(w => w.Text));
    }

    // ---- voices ----

    [Fact]
    public void AVoiceSpan_NamesTheSinger_AndIsNotShown()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v Alice>Hello there</v>").Cues[0].Lines[0];

        Assert.Equal("Alice", line.Voice);
        Assert.Equal("Hello there", Text(line));
    }

    [Fact]
    public void AVoiceSpan_WithClassesAndAnOpenEnd_IsRead()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v.loud.first Bob Smith>Hello").Cues[0].Lines[0];

        Assert.Equal("Bob Smith", line.Voice);
        Assert.Equal("Hello", Text(line));
    }

    [Fact]
    public void ALineWithNoVoice_HasNone()
        => Assert.Null(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nHello").Cues[0].Lines[0].Voice);

    [Fact]
    public void ADuetCue_GivesEachLineItsOwnVoice()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v Ann>One</v>\n<v Bo>Two</v>").Cues[0].Lines;

        Assert.Equal(["Ann", "Bo"], lines.Select(l => l.Voice));
        Assert.Equal(["One", "Two"], lines.Select(Text));
    }

    [Fact]
    public void AnOpenVoiceSpan_RunsOnToTheNextLines_UntilClosed()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:06.000\n<v Ann>One\nTwo</v>\nThree").Cues[0].Lines;

        Assert.Equal(["Ann", "Ann", null], lines.Select(l => l.Voice));
    }

    [Fact]
    public void VoiceNames_AreDecoded_AndAnEmptyOneIsNoVoice()
    {
        Assert.Equal("Tom & Jerry", Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v Tom &amp; Jerry>Hi").Cues[0].Lines[0].Voice);
        Assert.Null(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v>Hi").Cues[0].Lines[0].Voice);
    }

    [Fact]
    public void ALinesVoice_IsTheFirstOneOnIt()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<v Ann>One</v> <v Bo>two</v>").Cues[0].Lines[0];

        Assert.Equal("Ann", line.Voice);
        Assert.Equal("One two", Text(line));
    }

    [Fact]
    public void ALineThatStartsBeforeItsVoiceSpan_StillTakesTheVoice()
    {
        // MDN's sample: "I like <v Salame>lime.</v>" was left with no singer.
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nI like <v Salame>lime.</v>").Cues[0].Lines[0];

        Assert.Equal("Salame", line.Voice);
        Assert.Equal("I like lime.", Text(line));
    }

    [Fact]
    public void VoicesAndTimestamps_WorkTogether()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:04.000\n<v Ann>Sing <00:01.000>it <00:02.000>loud</v>").Cues[0].Lines[0];

        Assert.Equal("Ann", line.Voice);
        Assert.Equal(["Sing", " it", " loud"], line.Words.Select(w => w.Text));
    }

    // ---- tags ----

    [Fact]
    public void OtherTags_AreStripped()
        => Assert.Equal(["Plain bold under cls it lang"], Texts(Doc(
            "WEBVTT\n\n00:00.000 --> 00:05.000\n<c.yellow>Plain</c> <b>bold</b> <u>under</u> <c.x.y>cls</c> <i>it</i> <lang en-US>lang</lang>")));

    [Fact]
    public void RubyAnnotations_AreDropped_KeepingTheBaseText()
        => Assert.Equal(["漢字 and more"], Texts(Doc(
            "WEBVTT\n\n00:00.000 --> 00:05.000\n<ruby>漢字<rp>(</rp><rt>kanji</rt><rp>)</rp></ruby> and more")));

    [Fact]
    public void ATimestampInsideARubyAnnotation_StillTimesTheWords()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n<ruby>A<rt>x<00:01.000>y</rt></ruby><00:02.000>B").Cues[0].Lines[0];

        Assert.Equal(["A", "B"], line.Words.Select(w => w.Text));
        Assert.Equal(2, line.Words[1].StartSeconds);
    }

    [Fact]
    public void AnUnclosedOrStrayAngleBracket_IsText_AndNeverThrows()
    {
        Assert.Equal(["a < b"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\na < b")));
        Assert.Equal(["2<3"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n2<3")));
        Assert.Equal(["end <b"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nend <b")));
    }

    [Fact]
    public void ACloseTagWithNoOpenOne_IsIgnored()
        => Assert.Equal(["ab"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\na</i></v>b")));

    // ---- entities ----

    [Fact]
    public void Entities_AreDecoded()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nrock &amp; roll &lt;3 &gt; &#233; &#x1F3A4; &#X41;").Cues[0].Lines[0];

        Assert.Equal("rock & roll <3 > é 🎤 A", Text(line));
    }

    [Fact]
    public void NbspAndDirectionMarks_AreKeptAsTheirCharacters()
    {
        var text = Text(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\na&nbsp;b &lrm;c&rlm;").Cues[0].Lines[0]);

        Assert.Equal("a\u00A0b \u200Ec\u200F", text);
    }

    [Fact]
    public void ADecodedAngleBracket_IsNotATag()
        => Assert.Equal(["<b>bold</b>"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n&lt;b&gt;bold&lt;/b&gt;")));

    [Theory]
    [InlineData("&copy; &nope; &amp")]
    [InlineData("& &; &#; &#x; &#xZZ; &#0; &#xD800; &#99999999;")]
    public void UnknownOrBrokenEntities_AreLeftAsWritten(string text)
        => Assert.Equal(text, VttParser.DecodeEntities(text));

    // ---- multi-line cues ----

    [Fact]
    public void ATwoLineCue_IsTwoLines_SungOneAfterTheOther()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:10.000\nfirst line\nother line").Cues[0].Lines;

        Assert.Equal(["first line", "other line"], lines.Select(Text));
        Assert.Equal(0, lines[0].StartSeconds);
        Assert.Equal(5, lines[0].EndSeconds, 6);
        Assert.Equal(5, lines[1].StartSeconds, 6);
        Assert.Equal(10, lines[1].EndSeconds, 6);
    }

    [Fact]
    public void LinesOfDifferentLength_ShareTheCueByLength()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:08.000\naaaaaa\nbb").Cues[0].Lines;

        Assert.Equal(6, lines[0].EndSeconds, 6);
        Assert.Equal(6, lines[1].StartSeconds, 6);
    }

    [Fact]
    public void ATimestampedCue_AcrossLines_PutsEachWordOnItsOwnLine()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:06.000\nOne <00:01.000>two\n<00:03.000>three <00:04.000>four").Cues[0].Lines;

        Assert.Equal(["One two", "three four"], lines.Select(Text));
        Assert.Equal(3, lines[1].StartSeconds);
        Assert.Equal(4, lines[1].Words[1].StartSeconds);
        Assert.Equal(6, lines[1].EndSeconds);
    }

    [Fact]
    public void AWordRunningAcrossALineBreak_ShareItsTimeBetweenTheLines()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:04.000\nab\ncd <00:03.000>ef").Cues[0].Lines;

        Assert.Equal(["ab", "cd ef"], lines.Select(Text));
        Assert.Equal(0, lines[0].StartSeconds);
        Assert.Equal(1.5, lines[0].EndSeconds, 6);
        Assert.Equal(1.5, lines[1].StartSeconds, 6);
    }

    [Fact]
    public void ABlankPayloadLine_IsNotALine()
        => Assert.Equal(["a", "b"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:04.000\na\n \nb")));

    // ---- caption tokens that are not sung ----

    [Theory]
    [InlineData("once was [music] lost,", "once was lost,")]
    [InlineData("[Music] Glory", "Glory")]
    [InlineData("Glory [Applause]", "Glory")]
    [InlineData("'Twas grace [music and singing] that", "'Twas grace that")]
    public void ASquareBracketSoundTag_IsNotSung(string payload, string sung)
        => Assert.Equal([sung], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n" + payload)));

    [Fact]
    public void ATimedSoundTag_LeavesTheWordsAroundItOnTheirOwnTimes()
    {
        var line = Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nonce<00:01.000><c> was</c><00:02.000><c> [music]</c><00:03.000><c> lost,</c>").Cues[0].Lines[0];

        Assert.Equal(["once", " was", " lost,"], line.Words.Select(w => w.Text));
        Assert.Equal([0.0, 1.0, 3.0], line.Words.Select(w => w.StartSeconds));
    }

    [Theory]
    [InlineData("[Music]")]
    [InlineData("[music and singing]")]
    [InlineData("&gt;&gt; [singing]")]
    [InlineData(" \n[Applause]")]
    public void ACueOfOnlySoundTagsAndMarkers_IsDropped(string payload)
        => Assert.Empty(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n" + payload).Cues);

    [Fact]
    public void ASoundTag_TakesNoTimeFromTheLineBelowIt()
    {
        var line = Assert.Single(Doc("WEBVTT\n\n00:00.000 --> 00:04.000\n[Music]\nGlory").Cues[0].Lines);

        Assert.Equal("Glory", Text(line));
        Assert.Equal(0, line.StartSeconds);
        Assert.Equal(4, line.EndSeconds);
    }

    [Theory]
    [InlineData("&gt;&gt; Amazing [music]", "Amazing")]
    [InlineData("&gt;&gt;&gt; Amazing", "Amazing")]
    [InlineData(">> Amazing", "Amazing")]
    [InlineData("<00:00.000>&gt;&gt; Amazing", "Amazing")]
    [InlineData("[music] &gt;&gt; Amazing", "Amazing")]
    public void ASpeakerChangeMarker_AtTheStartOfALine_IsNotSung(string payload, string sung)
        => Assert.Equal([sung], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n" + payload)));

    [Fact]
    public void ASpeakerChangeMarker_OnASecondLine_IsNotSungEither()
        => Assert.Equal(["Hi", "Bye"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nHi\n&gt;&gt; Bye")));

    [Theory]
    [InlineData("(ooh) yeah")]
    [InlineData("Glory (glory) hallelujah")]
    [InlineData("five &gt;&gt; three")]
    [InlineData("&gt; a quote")]
    [InlineData("&gt;&gt;&gt;&gt; arrows")]
    public void ParenthesesAndOtherAngleBrackets_AreSung(string payload)
        => Assert.Equal([VttParser.DecodeEntities(payload)], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\n" + payload)));

    [Fact]
    public void AGreaterThanPair_PartWayAlongATimedLine_IsSung()
        => Assert.Equal(["five >> three"], Texts(Doc("WEBVTT\n\n00:00.000 --> 00:05.000\nfive <00:01.000>&gt;&gt; three")));

    // ---- rolling captions (YouTube auto-captions) ----

    // YouTube's auto-captions roll two lines up the screen. The cue that brings a line in times its
    // words; a cue of 10 ms then holds it alone; the next cue shows it again, untimed, on top of the
    // next line. Shape copied from real downloads (yt-dlp --write-auto-subs), words from the Battle
    // Hymn of the Republic (public domain).
    // A line of one space keeps a cue going where an empty one would end it, as YouTube writes it.
    private static readonly string Rolling = string.Join('\n',
        "WEBVTT",
        "Kind: captions",
        "Language: en",
        "",
        "00:00:01.000 --> 00:00:04.000 align:start position:0%",
        " ",
        "Mine<00:00:01.500><c> eyes</c><00:00:02.000><c> have</c><00:00:02.500><c> seen</c>",
        "",
        "00:00:04.000 --> 00:00:04.010 align:start position:0%",
        "Mine eyes have seen",
        " ",
        "",
        "00:00:04.010 --> 00:00:07.000 align:start position:0%",
        "Mine eyes have seen",
        "the<00:00:04.500><c> glory</c><00:00:05.500><c> of</c><00:00:06.000><c> the</c>",
        "",
        "00:00:07.000 --> 00:00:07.010 align:start position:0%",
        "the glory of the",
        " ",
        "",
        "00:00:07.010 --> 00:00:09.000 align:start position:0%",
        "the glory of the",
        "coming");

    [Fact]
    public void RollingCaptions_GiveEachLineOnce()
        => Assert.Equal(["Mine eyes have seen", "the glory of the", "coming"], Texts(Doc(Rolling)));

    [Fact]
    public void RollingCaptions_KeepTheTimedCopy_AndItsFirstWordStartsWithItsCue()
    {
        var lines = Doc(Rolling).Cues.SelectMany(c => c.Lines).ToList();

        Assert.Equal([1.0, 1.5, 2.0, 2.5], lines[0].Words.Select(w => w.StartSeconds));
        Assert.Equal([4.01, 4.5, 5.5, 6.0], lines[1].Words.Select(w => w.StartSeconds));
        Assert.Equal(7, lines[1].EndSeconds);
        Assert.Equal(7.01, lines[2].StartSeconds);
        Assert.Equal(9, lines[2].EndSeconds);
    }

    [Fact]
    public void ACarriedOverLine_IsDropped_EvenWhenItsOwnCueHadNoTimestamps()
    {
        // A one-word line comes as a cue with no timestamps at all, and is carried over all the same.
        var doc = Doc("WEBVTT\n\n00:01.000 --> 00:02.000\n \nHe\n\n00:02.000 --> 00:02.010\nHe\n \n\n00:02.010 --> 00:05.000\nHe\nis trampling");

        Assert.Equal(["He", "is trampling"], Texts(doc));
        Assert.Equal(2.01, doc.Cues[^1].Lines[0].StartSeconds, 6);
    }

    [Fact]
    public void RollUpCaptionsOfThreeLines_GiveEachLineOnce()
        => Assert.Equal(["one more", "two more", "three more"], Texts(Doc(
            "WEBVTT\n\n00:00.000 --> 00:02.000\none <00:01.000>more\n\n00:02.000 --> 00:04.000\none more\ntwo <00:03.000>more"
            + "\n\n00:04.000 --> 00:06.000\none more\ntwo more\nthree <00:05.000>more")));

    [Fact]
    public void ADroppedCarryOverLine_StillOpensItsVoiceForTheLinesAfterIt()
    {
        var lines = Doc("WEBVTT\n\n00:00.000 --> 00:02.000\n<v Ann>Hel<00:01.000>lo\n\n00:02.000 --> 00:04.000\n<v Ann>Hello\nworld").Cues.SelectMany(c => c.Lines).ToList();

        Assert.Equal(["Hello", "world"], lines.Select(Text));
        Assert.Equal(["Ann", "Ann"], lines.Select(l => l.Voice));
    }

    [Fact]
    public void ATinyCueWithWordsOfItsOwn_IsKept()
        => Assert.Equal(["Glory", "Hey", "hallelujah"], Texts(Doc(
            "WEBVTT\n\n00:01.000 --> 00:02.000\nGlory\n\n00:02.000 --> 00:02.010\nHey\n\n00:02.010 --> 00:03.000\nhallelujah")));

    // The chorus tests time the first copy, so the file shows the sign of rolling and only the
    // shape of the cues keeps the repeat.
    [Fact]
    public void AChorusLineSungTwice_InBackToBackCues_IsKept()
        => Assert.Equal(["Glory, glory, hallelujah", "Glory, glory, hallelujah"], Texts(Doc(
            "WEBVTT\n\n00:01.000 --> 00:03.000\nGlory, glory, <00:02.000>hallelujah\n\n00:03.000 --> 00:05.000\nGlory, glory, hallelujah")));

    [Fact]
    public void ATwoLineChorusSungTwice_IsKept()
        => Assert.Equal(["Glory, glory", "hallelujah", "Glory, glory", "hallelujah"], Texts(Doc(
            "WEBVTT\n\n00:01.000 --> 00:05.000\nGlory, glory\nhalle<00:04.000>lujah\n\n00:05.000 --> 00:09.000\nGlory, glory\nhallelujah")));

    [Fact]
    public void ALineRepeatedOnTopOfTheNextCue_WithItsOwnTimestamps_IsKept()
        => Assert.Equal(["His truth", "His truth", "is marching on"], Texts(Doc(
            "WEBVTT\n\n00:01.000 --> 00:03.000\nHis <00:02.000>truth\n\n00:03.000 --> 00:07.000\nHis <00:04.000>truth\nis <00:06.000>marching on")));

    [Fact]
    public void ACueThatShowsTheLineBeforeAgain_WithNoSignOfRolling_KeepsIt()
    {
        // web-platform-tests' comment-in-cue-text.vtt: neither copy is timed and no hold cue comes
        // between, so this is a cue showing two lines, not a caption rolling up.
        var doc = Doc("WEBVTT\n\n00:00.000 --> 00:01.000\nNOTE text\n\n00:01.000 --> 00:02.000\nNOTE text\nNOTE text2");

        Assert.Equal(["NOTE text", "NOTE text", "NOTE text2"], Texts(doc));
    }

    [Fact]
    public void ALineRepeatedOnTopOfACueAfterAGap_IsKept()
        => Assert.Equal(["His truth", "His truth", "is marching on"], Texts(Doc(
            "WEBVTT\n\n00:01.000 --> 00:03.000\nHis <00:02.000>truth\n\n00:05.000 --> 00:09.000\nHis truth\nis marching on")));

    // ---- overlap ----

    [Fact]
    public void OverlappingCues_AreBothKept_EachWithItsOwnTiming()
    {
        var doc = Doc("WEBVTT\n\n00:00.000 --> 00:06.000\nlong one\n\n00:02.000 --> 00:04.000\nshort one");

        Assert.Equal(2, doc.Cues.Count);
        Assert.Equal(6, doc.Cues[0].Lines[0].EndSeconds);
        Assert.Equal(2, doc.Cues[1].Lines[0].StartSeconds);
    }

    // ---- never throws ----

    [Theory]
    [InlineData("WEBVTT")]
    [InlineData("WEBVTT\n\n-->")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<>")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n</>")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<v")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<v >x</v >")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<00:00.500><00:00.500><00:00.500>")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n&")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n&#;&#x;&#99999999999999999999;")]
    [InlineData("WEBVTT\n\n99999999999999999999:00:00.000 --> 00:01.000\nx")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n<v Bob><v Al></v></v></v>x")]
    [InlineData("WEBVTT\n\n\0\0\0\n\n\uFFFD\uFFFD")]
    [InlineData("WEBVTT\r\r\r\r00:00.000 --> 00:01.000\r\r\rx")]
    [InlineData("WEBVTT\n\n00:00.000 --> 00:01.000\n-->\n-->")]
    public void MalformedInput_NeverThrows(string text)
    {
        var doc = VttParser.Parse(text);

        Assert.NotNull(doc);
    }

    [Fact]
    public void RandomGarbageAfterAHeader_NeverThrows()
    {
        var random = new Random(1234);
        var alphabet = "WEBVTT<>/&;#x0123456789:.,- \n\r\tvcibrtuNOTEASTYLEREGION-->";

        for (var n = 0; n < 2000; n++)
        {
            var text = "WEBVTT\n\n" + new string([.. Enumerable.Range(0, random.Next(0, 80)).Select(_ => alphabet[random.Next(alphabet.Length)])]);

            var doc = VttParser.Parse(text);
            Assert.NotNull(doc);
            foreach (var cue in doc.Cues)
            {
                Assert.True(cue.EndSeconds > cue.StartSeconds);
                foreach (var line in cue.Lines)
                    foreach (var word in line.Words)
                        Assert.True(word.EndSeconds >= word.StartSeconds && word.Text.Trim().Length > 0);
            }
        }
    }
}
