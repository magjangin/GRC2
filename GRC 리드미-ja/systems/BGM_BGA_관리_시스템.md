[한국어](../../GRC%20리드미/systems/BGM_BGA_관리_시스템.md) · [English](../../GRC%20리드미-en/systems/BGM_BGA_관리_시스템.md) · [日本語](BGM_BGA_관리_시스템.md) · [简体中文](../../GRC%20리드미-zh-CN/systems/BGM_BGA_관리_시스템.md)

> このドキュメントは韓国語版の翻訳です。

# BGM/BGA 管理システム

プレイシーンでカスタム BGM（音楽）と BGA（背景映像）を注入し、互いに同期させる仕組みを説明します。
選曲画面のプレビュー BGM は [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md) を参照してください。
ゲーム側の説明は `Decompiled/` の原本コードで確認した内容です。（2026-12-02 v0.8.7 時点）

## ゲーム原本：`cBGMBeatManager`

プレイ BGM を再生するコンポーネントです（`[RequireComponent(typeof(AudioSource))]`）。MOD が使うメソッド：

| メソッド | 原本の動作 |
|----------|------------|
| `setClip(AudioClip clip, bool isNeedLoad)` | `AudioSource.clip = clip`、`isNeedLoad` なら `LoadAudioData()` |
| `getAudioClip()` / `getAudioSorce()` | 現在の clip / `AudioSource` |
| `requestPlayAudio()` | `AudioSource.Play()`（最初から再生） |
| `getAudioSorceCurrentTime()` | `AudioSource.time` |
| `getCurrentSample()` | `AudioSource.timeSamples` |

**ノーツ時計は BGM そのものです。** `cFairyModeNotesManager.getCurrentJudgeSample()` は
`getCurrentSample()` + `mNoteMusicData.offset` + オプション判定補正値であり、ノーツの `perfectSample` とこの値を比較します。
そのため：

- MOD が BGM を差し替えて最初から再生し直しても、ノーツは新しい BGM に追従します。
- `timeSamples` は **BGM ファイルのサンプルレート** 単位であり、MOD は `perfectSample` を 48000Hz で計算します。
  **BGM は必ず 48kHz で保存しないと** ノーツがずれます（[알려진_문제.md](../maintenance/알려진_문제.md) B1）。

## 注入ループ：`BgmBgaInjector`

[BgmBgaInjector.cs](../../GRC2/Injectors/BgmBgaInjector.cs)。`SceneDetector` がシーンごとに開始/停止します。

| シーン | 呼び出し |
|--------|----------|
| `FairyModeScene`, `PlayMovieScene`, `RenderCutinScene` | `StartInjection(isPlayScene: true)` |
| `RythmGameResultScene`, `MusicSelectScene*`, `SoundPlayerScene`, `MoviePlayer_MovieSelect` | `StopInjection()` + `ResetPlaySceneState()` |
| その他の通常シーン | プレイシーン状態なら再注入、そうでなければコルーチンを回さない |

コルーチンは **2 秒ごとに**：

1. `ShouldInjectCustomContent()` が false ならスキップします。
2. 現在のアルバムの BGA/BGM パスをそのまま使います。アルバムに該当ファイルがなければパスが空になるためその注入はスキップされ、原本の BGA/BGM が
   流れます（2026-10-04 以前は直前のアルバムのファイルが残り別の曲に入っていました、既知の問題 C1）。
3. プレイシーンなら **BGM 注入 → BGA 注入** の順に試行します（大容量 BGA デコーダの準備を待つ間に BGM ロード・終了時間設定が 15 秒タイムアウトにかからないようにするため、v0.8.3）。
4. 両方完了するか、最大試行回数（`IsExhausted`）に達するか、プレイシーンを離れると（`!_isPlayScene`）停止します（H7、v0.8.1～v0.8.2）。

実際のログ（2026-08-03）では `FairyModeScene` ロード後約 3 秒後に BGA・BGM が注入され、その 2 秒後に終了時間が適用されました。

## BGM 注入：`BgmInjector` → `BgmLoader`

1. `cBGMBeatManager` を探します（`FindObjectOfType`）。1 曲あたり最大 10 回試行します。
2. `new Uri(Path.GetFullPath(bgmFilePath)).AbsoluteUri` で `#`/`%`/`?` 文字を含むパスを安全にエンコードし、`UnityWebRequestMultimedia.GetAudioClip(..., 拡張子別 AudioType)` で **全体をメモリに** 読み込みます（ストリーミングではない、I1）。
   タイムアウトは実時間基準で基本 10 秒 + 10MB あたり 1 秒、最大 60 秒です（F）。
   50MB 以上なら警告、200MB 以上ならエラーログを残します。
3. `setClip(clip, false)` で差し替え、差し替え前にすでに再生中（`wasPlaying`）だったときだけ `requestPlayAudio()` で続けて再生します（プレゲーム画面中の早期再生防止、v0.8.3）。
4. `BgmFinishTimeManager.SetFinishTime(clip.length, clip.samples)` + `BgmFinishTimePolicy.CalculateFadeSamples(...)` で、オーディオ長と開始オフセットの内側（`SafetyMarginSamples = 12000`）に楽曲終了フェードサンプルを設定します（[게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)）。

## BGA 注入：`BgaInjector`

1. 有効化されたすべての `VideoPlayer` を探します（なければ空検索カウントを 1 増やして次のループで再試行；準備試行最大 **5 回** `MaxAttemptCount = 5` または空検索最大 **10 回** `MaxEmptySearchCount = 10` に達すると `IsExhausted`）。
2. `BuildBgaFileUrl()` でパスを組み立てます（`#`、`%`、`?` を含むパスのみ `new Uri(Path.GetFullPath(bgaFilePath)).AbsoluteUri`、残りは `"file://" + path.Replace("\\", "/")`）。すべてに `source = Url`、`url`、`isLooping = true` を設定して `Prepare()` します。
3. 準備完了まで待ちます（実時間基準で基本 5 秒 + 100MB あたり 1 秒、最大 60 秒）。一部だけ準備できても準備できたものから再生します。
4. 0.5 秒後に実際に再生中なら注入完了とみなし：
   - `BgaCrossfadePatch.TryStopSwapCoroutine()`：原本の BGA 自動差し替えコルーチン（`coUpdateMovieInARow`）を停止します。
     止めないと曲終了の約 0.67 秒前に原本映像へ戻ります。
   - `BgaBgmSyncManager.StartSync()`：BGM との同期を開始します。

## BGA-BGM 同期：`BgaBgmSyncManager` + `BgaSyncPolicy`

[BgaBgmSyncManager.cs](../../GRC2/Injectors/BgaBgmSyncManager.cs) · [BgaSyncPolicy.cs](../../GRC2/Helpers/BgaSyncPolicy.cs)

- BGM ソース：`cBGMBeatManager.getAudioSorce()` 優先、なければ名前/再生状態でスコア付けして最もそれらしい `AudioSource`。
- BGM 時刻：`AudioSource.time`、0 なら `getAudioSorceCurrentTime()`。
- 0.1 秒ごとに `BgaSyncPolicy.Decide(...)` で判定します（ループ境界誤差は `WrapDrift` で折り畳み、非有限値は `Hold` で防御）：
  - **BGM 停止・一時停止・待機（`!bgmAdvancing`）**：`Hold` — 映像を一時停止/待機し、プレイ開始前や一時停止中に映像が先へ進まないようにします（L1、2026-11-25）。
  - **シーク直後（`secondsSinceSeek < 1.0s`）**：`None` — デコーダ安定化期間中の 0.1 秒ごとの連続シークを防ぎます。
  - **再生未開始（`!videoPlaying`）**：`Seek` — 止めていた映像を BGM 時刻に合わせて再生します。
  - **小さなずれ（`0.04s <= |drift| < 0.5s`、倍速対応時）**：`AdjustSpeed` — `0.9x ～ 1.1x` の倍速調整でキーフレームシークのカクつきなしに追いつきます。
  - **大きなずれ（`|drift| >= 0.5s`、倍速非対応時 `>= 0.25s`）**：`Seek` — `videoPlayer.time` を直接移動します。
- ログタグは以前の名前（`[BGAPlayerHook]`、`[BGABGMSyncHook]`）をそのまま使います。

## ファイル準備のコツ

- BGM：48kHz ogg 推奨。mp3/wav も動作しますが、wav はサイズが大きくアルバムのキー音 wav と混ざって誤選択される場合があります（ogg があれば ogg 優先）。
- BGA：mp4。BGM と長さが違っても構いません（短ければループ）。
  映像は H.264 8bit 4:2:0（yuv420p）で保存します。ゲームは Windows の映像デコーダを使うため、H.265 は HEVC 拡張機能がある PC でしか再生されず、AV1・VP9・10bit H.264 は表示されない場合があります。`tools\check_songs.ps1` が知らせてくれます（v0.9.93）。
- フォルダに BGA/BGM がなければその部分は原本曲のものが流れます。カスタム譜面に原本 BGM が流れてしまうため、BGM は曲ごとに入れておいてください。

## 関連ドキュメント

- [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md)
- [게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)
- [코루틴_및_비동기_처리_패턴.md](../maintenance/코루틴_및_비동기_처리_패턴.md)
- [HOOK_MAP.md](../maintenance/HOOK_MAP.md)
