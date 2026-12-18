[한국어](BMS_파서_내부_구조_분석.md) · [English](../../GRC%20리드미-en/bms/BMS_파서_내부_구조_분석.md) · [日本語](../../GRC%20리드미-ja/bms/BMS_파서_내부_구조_분석.md) · [简体中文](../../GRC%20리드미-zh-CN/bms/BMS_파서_내부_구조_분석.md)

# BMS 파서 내부 구조 분석

BMS 파일을 `List<BmsNote>`로 만드는 [`BmsParser`](../../GRC2/Parsers/BmsParser.cs)와
[`BmsNoteDataParser`](../../GRC2/Parsers/BmsNoteDataParser.cs)를 설명합니다. (2026-12-07 v0.9.13 기준)

## 파싱 순서

```csharp
public static List<BmsNote> ParseBmsFile(string filePath, bool printSummary = true)
{
    byte[] bytes = File.ReadAllBytes(filePath);
    string text = TextFileDecoder.Decode(bytes, out bool isValidUtf8); // UTF-8/UTF-16 BOM 자동 판별
    // ... ParseBmsText(text, filePath, printSummary):
    lines = BmsControlFlow.Apply(lines, out var controlFlow);             // 0. #RANDOM/#IF·#SWITCH/#CASE 분기 풀기(분기 1 또는 #SETRANDOM·#SETSWITCH 값, E4·E4b)
    int noteValueWidth = DetectNoteDataValueWidth(lines);                // 2 또는 3
    CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable);      // 1. #BPM, #BPMxx:
    var measureLengths = CollectMeasureLengths(lines);                    // 1-1. 채널 02 마디 길이 배율
    int lnType = BmsLongNoteChannels.DetectLnType(lines);                // #LNTYPE (없으면 1)
    var lnObj = new BmsLnObj.Marker(BmsLnObj.DetectValues(lines, ...));   // #LNOBJ 값(표에 있는 값은 거부)
    ParseNotes(..., unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj); // 2. 레인 채널 노트(LNOBJ 값은 끝 칸 표시) + 롱노트 채널 칸 모으기
    AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);          // 2-1. LNTYPE 1 롱노트 칸 → 홀드/페어리 짝(E8)
    ReportUnmappedNoteValues(...); ReportIgnoredChannelNotes(...);        // 2-2. 표에 없는 값(E6)·레인 없는 채널 노트(E7) 경고
    StableSort.SortInPlace(notes, CompareByTick);                         // Tick 안정 정렬
    ReportOverlaps(BmsOverlaps.Remove(notes, out var first), ...);        // 2-3. 같은 칸·같은 시각에 겹친 노트는 뒤에 적힌 것만(E10)
    ApplyLnObj(lnObj, ..., notes, sourceName);                            // 2-4. LNOBJ 끝 칸 → 같은 채널 바로 앞 노트를 Hold로(E9)
    HoldNoteProcessor.MatchHoldNotes(notes);                              // 3. 02-19 짝 (tick 기준)
    FairyNoteProcessor.MatchFairyNotes(notes);                            // 4. 11~18 - 1A/1B 1차 짝 (tick 기준)
    CalculateNoteTimes(notes, baseFreq, bpmChanges);                      // 5. BpmTimeline O(log N)으로 tick → 초
    FairyNoteProcessor.ReconcileFairyNotes(notes);                        // 6. 페어리 2차 보정 (초 기준)
    if (printSummary) BmsSummaryPrinter.PrintParseSummary(notes, filePath);
    return notes;
}
```

- 파일이 없거나 파싱 도중 예외가 나면 빈 리스트를 반환합니다(부분 결과로 `Time`이 0인 노트가 주입되지 않도록 전부 버림, H5).
- 3·4·6단계는 [홀드_노트_처리_가이드.md](홀드_노트_처리_가이드.md)를 봅니다.

## 데이터 모델 ([BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs))

```csharp
public class BmsNote
{
    public int Channel;          // BMS 채널 (10진수로 읽음: "16" → 16)
    public float Tick;           // 마디 단위 위치 (예: 5.5 = 5마디 한가운데)
    public float Time;           // 초
    public int Lane;             // 0~2 (게임 Lane_1~3)
    public bool IsLeft;
    public NoteType Type;        // Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd
    public NoteDirection? Direction; // 플릭/페어리 방향, 페어리 끝의 회전(Left/Right)
    public float Duration;       // 홀드/페어리 길이 (매칭 직후 tick, 5단계 이후 초)
    public BmsNote StartNote, EndNote; // 짝 참조
    public float BaseBpm;        // 파일의 #BPM (매칭 허용 오차 계산용)
}
```

## 정규식

```csharp
BpmRegex      = ^#BPM(?>\s*:\s*|\s+)(\S+)                        // #BPM 124 / #BPM: 140 / #BPM : 140 (대소문자 무시)
BpmIndexRegex = ^#BPM([0-9A-Za-z]{2})(?>\s*:\s*|\s+)(\S+)        // #BPM01: 140 또는 #BPM0G 140, 인덱스는 36진수 (E1, E6)
WavKeyRegex   = ^#WAV([0-9A-Fa-f]{2,3})(?:\s|:)                  // 16진수 WAV 키 폭 감지 (#WAVCMD/#WAVVOL 제외)
```

마디 줄 머리 `#mmmcc:`(예: `#00516:0001…`)는 정규식 없이 `BmsParser.TryReadMeasureHeader`가 ASCII 숫자 5자리와 콜론을 직접 읽습니다(117차, P46. 유니코드 숫자는 받지 않음). 데이터 길이가 칸 폭(레인은 노트 값 폭 2·3, BPM·정지 채널 03·08·09는 항상 2)의 배수가 아닌 줄은 파일마다 한 번 경고합니다(120차, E12·H5). 마디 길이(채널 02)는 0보다 크고 1000 이하만 받고, 시각이 무한대로 넘친 노트는 빼고 경고합니다(123차, E13).

`//`로 시작하는 줄과 빈 줄은 건너뜁니다. 채널은 두 자리 **10진수**로 읽으므로 `1A` 같은 16진 채널은 인식하지 않습니다.

## 채널 → 레인

```csharp
ChannelToLaneMap = {
    { 16, (0, true)  }, { 11, (1, true)  }, { 12, (2, true)  },   // 왼쪽 Lane_1~3
    { 14, (0, false) }, { 15, (1, false) }, { 18, (2, false) },   // 오른쪽 Lane_1~3
};
```

- 롱노트 채널 51·52·54·55·56·58(= 레인 채널 + 40)은 `#LNTYPE 1`이면 `BmsLongNoteChannels.Collector`가 칸을 모아 채널마다
  시간순으로 둘씩 짝지어 같은 레인의 `Hold`/`HoldEnd`(시작이 11~18, 끝이 1A/1B면 `Fairy`/`FairyEnd`)를 만듭니다(v0.9.12, E8).
- 레인 채널 안의 `#LNOBJ` 값 칸은 `HoldEnd`로 읽어 표시해 두고, Tick 정렬 뒤 `BmsLnObj.Marker.Apply`가 같은 채널의 바로 앞 노트(Touch·Hold)를
  `Hold`로 바꿉니다. 앞 노트가 플릭·페어리·끝 노트이거나 없으면 그 끝 칸을 뺍니다(v0.9.13, E9).
- 그 밖의 연주 채널(1P 13·17·19, 2P 21~29, 53·57·59, 61~69)은 버리고, 노트 종류 표 값이 있으면 차트마다 한 번 경고합니다(v0.9.11, E7).

## 노트 데이터

`ParseNoteData(measure, channel, data, valueWidth)`:

1. `data`를 `valueWidth`(2 또는 3)자씩 끊어 읽습니다(`ParseNoteValues`, 읽지 못한 조각은 빈 슬롯 `0`으로 두어 뒤쪽 슬롯이 밀리지 않게 함, H5).
   16진수로 읽히는 조각은 16진 값 그대로, G~Z가 든 36진 조각(`0I`, `ZZ`)은 `Base36NoteValueOffset`(0x10000)을 더한 값이라 아래 표의 "그 밖"(Touch)이 됩니다(E6, v0.9.7). 예전에는 G~Z 조각이 빈 슬롯이 되어 노트가 사라졌습니다.
   표에 없는 값은 `UnmappedNoteValues`로 세어 차트마다 한 번 경고합니다(개수·첫 값).
2. 값이 0이 아니면 `tick = measure + i / 조각 수`로 노트를 만듭니다.
3. `GetNoteType(value, out direction)`:

| 값 | Type | Direction |
|----|------|-----------|
| `01` | Touch | — |
| `02` | Hold | — |
| `19` | HoldEnd | — |
| `1A` / `1B` | FairyEnd | Left / Right (회전 방향) |
| `03`~`0A` | Flick | Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown |
| `11`~`18` | Fairy | 위와 같은 순서 |
| 그 밖 | Touch | — |

`DetectNoteDataValueWidth()`는 `#WAV001`처럼 3자리 WAV 키가 하나라도 있으면 3을, 아니면 2를 돌려줍니다.

## BPM

- `#BPM n` / `#BPM: n`: 기본 BPM (없으면 120). `baseFreq = 60 / BPM` (1박 길이).
- `#BPMxx: n` 또는 `#BPMxx n`: 인덱스 표(`bpmIndexTable[xx] = n`). `xx`는 표준대로 36진수(01~ZZ)이고, 채널 08 값도 `ParseBase36Data`로 같은 식으로 읽습니다(E6, v0.9.7).
- 채널 03은 16진수 값 자체를 BPM으로 쓰고, 채널 08은 `#BPMxx` 표 인덱스로 참조해 `BpmChange { Tick, Bpm, Freq }`를 추가합니다(표에 없는 인덱스면 경고를 남기고 건너뜁니다). 채널 04~07(BGA 채널)은 BPM 변화로 읽지 않습니다(E1).
- 숫자는 `BmsParser.TryParseBpm`으로 읽습니다. 소수점은 시스템 문화권과 무관하게 항상 `.`이고, 숫자가 아니거나(`1.2.3`)
  0 이하·무한대·`240 / bpm`이 `Infinity`로 넘치는 극소 값(`1e-39` 등)은 경고(`BPM 값을 읽지 못해 이 줄을 무시합니다`) 후 건너뜁니다.
- **채널 02(마디 길이 배율)**는 `CollectMeasureLengths` + `BuildMeasureStartTicks`로 완전 지원됩니다(v0.7.8). 채널 09(STOP)은 v0.9.6부터 `BmsStops`가 `#STOPxx` 정의(온음표의 n/192)와 그 위치 BPM으로 초를 계산해, 정지 위치보다 뒤의 노트 시간에 더합니다(같은 위치 노트는 정지 전, E5). `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`/`#ENDRANDOM`/`#SETRANDOM`은 `BmsControlFlow`가 풀어 매번 같은 분기(1, 또는 `#SETRANDOM` 값)만 남깁니다([알려진_문제.md](../maintenance/알려진_문제.md) E4). `#SWITCH`/`#SETSWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW`도 같은 스택(`IfFrame`/`SwitchFrame`)으로 C의 switch처럼 풉니다(v0.9.14, E4b).

## 시간 계산

1마디 = 4박이므로 **초 = tick × 4 × (60 / BPM) = tick × 240 / BPM**입니다.
실제 파싱(`CalculateNoteTimes`)은 `BpmTimeline`을 통해 변속 구간 누적 시간을 미리 구해 $O(\log M)$ 이분 탐색으로 계산하며, `BmsParser.CalculateTime`은 테스트용 기준 구현입니다.

```csharp
public static float CalculateTime(float tick, float baseBpm, float baseFreq, List<BpmChange> sortedBpmChanges)
{
    if (float.IsNaN(tick) || tick <= 0f)
        return 0f;
    if (sortedBpmChanges == null || sortedBpmChanges.Count == 0)
        return tick * 4f * baseFreq;

    float time = 0f, lastTick = 0f, lastFreq = baseFreq;
    foreach (var change in sortedBpmChanges)           // Tick 오름차순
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

- BPM 변화 목록은 `StableSort`로 한 번만 안정 정렬합니다.
- 홀드/페어리의 `Duration`은 `EndNote`가 있으면 `EndNote.Tick`의 시간과 시작 시간의 차로 계산합니다.

예: 124 BPM에서 `#00516:00000100` → 2자리씩 슬롯 4개 중 3번째(i = 2)가 `01` → tick = 5 + 2/4 = 5.5 →
5.5 × 240 / 124 ≈ 10.645초.

## 요약 출력 ([BmsSummaryPrinter.cs](../../GRC2/Parsers/BmsSummaryPrinter.cs))

노트 종류별 개수와, 홀드/페어리 시작마다 `EndNote` 참조 연결 여부 또는 `시작 시간 + Duration` 기준 0.01초 이내 끝 노트 존재 여부를 출력합니다.

## 테스트

[GRC2.Tests](../../GRC2.Tests)의 `BmsNoteDataParserTests`, `BmsTimeCalculatorTests`가 WAV 폭 감지, 3자리 파싱, BPM 없는 시간 계산을 확인합니다.
