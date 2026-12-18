[한국어](../../GRC%20리드미/systems/아티스트_ID_기반_시스템_분석.md) · [English](아티스트_ID_기반_시스템_분석.md) · [日本語](../../GRC%20리드미-ja/systems/아티스트_ID_기반_시스템_분석.md) · [简体中文](../../GRC%20리드미-zh-CN/systems/아티스트_ID_기반_시스템_분석.md)

> This is a translation of the Korean document.

# Artist ID (Character)-Based Template Song Selection

Explains how the mod chooses which original song to borrow the "actual song data" required by the original game from when starting a custom song.
(Based on 2026-09-28 code)

## Why It Is Needed

The song start window (`coOpenPreMusicStartWindow`) and the play preparation that follows look up song data for `mCurentMusicId` in `soRythmGameMusicDataMap`.
Because custom MusicIDs (`54~`) have no data there, right before starting the mod **borrows one original song's ID** (the template song).
The original flow then uses the template song's character (`MusicData.charactorID`), so matching the template song to the custom song's character
prevents character-related displays after starting from mismatching the custom song.

## Game Character Values

`artistID` is the game's `PCD.MainCharactor` enum, which has only three values.

| Enum | Value | Accepted spellings in `info.txt` (case-insensitive) |
|------|-------|---------------------------------------------------|
| `Morpho` | 0 | `Morpho`, `르호` |
| `Roro` | 1 | `Roro` |
| `Luxair` | 2 | `Luxair`, `룩시아` |

Hangul alias conversion lives in a single place—`CharacterNames.Normalize()` in [CharacterNames.cs](../../GRC2/Helpers/CharacterNames.cs)—and is used by
[AlbumManager.cs](../../GRC2/Core/AlbumManager.cs) (registering/looking up first song) and
[MusicScrollViewHooks.cs](../../GRC2/Harmony/MusicScrollViewHooks.cs) (determining `artistID`).
(Before 2026-09-29, the same logic existed in two places: `NormalizeArtistId()` in `AlbumManager` and `NormalizeCharacterName()` in `MusicScrollViewHooks`. Those names no longer exist, so they are written without code formatting.)

## 1. Registering the First Song per Character

When the song list is built (`initializeMusicDataByDefault` postfix), the mod scans original songs in list order and registers the first song's
`(MusicID, title)` for each character via `AlbumManager.RegisterArtistFirstSong()`. The key is the enum name (`Morpho`, etc.).

```
[AlbumManager] 아티스트 첫 곡 등록: Morpho (정규화: Morpho) -> MusicID: …, 제목: '…'
```

## 2. Determining the Template Song per Custom Song

In the same postfix, when creating custom entries, `RegisterTemplateSong()` picks the template song.

1. Looks up `GetArtistFirstSong()` using `info.txt`'s `캐릭터` (`character`) value → or `아티스트` (`artist`) value if absent.
2. If not found, uses the first song in the list (the song copied to build the entry) as the template.
3. Registers the template song's title via `RegisterOriginalTitle(template ID, title)` (target for `TextPatch` replacement).

The custom entry's `artistID` is also set to that character value if it is one of the three above; otherwise it keeps the template's value.

## 3. Replacing ID Right Before Song Start

`GameFlowHooks.CoOpenPreMusicStartWindowPrefix()` (`cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow` prefix):

1. Runs only when a custom song is selected (`ShouldInjectCustomContent()`).
2. Looks up `GetArtistFirstSong()` by character (or artist if absent); if not found, uses the template song decided in step 2 via `MusicScrollViewHooks.TryGetTemplateSong()`.
3. Sets `__instance.mCurentMusicId` to the template song ID and registers its title as the original title.

Because the original code does not revert this value, the rest of the flow runs using the template song data. To avoid saving the template ID,
`setCurrentSelectDataToGameData` and `initializePreFade` in the result scene restore it to the custom ID
([커스텀_곡_주입_시스템_분석.md](커스텀_곡_주입_시스템_분석.md)).

## 4. Title Replacement

When the template song's title appears on screen, [TextPatch](텍스트_패치_시스템_분석.md) replaces it with the custom title.

## Notes

- If no character is specified or it is not one of the three values, the first song in the list becomes the template.
- The template song's offset, base BPM, etc. still apply to the custom chart ([알려진_문제.md](../maintenance/알려진_문제.md) B2).

## Related Documents

- [커스텀_곡_주입_시스템_분석.md](커스텀_곡_주입_시스템_분석.md)
- [텍스트_패치_시스템_분석.md](텍스트_패치_시스템_분석.md)
- [앨범_관리_시스템_분석.md](앨범_관리_시스템_분석.md)
