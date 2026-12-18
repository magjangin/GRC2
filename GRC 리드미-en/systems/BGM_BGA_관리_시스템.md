[한국어](../../GRC%20리드미/systems/BGM_BGA_관리_시스템.md) · [English](BGM_BGA_관리_시스템.md) · [日本語](../../GRC%20리드미-ja/systems/BGM_BGA_관리_시스템.md) · [简体中文](../../GRC%20리드미-zh-CN/systems/BGM_BGA_관리_시스템.md)

> This is a translation of the Korean document.

# BGM/BGA Management System

Explains how custom BGM (music) and BGA (background video) are injected and synchronized with each other in the play scene.
For preview BGM on the song select screen, see [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md).
Game-side details were verified in the original code under `Decompiled/`. (As of 2026-12-02 v0.8.7)

## Original Game: `cBGMBeatManager`

Component that plays gameplay BGM (`[RequireComponent(typeof(AudioSource))]`). Methods used by the mod:

| Method | Original Behavior |
|--------|-------------------|
| `setClip(AudioClip clip, bool isNeedLoad)` | `AudioSource.clip = clip`; if `isNeedLoad`, calls `LoadAudioData()` |
| `getAudioClip()` / `getAudioSorce()` | Current clip / `AudioSource` |
| `requestPlayAudio()` | `AudioSource.Play()` (plays from start) |
| `getAudioSorceCurrentTime()` | `AudioSource.time` |
| `getCurrentSample()` | `AudioSource.timeSamples` |

**The note clock is the BGM itself.** `cFairyModeNotesManager.getCurrentJudgeSample()` computes
`getCurrentSample()` + `mNoteMusicData.offset` + option judgment offset, and compares note `perfectSample` against this value.
Therefore:

- Even if the mod swaps the BGM and restarts it from the beginning, the notes follow the new BGM.
- `timeSamples` is in units of the **BGM file's sample rate**, while the mod computes `perfectSample` at 48000Hz.
  **BGM must be saved at 48kHz** so notes do not drift ([알려진_문제.md](../maintenance/알려진_문제.md) B1).

## Injection Loop: `BgmBgaInjector`

[BgmBgaInjector.cs](../../GRC2/Injectors/BgmBgaInjector.cs). Started/stopped per scene by `SceneDetector`.

| Scene | Call |
|-------|------|
| `FairyModeScene`, `PlayMovieScene`, `RenderCutinScene` | `StartInjection(isPlayScene: true)` |
| `RythmGameResultScene`, `MusicSelectScene*`, `SoundPlayerScene`, `MoviePlayer_MovieSelect` | `StopInjection()` + `ResetPlaySceneState()` |
| Other regular scenes | Re-injects if in play scene state; otherwise runs no coroutine |

Every **2 seconds**, the coroutine:

1. Skips if `ShouldInjectCustomContent()` is false.
2. Uses the current album's BGA/BGM paths directly. If the album lacks that file, the path is empty, so that injection is skipped and the original BGA/BGM plays
   (before 2026-10-04, the previous album's file lingered and played on another song — Known Issue C1).
3. In the play scene, attempts **BGM injection → BGA injection** in order (so waiting for a large BGA decoder to prepare does not push BGM loading / end-time setup past the 15-second timeout, v0.8.3).
4. Stops when both succeed, when max attempts (`IsExhausted`) are reached, or when leaving the play scene (`!_isPlayScene`) (H7, v0.8.1–v0.8.2).

In actual logs (2026-08-03), BGA and BGM were injected about 3 seconds after `FairyModeScene` loaded, and the end time was applied 2 seconds later.

## BGM Injection: `BgmInjector` → `BgmLoader`

1. Finds `cBGMBeatManager` (`FindObjectOfType`). Attempts up to 10 times per song.
2. Safely encodes paths containing `#`/`%`/`?` via `new Uri(Path.GetFullPath(bgmFilePath)).AbsoluteUri` and reads the **entire file into memory** via `UnityWebRequestMultimedia.GetAudioClip(..., AudioType by extension)` (not streaming, I1).
   Timeout is real-time base 10s + 1s per 10MB, up to 60s (F).
   Logs a warning at >= 50MB and an error at >= 200MB.
3. Replaces via `setClip(clip, false)`, and only resumes playback via `requestPlayAudio()` if it was already playing (`wasPlaying`) before replacement (prevents premature playback on the pre-game screen, v0.8.3).
4. Calls `BgmFinishTimeManager.SetFinishTime(clip.length, clip.samples)` + `BgmFinishTimePolicy.CalculateFadeSamples(...)` to set song-end fade samples inside the audio length and start offset (`SafetyMarginSamples = 12000`) ([게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)).

## BGA Injection: `BgaInjector`

1. Finds all active `VideoPlayer`s (if none, increments empty-search count and retries on the next loop; reaches `IsExhausted` at **5** prepare attempts `MaxAttemptCount = 5` or **10** empty searches `MaxEmptySearchCount = 10`).
2. Builds the URL via `BuildBgaFileUrl()` (uses `new Uri(Path.GetFullPath(bgaFilePath)).AbsoluteUri` only for paths containing `#`, `%`, `?`; otherwise `"file://" + path.Replace("\\", "/")`). Sets `source = Url`, `url`, `isLooping = true`, and calls `Prepare()` on all of them.
3. Waits until prepared (real-time base 5s + 1s per 100MB, up to 60s). Even if only some are ready, starts playing those first.
4. After 0.5 seconds, if actually playing, treats injection as complete:
   - `BgaCrossfadePatch.TryStopSwapCoroutine()`: stops the original BGA auto-swap coroutine (`coUpdateMovieInARow`).
     If not stopped, it switches back to the original video about 0.67 seconds before the song ends.
   - `BgaBgmSyncManager.StartSync()`: starts syncing with BGM.

## BGA-BGM Sync: `BgaBgmSyncManager` + `BgaSyncPolicy`

[BgaBgmSyncManager.cs](../../GRC2/Injectors/BgaBgmSyncManager.cs) · [BgaSyncPolicy.cs](../../GRC2/Helpers/BgaSyncPolicy.cs)

- BGM source: `cBGMBeatManager.getAudioSorce()` first; if absent, scores `AudioSource`s by name/playback state and picks the most likely one.
- BGM time: `AudioSource.time`, or `getAudioSorceCurrentTime()` if 0.
- Every 0.1 seconds, evaluates `BgaSyncPolicy.Decide(...)` (loop boundary error is wrapped via `WrapDrift`, and non-finite values guard with `Hold`):
  - **BGM stopped / paused / waiting (`!bgmAdvancing`)**: `Hold` — pauses/holds the video so it does not run ahead before play starts or while paused (L1, 2026-11-25).
  - **Right after seek (`secondsSinceSeek < 1.0s`)**: `None` — prevents repeated 0.1s seeks while the decoder stabilizes.
  - **Playback not started (`!videoPlaying`)**: `Seek` — aligns the paused video to BGM time and starts playing.
  - **Small drift (`0.04s <= |drift| < 0.5s`, when speed adjustment is supported)**: `AdjustSpeed` — adjusts playback speed (`0.9x`–`1.1x`) to catch up without keyframe-seek stutter.
  - **Large drift (`|drift| >= 0.5s`, or `>= 0.25s` when speed adjustment is unsupported)**: `Seek` — directly seeks `videoPlayer.time`.
- Log tags retain their legacy names (`[BGAPlayerHook]`, `[BGABGMSyncHook]`).

## File Preparation Tips

- BGM: 48kHz `.ogg` recommended. `.mp3`/`.wav` also work, though `.wav` is large and may get mixed up with keysound `.wav`s in the album (when `.ogg` exists, `.ogg` takes priority).
- BGA: `.mp4`. Does not have to match BGM length (loops if shorter).
  Encode video as H.264 8-bit 4:2:0 (`yuv420p`). Because the game uses Windows video decoders, H.265 only plays on PCs with HEVC extensions, and AV1/VP9/10-bit H.264 may fail to display. `tools\check_songs.ps1` checks and reports this (v0.9.93).
- If an album lacks BGA or BGM, the original song's asset plays for that part. Without custom BGM, the original BGM plays under your custom chart, so always include BGM per song.

## Related Documents

- [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md)
- [게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)
- [코루틴_및_비동기_처리_패턴.md](../maintenance/코루틴_및_비동기_처리_패턴.md)
- [HOOK_MAP.md](../maintenance/HOOK_MAP.md)
