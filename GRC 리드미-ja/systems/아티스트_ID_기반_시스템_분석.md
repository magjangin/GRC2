[한국어](../../GRC%20리드미/systems/아티스트_ID_기반_시스템_분석.md) · [English](../../GRC%20리드미-en/systems/아티스트_ID_기반_시스템_분석.md) · [日本語](아티스트_ID_기반_시스템_분석.md) · [简体中文](../../GRC%20리드미-zh-CN/systems/아티스트_ID_기반_시스템_분석.md)

> このドキュメントは韓国語版の翻訳です。

# アーティスト ID（キャラクター）に基づくテンプレート曲選択

カスタム曲を開始するときに、原本ゲームが要求する「実曲データ」をどの原本曲から借りてくるかを決める方式を説明します。
（2026-09-28 コード基準）

## なぜ必要か

楽曲開始ウィンドウ（`coOpenPreMusicStartWindow`）とその後のプレイ準備では、`soRythmGameMusicDataMap` から `mCurentMusicId` の
楽曲データを探します。カスタム MusicID（54～）にはデータがないため、開始直前に **原本曲 1 曲の ID を借りて**（テンプレート曲）使います。
原本フローはその後テンプレート曲のキャラクター（`MusicData.charactorID`）を使うため、テンプレート曲をカスタム曲のキャラクターと合わせておかないと、
開始以降のキャラクター関連表示がカスタム曲と食い違ってしまいます。

## ゲームのキャラクター値

`artistID` はゲームの `PCD.MainCharactor` enum であり、値は 3 つだけです。

| enum | 値 | `info.txt` に書ける表記（大文字・小文字無視） |
|------|----|----------------------------------------------|
| `Morpho` | 0 | `Morpho`, `르호` |
| `Roro` | 1 | `Roro` |
| `Luxair` | 2 | `Luxair`, `룩시아` |

ハングル表記の変換は [CharacterNames.cs](../../GRC2/Helpers/CharacterNames.cs) の `CharacterNames.Normalize()` の 1 箇所にあり、
[AlbumManager.cs](../../GRC2/Core/AlbumManager.cs)（最初の曲登録・照会）と
[MusicScrollViewHooks.cs](../../GRC2/Harmony/MusicScrollViewHooks.cs)（`artistID` 決定）がこれを使います。
（2026-09-29 以前は AlbumManager の NormalizeArtistId() と MusicScrollViewHooks の NormalizeCharacterName() の 2 箇所に同じ内容がありました。今は存在しない名前なのでコード表記なしで記します。）

## 1. キャラクター別の最初の曲登録

楽曲リストが作られるとき（`initializeMusicDataByDefault` postfix）に原本曲をリスト順に見ていき、キャラクターごとに最初に出た曲の
`(MusicID, タイトル)` を `AlbumManager.RegisterArtistFirstSong()` で登録します。キーは enum 名（`Morpho` など）です。

```
[AlbumManager] 아티스트 첫 곡 등록: Morpho (정규화: Morpho) -> MusicID: …, 제목: '…'
```

## 2. カスタム曲ごとのテンプレート曲決定

同じ postfix でカスタム項目を作るときに `RegisterTemplateSong()` がテンプレート曲を決めます。

1. `info.txt` の `캐릭터`（character）値 → なければ `아티스트`（artist）値で `GetArtistFirstSong()` を探します。
2. 見つからなければリスト最初の曲（項目をコピーするときに使った曲）をテンプレートにします。
3. テンプレート曲のタイトルを `RegisterOriginalTitle(テンプレート ID, タイトル)` で登録します（TextPatch が差し替える対象）。

カスタム項目の `artistID` もキャラクター値が上記 3 つのいずれかならその値に変えます。そうでなければテンプレートの値を維持します。

## 3. 楽曲開始直前の ID 置換

`GameFlowHooks.CoOpenPreMusicStartWindowPrefix()`（`cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow` prefix）：

1. カスタム曲が選択された状態（`ShouldInjectCustomContent()`）のときだけ動作します。
2. キャラクター（なければアーティスト）で `GetArtistFirstSong()` を探し、なければ `MusicScrollViewHooks.TryGetTemplateSong()` で
   ステップ 2 で決めたテンプレート曲を使います。
3. `__instance.mCurentMusicId` をテンプレート曲 ID に変え、そのタイトルを原本タイトルとして登録します。

原本はこの値を戻さないため、以降の流れはテンプレート曲データで進行します。セーブにテンプレート ID が残らないよう、
`setCurrentSelectDataToGameData` とリザルトシーンの `initializePreFade` でカスタム ID に修正し直します
（[커스텀_곡_주입_시스템_분석.md](커스텀_곡_주입_시스템_분석.md)）。

## 4. タイトル差し替え

テンプレート曲タイトルが画面に出ると [TextPatch](텍스트_패치_시스템_분석.md) がカスタムタイトルへ差し替えます。

## 注意事項

- キャラクターを書かないか 3 つの値のいずれでもなければ、リスト最初の曲がテンプレートになります。
- テンプレート曲のオフセット・基本 BPM などはカスタム譜面にも適用されます（[알려진_문제.md](../maintenance/알려진_문제.md) B2）。

## 関連ドキュメント

- [커스텀_곡_주입_시스템_분석.md](커스텀_곡_주입_시스템_분석.md)
- [텍스트_패치_시스템_분석.md](텍스트_패치_시스템_분석.md)
- [앨범_관리_시스템_분석.md](앨범_관리_시스템_분석.md)
