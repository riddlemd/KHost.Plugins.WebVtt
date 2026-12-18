using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KHost.Common.Lyrics;

namespace KHost.Plugins.WebVtt;

/// <summary>One word, or part of one, as a cue times it.</summary>
/// <param name="StartSeconds">When it is sung.</param>
/// <param name="EndSeconds">When the next timestamp comes, or the cue's end for the last one.</param>
/// <param name="Text">The text, carrying the space before it when it has one.</param>
internal sealed record VttWord(double StartSeconds, double EndSeconds, string Text);

/// <summary>One line of a cue's payload as it is sung: who sings it and its words in order.</summary>
internal sealed record VttLine(string? Voice, IReadOnlyList<VttWord> Words)
{
    public double StartSeconds => Words[0].StartSeconds;

    public double EndSeconds => Words.Max(w => w.EndSeconds);
}

/// <summary>One cue: its window and the lines of its payload that have words in them.</summary>
internal sealed record VttCue(double StartSeconds, double EndSeconds, IReadOnlyList<VttLine> Lines);

/// <summary>What a .vtt file says: its cues in start order.</summary>
internal sealed record VttDocument(IReadOnlyList<VttCue> Cues, bool HasWordTiming);

/// <summary>A cue as written: its window and its payload lines, markup and all.</summary>
internal sealed record RawCue(double StartSeconds, double EndSeconds, IReadOnlyList<string> Payload);

/// <summary>Reads WebVTT (W3C) captions, with the inline <c>&lt;00:00:01.500&gt;</c> timestamps that
/// make them karaoke.</summary>
/// <remarks>
/// Followed from the spec:
/// <list type="bullet">
/// <item>The file must start (after an optional byte-order mark) with <c>WEBVTT</c>, alone or followed
/// by a space or tab. Anything else is not WebVTT and gives <c>null</c>.</item>
/// <item>Blocks are separated by blank lines. <c>NOTE</c>, <c>STYLE</c> and <c>REGION</c> blocks are skipped.</item>
/// <item>A cue is an optional identifier line, a timing line <c>[hh:]mm:ss.ttt --&gt; [hh:]mm:ss.ttt [settings]</c>
/// and payload lines. A cue whose timing line is malformed, or that ends no later than it starts, is skipped.</item>
/// <item>Inline timestamps time the words: text before the first one starts with the cue, every
/// segment runs to the next timestamp, and the last to the cue's end. A timestamp that runs backwards or
/// past the cue is held inside it.</item>
/// <item><c>&lt;v Name&gt;</c> / <c>&lt;v.loud Name&gt;</c> name the singer of a line (a voice span left open
/// runs on to the next lines); the first voice named on a line is the line's, even when words outside any
/// voice span come before it.</item>
/// <item>Caption tokens that are not sung are dropped: square-bracketed sound tags (<c>[Music]</c>) and a
/// speaker-change marker (<c>&gt;&gt;</c>) starting a line. A cue left with no words is skipped.</item>
/// <item>Every other tag is stripped. The annotation of <c>&lt;ruby&gt;</c>, <c>&lt;rt&gt;</c> (and <c>&lt;rp&gt;</c>) is
/// dropped, leaving the base text, since it would sit in the line as a second copy of the words.</item>
/// <item>Entities <c>&amp;amp; &amp;lt; &amp;gt; &amp;nbsp; &amp;lrm; &amp;rlm;</c> and numeric ones are decoded; anything
/// else is left as written.</item>
/// <item>Cue settings (<c>line</c>, <c>position</c>, <c>align</c>, <c>size</c>, <c>vertical</c>, <c>region</c>) are
/// ignored: the screen's karaoke layout decides where words go.</item>
/// </list>
/// A payload line is a line of lyrics: a two-line cue is two lines sung one after the other. Rolling
/// captions (YouTube's auto-captions), which show every line again in the cues after its own, are
/// collapsed to one copy of each line first; see <see cref="RollingCaptions"/>. A cue with
/// no inline timestamps has its words share the cue's time by length, so the chase sweeps it.
/// Nothing here throws on bad input; what cannot be read is skipped.
/// </remarks>
internal static partial class VttParser
{
    /// <summary>Returns the document, or null when the text is not WebVTT.</summary>
    public static VttDocument? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        if (!text.StartsWith("WEBVTT", StringComparison.Ordinal)) return null;
        if (text.Length > 6 && text[6] is not (' ' or '\t' or '\n' or '\r')) return null;

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        var raw = new List<RawCue>();
        foreach (var block in Blocks(lines))
            if (ReadTiming(block) is { } cue) raw.Add(cue);

        var cues = new List<VttCue>();
        var hasWordTiming = false;

        foreach (var cue in RollingCaptions.Collapse(raw))
        {
            var (payloadLines, hasStamps) = ReadPayload(string.Join('\n', cue.Payload), cue.StartSeconds, cue.EndSeconds);
            if (payloadLines.Count == 0) continue;
            cues.Add(new VttCue(cue.StartSeconds, cue.EndSeconds, payloadLines));
            hasWordTiming |= hasStamps;
        }

        // Stable: cues that start together keep the file's order.
        return new VttDocument([.. cues.OrderBy(c => c.StartSeconds)], hasWordTiming);
    }

    /// <summary>The blocks after the header, in file order.</summary>
    private static IEnumerable<List<string>> Blocks(string[] lines)
    {
        var block = new List<string>();
        var first = true;

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                if (block.Count > 0)
                {
                    foreach (var b in Emit(block, first)) yield return b;
                    first = false;
                }

                block = [];
                continue;
            }

            block.Add(line);
        }

        if (block.Count > 0)
            foreach (var b in Emit(block, first)) yield return b;
    }

    /// <summary>The header block is not a cue, except when the file runs a cue straight on from it
    /// with no blank line between, which is common enough to read.</summary>
    private static IEnumerable<List<string>> Emit(List<string> block, bool isHeader)
    {
        if (!isHeader)
        {
            yield return block;
            yield break;
        }

        var arrow = block.FindIndex(1, l => l.Contains("-->", StringComparison.Ordinal));
        if (arrow > 0) yield return block[arrow..];
    }

    /// <summary>A cue's timing and its payload lines as written.</summary>
    private static RawCue? ReadTiming(List<string> block)
    {
        // The timing line is the first or second line (an identifier may come first).
        var at = block[0].Contains("-->", StringComparison.Ordinal) ? 0
            : block.Count > 1 && block[1].Contains("-->", StringComparison.Ordinal) ? 1
            : -1;

        // No arrow: a NOTE, STYLE or REGION block, or junk. Neither is a cue.
        if (at < 0) return null;
        if (!TryTiming(block[at], out var start, out var end)) return null;

        return new RawCue(start, end, [.. block.Skip(at + 1)]);
    }

    // ---- timing ----

    /// <summary>Reads <c>start --&gt; end [settings]</c>. The settings are not read.</summary>
    internal static bool TryTiming(string line, out double start, out double end)
    {
        start = end = 0;

        var arrow = line.IndexOf("-->", StringComparison.Ordinal);
        if (arrow < 0) return false;

        if (!TryTimestamp(line[..arrow].Trim(' ', '\t'), out start)) return false;

        var rest = line[(arrow + 3)..].TrimStart(' ', '\t');
        var cut = rest.IndexOfAny([' ', '\t']);
        var endText = cut < 0 ? rest : rest[..cut];

        return TryTimestamp(endText, out end) && end > start;
    }

    /// <summary>Reads <c>[h+:]mm:ss.ttt</c>. Minutes and seconds are two digits under 60; the fraction
    /// takes a comma too (SRT habit) and one to three digits.</summary>
    internal static bool TryTimestamp(string text, out double seconds)
    {
        seconds = 0;

        var dot = text.LastIndexOfAny(['.', ',']);
        if (dot < 0) return false;

        var parts = text[..dot].Split(':');
        var fraction = text[(dot + 1)..];

        if (parts.Length is not (2 or 3) || fraction.Length is 0 or > 3 || !AllDigits(fraction)) return false;
        if (parts[^1].Length != 2 || parts[^2].Length != 2) return false;
        if (parts.Length == 3 && (parts[0].Length == 0 || !AllDigits(parts[0]))) return false;
        if (!AllDigits(parts[^1]) || !AllDigits(parts[^2])) return false;

        var s = int.Parse(parts[^1], CultureInfo.InvariantCulture);
        var m = int.Parse(parts[^2], CultureInfo.InvariantCulture);
        if (s > 59 || m > 59) return false;

        double hours = 0;
        if (parts.Length == 3 && !double.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours)) return false;

        var millis = int.Parse(fraction, CultureInfo.InvariantCulture) * Math.Pow(10, 3 - fraction.Length);
        seconds = hours * 3600 + m * 60 + s + millis / 1000.0;
        return true;
    }

    private static bool AllDigits(string s) => s.Length > 0 && s.All(c => c is >= '0' and <= '9');

    // ---- payload ----

    /// <summary>A stretch of text between two timestamps (or a voice-less start and the first one).</summary>
    private sealed record Segment(double Start, double End, string Text, int StartLine);

    private sealed record Open(string Name, string? Voice);

    private static (List<VttLine> Lines, bool HasStamps) ReadPayload(string payload, double cueStart, double cueEnd)
    {
        var segments = new List<Segment>();
        var voices = new Dictionary<int, string?>();
        var stack = new List<Open>();
        var text = new StringBuilder();
        var segStart = cueStart;
        var segLine = 0;
        var lineNo = 0;
        var hasStamps = false;

        void Flush(double end)
        {
            if (text.Length > 0) segments.Add(new Segment(segStart, end, text.ToString(), segLine));
            text.Clear();
        }

        void Add(string run)
        {
            if (stack.Any(o => o.Name is "rt" or "rp")) return;

            foreach (var c in run)
            {
                if (c == '\n')
                {
                    text.Append('\n');
                    lineNo++;
                }
                else if (c is ' ' or '\t' or '\r' or '\f')
                {
                    if (text.Length == 0 || text[^1] is not (' ' or '\n')) text.Append(' ');
                }
                else
                {
                    text.Append(c);
                    // The first singer named on the line is its singer, even after words sung outside
                    // any voice span ("I like <v Salame>lime.</v>").
                    if (stack.LastOrDefault(o => o.Name == "v")?.Voice is { } voice)
                        voices.TryAdd(lineNo, voice);
                }
            }
        }

        var i = 0;
        while (i < payload.Length)
        {
            if (payload[i] == '<' && i + 1 < payload.Length && (char.IsAsciiLetterOrDigit(payload[i + 1]) || payload[i + 1] == '/')
                && payload.IndexOf('>', i + 1) is var close and > 0)
            {
                var tag = payload[(i + 1)..close];
                i = close + 1;

                if (TryTimestamp(tag.Trim(), out var stamp))
                {
                    hasStamps = true;
                    stamp = Math.Clamp(stamp, segStart, cueEnd);
                    Flush(stamp);
                    segStart = stamp;
                    segLine = lineNo;
                }
                else if (tag[0] == '/')
                {
                    var name = TagName(tag[1..]);
                    var open = stack.FindLastIndex(o => o.Name == name);
                    if (open >= 0) stack.RemoveRange(open, stack.Count - open);
                }
                else
                {
                    var name = TagName(tag);
                    string? voice = null;

                    if (name == "v")
                    {
                        var space = tag.IndexOfAny([' ', '\t', '\n']);
                        var annotation = space < 0 ? "" : DecodeEntities(tag[(space + 1)..]).Trim(' ', '\t', '\n');
                        voice = annotation.Length == 0 ? null : annotation;
                    }

                    stack.Add(new Open(name, voice));
                }

                continue;
            }

            var next = payload.IndexOf('<', i + 1);
            if (next < 0) next = payload.Length;

            Add(DecodeEntities(payload[i..next]));
            i = next;
        }

        Flush(cueEnd);

        return (BuildLines(segments, voices, hasStamps), hasStamps);
    }

    /// <summary>The tag's name, lower case, without its classes or annotation.</summary>
    private static string TagName(string tag)
    {
        var end = tag.IndexOfAny(['.', ' ', '\t', '\n']);
        return (end < 0 ? tag : tag[..end]).ToLowerInvariant();
    }

    // ---- words ----

    private static List<VttLine> BuildLines(List<Segment> segments, Dictionary<int, string?> voices, bool hasStamps)
    {
        // A segment may run across payload lines; its time is shared out between them by length.
        var perLine = new SortedDictionary<int, List<VttWord>>();
        var lineHasWords = new HashSet<int>();

        foreach (var segment in segments)
        {
            var pieces = segment.Text.Split('\n');
            for (var k = 0; k < pieces.Length; k++)
            {
                pieces[k] = WithoutCaptionTokens(pieces[k], atLineStart: !lineHasWords.Contains(segment.StartLine + k));
                if (pieces[k].Trim(' ').Length > 0) lineHasWords.Add(segment.StartLine + k);
            }

            var weights = pieces.Select(p => (double)p.Trim(' ').Length).ToArray();
            var total = weights.Sum();
            // Space alone has no weight but still separates the words either side of it.

            var at = segment.Start;
            for (var k = 0; k < pieces.Length; k++)
            {
                var to = k == pieces.Length - 1 ? segment.End : at + (segment.End - segment.Start) * weights[k] / Math.Max(total, 1);
                if (pieces[k].Length > 0)
                {
                    if (!perLine.TryGetValue(segment.StartLine + k, out var words))
                        perLine[segment.StartLine + k] = words = [];
                    words.Add(new VttWord(at, to, pieces[k]));
                }

                at = to;
            }
        }

        var lines = new List<VttLine>();
        foreach (var (index, pieces) in perLine)
        {
            // No timestamps: the line is one piece, and its words share its time by length.
            var words = Tidy(hasStamps ? pieces : [.. pieces.SelectMany(SpreadWords)]);
            if (words.Count > 0)
                lines.Add(new VttLine(voices.GetValueOrDefault(index), words));
        }

        return lines;
    }

    /// <summary>A piece of a line less what captions show that is not sung: square-bracketed sound
    /// tags (<c>[Music]</c>, <c>[Applause]</c>, <c>[music and singing]</c>) anywhere, and the speaker-change
    /// marker (<c>&gt;&gt;</c> or <c>&gt;&gt;&gt;</c>) at the start of a line. Words in parentheses, such as a
    /// backing vocal's <c>(ooh)</c>, are sung and kept.</summary>
    private static string WithoutCaptionTokens(string piece, bool atLineStart)
    {
        if (piece.Length == 0) return piece;

        var text = SoundTag().Replace(piece, "");
        if (atLineStart) text = SpeakerChange().Replace(text, "");

        return text.Length == piece.Length ? text : RunOfSpaces().Replace(text, " ");
    }

    [GeneratedRegex(@"\[[^\[\]\n]*\]")]
    private static partial Regex SoundTag();

    [GeneratedRegex(@"^ *>{2,3}(?= |$)")]
    private static partial Regex SpeakerChange();

    [GeneratedRegex(" {2,}")]
    private static partial Regex RunOfSpaces();

    /// <summary>Splits an untimed piece into its words, sharing its time by length, as
    /// <see cref="LyricSyllables.SpreadByLength"/> does for every lyrics plugin.</summary>
    /// <remarks>A no-break space (<c>&amp;nbsp;</c>) holds two words together in WebVTT, where the shared
    /// helper would split at any space: it is stood in for by a character the piece does not use, and
    /// put back after.</remarks>
    private static IEnumerable<VttWord> SpreadWords(VttWord piece)
    {
        var text = piece.Text;
        var stand = '\0';

        if (text.Contains(NoBreakSpace))
        {
            stand = Enumerable.Range(0xE000, 0x1900).Select(c => (char)c).First(c => !text.Contains(c));
            text = text.Replace(NoBreakSpace, stand);
        }

        return LyricSyllables.SpreadByLength(piece.StartSeconds, piece.EndSeconds, text)
            .Select(s => new VttWord(s.StartSeconds, s.EndSeconds, stand == '\0' ? s.Text : s.Text.Replace(stand, NoBreakSpace)));
    }

    private const char NoBreakSpace = '\u00A0';

    /// <summary>Makes the spacing right: no space at either end of the line or twice running, and a
    /// piece that is only space gives its space to the next piece instead of being a syllable.</summary>
    private static List<VttWord> Tidy(List<VttWord> pieces)
    {
        var words = new List<VttWord>();
        var pendingSpace = false;

        foreach (var piece in pieces)
        {
            var body = piece.Text.Trim(' ');
            if (body.Length == 0)
            {
                pendingSpace |= piece.Text.Length > 0;
                continue;
            }

            var space = words.Count > 0 && (pendingSpace || piece.Text[0] == ' ');
            words.Add(piece with { Text = (space ? " " : "") + body });
            pendingSpace = piece.Text[^1] == ' ';
        }

        return words;
    }

    // ---- entities ----

    /// <summary>Decodes the character references WebVTT defines (<c>&amp;amp; &amp;lt; &amp;gt; &amp;nbsp; &amp;lrm;
    /// &amp;rlm;</c>) and numeric ones. Anything else is left as written.</summary>
    internal static string DecodeEntities(string text)
    {
        if (text.IndexOf('&') < 0) return text;

        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '&' && text.IndexOf(';', i + 1) is var semi and > 0 && semi - i <= 10
                && Entity(text[(i + 1)..semi]) is { } decoded)
            {
                result.Append(decoded);
                i = semi;
            }
            else
            {
                result.Append(text[i]);
            }
        }

        return result.ToString();
    }

    private static string? Entity(string name)
    {
        switch (name)
        {
            case "amp": return "&";
            case "lt": return "<";
            case "gt": return ">";
            case "nbsp": return "\u00A0";
            case "lrm": return "\u200E";
            case "rlm": return "\u200F";
        }

        if (name.Length < 2 || name[0] != '#') return null;

        var hex = name[1] is 'x' or 'X';
        var digits = name[(hex ? 2 : 1)..];

        return digits.Length > 0
            && int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var code)
            && code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF)
                ? char.ConvertFromUtf32(code)
                : null;
    }
}
