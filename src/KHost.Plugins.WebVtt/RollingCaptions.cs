using System.Text.RegularExpressions;

namespace KHost.Plugins.WebVtt;

/// <summary>Collapses rolling captions, which show each line again in the cues after its own, to
/// one copy of every line: the copy its own cue times.</summary>
/// <remarks>
/// <para>YouTube's auto-captions (what <c>yt-dlp --write-auto-subs</c> saves) roll two lines up the
/// screen. Each line is written three times:</para>
/// <list type="number">
/// <item>in the cue that brings it in, under the line before, its words timed with inline timestamps
/// (a one-word line has none, and is timed by its cue);</item>
/// <item>in a cue of about 10 ms that holds it alone while it scrolls up;</item>
/// <item>untimed, on top of the next cue, above the line that brings in.</item>
/// </list>
/// <para>Read as written, every line would be sung three times, the second squeezed into 10 ms. So a
/// hold cue (<see cref="HoldSeconds"/> or shorter) whose lines all repeat a neighbouring cue's is
/// dropped, and a cue's leading lines are dropped when they are an untimed copy of the last lines of
/// the cue before it, the two cues meet (within <see cref="MeetSeconds"/>), and the file shows it is
/// rolling there: the cue before timed its own last line with inline timestamps, or a hold cue came
/// between. The cue keeps at least its last line. Roll-up captions of three lines collapse the same
/// way.</para>
/// <para>Nothing else is touched. A chorus line sung twice in back-to-back cues stays twice: a cue
/// that is only that line keeps it, and so does a copy with timestamps of its own, one after a gap,
/// or one in a plain file where nothing is timed or held (a cue showing two lines, the first of
/// them the line before, as in web-platform-tests' comment-in-cue-text.vtt). A dropped line's tags are kept, so a voice span it opens still names the singer of the lines
/// after it.</para>
/// </remarks>
internal static partial class RollingCaptions
{
    /// <summary>A cue this short is never meant to be read: YouTube's holds last 10 ms.</summary>
    internal const double HoldSeconds = 0.02;

    /// <summary>How near the next cue must start to where the last one ended to carry its lines.</summary>
    internal const double MeetSeconds = 0.05;

    // Slightly over, so 0.020 written in the file is still a hold after floating-point sums.
    private const double Tolerance = 1e-6;

    /// <summary>A tag, by the parser's rule: '&lt;' then a letter, digit or '/'.</summary>
    [GeneratedRegex(@"<[A-Za-z0-9/][^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spacing();

    /// <summary>The cues in file order, with hold cues and carried-over lines taken out.</summary>
    public static List<RawCue> Collapse(IReadOnlyList<RawCue> cues)
    {
        ArgumentNullException.ThrowIfNull(cues);

        var spoken = cues.Select(c => c.Payload.Select(Plain).Where(l => l.Length > 0).ToArray()).ToArray();
        var kept = new List<RawCue>(cues.Count);

        string[] lastLines = [];
        var lastEnd = double.NegativeInfinity;
        var lastLineTimed = false;
        var heldSinceLast = false;

        for (var i = 0; i < cues.Count; i++)
        {
            var cue = cues[i];
            if (spoken[i].Length == 0)
            {
                // Nothing to read, nothing to carry; the parser finds no lines in it.
                kept.Add(cue);
                continue;
            }

            if (IsHold(cue) && spoken[i].All(line => Neighbour(i - 1).Contains(line) || Neighbour(i + 1).Contains(line)))
            {
                heldSinceLast = true;
                continue;
            }

            // Rolling, not a cue that shows two lines: the cue before timed its own last line, or a
            // hold came between.
            var rolls = Math.Abs(cue.StartSeconds - lastEnd) <= MeetSeconds + Tolerance && (lastLineTimed || heldSinceLast);
            kept.Add(rolls ? WithoutCarriedLines(cue, lastLines) : cue);

            lastLines = spoken[i];
            lastEnd = cue.EndSeconds;
            lastLineTimed = IsTimed(cue.Payload.Last(line => Plain(line).Length > 0));
            heldSinceLast = false;
        }

        return kept;

        string[] Neighbour(int at) => at >= 0 && at < spoken.Length ? spoken[at] : [];
    }

    private static bool IsHold(RawCue cue) => cue.EndSeconds - cue.StartSeconds <= HoldSeconds + Tolerance;

    /// <summary>The cue less its leading lines that repeat, untimed, the last lines of the cue before.
    /// The longest such run is taken, and the cue's last line is always kept.</summary>
    private static RawCue WithoutCarriedLines(RawCue cue, string[] before)
    {
        // Payload indexes of the lines with words, in order.
        var lines = Enumerable.Range(0, cue.Payload.Count).Where(i => Plain(cue.Payload[i]).Length > 0).ToList();

        for (var run = Math.Min(before.Length, lines.Count - 1); run > 0; run--)
        {
            var carried = lines.Take(run).ToList();
            var repeats = carried.Select((index, k) => Plain(cue.Payload[index]) == before[before.Length - run + k]).All(same => same);
            if (!repeats || carried.Any(index => IsTimed(cue.Payload[index]))) continue;

            var payload = cue.Payload.ToArray();
            foreach (var index in carried) payload[index] = TagsOf(payload[index]);
            return cue with { Payload = payload };
        }

        return cue;
    }

    /// <summary>The words of a payload line, as a reader sees them: no tags, entities decoded, any run
    /// of spacing one space, none at either end.</summary>
    internal static string Plain(string line)
        => Spacing().Replace(VttParser.DecodeEntities(Tag().Replace(line, "")), " ").Trim();

    private static bool IsTimed(string line)
        => Tag().Matches(line).Any(tag => VttParser.TryTimestamp(tag.Value[1..^1].Trim(), out _));

    /// <summary>Only the tags of a line, so a span it opens or closes still does.</summary>
    private static string TagsOf(string line) => string.Concat(Tag().Matches(line).Select(tag => tag.Value));
}
