using System.Text.RegularExpressions;
using KHost.Abstractions.Models;

namespace KHost.Plugins.WebVtt;

/// <summary>Lays a .vtt file's lines out as two rolling lines, the way a karaoke screen shows them.</summary>
/// <remarks>
/// Each payload line is a page of its own with a fixed slot, top or bottom, taken in turn, in the
/// order the lines start (a cue's lines are sung one after the other, so they follow each other).
/// A line appears once its slot is free (the line two before it has gone) and no more than
/// <see cref="ShowAheadSeconds"/> early, and goes shortly after its last word, so the singer reads
/// the next line while singing this one.
///
/// WebVTT lets cues overlap. Two lines sung together simply sit in both slots. A third has to wait
/// for a slot, and may come up part way through its words; a line is never taken off before its own
/// last word to make room.
///
/// The screen draws a line from its box's left edge and only shrinks text to fit, so centring is
/// done here from an estimate of the text's width at the screen's weight of sans-serif.
/// </remarks>
internal static partial class VttLayout
{
    /// <summary>The page the boxes are measured in; the screen scales it to fit.</summary>
    internal static readonly LyricBox Bounds = new(0, 0, 640, 360);

    /// <summary>How early a line may appear in its slot.</summary>
    internal const double ShowAheadSeconds = 4;

    /// <summary>How long a line stays after its last word.</summary>
    internal const double HoldSeconds = 0.5;

    /// <summary>A silence this long before a line gets a count-in bar.</summary>
    internal const double CountInGapSeconds = 8;

    /// <summary>A file states no length; the song is taken to run this long past its last word.</summary>
    internal const double TailSeconds = 1;

    private const double LineHeight = 48;
    private const double TopSlotY = 128;
    private const double SlotGap = 8;
    private const double SideMargin = 20;

    // The screen draws at 0.82 of the box's height in a 600-weight sans-serif, whose average
    // character runs a little over half its size.
    private const double CharWidthPerHeight = 0.82 * 0.56;

    [GeneratedRegex(@"[\p{IsHebrew}\p{IsArabic}]")]
    private static partial Regex RightToLeftLetter();

    public static TimedLyrics? Lay(VttDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Cue order is start order; a cue's own lines can start later than the next cue's, so sort again.
        var lines = document.Cues.SelectMany(c => c.Lines).OrderBy(l => l.StartSeconds).ToList();
        if (lines.Count == 0) return null;

        var from = new double[lines.Count];
        var until = new double[lines.Count];

        for (var i = 0; i < lines.Count; i++)
        {
            var sameSlotBefore = i >= 2 ? until[i - 2] : 0;
            from[i] = Math.Max(sameSlotBefore, Math.Max(0, lines[i].StartSeconds - ShowAheadSeconds));

            var nextSameSlot = i + 2 < lines.Count ? lines[i + 2].StartSeconds : double.MaxValue;
            var end = lines[i].EndSeconds;
            until[i] = Math.Max(Math.Max(from[i], end), Math.Min(end + HoldSeconds, nextSameSlot));
        }

        var pages = new List<LyricPage>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            pages.Add(new LyricPage
            {
                ShowFromSeconds = from[i],
                ShowUntilSeconds = until[i],
                Voice = lines[i].Voice,
                Lines =
                [
                    new LyricLine
                    {
                        Position = BoxFor(lines[i], slot: i % 2),
                        Syllables = [.. lines[i].Words.Select(w => new LyricSyllable(w.StartSeconds, w.EndSeconds, w.Text))],
                    },
                ],
            });
        }

        return new TimedLyrics
        {
            DurationSeconds = lines.Max(l => l.EndSeconds) + TailSeconds,
            Bounds = Bounds,
            Pages = pages,
            CountIns = CountIns(lines),
            IsRightToLeft = lines.Any(l => l.Words.Any(w => RightToLeftLetter().IsMatch(w.Text))),
        };
    }

    /// <summary>A bar over the top slot through the last few seconds of every long silence.</summary>
    private static List<LyricCountIn> CountIns(IReadOnlyList<VttLine> lines)
    {
        var bars = new List<LyricCountIn>();
        var silenceFrom = 0.0;

        foreach (var line in lines)
        {
            if (line.StartSeconds - silenceFrom >= CountInGapSeconds)
            {
                bars.Add(new LyricCountIn
                {
                    StartSeconds = line.StartSeconds - 3,
                    EndSeconds = line.StartSeconds,
                    Position = new LyricBox(Bounds.Width / 2 - 100, TopSlotY - 28, 200, 12),
                    StepSeconds = 1,
                    Steps = 3,
                });
            }

            silenceFrom = Math.Max(silenceFrom, line.EndSeconds);
        }

        return bars;
    }

    private static LyricBox BoxFor(VttLine line, int slot)
    {
        var characters = line.Words.Sum(w => w.Text.Length);
        var width = Math.Min(Bounds.Width - 2 * SideMargin, Math.Max(LineHeight, characters * LineHeight * CharWidthPerHeight));
        var y = TopSlotY + slot * (LineHeight + SlotGap);

        return new LyricBox((Bounds.Width - width) / 2, y, width, LineHeight);
    }
}
