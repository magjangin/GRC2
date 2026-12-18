[한국어](아티스트_ID_기반_시스템_분석.md) · [English](아티스트_ID_기반_시스템_분석.en.md) · [日本語](아티스트_ID_기반_시스템_분석.ja.md) · [简体中文](아티스트_ID_기반_시스템_분석.zh-CN.md)

> 本文档为韩语原版的翻译。

# 基于艺术家 ID（角色）的模板曲目选择

说明在开始自制曲目时，如何决定从哪一首原版曲目借用原版游戏所需的“实际曲目数据”。
（以 2026-09-28 代码为准）

## 为何需要

曲目开始弹窗（`coOpenPreMusicStartWindow`）及之后的游玩准备会在 `soRythmGameMusicDataMap` 中查找 `mCurentMusicId` 的
曲目数据。由于自制 MusicID（54~）中没有数据，因此在开始前夕**借用一首原版曲目的 ID**（模板曲目）。
之后原版流程会使用模板曲目的角色（`MusicData.charactorID`），因此必须使模板曲目与自制曲目的角色一致，
开始后与角色相关的显示才不会与自制曲目产生错位。

## 游戏中的角色值

`artistID` 是游戏的 `PCD.MainCharactor` 枚举，只有三个值。

| 枚举 | 值 | 可在 `info.txt` 中填写的写法（忽略大小写） |
|------|----|--------------------------------------------|
| `Morpho` | 0 | `Morpho`, `르호` |
| `Roro` | 1 | `Roro` |
| `Luxair` | 2 | `Luxair`, `룩시아` |

韩文别名的转换集中于 [CharacterNames.cs](../../GRC2/Helpers/CharacterNames.cs) 的 `CharacterNames.Normalize()` 一处，
[AlbumManager.cs](../../GRC2/Core/AlbumManager.cs)（首曲注册与查询）和
[MusicScrollViewHooks.cs](../../GRC2/Harmony/MusicScrollViewHooks.cs)（`artistID` 决定）均使用该方法。
（2026-09-29 之前在 AlbumManager 的 NormalizeArtistId() 和 MusicScrollViewHooks 的 NormalizeCharacterName() 两处存在相同内容。现已无此名称，故不加代码格式。）

## 1. 注册各角色首曲

构建曲目列表时（`initializeMusicDataByDefault` postfix），会按列表顺序遍历原版曲目，将每个角色首次出现的曲目的
`(MusicID, 标题)` 通过 `AlbumManager.RegisterArtistFirstSong()` 注册。键为枚举名（如 `Morpho`）。

```
[AlbumManager] 아티스트 첫 곡 등록: Morpho (정규화: Morpho) -> MusicID: …, 제목: '…'
```

## 2. 为每首自制曲目确定模板曲目

在同一个 postfix 中创建自制条目时，由 `RegisterTemplateSong()` 确定模板曲目。

1. 使用 `info.txt` 的 `캐릭터`（character）值 → 若无则使用 `아티스트`（artist）值查找 `GetArtistFirstSong()`。
2. 若未找到，则将列表第一首曲目（复制条目时使用的曲目）作为模板。
3. 通过 `RegisterOriginalTitle(模板 ID, 标题)` 注册模板曲目的标题（供 `TextPatch` 替换的目标）。

若自制条目的角色值为上述三者之一，其 `artistID` 也会改为该值；否则保留模板值。

## 3. 开始曲目前夕替换 ID

`GameFlowHooks.CoOpenPreMusicStartWindowPrefix()`（`cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow` prefix）：

1. 仅在选中自制曲目（`ShouldInjectCustomContent()`）时运行。
2. 按角色（若无则按艺术家）查找 `GetArtistFirstSong()`，若未找到则通过 `MusicScrollViewHooks.TryGetTemplateSong()`
   使用第 2 步确定的模板曲目。
3. 将 `__instance.mCurentMusicId` 改为模板曲目 ID，并将其标题注册为原标题。

由于原版不会恢复此值，后续流程都会以模板曲目数据运行。为避免模板 ID 残留进存档，
会在 `setCurrentSelectDataToGameData` 与结算场景的 `initializePreFade` 中改回自制 ID
（[커스텀_곡_주입_시스템_분석.zh-CN.md](커스텀_곡_주입_시스템_분석.zh-CN.md)）。

## 4. 标题替换

模板曲目标题出现在屏幕上时，[TextPatch](텍스트_패치_시스템_분석.zh-CN.md) 会将其替换为自制标题。

## 注意事项

- 若未填写角色或不是三者之一，则以列表第一首曲目作为模板。
- 模板曲目的偏移、基础 BPM 等仍会套用到自制谱面上（[알려진_문제.zh-CN.md](../maintenance/알려진_문제.zh-CN.md) B2）。

## 相关文档

- [커스텀_곡_주입_시스템_분석.zh-CN.md](커스텀_곡_주입_시스템_분석.zh-CN.md)
- [텍스트_패치_시스템_분석.zh-CN.md](텍스트_패치_시스템_분석.zh-CN.md)
- [앨범_관리_시스템_분석.zh-CN.md](앨범_관리_시스템_분석.zh-CN.md)
