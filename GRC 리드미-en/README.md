[한국어](../GRC%20리드미/README.md) · [English](README.md) · [日本語](../GRC%20리드미-ja/README.md) · [简体中文](../GRC%20리드미-zh-CN/README.md)

> This is a translation of the Korean document.

# GRC2 Documentation Index

This folder is the current location for project documentation. Documents are grouped by maintenance purpose rather than creation date.
(As of 2026-12-02. Change history is in [정리_이력.md](maintenance/정리_이력.md) and the Cleanup Log in HOOK_MAP.)

## Start Here

- [HOOK_MAP.md](maintenance/HOOK_MAP.md): Owning file, purpose, and removal risk of current Harmony/MelonLoader hooks. **The canonical reference for hook ownership.**
- [업데이트_대응_가이드.md](maintenance/업데이트_대응_가이드.md): Verification and fix procedure when the game updates, verified baseline build (Build ID and MVID), and compatibility test explanation.
- [알려진_문제.md](maintenance/알려진_문제.md): Unresolved issues and directions for fixing them
  (read Section A first before reinstalling the game or moving to another PC).
- [게임_코드_분석.md](architecture/게임_코드_분석.md): Topic index of all current documentation.
- [BMS Chart Authoring Rules](bms/BMS_파싱_및_변환_로직_가이드.md): Required formats for charts, BGM, and `info.txt`.
- [Harmony Layer README](../GRC2/Harmony/README.en.md): Overview of the `GRC2/Harmony` source folder.
- [README_legacy.md](../GRC%20리드미/archive/README_legacy.md): Old comprehensive document. Kept for reference only.

The mod directly references `Assembly-CSharp` as compile-time types. Private fields are accessed via `LazyFieldRef<T, F>("fieldName")`, and
the only methods looked up by string are `CreditTextPatch.CreditGetterPatch.TargetMethods` (the 7 `MusicData.get*Text` getters).
Because `Decompiled/` (decompiled original game code) is excluded from git for copyright reasons, notes stating "verified in `Decompiled/`" can only be reproduced locally.

## Folders

### `architecture`

Game and mod structure:

- `게임_아키텍처_개요.md`
- `게임_코드_분석.md`
- `게임_클래스_구조.md`
- `게임_플로우_및_메서드.md`
- `씬_관리_및_라이프사이클.md`

### `systems`

Runtime systems and user-visible mod behavior:

- `앨범_관리_시스템_분석.md`
- `커스텀_곡_주입_시스템_분석.md`
- `커스텀_에셋_로딩_시스템.md`
- `BGM_BGA_관리_시스템.md`
- `텍스트_패치_시스템_분석.md`
- `아티스트_ID_기반_시스템_분석.md`
- `터치_판정_영역_시스템_분석.md`

### `bms`

BMS parsing, note conversion, and note processing:

- `BMS_파서_내부_구조_분석.md`
- `BMS_파싱_및_변환_로직_가이드.md`
- `노트_생성_및_변환_파이프라인.md`
- `홀드_노트_처리_가이드.md`

### `harmony`

Harmony patching and game enums:

- `Harmony_패칭_시스템_상세_가이드.md`
- `Enum_및_타입_시스템_관리.md`

### `maintenance`

Maintenance reference docs, known issues, cleanup history, and timing:

- `HOOK_MAP.md`
- `업데이트_대응_가이드.md`: Post-game-update verification/fix procedure and baseline build
- `알려진_문제.md`
- `정리_이력.md`: Chronological record of source file counts and refactoring stages
- `게임_종료_로직.md`
- `게임_종료_시간_조정_가이드.md`
- `코루틴_및_비동기_처리_패턴.md`

### `archive`

Pre-cleanup documents or notes for historical context. They may mention deleted code (`HarmonyHookManager`, `BgaVideoHooks`, `GameTypeInspector`,
`ReflectionHelper`, `FieldAccessHelper`, `NoteArrayJsonDumper`, etc.) and **do not match the current codebase.**
Check the `[보관]`/`[폐기됨]` (`[Archived]`/`[Deprecated]`) notice at the top of each document first.

- Moved on 2026-09-28 because they only described the reflection layer: `리플렉션_및_필드_접근_시스템.md`, `성능_분석_및_최적화_권장사항.md`,
  `성능_최적화_기법_종합_가이드.md`, `최적화_완료_보고서.md`
- Old comprehensive/analogy documents: `README_legacy.md`, `비유와_수학공식_가이드.md`, `코드_리뷰_및_비유.md`,
  `에러_처리_및_디버깅_시스템_legacy.md`

Check the archive only when investigating past decisions.
