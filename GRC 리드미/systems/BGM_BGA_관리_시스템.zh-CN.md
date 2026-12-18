[한국어](BGM_BGA_관리_시스템.md) · [English](BGM_BGA_관리_시스템.en.md) · [日本語](BGM_BGA_관리_시스템.ja.md) · [简体中文](BGM_BGA_관리_시스템.zh-CN.md)

> 本文档为韩语原版的翻译。

# BGM/BGA 管理系统

说明在游玩场景中注入自制 BGM（音乐）与 BGA（背景视频）并使其保持同步的方式。
选曲界面的试听 BGM 请参阅 [커스텀_에셋_로딩_시스템.zh-CN.md](커스텀_에셋_로딩_시스템.zh-CN.md)。
游戏侧说明均已通过 `Decompiled/` 的原版代码确认。（以 2026-12-02 v0.8.7 为准）

## 游戏原版：`cBGMBeatManager`

负责播放游玩 BGM 的组件（`[RequireComponent(typeof(AudioSource))]`）。模组使用的方法：

| 方法 | 原版行为 |
|------|----------|
| `setClip(AudioClip clip, bool isNeedLoad)` | `AudioSource.clip = clip`，若 `isNeedLoad` 则调用 `LoadAudioData()` |
| `getAudioClip()` / `getAudioSorce()` | 当前 clip / `AudioSource` |
| `requestPlayAudio()` | `AudioSource.Play()`（从头播放） |
| `getAudioSorceCurrentTime()` | `AudioSource.time` |
| `getCurrentSample()` | `AudioSource.timeSamples` |

**音符时钟就是 BGM 本身。** `cFairyModeNotesManager.getCurrentJudgeSample()` 为
`getCurrentSample()` + `mNoteMusicData.offset` + 选项判定偏移值，并将音符的 `perfectSample` 与该值进行比较。
因此：

- 即使模组替换 BGM 并从头重新播放，音符也会跟随新的 BGM。
- `timeSamples` 的单位是 **BGM 文件的采样率**，而模组按 48000Hz 计算 `perfectSample`。
  **BGM 必须保存为 48kHz**，否则音符会逐渐错位（[알려진_문제.zh-CN.md](../maintenance/알려진_문제.zh-CN.md) B1）。

## 注入循环：`BgmBgaInjector`

[BgmBgaInjector.cs](../../GRC2/Injectors/BgmBgaInjector.cs)。由 `SceneDetector` 按场景启动/停止。

| 场景 | 调用 |
|------|------|
| `FairyModeScene`、`PlayMovieScene`、`RenderCutinScene` | `StartInjection(isPlayScene: true)` |
| `RythmGameResultScene`、`MusicSelectScene*`、`SoundPlayerScene`、`MoviePlayer_MovieSelect` | `StopInjection()` + `ResetPlaySceneState()` |
| 其他普通场景 | 若处于游玩场景状态则重新注入，否则不运行任何协程 |

协程**每 2 秒**：

1. 若 `ShouldInjectCustomContent()` 为 false 则跳过。
2. 直接沿用当前专辑的 BGA/BGM 路径。若专辑中没有对应文件则路径为空，跳过该项注入并播放原版 BGA/BGM
   （2026-10-04 之前会残留上一个专辑的文件并被放到其他曲目中，已知问题 C1）。
3. 若处于游玩场景，则按 **BGM 注入 → BGA 注入** 顺序尝试（避免等待大容量 BGA 解码器准备时，导致 BGM 加载和结束时间设置触发 15 秒超时，v0.8.3）。
4. 两者均完成、达到最大尝试次数（`IsExhausted`）或离开游玩场景（`!_isPlayScene`）时停止（H7，v0.8.1~v0.8.2）。

实际日志（2026-08-03）显示在 `FairyModeScene` 加载约 3 秒后注入了 BGA·BGM，2 秒后应用了结束时间。

## BGM 注入：`BgmInjector` → `BgmLoader`

1. 查找 `cBGMBeatManager`（`FindObjectOfType`）。每首曲目最多尝试 10 次。
2. 通过 `new Uri(Path.GetFullPath(bgmFilePath)).AbsoluteUri` 安全编码包含 `#`/`%`/`?` 字符的路径，并使用 `UnityWebRequestMultimedia.GetAudioClip(..., 按扩展名区分的 AudioType)` **整文件读入内存**（非流式，I1）。
   超时以实际时间为准，基础 10 秒 + 每 10MB 加 1 秒，上限 60 秒（F）。
   超过 50MB 记录警告，超过 200MB 记录错误日志。
3. 通过 `setClip(clip, false)` 替换，且仅当替换前已在播放（`wasPlaying`）时才调用 `requestPlayAudio()` 继续播放（防止在开场前画面提前播放，v0.8.3）。
4. 通过 `BgmFinishTimeManager.SetFinishTime(clip.length, clip.samples)` + `BgmFinishTimePolicy.CalculateFadeSamples(...)` 在音频长度和起始偏移内侧（`SafetyMarginSamples = 12000`）设定曲目结束淡出采样点（[게임_종료_시간_조정_가이드.zh-CN.md](../maintenance/게임_종료_시간_조정_가이드.zh-CN.md)）。

## BGA 注入：`BgaInjector`

1. 查找所有已启用的 `VideoPlayer`（若未找到则将空搜索计数加 1 并在下一轮重试；达到最大准备尝试 **5 次** `MaxAttemptCount = 5` 或最大空搜索 **10 次** `MaxEmptySearchCount = 10` 时变为 `IsExhausted`）。
2. 通过 `BuildBgaFileUrl()` 拼接路径（仅包含 `#`、`%`、`?` 的路径使用 `new Uri(Path.GetFullPath(bgaFilePath)).AbsoluteUri`，其余使用 `"file://" + path.Replace("\\", "/")`）。为所有播放器设置 `source = Url`、`url`、`isLooping = true` 并调用 `Prepare()`。
3. 等待准备完成（实际时间基础 5 秒 + 每 100MB 加 1 秒，上限 60 秒）。即使只有部分准备好，也会先播放已准备好的。
4. 0.5 秒后若确实在播放则视为注入完成：
   - `BgaCrossfadePatch.TryStopSwapCoroutine()`：停止原版的 BGA 自动替换协程（`coUpdateMovieInARow`）。
     若不停止，会在曲目结束前约 0.67 秒切回原版视频。
   - `BgaBgmSyncManager.StartSync()`：开始与 BGM 同步。

## BGA-BGM 同步：`BgaBgmSyncManager` + `BgaSyncPolicy`

[BgaBgmSyncManager.cs](../../GRC2/Injectors/BgaBgmSyncManager.cs) · [BgaSyncPolicy.cs](../../GRC2/Helpers/BgaSyncPolicy.cs)

- BGM 源：优先 `cBGMBeatManager.getAudioSorce()`，若无则按名称/播放状态打分选出最可能的 `AudioSource`。
- BGM 时间：`AudioSource.time`，若为 0 则取 `getAudioSorceCurrentTime()`。
- 每 0.1 秒通过 `BgaSyncPolicy.Decide(...)` 判断（循环边界误差用 `WrapDrift` 折叠，非有限值用 `Hold` 防护）：
  - **BGM 停止·暂停·等待（`!bgmAdvancing`）**：`Hold` — 暂停/保持视频，避免在游玩开始前或暂停期间视频超前（L1，2026-11-25）。
  - **刚跳转后（`secondsSinceSeek < 1.0s`）**：`None` — 解码器稳定期间阻止每 0.1 秒反复跳转。
  - **尚未开始播放（`!videoPlaying`）**：`Seek` — 将暂停的视频对齐到 BGM 时间后开始播放。
  - **小偏差（`0.04s <= |drift| < 0.5s`，支持倍速时）**：`AdjustSpeed` — 通过 `0.9x ~ 1.1x` 倍速微调追赶，避免关键帧 seek 卡顿。
  - **大偏差（`|drift| >= 0.5s`，不支持倍速时 `>= 0.25s`）**：`Seek` — 直接移动 `videoPlayer.time`。
- 日志标签沿用旧名称（`[BGAPlayerHook]`、`[BGABGMSyncHook]`）。

## 文件准备技巧

- BGM：推荐 48kHz ogg。mp3/wav 也可行，但 wav 体积大且可能与专辑中的键音 wav 混淆而选错（存在 ogg 时优先 ogg）。
- BGA：mp4。长度不必与 BGM 一致（较短时会循环）。
  视频请保存为 H.264 8bit 4:2:0（yuv420p）。游戏使用 Windows 的视频解码器，因此 H.265 仅在装有 HEVC 扩展的电脑上能播放，AV1·VP9·10bit H.264 可能无法显示。`tools\check_songs.ps1` 会给出提示（v0.9.93）。
- 若文件夹中没有 BGA/BGM，对应部分会播放原版曲目的资源。不放 BGM 会导致自制谱面配原版 BGM，因此请务必为每首曲目放入 BGM。

## 相关文档

- [커스텀_에셋_로딩_시스템.zh-CN.md](커스텀_에셋_로딩_시스템.zh-CN.md)
- [게임_종료_시간_조정_가이드.zh-CN.md](../maintenance/게임_종료_시간_조정_가이드.zh-CN.md)
- [코루틴_및_비동기_처리_패턴.zh-CN.md](../maintenance/코루틴_및_비동기_처리_패턴.zh-CN.md)
- [HOOK_MAP.zh-CN.md](../maintenance/HOOK_MAP.zh-CN.md)
