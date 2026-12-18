[한국어](../../GRC%20리드미/bms/BMS_파싱_및_변환_로직_가이드.md) · [English](BMS_파싱_및_변환_로직_가이드.md) · [日本語](../../GRC%20리드미-ja/bms/BMS_파싱_및_변환_로직_가이드.md) · [简体中文](../../GRC%20리드미-zh-CN/bms/BMS_파싱_및_변환_로직_가이드.md)

> This is a translation of the Korean document.

# BMS Parsing and Conversion Overview (Chart Authoring Guide)

Gives an overview of how a BMS chart becomes in-game notes and summarizes the rules to follow when authoring charts.
Implementation details are split across the three documents below. (Based on 2026-12-07 v0.9.14 code)

| Document | Contents |
|----------|----------|
| [BMS_파서_내부_구조_분석.md](BMS_파서_내부_구조_분석.md) | File → `BmsNote` (channels, note values, BPM, time calculation) |
| [노트_생성_및_변환_파이프라인.md](노트_생성_및_변환_파이프라인.md) | `BmsNote` → game `NoteCreateData[]`, injection cancellation conditions |
| [홀드_노트_처리_가이드.md](홀드_노트_처리_가이드.md) | Hold (`02`/`19`) and fairy (`11`–`18`/`1A`–`1B`) start/end matching |

## Overall Flow

```
Game start: SceneDetector.OnInitializeMelon
  └─ Parse only the currently selected album's BMS → ParsedBmsNotesByFile (full-path key cache)
Enter play scene: SceneDetector.ReloadCurrentAlbumAssets
  └─ First BMS of current album (re-parsed if uncached or modified time changed) → NoteArrayHooks.UpdateBmsNotes
cFairyModeNotesManager.createAllNote [prefix: NoteArrayHooks]
  └─ If ShouldInjectCustomContent()
       BmsNoteConverter.ConvertBmsNotesToNoteCreateData
         ├─ Success → replace mFairyNoteCreateDataArray
         └─ null (injection cancelled) → keep original array + 8s GameHud warning: original song notes appear over custom BGM
```

- If an album contains multiple BMS files, **only the first file alphabetically** is injected ([알려진_문제.md](../maintenance/알려진_문제.md) H8).
- `createAllNote` is also called from the option preview window in the song select scene, but the mod only injects in the play scene, so the preview shows the original sample notes
  untouched (fixed 2026-10-04, [알려진_문제.md](../maintenance/알려진_문제.md) H1).
- When injection is cancelled, a warning is displayed at the top of the play screen for 8 seconds and the detailed reason is logged (`BMS 노트 주입이 취소되었습니다`, H2).
- Editing a BMS takes effect from the next play (or re-entering song select) without restarting the game (H12).
- No injection occurs when a custom song is not selected, or in `SoundPlayerScene`/`MoviePlayer_MovieSelect`.

## Chart Authoring Rules

### Lanes (Channels)

| Channel | Position | Game Value |
|---------|----------|------------|
| 16 | Left Lane 1 | `Left` / `Lane_1` |
| 11 | Left Lane 2 | `Left` / `Lane_2` |
| 12 | Left Lane 3 | `Left` / `Lane_3` |
| 14 | Right Lane 1 | `Right` / `Lane_1` |
| 15 | Right Lane 2 | `Right` / `Lane_2` |
| 18 | Right Lane 3 | `Right` / `Lane_3` |

Other channels have no lanes and are discarded. If 1P 13/17/19, 2P 21–29, or long-note channels 51–59/61–69 contain **note-type table values (`01`–`0A`, `11`–`1B`)**,
a warning `게임 레인이 없는 채널(…)에 노트 값 … 버렸습니다` is logged once per chart (v0.9.11, [알려진_문제.md](../maintenance/알려진_문제.md) E7).
Placing `0I` (`music.ogg`) on 2P channel 21 to preview BGM in an editor—as current charts do—is not a note-type value and does not warn.

### Long-Note Channels (v0.9.12, E8)

Holds drawn in an editor's long-note mode (`#LNTYPE 1`, default) go into lane channel + 40. Non-zero slots on 51, 52, 54, 55, 56, and 58 are
paired chronologically two by two (start/end) into hold start (`02`) and end (`19`) on the same lane (11, 12, 14, 15, 16, 18). Slot values do not matter, except
when the start is a fairy value (`11`–`18`) and the end is `1A`/`1B`, in which case it becomes a fairy note. An unpaired trailing slot is inserted as a normal note with a warning
(since an unclosed hold cancels injection for the entire song). `#LNTYPE 2` (MGQ) is unsupported; those slots are dropped with a warning.
The traditional method of placing `02`/`19` directly in lane channels also works as before.

### #LNOBJ (v0.9.13, E9)

When `#LNOBJ ZZ` is placed in the header, a `ZZ` slot in a lane channel converts the **immediately preceding note on the same channel** into a hold start (`02`) and becomes the hold end (`19`).
Charts saved by an editor in LNOBJ format (keysound value at start slot, LNOBJ value at end slot) become holds directly.

- If the preceding note is a normal note (`01` or a keysound value not in the note-type table) or `02`, it becomes a hold. If it follows a flick, fairy, or end note—or if there is no preceding note on the same channel—
  that end slot is dropped with a warning (this game has no flick/fairy long notes, and an end without a start cancels injection for the whole song).
- The LNOBJ value must not be in the note-type table (e.g., `ZZ`). If it is a table value such as `#LNOBJ 01`, it is ignored with a warning to avoid conflicting with its existing meaning.
- Without `#LNOBJ`, behavior is unchanged (that value is a normal note).

### Overlapping Notes (v0.9.87, E10)

When two or more notes occupy the same slot on the same channel, following standard BMS behavior, **only the last one written** is kept and a warning is emitted once per chart (including the measure and channel of the first overlap).
The original game only judges one note per press, so leaving overlaps causes a combo break at a spot that looks like a single note. Normal/hold, flick, and fairy use different inputs and are not treated as overlapping with each other.

### Note Values (WAV Numbers)

| Value | Note |
|-------|------|
| `01` | Touch |
| `02` | Hold start — **must have a `19` end on the same lane** |
| `03`–`0A` | Flick (Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown) |
| `11`–`18` | Fairy start (same direction order as flick) — **must have a `1A`/`1B` end on the same lane** |
| `19` | Hold end |
| `1A` | Fairy end, rotate left |
| `1B` | Fairy end, rotate right |
| Other | Treated as Touch |

- If at least one **3-digit WAV key** like `#WAV001` is present, note data is also read 3 characters at a time (`001` = 1).
- If even one hold or fairy lacks an end note, **custom note injection for the entire song is cancelled** (to prevent the game from hanging).
  The log records `❌❌❌ BMS 노트 주입 실패` and the list of problematic notes.
- Notes at exactly 0 seconds (`perfectSample == 0`) are treated as dummy notes and removed.

### BPM and Timing

- Set base BPM with `#BPM 124` (120 if omitted).
- Note time is **time (sec) = tick × 240 / BPM** (tick is in measures; 1 measure = 4 beats).
  Example: at 124 BPM, 5.5 measures = 5.5 × 240 / 124 ≈ 10.645 seconds.
- BPM changes support channel 03 (direct hex BPM) and channel 08 (lookup in `#BPMxx: value` or `#BPMxx value` table), as well as measure length multipliers (channel 02 `#xxx02:factor`) (E1).
  STOP (channel 09) is also supported (v0.9.6): duration = n × (60/BPM) / 48 seconds, delaying only notes after the stop position ([알려진_문제.md](../maintenance/알려진_문제.md) E5). If multiple stops overlap at the same position, only the last one written is used (v0.9.88, E11).
- Key numbers accept base-36 (`01`–`ZZ`) per the standard (v0.9.7, E6). Values `0G`–`ZZ` on lanes become normal notes (with a one-time warning that the value is not in the note-type table), and `#BPMxx`/`#STOPxx` indices also use `0G`–`ZZ`. Only channel 03 (direct BPM value) is hexadecimal.
- `#RANDOM`/`#IF` branches always select only branch 1 (or `n` if `#SETRANDOM n` is present) so the same chart is produced every time. Previously notes from all branches were overlaid (E4).
- `#SWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` follow the same principle, choosing `#CASE 1` (or `n` if `#SETSWITCH n`) (v0.9.14, E4b). Like a C `switch`,
  it reads from the matching `#CASE` until `#SKIP` (falling through to the next `#CASE` if `#SKIP` is omitted), or from `#DEF` if no `#CASE` matches. Put `#DEF` at the end
  (no lookahead for later `#CASE`s is performed, so if `#DEF` appears earlier it starts right there).

### Accompanying Files

- Save BGM at **48kHz**. Because the game's note clock tracks the BGM sample position, any other sample rate causes notes to drift progressively (Known Issue B1).
- Save `info.txt` as UTF-8 ([앨범_관리_시스템_분석.md](../systems/앨범_관리_시스템_분석.md)).

## Checking via Logs

When entering a song to play (on the first parse of that chart or when the file changed), a summary is printed. At game startup, only the current song is parsed without a summary (P6).

```
=== BMS 파일 파싱 결과 ===
[shut up] hwa2.bms:
  - 총 노트: …개
  - 일반 노트(01): …개
  - 홀드 노트(02): …개
  - 플릭 노트(03-0A): …개
  - 페어리 노트(11-18): …개
  - ✓ 모든 홀드/페어리 노트에 끝노트가 있습니다
```

If you see `⚠️ … 끝노트가 없는 노트가 있습니다` ("there are notes without end notes"), injection for that song will be cancelled when played.

## Tests

`GRC2.Tests` includes pure-function parser tests (3-digit WAV width, base-36 keys, BPM/STOP/branches, `info.txt` credit lines, etc.) and golden tests on real `hwa` charts (`ChartGoldenTests`).

```powershell
dotnet test GRC2.Tests\GRC2.Tests.csproj
```

`test_debug.bat` runs tests via `GRC2.sln`. The test project was added to `GRC2.sln` on 2026-10-08 ([알려진_문제.md](../maintenance/알려진_문제.md) F).
