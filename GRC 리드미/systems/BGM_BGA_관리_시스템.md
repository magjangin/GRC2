[한국어](BGM_BGA_관리_시스템.md) · [English](../../GRC%20리드미-en/systems/BGM_BGA_관리_시스템.md) · [日本語](../../GRC%20리드미-ja/systems/BGM_BGA_관리_시스템.md) · [简体中文](../../GRC%20리드미-zh-CN/systems/BGM_BGA_관리_시스템.md)

# BGM/BGA 관리 시스템

플레이 씬에서 커스텀 BGM(음악)과 BGA(배경 영상)를 넣고 서로 맞추는 방식을 설명합니다.
곡 선택 화면의 프리뷰 BGM은 [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md)를 봅니다.
게임 쪽 설명은 `Decompiled/`의 원본 코드로 확인한 내용입니다. (2026-12-02 v0.8.7 기준)

## 게임 원본: `cBGMBeatManager`

플레이 BGM을 재생하는 컴포넌트입니다(`[RequireComponent(typeof(AudioSource))]`). 모드가 쓰는 메서드:

| 메서드 | 원본 동작 |
|--------|-----------|
| `setClip(AudioClip clip, bool isNeedLoad)` | `AudioSource.clip = clip`, `isNeedLoad`면 `LoadAudioData()` |
| `getAudioClip()` / `getAudioSorce()` | 현재 clip / `AudioSource` |
| `requestPlayAudio()` | `AudioSource.Play()` (처음부터 재생) |
| `getAudioSorceCurrentTime()` | `AudioSource.time` |
| `getCurrentSample()` | `AudioSource.timeSamples` |

**노트 시계는 BGM 자체입니다.** `cFairyModeNotesManager.getCurrentJudgeSample()`은
`getCurrentSample()` + `mNoteMusicData.offset` + 옵션 판정 보정값이고, 노트의 `perfectSample`과 이 값을 비교합니다.
그래서:

- 모드가 BGM을 바꾸고 처음부터 다시 틀어도 노트는 새 BGM을 따라갑니다.
- `timeSamples`는 **BGM 파일의 샘플레이트** 단위이고, 모드는 `perfectSample`을 48000Hz로 계산합니다.
  **BGM은 반드시 48kHz로 저장해야** 노트가 밀리지 않습니다([알려진_문제.md](../maintenance/알려진_문제.md) B1).

## 주입 루프: `BgmBgaInjector`

[BgmBgaInjector.cs](../../GRC2/Injectors/BgmBgaInjector.cs). `SceneDetector`가 씬마다 시작/정지합니다.

| 씬 | 호출 |
|----|------|
| `FairyModeScene`, `PlayMovieScene`, `RenderCutinScene` | `StartInjection(isPlayScene: true)` |
| `RythmGameResultScene`, `MusicSelectScene*`, `SoundPlayerScene`, `MoviePlayer_MovieSelect` | `StopInjection()` + `ResetPlaySceneState()` |
| 그 밖의 일반 씬 | 플레이 씬 상태면 재주입, 아니면 아무 코루틴도 돌리지 않음 |

코루틴은 **2초마다**:

1. `ShouldInjectCustomContent()`가 false면 건너뜁니다.
2. 현재 앨범의 BGA/BGM 경로를 그대로 따라갑니다. 앨범에 해당 파일이 없으면 경로가 비어 그 주입은 건너뛰고 원본 BGA/BGM이
   나옵니다(2026-10-04 이전에는 직전 앨범의 파일이 남아 다른 곡에 들어갔습니다, 알려진 문제 C1).
3. 플레이 씬이면 **BGM 주입 → BGA 주입** 순서로 시도합니다(대용량 BGA 디코더 준비를 기다리느라 BGM 로딩·종료 시간 설정이 15초 타임아웃에 걸리지 않게 하기 위함, v0.8.3).
4. 둘 다 끝나거나 최대 시도 횟수(`IsExhausted`)를 소진하거나 플레이 씬을 벗어나면(`!_isPlayScene`) 멈춥니다(H7, v0.8.1~v0.8.2).

실제 로그(2026-08-03)에서는 `FairyModeScene` 로드 후 약 3초 뒤 BGA·BGM이 주입되고, 그 2초 뒤 종료 시간이 적용됐습니다.

## BGM 주입: `BgmInjector` → `BgmLoader`

1. `cBGMBeatManager`를 찾습니다(`FindObjectOfType`). 곡당 최대 10번 시도합니다.
2. `new Uri(Path.GetFullPath(bgmFilePath)).AbsoluteUri`로 `#`/`%`/`?` 문자가 포함된 경로를 안전하게 인코딩해 `UnityWebRequestMultimedia.GetAudioClip(..., 확장자별 AudioType)`로 **전체를 메모리에** 읽습니다(스트리밍 아님, I1).
   타임아웃은 실제 시간 기준 기본 10초 + 10MB당 1초, 최대 60초입니다(F).
   50MB 이상이면 경고, 200MB 이상이면 오류 로그를 남깁니다.
3. `setClip(clip, false)`로 교체하고, 교체 전에 이미 재생 중(`wasPlaying`)이었을 때만 `requestPlayAudio()`로 이어 재생합니다(프리게임 화면 중 조기 재생 방지, v0.8.3).
4. `BgmFinishTimeManager.SetFinishTime(clip.length, clip.samples)` + `BgmFinishTimePolicy.CalculateFadeSamples(...)`로 오디오 길이와 시작 오프셋 안쪽(`SafetyMarginSamples = 12000`)으로 곡 종료 페이드 샘플을 정합니다([게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)).

## BGA 주입: `BgaInjector`

1. 활성화된 모든 `VideoPlayer`를 찾습니다(없으면 빈 검색 카운트를 1 올리고 다음 루프에서 재시도; 준비 시도 최대 **5회** `MaxAttemptCount = 5` 또는 빈 검색 최대 **10회** `MaxEmptySearchCount = 10` 도달 시 `IsExhausted`).
2. `BuildBgaFileUrl()`로 경로를 조합합니다(`#`, `%`, `?`가 포함된 경로만 `new Uri(Path.GetFullPath(bgaFilePath)).AbsoluteUri`, 나머지는 `"file://" + path.Replace("\\", "/")`). 모두에 `source = Url`, `url`, `isLooping = true`를 넣고 `Prepare()`합니다.
3. 준비될 때까지 기다립니다(실제 시간 기준 기본 5초 + 100MB당 1초, 최대 60초). 일부만 준비돼도 준비된 것부터 재생합니다.
4. 0.5초 뒤 실제로 재생 중이면 주입 완료로 보고:
   - `BgaCrossfadePatch.TryStopSwapCoroutine()`: 원본의 BGA 자동 교체 코루틴(`coUpdateMovieInARow`)을 멈춥니다.
     멈추지 않으면 곡 끝 약 0.67초 전에 원본 영상으로 돌아갑니다.
   - `BgaBgmSyncManager.StartSync()`: BGM과 동기화를 시작합니다.

## BGA-BGM 동기화: `BgaBgmSyncManager` + `BgaSyncPolicy`

[BgaBgmSyncManager.cs](../../GRC2/Injectors/BgaBgmSyncManager.cs) · [BgaSyncPolicy.cs](../../GRC2/Helpers/BgaSyncPolicy.cs)

- BGM 소스: `cBGMBeatManager.getAudioSorce()` 우선, 없으면 이름/재생 상태로 점수를 매겨 가장 그럴듯한 `AudioSource`.
- BGM 시간: `AudioSource.time`, 0이면 `getAudioSorceCurrentTime()`.
- 0.1초마다 `BgaSyncPolicy.Decide(...)`로 판단합니다(루프 경계 오차는 `WrapDrift`로 접고 비유한 값은 `Hold`로 방어):
  - **BGM 정지·일시정지·대기(`!bgmAdvancing`)**: `Hold` — 영상을 일시정지/대기해 플레이 시작 전이나 일시정지 중 영상이 앞서 나가지 않게 합니다(L1, 2026-11-25).
  - **탐색 직후(`secondsSinceSeek < 1.0s`)**: `None` — 디코더 안정화 기간 동안 0.1초 반복 시크를 막습니다.
  - **재생 미시작(`!videoPlaying`)**: `Seek` — 멈춰 둔 영상을 BGM 시각으로 맞추고 재생합니다.
  - **작은 차이(`0.04s <= |drift| < 0.5s`, 배속 지원 시)**: `AdjustSpeed` — `0.9x ~ 1.1x` 배속 조절로 키프레임 시크 끊김 없이 따라잡습니다.
  - **큰 차이(`|drift| >= 0.5s`, 배속 미지원 시 `>= 0.25s`)**: `Seek` — `videoPlayer.time`을 직접 이동합니다.
- 로그 태그는 예전 이름(`[BGAPlayerHook]`, `[BGABGMSyncHook]`)을 그대로 씁니다.

## 파일 준비 요령

- BGM: 48kHz ogg 권장. mp3/wav도 되지만 wav는 크고, 앨범의 키음 wav와 섞여 잘못 선택될 수 있습니다(ogg가 있으면 ogg 우선).
- BGA: mp4. BGM과 길이가 달라도 됩니다(짧으면 반복).
  영상은 H.264 8비트 4:2:0(yuv420p)으로 저장합니다. 게임은 Windows의 영상 디코더를 쓰므로 H.265는 HEVC 확장이 있는 PC에서만 나오고, AV1·VP9·10비트 H.264는 안 나올 수 있습니다. `tools\check_songs.ps1`이 알려 줍니다(v0.9.93).
- 폴더에 BGA/BGM이 없으면 그 부분은 원본 곡의 것이 나옵니다. 커스텀 차트에 원본 BGM이 깔리므로 BGM은 곡마다 넣어 두세요.

## 관련 문서

- [커스텀_에셋_로딩_시스템.md](커스텀_에셋_로딩_시스템.md)
- [게임_종료_시간_조정_가이드.md](../maintenance/게임_종료_시간_조정_가이드.md)
- [코루틴_및_비동기_처리_패턴.md](../maintenance/코루틴_및_비동기_처리_패턴.md)
- [HOOK_MAP.md](../maintenance/HOOK_MAP.md)
