[한국어](../../GRC%20리드미/bms/BMS_파서_내부_구조_분석.md) · [English](../../GRC%20리드미-en/bms/BMS_파서_내부_구조_분석.md) · [日本語](BMS_파서_내부_구조_분석.md) · [简体中文](../../GRC%20리드미-zh-CN/bms/BMS_파서_내부_구조_분석.md)

> このドキュメントは韓国語版の翻訳です。

# BMS パーサー内部構造解析

BMS ファイルを `List<BmsNote>` に変換する [`BmsParser`](../../GRC2/Parsers/BmsParser.cs) と
[`BmsNoteDataParser`](../../GRC2/Parsers/BmsNoteDataParser.cs) を説明します。（2026-12-07 v0.9.13 時点）

## パース順序

```csharp
public static List<BmsNote> ParseBmsFile(string filePath, bool printSummary = true)
{
    byte[] bytes = File.ReadAllBytes(filePath);
    string text = TextFileDecoder.Decode(bytes, out bool isValidUtf8); // UTF-8/UTF-16 BOM 自動判別
    // ... ParseBmsText(text, filePath, printSummary):
    lines = BmsControlFlow.Apply(lines, out var controlFlow);             // 0. #RANDOM/#IF・#SWITCH/#CASE 分岐展開（分岐 1 または #SETRANDOM/#SETSWITCH 値、E4・E4b）
    int noteValueWidth = DetectNoteDataValueWidth(lines);                // 2 または 3
    CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable);      // 1. #BPM, #BPMxx:
    var measureLengths = CollectMeasureLengths(lines);                    // 1-1. チャンネル 02 小節長倍率
    int lnType = BmsLongNoteChannels.DetectLnType(lines);                // #LNTYPE（なければ 1）
    var lnObj = new BmsLnObj.Marker(BmsLnObj.DetectValues(lines, ...));   // #LNOBJ 値（テーブルにある値は拒否）
    ParseNotes(..., unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj); // 2. レーンチャンネルノーツ（LNOBJ 値は終端スロット表示）+ ロングノーツチャンネルスロット収集
    AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);          // 2-1. LNTYPE 1 ロングノーツスロット → ホールド/フェアリーペア（E8）
    ReportUnmappedNoteValues(...); ReportIgnoredChannelNotes(...);        // 2-2. テーブルにない値（E6）・レーンなしチャンネルノーツ（E7）警告
    StableSort.SortInPlace(notes, CompareByTick);                         // Tick 安定ソート
    ReportOverlaps(BmsOverlaps.Remove(notes, out var first), ...);        // 2-3. 同スロット・同時刻の重複ノーツは後ろに書かれたもののみ（E10）
    ApplyLnObj(lnObj, ..., notes, sourceName);                            // 2-4. LNOBJ 終端スロット → 同チャンネル直前ノーツを Hold へ（E9）
    HoldNoteProcessor.MatchHoldNotes(notes);                              // 3. 02-19 ペア（tick 基準）
    FairyNoteProcessor.MatchFairyNotes(notes);                            // 4. 11～18 - 1A/1B 1次ペア（tick 基準）
    CalculateNoteTimes(notes, baseFreq, bpmChanges);                      // 5. BpmTimeline O(log N) で tick → 秒
    FairyNoteProcessor.ReconcileFairyNotes(notes);                        // 6. フェアリー 2次補正（秒基準）
    if (printSummary) BmsSummaryPrinter.PrintParseSummary(notes, filePath);
    return notes;
}
```

- ファイルがないかパース中に例外が発生した場合は空リストを返します（部分結果として `Time` が 0 のノーツが注入されないようすべて破棄、H5）。
- 3・4・6 段階は [홀드_노트_처리_가이드.md](홀드_노트_처리_가이드.md) を参照してください。

## データモデル（[BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs)）

```csharp
public class BmsNote
{
    public int Channel;          // BMS チャンネル（10進数として読む："16" → 16）
    public float Tick;           // 小節単位の位置（例：5.5 = 5小節目の真ん中）
    public float Time;           // 秒
    public int Lane;             // 0～2（ゲーム Lane_1～3）
    public bool IsLeft;
    public NoteType Type;        // Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd
    public NoteDirection? Direction; // フリック/フェアリー方向、フェアリー終端の回転（Left/Right）
    public float Duration;       // ホールド/フェアリー長さ（マッチング直後は tick、5段階以降は秒）
    public BmsNote StartNote, EndNote; // ペア参照
    public float BaseBpm;        // ファイルの #BPM（マッチング許容誤差計算用）
}
```

## 正規表現

```csharp
BpmRegex      = ^#BPM(?>\s*:\s*|\s+)(\S+)                        // #BPM 124 / #BPM: 140 / #BPM : 140（大文字・小文字無視）
BpmIndexRegex = ^#BPM([0-9A-Za-z]{2})(?>\s*:\s*|\s+)(\S+)        // #BPM01: 140 または #BPM0G 140、インデックスは 36進数（E1, E6）
WavKeyRegex   = ^#WAV([0-9A-Fa-f]{2,3})(?:\s|:)                  // 16進数 WAV キー幅検出（#WAVCMD/#WAVVOL 除外）
```

小節行ヘッダ `#mmmcc:`（例：`#00516:0001…`）は正規表現なしで `BmsParser.TryReadMeasureHeader` が ASCII 数字 5 桁とコロンを直接読み取ります（117次、P46。Unicode 数字は受け付けません）。データ長がスロット幅（レーンはノーツ値幅 2・3、BPM・ストップチャンネル 03・08・09 は常に 2）の倍数でない行はファイルごとに 1 回警告します（120次、E12・H5）。小節長（チャンネル 02）は 0 より大きく 1000 以下のみを受け付け、時刻が無限大にオーバーフローしたノーツは除外して警告します（123次、E13）。

`//` で始まる行と空行はスキップします。チャンネルは 2 桁の **10 進数** として読むため、`1A` のような 16 進チャンネルは認識しません。

## チャンネル → レーン

```csharp
ChannelToLaneMap = {
    { 16, (0, true)  }, { 11, (1, true)  }, { 12, (2, true)  },   // 左 Lane_1～3
    { 14, (0, false) }, { 15, (1, false) }, { 18, (2, false) },   // 右 Lane_1～3
};
```

- ロングノーツチャンネル 51・52・54・55・56・58（= レーンチャンネル + 40）は、`#LNTYPE 1` なら `BmsLongNoteChannels.Collector` がスロットを集めてチャンネルごとに
  時系列で 2 つずつペアにし、同レーンの `Hold`/`HoldEnd`（開始が 11～18、終端が 1A/1B なら `Fairy`/`FairyEnd`）を作ります（v0.9.12、E8）。
- レーンチャンネル内の `#LNOBJ` 値スロットは `HoldEnd` として読み込んで印を付けておき、Tick ソート後に `BmsLnObj.Marker.Apply` が同チャンネルの直前のノーツ（Touch・Hold）を
  `Hold` に変換します。直前のノーツがフリック・フェアリー・終端ノーツであるか存在しない場合はその終端スロットを除外します（v0.9.13、E9）。
- その他の演奏チャンネル（1P 13・17・19、2P 21～29、53・57・59、61～69）は破棄し、ノーツ種類表の値があれば譜面ごとに 1 回警告します（v0.9.11、E7）。

## ノーツデータ

`ParseNoteData(measure, channel, data, valueWidth)`：

1. `data` を `valueWidth`（2 または 3）文字ずつ区切って読み込みます（`ParseNoteValues`、読めない断片は空スロット `0` にして後続スロットがずれないようにする、H5）。
   16 進数として読める断片は 16 進値そのまま、G～Z を含む 36 進断片（`0I`、`ZZ`）は `Base36NoteValueOffset`（0x10000）を加えた値になるため下の表の「その他」（Touch）になります（E6、v0.9.7）。以前は G～Z 断片が空スロットになりノーツが消えていました。
   表にない値は `UnmappedNoteValues` として集計し、譜面ごとに 1 回警告します（個数・最初の値）。
2. 値が 0 でなければ `tick = measure + i / スロット数` でノーツを生成します。
3. `GetNoteType(value, out direction)`：

| 値 | Type | Direction |
|----|------|-----------|
| `01` | Touch | — |
| `02` | Hold | — |
| `19` | HoldEnd | — |
| `1A` / `1B` | FairyEnd | Left / Right（回転方向） |
| `03`～`0A` | Flick | Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown |
| `11`～`18` | Fairy | 上と同じ順序 |
| その他 | Touch | — |

`DetectNoteDataValueWidth()` は `#WAV001` のように 3 桁の WAV キーが 1 つでもあれば 3 を、なければ 2 を返します。

## BPM

- `#BPM n` / `#BPM: n`：基本 BPM（なければ 120）。`baseFreq = 60 / BPM`（1 拍の長さ）。
- `#BPMxx: n` または `#BPMxx n`：インデックステーブル（`bpmIndexTable[xx] = n`）。`xx` は標準どおり 36 進数（01～ZZ）であり、チャンネル 08 の値も `ParseBase36Data` で同様に読み込みます（E6、v0.9.7）。
- チャンネル 03 は 16 進数値そのものを BPM として使い、チャンネル 08 は `#BPMxx` テーブルインデックスを参照して `BpmChange { Tick, Bpm, Freq }` を追加します（テーブルにないインデックスなら警告を残してスキップします）。チャンネル 04～07（BGA チャンネル）は BPM 変化として読みません（E1）。
- 数値は `BmsParser.TryParseBpm` で読み込みます。小数点はシステムロケールに関係なく常に `.` であり、数値でないか（`1.2.3`）
  0 以下・無限大・`240 / bpm` が `Infinity` にオーバーフローする極小値（`1e-39` など）は警告（`BPM 값을 읽지 못해 이 줄을 무시합니다`）後にスキップします。
- **チャンネル 02（小節長倍率）** は `CollectMeasureLengths` + `BuildMeasureStartTicks` で完全サポートされています（v0.7.8）。チャンネル 09（STOP）は v0.9.6 から `BmsStops` が `#STOPxx` 定義（全音符の n/192）とその位置の BPM から秒を計算し、停止位置より後ろのノーツ時刻に加算します（同位置のノーツは停止前、E5）。`#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`/`#ENDRANDOM`/`#SETRANDOM` は `BmsControlFlow` が展開して毎回同じ分岐（1、または `#SETRANDOM` 値）だけを残します（[알려진_문제.md](../maintenance/알려진_문제.md) E4）。`#SWITCH`/`#SETSWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` も同じスタック（`IfFrame`/`SwitchFrame`）で C の switch のように展開します（v0.9.14、E4b）。

## 時間計算

1 小節 = 4 拍なので **秒 = tick × 4 × (60 / BPM) = tick × 240 / BPM** です。
実際のパース（`CalculateNoteTimes`）は `BpmTimeline` を通じて変速区間の累積時間をあらかじめ求め、$O(\log M)$ の二分探索で計算します。`BmsParser.CalculateTime` はテスト用の基準実装です。

```csharp
public static float CalculateTime(float tick, float baseBpm, float baseFreq, List<BpmChange> sortedBpmChanges)
{
    if (float.IsNaN(tick) || tick <= 0f)
        return 0f;
    if (sortedBpmChanges == null || sortedBpmChanges.Count == 0)
        return tick * 4f * baseFreq;

    float time = 0f, lastTick = 0f, lastFreq = baseFreq;
    foreach (var change in sortedBpmChanges)           // Tick 昇順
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

- BPM 変化リストは `StableSort` で 1 回だけ安定ソートします。
- ホールド/フェアリーの `Duration` は `EndNote` があれば `EndNote.Tick` の時刻と開始時刻の差で計算します。

例：124 BPM で `#00516:00000100` → 2 桁ずつスロット 4 個のうち 3 番目（i = 2）が `01` → tick = 5 + 2/4 = 5.5 →
5.5 × 240 / 124 ≈ 10.645 秒。

## サマリー出力（[BmsSummaryPrinter.cs](../../GRC2/Parsers/BmsSummaryPrinter.cs)）

ノーツ種類別の個数と、ホールド/フェアリー開始ごとの `EndNote` 参照連結有無または `開始時刻 + Duration` 基準 0.01 秒以内の終端ノーツ存在有無を出力します。

## テスト

[GRC2.Tests](../../GRC2.Tests) の `BmsNoteDataParserTests`、`BmsTimeCalculatorTests` が WAV 幅検出、3 桁パース、BPM なしの時間計算を確認します。
