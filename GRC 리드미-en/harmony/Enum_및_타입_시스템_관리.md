[한국어](../../GRC%20리드미/harmony/Enum_및_타입_시스템_관리.md) · [English](Enum_및_타입_시스템_관리.md) · [日本語](../../GRC%20리드미-ja/harmony/Enum_및_타입_시스템_관리.md) · [简体中文](../../GRC%20리드미-zh-CN/harmony/Enum_및_타입_시스템_관리.md)

> This is a translation of the Korean document.

# Enum and Type System Management

Summarizes the game enums used by the mod and [`EnumValueHelper`](../../GRC2/Helpers/EnumValueHelper.cs), which maps BMS values to game enums.
Because game types directly reference `Assembly-CSharp.dll`, neither `Enum.Parse` nor runtime type discovery is used.
Values were verified in `Decompiled/`. (As of 2026-09-28)

## Game Enums

| Enum (Namespace) | Members = Values |
|------------------|------------------|
| `NoteTypeId` (`IntiCreates.RythmGame.FairyMode`) | Touch=0, Flick=1, Fairy=2, Hold=3, Boost_ButForSystem=4, Hold_Middle=5, NUM=6 |
| `NoteLaneLeftRight` (`…FairyMode`) | Left=0, Right=1, Num=2 |
| `NoteSubLaneType` (`…FairyMode`) | Lane_1=0, Lane_2=1, Lane_3=2, Num=3 |
| `NoteDirectionIndex` (`IntiCreates.RythmGame`) | LEFT_BOTTOM=0, CENTER_BOTTOM=1, RIGHT_BOTTOM=2, LEFT_MIDDLE=3, CENTER_MIDDLE=4, RIGHT_MIDDLE=5, LEFT_TOP=6, CENTER_TOP=7, RIGHT_TOP=8, NUM=9 |
| `TurnDirection` (`IntiCreates.RythmGame`) | Right=0, Left=1, NUM=2 |
| `NoteSize` (`IntiCreates.RythmGame`) | Scale1=0, Scale1_5Right=1, Scale1_5Left=2, Scale2=3 (=FullOfFairyLane), NUM=4 |
| `JudgeType` (`IntiCreates.RythmGame`) | PERFECT=0, GREAT=1, GOOD=2, BAD=3, MISS=4 |
| `ResultClearBadge` (`IntiCreates.RythmGame`) | NoPlayed=0, NoCleard=1, Cleard=2, FullCombo=3, AllPerfect=4 |
| `PCD.MainCharactor` (`IntiCreates`) | Morpho=0, Roro=1, Luxair=2, Num=3, Invalid=4 (verified by `CharacterNames_CanonicalNamesExistInMainCharactorEnum`) |

The `slideEndFlickDirection` field is not a separate enum; it uses `NoteDirectionIndex` (default `NUM`).

### `soRythmGameMusicDataMap.MusicID`

| Range | Meaning |
|-------|---------|
| 0–21 | Base songs (`FIRST_VER_DATA_TOP` ~ `FIRST_VER_DATA_END`) |
| 22–53 | DLC songs (`DLC1_DATA_TOP` ~ `DLC2_02_DATA_END`) |
| **54–7999** (excluding reserved values) | Mod's custom song IDs (skips named enum values such as `SAVEABLE_ID_END=512` and expands save arrays via `EnsureSaveSlots`) |
| 512 | `SAVEABLE_ID_END` (default save array size) |
| 8000~ | `UNIQUE_TOP`, tutorials, previews, etc. |

## BMS → Game Mapping (`EnumValueHelper`)

All implemented as `switch` statements with no cache.

| Method | Mapping |
|--------|---------|
| `GetNoteTypeId(NoteType)` | Touch→Touch, Hold/HoldEnd→Hold, Flick→Flick, Fairy/FairyEnd→Fairy |
| `GetDirectionIndex(NoteDirection)` | Left→LEFT_MIDDLE, LeftUp→LEFT_TOP, Up→CENTER_TOP, RightUp→RIGHT_TOP, Right→RIGHT_MIDDLE, RightDown→RIGHT_BOTTOM, Down→CENTER_BOTTOM, LeftDown→LEFT_BOTTOM, Other→CENTER_MIDDLE |
| `GetDirectionIndexFromLane(lane, isLeft)` | For hold starts. Lane 0/1/2 → *_BOTTOM/*_MIDDLE/*_TOP (`LEFT_`/`RIGHT_` by side) |
| `GetSubLaneType(lane)` | 0→Lane_1, 1→Lane_2, 2→Lane_3 |
| `GetLaneLeftRight(isLeft)` | true→Left, false→Right |
| `ToLaneIndex(NoteSubLaneType)` | Reverse of above |
| `ToBmsNoteType(NoteTypeId)` | Fairy→Fairy, Hold/Hold_Middle→Hold, Touch→Touch, Flick→Flick, Other→null |
| `IsLeftDirection(NoteDirectionIndex)` | true if LEFT_BOTTOM/LEFT_MIDDLE/LEFT_TOP (`CENTER` treated as right) |

## Mod-Side Enums ([BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs))

```csharp
public enum NoteType { Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd }
public enum NoteDirection { None, Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown }
```

## When Using a New Enum Value

1. Check the enum definition and how the original game uses that value in `Decompiled/`.
2. Reference the game enum type directly (never look it up by string). If a game update renames it, it will surface as a compile error.
3. Add a `switch` arm in `EnumValueHelper` and update the table in this document.
