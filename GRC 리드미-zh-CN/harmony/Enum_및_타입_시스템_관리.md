[한국어](../../GRC%20리드미/harmony/Enum_및_타입_시스템_관리.md) · [English](../../GRC%20리드미-en/harmony/Enum_및_타입_시스템_관리.md) · [日本語](../../GRC%20리드미-ja/harmony/Enum_및_타입_시스템_관리.md) · [简体中文](Enum_및_타입_시스템_관리.md)

> 本文档为韩语原版的翻译。

# 枚举与类型系统管理

整理模组使用的游戏枚举，以及将 BMS 值转换为游戏枚举的 [`EnumValueHelper`](../../GRC2/Helpers/EnumValueHelper.cs)。
由于游戏类型直接引用 `Assembly-CSharp.dll`，不使用 `Enum.Parse` 或运行时类型查找。
各值均通过 `Decompiled/` 确认。（以 2026-09-28 为准）

## 游戏枚举

| 枚举（命名空间） | 成员 = 值 |
|------------------|-----------|
| `NoteTypeId`（`IntiCreates.RythmGame.FairyMode`） | Touch=0, Flick=1, Fairy=2, Hold=3, Boost_ButForSystem=4, Hold_Middle=5, NUM=6 |
| `NoteLaneLeftRight`（`…FairyMode`） | Left=0, Right=1, Num=2 |
| `NoteSubLaneType`（`…FairyMode`） | Lane_1=0, Lane_2=1, Lane_3=2, Num=3 |
| `NoteDirectionIndex`（`IntiCreates.RythmGame`） | LEFT_BOTTOM=0, CENTER_BOTTOM=1, RIGHT_BOTTOM=2, LEFT_MIDDLE=3, CENTER_MIDDLE=4, RIGHT_MIDDLE=5, LEFT_TOP=6, CENTER_TOP=7, RIGHT_TOP=8, NUM=9 |
| `TurnDirection`（`IntiCreates.RythmGame`） | Right=0, Left=1, NUM=2 |
| `NoteSize`（`IntiCreates.RythmGame`） | Scale1=0, Scale1_5Right=1, Scale1_5Left=2, Scale2=3（=FullOfFairyLane）, NUM=4 |
| `JudgeType`（`IntiCreates.RythmGame`） | PERFECT=0, GREAT=1, GOOD=2, BAD=3, MISS=4 |
| `ResultClearBadge`（`IntiCreates.RythmGame`） | NoPlayed=0, NoCleard=1, Cleard=2, FullCombo=3, AllPerfect=4 |
| `PCD.MainCharactor`（`IntiCreates`） | Morpho=0, Roro=1, Luxair=2, Num=3, Invalid=4（由 `CharacterNames_CanonicalNamesExistInMainCharactorEnum` 验证） |

`slideEndFlickDirection` 字段不是独立枚举，而是 `NoteDirectionIndex`（默认值为 `NUM`）。

### `soRythmGameMusicDataMap.MusicID`

| 范围 | 含义 |
|------|------|
| 0~21 | 基础曲目（`FIRST_VER_DATA_TOP` ~ `FIRST_VER_DATA_END`） |
| 22~53 | DLC 曲目（`DLC1_DATA_TOP` ~ `DLC2_02_DATA_END`） |
| **54~7999**（排除保留值） | 模组的自制曲目 ID（跳过 `SAVEABLE_ID_END=512` 等具名枚举值，并通过 `EnsureSaveSlots` 扩展存档数组） |
| 512 | `SAVEABLE_ID_END`（默认存档数组大小） |
| 8000~ | `UNIQUE_TOP`、教程、预览等 |

## BMS → 游戏映射（`EnumValueHelper`）

全部采用 `switch` 语句实现，无缓存。

| 方法 | 映射 |
|------|------|
| `GetNoteTypeId(NoteType)` | Touch→Touch, Hold/HoldEnd→Hold, Flick→Flick, Fairy/FairyEnd→Fairy |
| `GetDirectionIndex(NoteDirection)` | Left→LEFT_MIDDLE, LeftUp→LEFT_TOP, Up→CENTER_TOP, RightUp→RIGHT_TOP, Right→RIGHT_MIDDLE, RightDown→RIGHT_BOTTOM, Down→CENTER_BOTTOM, LeftDown→LEFT_BOTTOM, 其他→CENTER_MIDDLE |
| `GetDirectionIndexFromLane(lane, isLeft)` | 用于长按起点。Lane 0/1/2 → *_BOTTOM/*_MIDDLE/*_TOP（按左右取 LEFT_/RIGHT_） |
| `GetSubLaneType(lane)` | 0→Lane_1, 1→Lane_2, 2→Lane_3 |
| `GetLaneLeftRight(isLeft)` | true→Left, false→Right |
| `ToLaneIndex(NoteSubLaneType)` | 上述反向映射 |
| `ToBmsNoteType(NoteTypeId)` | Fairy→Fairy, Hold/Hold_Middle→Hold, Touch→Touch, Flick→Flick, 其他→null |
| `IsLeftDirection(NoteDirectionIndex)` | 为 LEFT_BOTTOM/LEFT_MIDDLE/LEFT_TOP 时为 true（CENTER 视为右侧） |

## 模组侧枚举（[BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs)）

```csharp
public enum NoteType { Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd }
public enum NoteDirection { None, Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown }
```

## 使用新的枚举值时

1. 在 `Decompiled/` 中确认枚举定义及原版如何使用该值。
2. 直接引用游戏枚举类型（不要按字符串查找）。若游戏更新导致名称变化，编译错误会直接暴露问题。
3. 在 `EnumValueHelper` 中添加一行 `switch`，并更新本文档中的表格。
