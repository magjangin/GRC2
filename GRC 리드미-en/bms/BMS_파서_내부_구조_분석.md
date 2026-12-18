[한국어](../../GRC%20리드미/bms/BMS_파서_내부_구조_분석.md) · [English](BMS_파서_내부_구조_분석.md) · [日本語](../../GRC%20리드미-ja/bms/BMS_파서_내부_구조_분석.md) · [简体中文](../../GRC%20리드미-zh-CN/bms/BMS_파서_내부_구조_분석.md)

> This is a translation of the Korean document.

# BMS Parser Internal Architecture Analysis

Explains [`BmsParser`](../../GRC2/Parsers/BmsParser.cs) and
[`BmsNoteDataParser`](../../GRC2/Parsers/BmsNoteDataParser.cs), which convert BMS files into `List<BmsNote>`. (As of 2026-12-07 v0.9.13)

## Parsing Order

```csharp
public static List<BmsNote> ParseBmsFile(string filePath, bool printSummary = true)
{
    byte[] bytes = File.ReadAllBytes(filePath);
    string text = TextFileDecoder.Decode(bytes, out bool isValidUtf8); // Auto-detect UTF-8/UTF-16 BOM
    // ... ParseBmsText(text, filePath, printSummary):
    lines = BmsControlFlow.Apply(lines, out var controlFlow);             // 0. Expand #RANDOM/#IF and #SWITCH/#CASE branches (branch 1 or #SETRANDOM/#SETSWITCH value, E4/E4b)
    int noteValueWidth = DetectNoteDataValueWidth(lines);                // 2 or 3
    CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable);      // 1. #BPM, #BPMxx:
    var measureLengths = CollectMeasureLengths(lines);                    // 1-1. Channel 02 measure length multiplier
    int lnType = BmsLongNoteChannels.DetectLnType(lines);                // #LNTYPE (1 if absent)
    var lnObj = new BmsLnObj.Marker(BmsLnObj.DetectValues(lines, ...));   // #LNOBJ value (values in note table are rejected)
    ParseNotes(..., unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj); // 2. Lane channel notes (LNOBJ value marks end slot) + collect long-note channel slots
    AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);          // 2-1. LNTYPE 1 long-note slots → hold/fairy pairs (E8)
    ReportUnmappedNoteValues(...); ReportIgnoredChannelNotes(...);        // 2-2. Warn on unmapped values (E6) and non-lane channel notes (E7)
    StableSort.SortInPlace(notes, CompareByTick);                         // Stable sort by Tick
    ReportOverlaps(BmsOverlaps.Remove(notes, out var first), ...);        // 2-3. Overlapping notes at same slot/time keep only the last one written (E10)
    ApplyLnObj(lnObj, ..., notes, sourceName);                            // 2-4. LNOBJ end slot → convert immediately preceding note on same channel to Hold (E9)
    HoldNoteProcessor.MatchHoldNotes(notes);                              // 3. 02-19 pairing (by tick)
    FairyNoteProcessor.MatchFairyNotes(notes);                            // 4. 11~18 - 1A/1B primary pairing (by tick)
    CalculateNoteTimes(notes, baseFreq, bpmChanges);                      // 5. tick → seconds via BpmTimeline O(log N)
    FairyNoteProcessor.ReconcileFairyNotes(notes);                        // 6. Fairy secondary reconciliation (by seconds)
    if (printSummary) BmsSummaryPrinter.PrintParseSummary(notes, filePath);
    return notes;
}
```

- If the file does not exist or an exception occurs during parsing, an empty list is returned (discards all partial results so no notes with `Time` 0 are injected, H5).
- Steps 3, 4, and 6 are covered in [홀드_노트_처리_가이드.md](홀드_노트_처리_가이드.md).

## Data Model ([BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs))

```csharp
public class BmsNote
{
    public int Channel;          // BMS channel (parsed as decimal: "16" → 16)
    public float Tick;           // Position in measures (e.g. 5.5 = middle of measure 5)
    public float Time;           // Seconds
    public int Lane;             // 0~2 (game Lane_1~3)
    public bool IsLeft;
    public NoteType Type;        // Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd
    public NoteDirection? Direction; // Flick/fairy direction, fairy end rotation (Left/Right)
    public float Duration;       // Hold/fairy duration (ticks right after matching, seconds after step 5)
    public BmsNote StartNote, EndNote; // Pair references
    public float BaseBpm;        // #BPM from file (used for matching tolerance calculation)
}
```

## Regular Expressions

```csharp
BpmRegex      = ^#BPM(?>\s*:\s*|\s+)(\S+)                        // #BPM 124 / #BPM: 140 / #BPM : 140 (case-insensitive)
BpmIndexRegex = ^#BPM([0-9A-Za-z]{2})(?>\s*:\s*|\s+)(\S+)        // #BPM01: 140 or #BPM0G 140; index is base-36 (E1, E6)
WavKeyRegex   = ^#WAV([0-9A-Fa-f]{2,3})(?:\s|:)                  // Detect hex WAV key width (excluding #WAVCMD/#WAVVOL)
```

For measure line headers `#mmmcc:` (e.g., `#00516:0001…`), `BmsParser.TryReadMeasureHeader` directly reads 5 ASCII digits and a colon without regex (Round 117, P46; Unicode digits are not accepted). Lines whose data length is not a multiple of the slot width (2 or 3 for lanes; always 2 for BPM/STOP channels 03, 08, 09) emit a warning once per file (Round 120, E12·H5). Measure lengths (channel 02) only accept values `> 0` and `<= 1000`, and notes whose time overflows to infinity are dropped with a warning (Round 123, E13).

Lines starting with `//` and blank lines are skipped. Channels are parsed as two-digit **decimal** numbers, so hexadecimal channels like `1A` are not recognized.

## Channel → Lane

```csharp
ChannelToLaneMap = {
    { 16, (0, true)  }, { 11, (1, true)  }, { 12, (2, true)  },   // Left Lane_1~3
    { 14, (0, false) }, { 15, (1, false) }, { 18, (2, false) },   // Right Lane_1~3
};
```

- For long-note channels 51, 52, 54, 55, 56, 58 (= lane channel + 40), when `#LNTYPE 1` is active, `BmsLongNoteChannels.Collector` collects slots and pairs them chronologically two by two per channel into `Hold`/`HoldEnd` on the same lane (or `Fairy`/`FairyEnd` if start is 11–18 and end is 1A/1B) (v0.9.12, E8).
- `#LNOBJ`-valued slots in lane channels are read and marked as `HoldEnd`, and after tick sorting `BmsLnObj.Marker.Apply` converts the immediately preceding note (`Touch` or `Hold`) on the same channel into `Hold`. If the preceding note is a flick, fairy, or end note—or if there is none—that end slot is dropped (v0.9.13, E9).
- Other playable channels (1P 13, 17, 19; 2P 21–29; 53, 57, 59; 61–69) are discarded, and if they contain values from the note-type table, a warning is emitted once per chart (v0.9.11, E7).

## Note Data

`ParseNoteData(measure, channel, data, valueWidth)`:

1. Splits `data` into chunks of `valueWidth` (2 or 3) characters (`ParseNoteValues`; unparseable chunks become empty slots `0` so subsequent slots do not shift, H5).
   Chunks valid in hex keep their hex value, while base-36 chunks containing G–Z (`0I`, `ZZ`) add `Base36NoteValueOffset` (`0x10000`) and therefore fall into "Other" (`Touch`) in the table below (E6, v0.9.7). Previously, G–Z chunks became empty slots and notes disappeared.
   Values not in the table are counted in `UnmappedNoteValues` and warned once per chart (count and first value).
2. If the value is non-zero, creates a note at `tick = measure + i / slotCount`.
3. `GetNoteType(value, out direction)`:

| Value | Type | Direction |
|-------|------|-----------|
| `01` | Touch | — |
| `02` | Hold | — |
| `19` | HoldEnd | — |
| `1A` / `1B` | FairyEnd | Left / Right (rotation direction) |
| `03`–`0A` | Flick | Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown |
| `11`–`18` | Fairy | Same order as above |
| Other | Touch | — |

`DetectNoteDataValueWidth()` returns 3 if at least one 3-digit WAV key like `#WAV001` exists, otherwise 2.

## BPM

- `#BPM n` / `#BPM: n`: Base BPM (120 if omitted). `baseFreq = 60 / BPM` (duration of 1 beat).
- `#BPMxx: n` or `#BPMxx n`: Index table (`bpmIndexTable[xx] = n`). `xx` is standard base-36 (`01`–`ZZ`), and channel 08 values are also read the same way via `ParseBase36Data` (E6, v0.9.7).
- Channel 03 uses the hex value itself as BPM, while channel 08 references `#BPMxx` table indices to add `BpmChange { Tick, Bpm, Freq }` (if an index is missing from the table, logs a warning and skips it). Channels 04–07 (BGA channels) are not read as BPM changes (E1).
- Numbers are parsed via `BmsParser.TryParseBpm`. Decimal point is always `.` regardless of system locale; non-numeric values (`1.2.3`), values `<= 0`, infinity, or tiny values (`1e-39`, etc.) where `240 / bpm` overflows to `Infinity` log a warning (`BPM 값을 읽지 못해 이 줄을 무시합니다`) and are skipped.
- **Channel 02 (measure length multiplier)** is fully supported via `CollectMeasureLengths` + `BuildMeasureStartTicks` (v0.7.8). Since v0.9.6, Channel 09 (STOP) is handled by `BmsStops`, which computes seconds from `#STOPxx` definitions (n/192 of a whole note) and the BPM at that position, adding it to the time of notes after the stop position (notes at the exact stop position occur before the stop, E5). `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`/`#ENDRANDOM`/`#SETRANDOM` are expanded by `BmsControlFlow`, keeping only the same branch each time (1, or the `#SETRANDOM` value) ([알려진_문제.md](../maintenance/알려진_문제.md) E4). `#SWITCH`/`#SETSWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` are expanded like a C `switch` using the same stack (`IfFrame`/`SwitchFrame`) (v0.9.14, E4b).

## Time Calculation

Since 1 measure = 4 beats, **seconds = tick × 4 × (60 / BPM) = tick × 240 / BPM**.
Actual parsing (`CalculateNoteTimes`) precomputes cumulative times per BPM segment via `BpmTimeline` and resolves them with $O(\log M)$ binary search; `BmsParser.CalculateTime` is the reference implementation for tests.

```csharp
public static float CalculateTime(float tick, float baseBpm, float baseFreq, List<BpmChange> sortedBpmChanges)
{
    if (float.IsNaN(tick) || tick <= 0f)
        return 0f;
    if (sortedBpmChanges == null || sortedBpmChanges.Count == 0)
        return tick * 4f * baseFreq;

    float time = 0f, lastTick = 0f, lastFreq = baseFreq;
    foreach (var change in sortedBpmChanges)           // Ascending by Tick
    {
        if (change.Tick > tick) break;
        if (change.Tick > lastTick)
        {
            time += (change.Tick - lastTick) * 4f * lastFreq;
            lastTick = change.Tick;
        }
        lastFreq = change.Freq;
    }
    if (tick > lastTick)
        time += (tick - lastTick) * 4f * lastFreq;
    return time;
}
```

- The BPM change list is stably sorted once with `StableSort`.
- For holds/fairies, if `EndNote` is present, `Duration` is calculated as the difference between `EndNote.Tick`'s time and the start time.

Example: At 124 BPM, `#00516:00000100` → out of 4 two-digit slots, the 3rd (i = 2) is `01` → tick = 5 + 2/4 = 5.5 →
5.5 × 240 / 124 ≈ 10.645 seconds.

## Summary Output ([BmsSummaryPrinter.cs](../../GRC2/Parsers/BmsSummaryPrinter.cs))

Outputs counts by note type and, for each hold/fairy start, whether an `EndNote` reference is linked or an end note exists within 0.01 seconds of `start time + Duration`.

## Tests

`BmsNoteDataParserTests` and `BmsTimeCalculatorTests` in [GRC2.Tests](../../GRC2.Tests) verify WAV width detection, 3-digit parsing, and time calculation without BPM changes.
