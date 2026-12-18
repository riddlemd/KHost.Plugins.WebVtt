# Test fixtures

Real WebVTT files the tests read as they are, byte for byte (`.gitattributes` keeps git from changing their line
endings: several mix CR, LF and CRLF on purpose). Only files whose licence allows them here are copied in; lyrics and
captions of copyrighted songs are not.

| file | what it exercises | source | licence |
|---|---|---|---|
| `mdn-cue-classes-voice.vtt` | cue classes on every tag, ruby, a voice with a class | [MDN, Web Video Text Tracks Format](https://developer.mozilla.org/en-US/docs/Web/API/WebVTT_API/Web_Video_Text_Tracks_Format) | CC0-1.0 (MDN code samples) |
| `mdn-style-block.vtt` | a `STYLE` block before the cues | same page | CC0-1.0 |
| `mdn-voice-lang.vtt` | `<lang>` spans, and a voice span part way along a line | same page | CC0-1.0 |
| `wpt-comment-in-cue-text.vtt` | `NOTE` inside cue text and as blocks | [web-platform-tests `webvtt/parsing/file-parsing/tests/support/comment-in-cue-text.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/comment-in-cue-text.vtt) | BSD-3-Clause (W3C, web-platform-tests) |
| `wpt-header-regions.vtt` | `REGION` definitions in the header | [wpt `.../support/header-regions.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/header-regions.vtt) | BSD-3-Clause |
| `wpt-newlines.vtt` | CR, LF and CRLF line endings mixed | [wpt `.../support/newlines.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/newlines.vtt) | BSD-3-Clause |
| `wpt-regions-id.vtt` | region ids | [wpt `.../support/regions-id.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/regions-id.vtt) | BSD-3-Clause |
| `wpt-settings-multiple.vtt` | several cue settings on a timing line | [wpt `.../support/settings-multiple.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/settings-multiple.vtt) | BSD-3-Clause |
| `wpt-signature-bom.vtt` | a byte-order mark, and a header with no cues | [wpt `.../support/signature-bom.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/signature-bom.vtt) | BSD-3-Clause |
| `wpt-timings-omitted-hours.vtt` | timestamps with no hours | [wpt `.../support/timings-omitted-hours.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/timings-omitted-hours.vtt) | BSD-3-Clause |
| `wpt-whitespace-chars.vtt` | tabs and form feeds around timings | [wpt `.../support/whitespace-chars.vtt`](https://github.com/web-platform-tests/wpt/blob/master/webvtt/parsing/file-parsing/tests/support/whitespace-chars.vtt) | BSD-3-Clause |
| `youtube-rolling-battle-hymn.vtt` | YouTube rolling auto-captions: words timed in the cue that brings a line in, 10 ms hold cues, the line again untimed above the next, a one-word line with no timestamps, `[Music]`/`[Applause]` tags, a `>>` speaker marker, and a chorus line sung three times that must stay three times | hand-made for this repo, copying the layout of a real auto-caption download (`yt-dlp --write-auto-subs`) | MIT (this repo); words from *The Battle Hymn of the Republic*, Julia Ward Howe, 1862, public domain |

The web-platform-tests files are Copyright © web-platform-tests contributors, under the
[3-Clause BSD License](https://github.com/web-platform-tests/wpt/blob/master/LICENSE.md).
