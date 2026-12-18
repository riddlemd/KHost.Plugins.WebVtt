<div align="center">

![KHost.Plugins.WebVtt: captions become karaoke](docs/assets/social-preview.png)

[![KHost 2.6+](https://img.shields.io/badge/KHost-2.6%2B-c8372d)](https://github.com/riddlemd/KHost)
[![KHost contracts 1.6](https://img.shields.io/badge/KHost-contracts%201.6-2f6f78)](https://github.com/riddlemd/KHost)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-lightgrey)](https://github.com/riddlemd/KHost)
[![WebVTT](https://img.shields.io/badge/W3C-WebVTT-F0B85C)](https://www.w3.org/TR/webvtt1/)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

[Install](#install) ·
[What it reads](#what-it-reads) ·
[Build from source](#build-from-source) ·
[License](#license)

</div>

---

A lyrics provider for [KHost](https://github.com/riddlemd/KHost). It shows the words from a
[WebVTT](https://www.w3.org/TR/webvtt1/) file sitting beside a song (`song.mp4` + `song.vtt`), word by word when the
file times its words with inline timestamps.

It is a format plugin: no catalog, no search, nothing to configure. A song with a `.vtt` beside it gets its words on the
screen; a song without one plays as before.

## Install

Needs KHost 2.6.0 or later.

**By hand:** unzip the [release](https://github.com/riddlemd/KHost.Plugins.WebVtt/releases/latest) into its own folder
under KHost's `plugins/` directory, enable it on KHost's Plugins page, and restart KHost. The zip carries
`manifest.json`, the entry dll and its `.deps.json`, and never a copy of the KHost contract assemblies.

## What it reads

The `.vtt` must share the song's name (`Song.mp4` → `Song.vtt`; on Linux the case may differ). Only plain audio and
video files are claimed. A CD+G song's words are its picture, so a `.vtt` beside an MP3+G pair is left alone, and
`.cdg`, `.zip` and other plugins' containers are never claimed. Files over 1 MB are ignored.

The file is read as UTF-8 (WebVTT's own encoding); a byte-order mark for UTF-8 or UTF-16 is honoured, and a file
that is not valid UTF-8 is read as Latin-1 rather than refused.

Supported:

- The `WEBVTT` header (a byte-order mark and header text are fine); a file that does not start with it is ignored.
- Cues with or without an identifier, hours optional in timestamps (`00:01.500`, `01:00:01.500`), any line ending.
- **Inline word timing:** `<00:00:01.500>` gives karaoke timing. Text before the first one starts with the cue, each
  piece runs to the next timestamp and the last to the cue's end. A split word (`Ka<…>ra<…>oke`) is lit part by part.
- **Cues with no inline timestamps:** the words share the cue's time by length, so the chase still sweeps the line.
- **Voices:** `<v Name>` and `<v.loud Name>` set the singer of a line, for duets.
- Entities `&amp; &lt; &gt; &nbsp; &lrm; &rlm;` and numeric ones (`&#233;`, `&#x1F3A4;`).
- **Multi-line cues:** each payload line is a line of lyrics, sung one after the other in the cue's time.
- **YouTube auto-captions** (`yt-dlp --write-auto-subs`): these roll two lines up the screen, writing each line three
  times (timed in its own cue, held alone for 10 ms, then untimed above the next line). Each line is shown once, with
  its own word timing. Only that pattern is collapsed, and only where the file shows it rolls (the line was timed in its
own cue, or held in a short cue between): a chorus line sung twice in back-to-back cues stays twice, and so does a
plain cue that shows the line before it again.
- **Caption tokens that are not sung** are dropped: square-bracketed sound tags (`[Music]`, `[Applause]`,
  `[music and singing]`) and the speaker-change marker `>>` at the start of a line. A cue left empty is skipped. Words in
  parentheses, such as `(ooh)`, are sung and kept.
- **Overlapping cues:** both are shown, in the two rolling slots; a third waits for a slot, and a line is never taken
  off before its last word.
- Long silences get a count-in bar, and Hebrew/Arabic text is drawn right to left.

Ignored:

- `NOTE`, `STYLE` and `REGION` blocks, and CSS.
- Cue settings (`line`, `position`, `align`, `size`, `vertical`, `region`): the karaoke layout, two centred rolling
  lines, decides where words go.
- Styling tags (`<c>`, `<i>`, `<b>`, `<u>`, `<lang>`) are stripped and their text kept.
- Ruby annotations (`<rt>`, `<rp>`) are dropped, leaving the base text.
- Cues that are malformed, or end no later than they start, are skipped; the rest of the file is still read.

## Build from source

The plugin builds against the published contracts, `KHost.Abstractions` and `KHost.Common` 1.6.0, as NuGet packages.

```bash
dotnet build src/KHost.Plugins.WebVtt -c Release
dotnet test
```

The payload is `src/KHost.Plugins.WebVtt/bin/Release/net10.0/`.

## License

[MIT](LICENSE) © 2026 Michael Riddle
