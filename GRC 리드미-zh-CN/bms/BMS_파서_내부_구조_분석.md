[한국어](../../GRC%20리드미/bms/BMS_파서_내부_구조_분석.md) · [English](../../GRC%20리드미-en/bms/BMS_파서_내부_구조_분석.md) · [日本語](../../GRC%20리드미-ja/bms/BMS_파서_내부_구조_분석.md) · [简体中文](BMS_파서_내부_구조_분석.md)

> 本文档为韩语原版的翻译。

# BMS 解析器内部结构分析

说明将 BMS 文件转换为 `List<BmsNote>` 的 [`BmsParser`](../../GRC2/Parsers/BmsParser.cs) 与
[`BmsNoteDataParser`](../../GRC2/Parsers/BmsNoteDataParser.cs)。（以 2026-12-07 v0.9.13 为准）

## 解析顺序

```csharp
public static List<BmsNote> ParseBmsFile(string filePath, bool printSummary = true)
{
    byte[] bytes = File.ReadAllBytes(filePath);
    string text = TextFileDecoder.Decode(bytes, out bool isValidUtf8); // 自动识别 UTF-8/UTF-16 BOM
    // ... ParseBmsText(text, filePath, printSummary):
    lines = BmsControlFlow.Apply(lines, out var controlFlow);             // 0. 展开 #RANDOM/#IF·#SWITCH/#CASE 分支（分支 1 或 #SETRANDOM/#SETSWITCH 值，E4·E4b）
    int noteValueWidth = DetectNoteDataValueWidth(lines);                // 2 或 3
    CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable);      // 1. #BPM, #BPMxx:
    var measureLengths = CollectMeasureLengths(lines);                    // 1-1. 通道 02 小节长度倍率
    int lnType = BmsLongNoteChannels.DetectLnType(lines);                // #LNTYPE（若无则为 1）
    var lnObj = new BmsLnObj.Marker(BmsLnObj.DetectValues(lines, ...));   // #LNOBJ 值（表中的值会被拒绝）
    ParseNotes(..., unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj); // 2. 轨道通道音符（LNOBJ 值标记为结束槽位）+ 收集长条通道槽位
    AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);          // 2-1. LNTYPE 1 长条槽位 → 长按/妖精配对（E8）
    ReportUnmappedNoteValues(...); ReportIgnoredChannelNotes(...);        // 2-2. 警告不在表中的值（E6）·无轨道的通道音符（E7）
    StableSort.SortInPlace(notes, CompareByTick);                         // 按 Tick 稳定排序
    ReportOverlaps(BmsOverlaps.Remove(notes, out var first), ...);        // 2-3. 同槽位同时刻重叠的音符仅保留后写的（E10）
    ApplyLnObj(lnObj, ..., notes, sourceName);                            // 2-4. LNOBJ 结束槽位 → 将同通道紧邻的前一个音符转为 Hold（E9）
    HoldNoteProcessor.MatchHoldNotes(notes);                              // 3. 02-19 配对（按 tick）
    FairyNoteProcessor.MatchFairyNotes(notes);                            // 4. 11~18 - 1A/1B 首次配对（按 tick）
    CalculateNoteTimes(notes, baseFreq, bpmChanges);                      // 5. 通过 BpmTimeline O(log N) 将 tick → 秒
    FairyNoteProcessor.ReconcileFairyNotes(notes);                        // 6. 妖精二次修正（按秒）
    if (printSummary) BmsSummaryPrinter.PrintParseSummary(notes, filePath);
    return notes;
}
```

- 文件不存在或解析过程中发生异常时返回空列表（为避免部分结果导致注入 `Time` 为 0 的音符，全部丢弃，H5）。
- 第 3、4、6 步请参阅 [홀드_노트_처리_가이드.md](홀드_노트_처리_가이드.md)。

## 数据模型（[BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs)）

```csharp
public class BmsNote
{
    public int Channel;          // BMS 通道（按十进制读取："16" → 16）
    public float Tick;           // 小节单位位置（例：5.5 = 第 5 小节正中）
    public float Time;           // 秒
    public int Lane;             // 0~2（游戏 Lane_1~3）
    public bool IsLeft;
    public NoteType Type;        // Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd
    public NoteDirection? Direction; // 滑键/妖精方向、妖精终点的旋转（Left/Right）
    public float Duration;       // 长按/妖精长度（刚匹配完为 tick，第 5 步之后为秒）
    public BmsNote StartNote, EndNote; // 配对引用
    public float BaseBpm;        // 文件的 #BPM（用于计算匹配容差）
}
```

## 正则表达式

```csharp
BpmRegex      = ^#BPM(?>\s*:\s*|\s+)(\S+)                        // #BPM 124 / #BPM: 140 / #BPM : 140（忽略大小写）
BpmIndexRegex = ^#BPM([0-9A-Za-z]{2})(?>\s*:\s*|\s+)(\S+)        // #BPM01: 140 或 #BPM0G 140，索引为 36 进制（E1, E6）
WavKeyRegex   = ^#WAV([0-9A-Fa-f]{2,3})(?:\s|:)                  // 检测十六进制 WAV 键宽度（排除 #WAVCMD/#WAVVOL）
```

小节行头部 `#mmmcc:`（例如 `#00516:0001…`）不使用正则表达式，由 `BmsParser.TryReadMeasureHeader` 直接读取 5 位 ASCII 数字和冒号（第 117 轮，P46，不接受 Unicode 数字）。数据长度不是槽位宽度（轨道为音符值宽度 2·3，BPM·停止通道 03·08·09 恒为 2）整数倍的行，每个文件警告一次（第 120 轮，E12·H5）。小节长度（通道 02）仅接受大于 0 且不超过 1000 的值，时间溢出为无穷大的音符会被丢弃并警告（第 123 轮，E13）。

以 `//` 开头的行和空行会被跳过。通道按两位**十进制**读取，因此不识别像 `1A` 这样的十六进制通道。

## 通道 → 轨道

```csharp
ChannelToLaneMap = {
    { 16, (0, true)  }, { 11, (1, true)  }, { 12, (2, true)  },   // 左侧 Lane_1~3
    { 14, (0, false) }, { 15, (1, false) }, { 18, (2, false) },   // 右侧 Lane_1~3
};
```

- 长条通道 51·52·54·55·56·58（= 轨道通道 + 40）在 `#LNTYPE 1` 时，由 `BmsLongNoteChannels.Collector` 收集槽位并按通道
  依时间顺序两两配对，生成同轨道的 `Hold`/`HoldEnd`（若起点为 11~18 且终点为 1A/1B 则为 `Fairy`/`FairyEnd`）（v0.9.12，E8）。
- 轨道通道中的 `#LNOBJ` 值槽位先按 `HoldEnd` 读取并做标记，Tick 排序后由 `BmsLnObj.Marker.Apply` 将同通道紧邻的前一个音符（Touch·Hold）
  转换为 `Hold`。若前一个音符是滑键、妖精或结束音符，或前面没有音符，则丢弃该结束槽位（v0.9.13，E9）。
- 其他演奏通道（1P 13·17·19，2P 21~29，53·57·59，61~69）会被丢弃，若其中存在音符类型表的值，每份谱面警告一次（v0.9.11，E7）。

## 音符数据

`ParseNoteData(measure, channel, data, valueWidth)`：

1. 将 `data` 按 `valueWidth`（2 或 3）个字符切分读取（`ParseNoteValues`，无法读取的片段视为空槽位 `0`，避免后续槽位错位，H5）。
   可按十六进制读取的片段保留原十六进制值，含有 G~Z 的 36 进制片段（`0I`、`ZZ`）则会加上 `Base36NoteValueOffset`（0x10000），因此归入下表的“其他”（Touch）（E6，v0.9.7）。过去 G~Z 片段会变成空槽位导致音符消失。
   不在表中的值会记入 `UnmappedNoteValues`，每份谱面警告一次（数量与首个值）。
2. 若值不为 0，则以 `tick = measure + i / 槽位数` 创建音符。
3. `GetNoteType(value, out direction)`：

| 值 | Type | Direction |
|----|------|-----------|
| `01` | Touch | — |
| `02` | Hold | — |
| `19` | HoldEnd | — |
| `1A` / `1B` | FairyEnd | Left / Right（旋转方向） |
| `03`~`0A` | Flick | Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown |
| `11`~`18` | Fairy | 与上相同顺序 |
| 其他 | Touch | — |

`DetectNoteDataValueWidth()` 只要存在任意一个像 `#WAV001` 这样的 3 位 WAV 键就返回 3，否则返回 2。

## BPM

- `#BPM n` / `#BPM: n`：基础 BPM（若无则为 120）。`baseFreq = 60 / BPM`（1 拍长度）。
- `#BPMxx: n` 或 `#BPMxx n`：索引表（`bpmIndexTable[xx] = n`）。`xx` 按标准为 36 进制（01~ZZ），通道 08 的值也通过 `ParseBase36Data` 以相同方式读取（E6，v0.9.7）。
- 通道 03 直接使用十六进制值本身作为 BPM，通道 08 则引用 `#BPMxx` 表索引添加 `BpmChange { Tick, Bpm, Freq }`（若索引不在表中则留下警告并跳过）。通道 04~07（BGA 通道）不作为 BPM 变化读取（E1）。
- 数字通过 `BmsParser.TryParseBpm` 读取。小数点与系统区域设置无关，恒为 `.`；非数字（`1.2.3`）、
  小于等于 0、无穷大、或因 `240 / bpm` 溢出为 `Infinity` 的极小值（如 `1e-39`）会在输出警告（`BPM 값을 읽지 못해 이 줄을 무시합니다`）后跳过。
- **通道 02（小节长度倍率）** 自 v0.7.8 起通过 `CollectMeasureLengths` + `BuildMeasureStartTicks` 完全支持。通道 09（STOP）自 v0.9.6 起由 `BmsStops` 根据 `#STOPxx` 定义（全音符的 n/192）与该处 BPM 计算秒数，并加到停止位置之后的音符时间上（同位置音符位于停止之前，E5）。`#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`/`#ENDRANDOM`/`#SETRANDOM` 由 `BmsControlFlow` 展开，每次仅保留同一分支（1，或 `#SETRANDOM` 值）（[알려진_문제.md](../maintenance/알려진_문제.md) E4）。`#SWITCH`/`#SETSWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` 也使用相同的栈（`IfFrame`/`SwitchFrame`）像 C 的 switch 一样展开（v0.9.14，E4b）。

## 时间计算

由于 1 小节 = 4 拍，因此 **秒 = tick × 4 × (60 / BPM) = tick × 240 / BPM**。
实际解析（`CalculateNoteTimes`）通过 `BpmTimeline` 预先求出变速区间的累计时间，以 $O(\log M)$ 二分查找计算；`BmsParser.CalculateTime` 为测试用的基准实现。

```csharp
public static float CalculateTime(float tick, float baseBpm, float baseFreq, List<BpmChange> sortedBpmChanges)
{
    if (float.IsNaN(tick) || tick <= 0f)
        return 0f;
    if (sortedBpmChanges == null || sortedBpmChanges.Count == 0)
        return tick * 4f * baseFreq;

    float time = 0f, lastTick = 0f, lastFreq = baseFreq;
    foreach (var change in sortedBpmChanges)           // Tick 升序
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

- BPM 变化列表仅使用 `StableSort` 稳定排序一次。
- 长按/妖精的 `Duration` 若存在 `EndNote`，则按 `EndNote.Tick` 的时间与开始时间之差计算。

例：在 124 BPM 下 `#00516:00000100` → 4 个两位槽位中第 3 个（i = 2）为 `01` → tick = 5 + 2/4 = 5.5 →
5.5 × 240 / 124 ≈ 10.645 秒。

## 摘要输出（[BmsSummaryPrinter.cs](../../GRC2/Parsers/BmsSummaryPrinter.cs)）

输出各类型音符数量，以及每个长按/妖精起点是否已连接 `EndNote` 引用或在 `开始时间 + Duration` 的 0.01 秒内存在结束音符。

## 测试

[GRC2.Tests](../../GRC2.Tests) 中的 `BmsNoteDataParserTests`、`BmsTimeCalculatorTests` 验证了 WAV 宽度检测、3 位数解析以及无 BPM 变化时的时间计算。
