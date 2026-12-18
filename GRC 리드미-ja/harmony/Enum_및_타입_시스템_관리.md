[한국어](../../GRC%20리드미/harmony/Enum_및_타입_시스템_관리.md) · [English](../../GRC%20리드미-en/harmony/Enum_및_타입_시스템_관리.md) · [日本語](Enum_및_타입_시스템_관리.md) · [简体中文](../../GRC%20리드미-zh-CN/harmony/Enum_및_타입_시스템_관리.md)

> このドキュメントは韓国語版の翻訳です。

# Enum および型システム管理

MOD が使用するゲーム enum と、BMS 値をゲーム enum に変換する [`EnumValueHelper`](../../GRC2/Helpers/EnumValueHelper.cs) を整理します。
ゲーム型は `Assembly-CSharp.dll` を直接参照するため、`Enum.Parse` や実行時の型探索は使いません。
値は `Decompiled/` で確認しました。（2026-09-28 時点）

## ゲーム enum

| enum（名前空間） | メンバー = 値 |
|------------------|---------------|
| `NoteTypeId`（`IntiCreates.RythmGame.FairyMode`） | Touch=0, Flick=1, Fairy=2, Hold=3, Boost_ButForSystem=4, Hold_Middle=5, NUM=6 |
| `NoteLaneLeftRight`（`…FairyMode`） | Left=0, Right=1, Num=2 |
| `NoteSubLaneType`（`…FairyMode`） | Lane_1=0, Lane_2=1, Lane_3=2, Num=3 |
| `NoteDirectionIndex`（`IntiCreates.RythmGame`） | LEFT_BOTTOM=0, CENTER_BOTTOM=1, RIGHT_BOTTOM=2, LEFT_MIDDLE=3, CENTER_MIDDLE=4, RIGHT_MIDDLE=5, LEFT_TOP=6, CENTER_TOP=7, RIGHT_TOP=8, NUM=9 |
| `TurnDirection`（`IntiCreates.RythmGame`） | Right=0, Left=1, NUM=2 |
| `NoteSize`（`IntiCreates.RythmGame`） | Scale1=0, Scale1_5Right=1, Scale1_5Left=2, Scale2=3（=FullOfFairyLane）, NUM=4 |
| `JudgeType`（`IntiCreates.RythmGame`） | PERFECT=0, GREAT=1, GOOD=2, BAD=3, MISS=4 |
| `ResultClearBadge`（`IntiCreates.RythmGame`） | NoPlayed=0, NoCleard=1, Cleard=2, FullCombo=3, AllPerfect=4 |
| `PCD.MainCharactor`（`IntiCreates`） | Morpho=0, Roro=1, Luxair=2, Num=3, Invalid=4（`CharacterNames_CanonicalNamesExistInMainCharactorEnum` で検証） |

`slideEndFlickDirection` フィールドは別の enum ではなく `NoteDirectionIndex` です（デフォルト値 `NUM`）。

### `soRythmGameMusicDataMap.MusicID`

| 範囲 | 意味 |
|------|------|
| 0～21 | 基本曲（`FIRST_VER_DATA_TOP` ～ `FIRST_VER_DATA_END`） |
| 22～53 | DLC 曲（`DLC1_DATA_TOP` ～ `DLC2_02_DATA_END`） |
| **54～7999**（予約値除く） | MOD のカスタム曲 ID（`SAVEABLE_ID_END=512` など名前付き enum 値はスキップし、セーブ配列を `EnsureSaveSlots` で拡張） |
| 512 | `SAVEABLE_ID_END`（デフォルトセーブ配列サイズ） |
| 8000～ | `UNIQUE_TOP`、チュートリアル・プレビューなど |

## BMS → ゲームマッピング（`EnumValueHelper`）

すべて `switch` 文で書かれており、キャッシュはありません。

| メソッド | マッピング |
|----------|------------|
| `GetNoteTypeId(NoteType)` | Touch→Touch, Hold/HoldEnd→Hold, Flick→Flick, Fairy/FairyEnd→Fairy |
| `GetDirectionIndex(NoteDirection)` | Left→LEFT_MIDDLE, LeftUp→LEFT_TOP, Up→CENTER_TOP, RightUp→RIGHT_TOP, Right→RIGHT_MIDDLE, RightDown→RIGHT_BOTTOM, Down→CENTER_BOTTOM, LeftDown→LEFT_BOTTOM, その他→CENTER_MIDDLE |
| `GetDirectionIndexFromLane(lane, isLeft)` | ホールド開始用。Lane 0/1/2 → *_BOTTOM/*_MIDDLE/*_TOP（左右に応じて LEFT_/RIGHT_） |
| `GetSubLaneType(lane)` | 0→Lane_1, 1→Lane_2, 2→Lane_3 |
| `GetLaneLeftRight(isLeft)` | true→Left, false→Right |
| `ToLaneIndex(NoteSubLaneType)` | 上記の逆方向 |
| `ToBmsNoteType(NoteTypeId)` | Fairy→Fairy, Hold/Hold_Middle→Hold, Touch→Touch, Flick→Flick, その他→null |
| `IsLeftDirection(NoteDirectionIndex)` | LEFT_BOTTOM/LEFT_MIDDLE/LEFT_TOP なら true（CENTER は右扱い） |

## MOD 側の enum（[BmsDataModels.cs](../../GRC2/Parsers/BmsDataModels.cs)）

```csharp
public enum NoteType { Touch, Hold, HoldEnd, Flick, Fairy, FairyEnd }
public enum NoteDirection { None, Left, LeftUp, Up, RightUp, Right, RightDown, Down, LeftDown }
```

## 新しい enum 値を使うとき

1. `Decompiled/` で enum 定義と原本がその値をどう使っているかを確認します。
2. ゲームの enum 型をそのまま参照します（文字列で検索しない）。ゲームアップデートで名前が変わればコンパイルエラーとして現れます。
3. `EnumValueHelper` に `switch` を 1 行追加し、このドキュメントの表を更新します。
