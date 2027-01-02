[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# GRC2

GRC2 is a MelonLoader/Harmony mod project for injecting custom charts, BGM, BGA, artwork and metadata into GUNVOLT RECORDS Cychronicle.

## Documentation

Start with the documents below.

- [Documentation index](GRC%20리드미-en/README.md)
- [Current hook map](GRC%20리드미-en/maintenance/HOOK_MAP.md)
- [Game update response guide](GRC%20리드미-en/maintenance/업데이트_대응_가이드.md): the procedure for finding what broke after a Steam update
- [Known issues](GRC%20리드미-en/maintenance/알려진_문제.md): issues not yet fixed. Check section A first before reinstalling the game or moving to another PC.
- [Chart authoring rules](GRC%20리드미-en/bms/BMS_파싱_및_변환_로직_가이드.md): BMS channels and note values, BGM at 48kHz, UTF-8 recommended for `info.txt`
- [Harmony layer README](GRC2/Harmony/README.en.md)

Documents from before the cleanup and previously generated notes are kept in [`GRC 리드미/archive`](GRC%20리드미/archive) (archive of the docs folder). These are not current reference documents; use them only to look up past context.

## User summary

Paths are relative to the game folder (`GUNVOLT RECORDS Cychronicle\`).

| Location | Purpose |
| --- | --- |
| `Mods\GRC2.dll` | The mod itself |
| `hwa\<song folder>\` | One song: `*.bms`, `info.txt` (UTF-8 recommended; Notepad ANSI and Shift-JIS are also read), BGM (`.ogg/.mp3/.wav`, 48kHz), artwork (`.png/.jpg`), BGA (`.mp4`). Put the files directly inside the song folder — if unzipping creates an extra level such as `song\song\…`, that song is not loaded and the log and `check_songs.ps1` report it (v0.9.107, G6). Other formats such as `.bmson`, `.flac`, `.webm` and `.bmp` are not read; if only those are present, you are told that the template song's file will be used instead (v0.9.108, G7). |
| `hwa\fonts\` | (Optional) Fonts (`.ttf/.otf/.ttc`) for drawing characters missing from the game fonts. They are used in this order: this folder → the mod's built-in Sunflower Light → Windows fonts (YaHei, JhengHei, Yu Gothic, Malgun Gothic). This folder is not scanned as a song folder. |
| `savecustomkey\config.txt` | Settings such as AutoPlay, the judgment bar and BlockSave. Changes apply from the next play. With `VerboseLog=1`, detailed per-song and per-note logs are written (default 0). Set `SmokeTest=1` and start the game: with the sound muted it plays one custom song by itself and logs `[SmokeTest] PASS`/`FAIL` (default 0, nothing is saved). |

- **How to write the settings file:** One `key=value` per line; lines starting with `#` or `//` are comments. You can add an end-of-line comment after a space following the value (`AutoPlay=1 # for practice`, v0.9.15, H3b).
  If the same key appears more than once, the last value is used and a warning is shown. If the file was created by an older version and lacks new keys, those keys are appended to the end of the file with descriptions and default values when the game starts (v0.9.97, H16; other lines are left untouched).
  Files that are not UTF-8 (such as Notepad's ANSI) are not modified; this is only reported in the log. If you need a fresh file containing every key and description, delete `config.txt` and start the game.
  Write decimals with a period, as in `0.8`. Comma decimals (`0,8`) and full-width digits (`０．８`) are also read, but the log reports "read as 0.8" (v0.9.105, H17).
- **Song check:** After adding songs, run `powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1` to see, without starting the game, which files each song will use and
  the BGM sample rate, with warnings for BGM that is not 48kHz (notes gradually drift) and for `info.txt` files with garbled characters (v0.9.24).
  It also reads the charts with the installed mod and shows the note count and the time of the last note, along with warnings such as charts that cannot be put into the game because the end note is missing, and overlapping notes (v0.9.91). It also reports lines in `info.txt` that could not be used (key typos, non-numeric difficulty) and unknown character names (v0.9.92).
  It also reports songs whose BGM ends before the last note, and `.mp4` files that are not H.264 and so may not show the background video (v0.9.93). During play, a warning also appears at the top of the screen if the BGM is not 48kHz.
- **Song count:** Up to about 7,900 songs (MusicID 54–7999, excluding values reserved by the game, assigned automatically in memory without an external map file). The previous limit was 458 songs.
- **Adding and editing songs:** If you add songs to `hwa` or edit `info.txt`, BMS or artwork while the game is running, the changes are applied when you re-enter the song select screen.
- **Long song titles:** On the song select screen, if the selected song's title is longer than its field, it scrolls sideways to show the whole title.
- **Garbled characters (□):** Characters missing from the game fonts (such as Simplified Chinese characters) are drawn with the fallback fonts above. Hangul syllables missing from the game's Korean font (such as `텀`, `탬`, `블`) are drawn with a similar-looking built-in font so they do not stand out.
- **Song select filter:** A "Custom songs" option is added to the "Series" row of the sort and filter window. Selecting it shows only custom songs.
- **Font license:** The built-in font [Sunflower](https://fonts.google.com/specimen/Sunflower) (Copyright 2008 The Sunflower Project Authors) is licensed under the SIL Open Font License 1.1. On first run, the font and its license file (`Sunflower-OFL.txt`) are extracted to `UserData\GRC2\fonts\`.

## Source layout

- Main mod source: `GRC2/`
- Tests: `GRC2.Tests/`
- Currently maintained C# sources excluding `bin/obj`: 101 in `GRC2`, 159 in `GRC2.Tests`
- Under SDK-style project rules, `.cs` sources under `GRC2/` and `GRC2.Tests/` are included in compilation automatically.
- The current hook ownership structure is documented in [`GRC 리드미/maintenance/HOOK_MAP.en.md`](GRC%20리드미-en/maintenance/HOOK_MAP.md).

## Verification

You can run the tests for the whole solution or for a specific test project.

```powershell
dotnet test GRC2.sln --logger "console;verbosity=normal"
```

Alternatively, run `test_debug.bat` or specify the test project directly as below (as of v0.16.2 on 2027-01-02, including golden tests on real chart and song folders). Use `tools\check_game_version.ps1` to check, without starting the game, whether the installed game matches the verified build.

```powershell
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --logger "console;verbosity=normal"
```
