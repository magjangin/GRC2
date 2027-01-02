# 변경 내역

`tools/release.ps1`이 이 파일 최상단 `## [버전]` 항목을 릴리즈 노트로 씁니다. 버전은 세 곳을 같이 올립니다:
`GRC2/Properties/AssemblyInfo.cs`의 `AssemblyVersion`·`AssemblyFileVersion`·`MelonInfo`, 그리고 이 파일.
0.6.0 이전 내역은 [GitHub 릴리즈](https://github.com/magjangin/GRC2/releases)를 보세요.

## [0.16.3] - 2027-01-02

안정성·유지보수성 강화 및 리팩토링 10회차(재실행)이며 플레이 동작은 그대로입니다.

### 리팩토링
- **미리듣기·세이브 차단 정리 (r1, r2):** `PreviewAudioManager`에 `IsAlive`·`IsSlotStillOwned`·`MuteUpdaterSources`·`RememberPreviewVolume` 헬퍼를 통합하고, `RecordBlockPatch`의 스냅샷 캡처·복원(`CaptureSnapshot`·`RestoreSnapshot`) 및 하이스코어 초기화(`ResetOldHighScore`) 중복을 분리했습니다.
- **아트워크 캐시 정리 (r3):** `CustomAssetManager`에 `EvictOverflowArtwork`·`AddCallbackIfNotNull`·`ReplaceCurrentSpriteIfSame` 헬퍼를 통합했습니다(기존 계약 테스트 문구 보존).
- **무인 점검·설정 정리 (r4, r5):** `SmokeTest`에서 `CalcTimeoutSeconds`·`CalcMiddleSample`·`ShouldPressTouchNote` 순수 헬퍼를 분리하고 씬 UI null 방어를 보강했으며, `CustomKeySettings`에 `EnsureConfigFileExists`·`DetectNewline`·`IsCommentLine`·`IsInlineCommentStart`·`NormalizeNumberChar` 헬퍼를 분리했습니다.
- **스캔·폰트·진단 정리 (r6, r7):** `AlbumManager.Scanning`에 `IsSameHwaRoot`·`ShouldIncludeAlbumDirectory`·`RecordFolderSignature`를 통합하고, `FontFallback`에 `MarkAssetDontUnload`·`AddMissingFallbackFonts`를 통합했으며, `ResultScreenDiagnostics`에 `IsScannableActiveText`·`AppendGlyphDetails`·`AppendMaterialDetails`를 분리했습니다.

### 수정 · 성능
- **예외 격리·파괴 가드 (r8):** `PlaySceneArtworkInjector.StopActiveCoroutine`의 코루틴 중지 예외를 격리하고, `TextMarquee.LateUpdate`에 `_text.gameObject == null` 가드와 `IsMaskClipping` 헬퍼를 추가했으며, `CustomMusicIdRegistry.TryDeleteIfEmptyLegacyDirectory`를 분리했습니다.
- **할당 최적화 (r9):** `BmsNoteDataParser.FindTrimmedBounds`를 도입해 `ParseTokens`의 불필요한 `Trim()` 할당과 `IgnoredChannelNotes.AddLine`의 임시 리스트 할당을 제거했습니다.

### 테스트
- 분리한 순수 헬퍼(`ParseHexData`, `IgnoredChannelNotes.AddLine`, `DetectNewline`, `NormalizeNumberText`, `StripInlineComment`, `ShouldIncludeAlbumDirectory`, `CalcTimeoutSeconds`, `CalcMiddleSample`, `ShouldPressTouchNote`) 및 파괴 가드 단위 테스트 15건을 기존 주제별 파일에 추가했습니다(총 1265개 통과, 게임 Mono 포함).

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시). 빌드 경고 0건, `tools\check_songs.ps1` 곡 5개 문제 0건.

## [0.16.2] - 2027-01-02

안정성·유지보수성 강화 및 리팩토링 10회차 중심이며 플레이 동작은 그대로입니다.

### 리팩토링
- **파서 헬퍼 분리 (r1):** `BmsLongNoteChannels.TryReadLnType`·`AddLongNotePair` 및 `BmsLnObj.Marker.CanConvertPreviousToHold`를 추출했습니다.
- **요약·프로브 분리 (r2):** `BmsSummaryPrinter.CountNotes`·`NoteSummaryCounts` 집계 분리 및 `ChartConversionProbe.ValidateNote`·`MixNoteIntoHash` 단계 분리를 적용했습니다.
- **주입기 헬퍼 통합 (r3, r6):** `BgaInjector.CalcPrepareTimeoutSeconds` 분리, `BgmBgaInjector.UpdateMediaPath` 중복 통합, `BgaBgmSyncManager`·`BgaInjector`의 `IsAlive`·`SafeName` 헬퍼를 정리했습니다(기존 계약 테스트 문구는 보존).
- **보고서·모니터 분리 (r4):** `CompatReport.Format`을 `AppendHeader`·`AppendListSection`·`AppendRuntimeIssuesSection`으로 나누고, `BgmGameEndMonitor`의 샘플 수집을 `CollectNoteSamples`로 분리했습니다.
- **노트 프로세서 정리 (r5):** `FairyNoteProcessor.IsValidFairyLink` 분리 및 `HoldNoteProcessor.LogCandidateEndDiff` 후보 로그 중복 통합을 적용했습니다.
- **오디오 검증·안전 로그 통합 (r7, r8):** `BgmLoader.IsValidAudioMetrics`를 분리해 `CustomBgmPlayer.TryExtractAudioClip`과 공유하고, `CustomBgmPlayer.StopPlayback`에 `gameObject == null` 가드를 추가했으며, `BmsParser.ParseBmsText` 끝의 빈 `catch`를 `ModLog.SafeInfo`로 통합했습니다.

### 수정 · 업데이트 내성 · 성능
- **계약 타입 표기 방어 (r7):** `GameCompatibility.ResolveContractType`·`ContractTypeLabel`에 null/빈 문자열 및 `List<...>` 닫는 꺾쇠 방어를 추가하고, `ModReferenceScanner.AddStateMachineMoveNextEdge`의 의도된 `catch` 주석을 명시했습니다.
- **할당 최적화 (r9):** `BmsParser.FindFirstNonWhitespace`를 도입해 `DetectNoteDataValueWidth`·`CollectBpmInfo`·`CollectMeasureLengths`의 비매칭 줄 `TrimStart` 할당을 제거했습니다.

### 테스트
- 분리한 순수 헬퍼(`TryReadLnType`, `CalcPrepareTimeoutSeconds`, `IsValidAudioMetrics`, `CompatReport.Format`, `CountNotes`, `IsValidFairyLink`, `DetectNoteDataValueWidth`) 단위 테스트 12건을 기존 주제별 파일에 추가했습니다(총 1250개 통과, 게임 Mono 포함).

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시). 빌드 경고 0건, `tools\check_songs.ps1` 곡 5개 문제 0건.

## [0.16.1] - 2027-01-02

### 수정
- BMS 머리줄의 이름과 값 사이가 전각 공백(　)이나 줄바꿈 없는 공백(웹에서 복사한 글)이면 그 줄을 못 읽던 것을 고쳤습니다. `#WAV`·`#BPM`·`#STOP`·`#LNOBJ`가 모두 해당합니다.

### 내부
- 게임 필드 점검 목록 51개를 코드 대신 표로 바꿨습니다(점검 내용은 이전과 같음을 대조로 확인).
- 곡 선택·시작 직전·결과 화면에 따로 있던 자켓 적용 코드를 하나로 합쳤습니다.
- 회차 번호로 된 시험 파일 130개를 다루는 주제 이름으로 바꿨습니다.

### 확인
- 게시한 파일로 게임을 켜서 확인했습니다. 시험 곡의 노트 81개를 모두 쳤고 시각 오차는 최대 0.016ms입니다. 손으로 직접 친 판정은 확인하지 않았습니다.

## [0.16.0] - 2027-01-02

### 추가
- 무인 점검(스모크 테스트)을 모드 안에 합쳤습니다. `savecustomkey/config.txt`에서 `SmokeTest=1`로 두고 게임을 켜면 소리 없이 커스텀 곡 하나를 스스로 플레이해 결과 화면까지 가 보고, 로그에 `[SmokeTest] PASS` 또는 `FAIL`을 남깁니다. 기본은 꺼짐이고, 꺼져 있으면 훅도 붙지 않습니다. 켜져 있는 동안 저장 파일에는 아무것도 쓰지 않습니다.
- 점검할 때 `Mods`에 잠깐 넣던 도우미 모드(`zz_playtest.dll`)는 없앴습니다.

### 변경
- 처음 켤 때 설정 파일 끝에 `SmokeTest=0`이 덧붙습니다. 쓰던 값과 다른 줄은 그대로입니다.

### 확인
- 이 버전으로 게임을 켜서 확인했습니다. 시험 곡은 노트 81개를 모두 쳤고 시각 오차는 최대 0.016ms입니다. 시험 곡 없이 켰을 때는 실제 곡(388노트)이 결과 화면까지 갔습니다. 시험 1236개 통과.
- 같은 날 나온 0.15.16의 변경을 모두 담고 있습니다.

## [0.15.16] - 2027-01-02

안정성 보강과 리팩토링 중심이며 플레이 동작은 그대로입니다.

### 수정
- `BgaBgmSyncManager.StartSync`에서 코루틴 시작(`MelonCoroutines.Start`)이 예외를 던지면 `_isSyncing`이 영구히 켜져 이후 BGA-BGM 동기화가 막히던 문제를 격리·초기화하도록 수정했습니다.

### 리팩토링
- `CustomAssetManager`의 스프라이트·텍스처 파괴 중복을 `DestroySpriteAndTexture`로, `CustomBgmPlayer.AddToCache`의 캐시 축출 중복을 `EvictCachedClip`으로 통합했습니다.
- `GameFlowHooks`·`MusicScrollViewHooks`에 중복된 캐릭터/아티스트 키 선택을 `AlbumManager.ResolveArtistKey`로 통합하고, `InjectSortedAlbums`를 분리했습니다.
- `PlaySceneArtworkInjector.EnsureCachedArtworkImage`의 중복 `GetActiveScene().GetHashCode()` 호출과 미사용 `ArtworkImageFinder.IsCachedImageValid`를 제거했습니다.
- `TextMarquee`의 8개 로그 상태 정적 필드를 `MarqueeLogState` 구조체로 묶고, `SongInfoParser`의 중복 `TextFileDecoder.Compose` 제거 및 `ApplyDifficultyListLine` 분리를 적용했습니다.
- `TextPatch.SetTextPrefix`의 중복 검사/이중 `IndexOf`를 제거하고, `BmsParser.CollectBpmInfo`가 기본 `#BPM` 일치 후 `BpmIndexRegex`를 건너뛰게 했습니다.
- `ModReferenceScanner.ScanMethod`를 `ValidateMethodSignature`·`ReadAndValidateMethodBody`·`GetGenericContext`로 분리했습니다.
- `AuditRound103Tests.GameMono_PassesTheWholeTestSuite`를 `async Task`로 전환해 솔루션 내 마지막 컴파일 경고(`xUnit1031`)를 해소했습니다.

### 확인
- 회귀 테스트 `AuditRound181Tests` 9건 추가, 전체 테스트 1236/1236 통과(게임 Mono 포함), 빌드 경고 0건.
- `tools\check_songs.ps1` 곡 5개 문제 0건, Python 도구 구문 검사 통과. 인게임 실행은 하지 않았습니다.

## [0.15.15] - 2027-01-02

리팩토링 중심이며 플레이 동작은 그대로입니다.

### 리팩토링
- 앨범 폴더 훑기(`AlbumManager.ScanAlbums`)를 `TryReuseFolder`·`RescanFolder`로, 제목·아티스트 읽기의 같은 코드 두 벌을 `TryReadHeader`로 나눴습니다.
- 개발용 `tools/CsSymbolTool`의 100줄 안팎 함수 다섯 개를 나눴습니다. 결과는 5,057줄 모두 이전과 같습니다.
- `tools/check_shared_sources.py`가 KALPA 모드까지 아홉 곳을 견줍니다.

### 확인
- 시험 1227개 통과. 모드가 부르는 게임 멤버 1,515개와 훅 대상 54개가 설치된 게임에 모두 있는 것을 확인했습니다.

## [0.15.14] - 2027-01-01

곡 정보 파일을 더 너그럽게 읽습니다. 플레이 동작은 그대로입니다.

### 개선
- 같은 곡 폴더를 다른 커스텀 차트 모드와 함께 쓸 수 있게, `info.txt`의 이름표를 일곱 모드가 같은 목록으로 읽습니다. 중국어·일본어로 적은 제목·아티스트·편곡 줄과 전각 등호(`＝`)를 새로 받습니다.

### 리팩토링
- 세 파일에 흩어져 있던 네트워크 요청 정리 코드를 `WebRequests`로 합쳤습니다.
- 인코딩 표시(BOM) 판별을 표로, `#LNOBJ` 읽기(`BmsLnObj.TryReadToken`)·판정바 집계 여부(`JudgmentBarPatch.ShouldReport`)·패치 클래스 판별(`HarmonyPatchClasses`)을 작은 함수로 나눴습니다.
- 형제 모드와 함께 쓰는 파일이 서로 어긋났는지 보는 `tools/check_shared_sources.py`를 더했습니다.

### 확인
- 글자·곡 정보·채보 무작위 입력 98,000건을 이전 버전과 견줘 결과가 같습니다. 시험 1227개 통과. 게임 Mono 전체 시험은 여섯으로 나눠 동시에 돌려 더 빨리 끝납니다.

## [0.15.13] - 2027-01-01

리팩토링 중심이며 플레이 동작은 그대로입니다.

### 리팩토링
- 여섯 파일에 따로 복사돼 있던 로그 보호 도우미 14개를 `ModLog.SafeInfo`·`SafeWarning`·`SafeError` 셋으로 합쳤습니다.
- 긴 함수를 단계별로 나눴습니다: `BmsParser.Timeline`의 노트 읽기(`ClassifyChannel`), `BmsStops`(`TryReadStopLine`·`KeepLastPerPosition`), 홀드·페어리 노트 짝짓기(`FindNearestStart`·`AttachFairyEnd`), `MusicScrollViewHooks.RemoveInjectedItems`, IL 점검(`IlReader.OperandSize`, `ModReferenceScanner.ResolveCached`·`AddModCallee`).

### 확인
- 무작위 채보 5,000개를 이전 버전과 새 버전에 똑같이 넣어 노트 시각·길이·레인·변환 결과가 모두 같은 것을 확인했습니다. 시험 1223개 통과.

## [0.15.12] - 2026-12-31

### 리팩토링
- `BmsControlFlow.cs`의 100줄 넘는 분기 처리 함수를 `BranchState` 클래스로 나눴습니다. `#RANDOM`·`#IF`·`#SWITCH`를 읽는 결과는 그대로입니다(이전 버전과 제어 구문 6,000개, 실제·무작위 채보 1,500여 개를 견줘 차이 0). 여덟 모드가 namespace만 다른 같은 파일을 씁니다.

## [0.15.11] - 2026-12-31

### 리팩토링
- **긴 메서드 단계별 분리 (1~2회차):** `SceneDetector.OnInitializeMelon`, `SceneDetector.RouteSceneLoaded`, `BmsParser.ParseBmsText`, `SteamApiHijacker.InitializePostfix`, `BgmLoader.InjectLoadedClip`, `FallbackFontCandidates.Resolve`를 의미 단위 `private static` 헬퍼로 분리했습니다(`AuditRound58Tests` 종료 분기 4개 계약 유지).
- **공통 가드·매직 상수 정리 (3회차):** `CustomAssetManager.IsSpriteAlive` 헬퍼와 `ArtworkPixelsPerUnit`·`PlaySceneApplyDelaySeconds`·`PlayStartVerifyDelaySeconds`·`ActivateTimeoutSeconds`·`CaptureDelaySeconds` 상수를 명명했습니다(`AuditRound140Tests` 소스 계약 유지).

### 수정 · 감사 보강
- **코루틴 예외 격리·Unity 생존 가드 (4회차):** `ResultScreenDiagnostics.Run`·`PlaySceneArtworkInjector.StartArtworkInjection`의 `MelonCoroutines.Start` 예외 시 상태 플래그/참조를 복구하고, `ResultScreenDiagnostics.LogAllTexts`의 `gameObject == null` 가드를 보강했습니다.
- **업데이트 내성 보강 (5회차):** `MethodFingerprint.Mix`에 `method.Module == null`·`operand + 4 <= il.Length`·`member != null` 가드를, `GameMethodResolver.FormatParameters`에 `parameters`/`ParameterType` null 방어를 보강했습니다.
- **성능·할당 최적화 (6회차):** `BmsLnObj.DetectValues`·`BmsLongNoteChannels.DetectLnType`에서 비매칭 줄의 `TrimStart` 할당을 제거했습니다.
- **크로스플랫폼 경로·URI 보강 (7회차):** `PathHelper.ToFileUri`의 루트(`/`, `C:/`, `C:\`) 슬래시 보존을 고치고, `PathHelper.TrimTrailingSeparators`와 `PathHelper.IsMacSidecarFile`이 Linux CI에서도 Windows·POSIX 구분자 모두 동일하게 동작하도록 보강했습니다.

### 테스트
- `GRC2.Tests/AuditRound176Tests.cs` 17개 추가(총 1223개 통과, 게임 Mono 실행 포함). 다국어 README 테스트 파일 수(158개)를 동기화했습니다.

## [0.15.10] - 2026-12-31

### 리팩토링
- **긴 메서드·중복 헬퍼 정리 (1~2회차):** 파서·롱노트·홀드/페어리 프로세서(`BmsParser.cs`, `BmsLongNoteChannels.cs`, `BmsLnObj.cs`, `HoldNoteProcessor.cs`, `FairyNoteProcessor.cs`)와 세이브차단·폰트진단·자막마스크(`RecordBlockPatch.cs`, `FontFallback.cs`, `TextMarquee.cs`)의 긴 메서드를 단계별 헬퍼로 분리하고, 중복 기준 BPM 조회를 `NoteProcessorHelper.FindBaseBpm`으로 통합했습니다.
- **경로 정규화·매직 상수 정리 (3회차):** 4개 파일 10곳에 중복된 끝 구분자 제거를 루트 경로(`C:\`, `/`)를 보존하는 `PathHelper.TrimTrailingSeparators`로 통합하고, `CustomMusicIdRegistry.cs`와 `ResultSceneUpdaterPatch.cs`의 매직 숫자를 상수화했습니다.

### 수정 · 감사 보강
- **Unity 파괴·비정상 길이 가드 (4회차):** `BgmLoader.cs`, `BgaBgmSyncManager.cs`, `ArtworkUpdater.cs`, `CustomBgmPlayer.cs`의 `gameObject == null` 생존 가드와 오디오 클립 비유한(`NaN`/`Infinity`) 길이 방어를 보강했습니다.
- **업데이트 내성 보강 (5회차):** `GameCompatibility.FindBrokenFieldContracts`의 빈 필드명·검사 예외 격리, `GameMethodResolver.Resolve`의 오버로드 인자 조회 예외 격리(`SafeFormatParameters`), `ModReferenceScanner.cs`의 IL 토큰 경계·모듈 null 가드를 보강했습니다.
- **성능·할당 최적화 (6회차):** `BmsParser.Timeline.cs`에서 비연주 채널(01, 04~07 등)의 불필요한 `Substring`/`Trim` 할당을 생략하고, `BmsNoteDataParser.cs`의 빈 노트 줄 할당을 줄였으며, `FontFallback.cs` 정렬 비교자를 정적 필드로 승격했습니다.
- **플랫폼·인코딩·AppleDouble 가드 (7회차):** `AlbumManager.Scanning.cs`의 스캔·지문 계산·중첩 폴더 탐색에서 macOS `._*` 부속 폴더를 제외하고, `CustomMusicIdRegistry.CleanupLegacyPreferencesSection`이 `TextFileDecoder.ReadAllBytesShared`로 공유 읽기하고 비-UTF-8 `MelonPreferences.cfg`를 건드리지 않도록 보강했습니다.

### 테스트
- `GRC2.Tests/AuditRound175Tests.cs` 21개 추가(총 1206개 통과, 게임 Mono 실행 포함). `README.md`(및 영/일/중 README)의 테스트 파일 수(157개)를 동기화했습니다.

## [0.15.9] - 2026-12-31

### 리팩토링
- **긴 메서드 단계별 분리 (1~2회차):** 파서·차트·설정·ID배정기(`BmsParser.cs`, `ChartConversionProbe.cs`, `BmsNoteConverter.cs`, `CustomKeySettings.cs`, `CustomMusicIdAllocator.cs`)와 에셋·미디어·HUD·필터(`CustomAssetManager.cs`, `BgaBgmSyncManager.cs`, `BgmBgaInjector.cs`, `GameHud.cs`, `CustomSeriesFilterPatch.cs`)의 긴 메서드를 의미 단위 `private static` 헬퍼로 분리했습니다. 동작은 그대로입니다.
- **중복 유틸 통합 (3회차):** 4곳에 흩어져 있던 파일 수정 시각 조회 헬퍼를 `PathHelper.GetLastWriteTimeUtcOrMin`으로 통합하고, macOS 부속 파일 판별을 `PathHelper.IsMacSidecarFile`로 모았습니다.

### 수정 · 감사 보강
- **예외 신호 호환성 리포트 전달 (4회차):** 무음·상세 로그 `catch` 4곳(`AlbumManager.FolderReader.cs`, `BgaBgmSyncManager.cs`, `CustomSeriesFilterPatch.cs`, `CustomAssetManager.cs`)에서 `ModLog.RecordUpdateSignal`을 호출해 사라진 게임 멤버 등 업데이트 신호가 `compat_report.txt`에 남도록 보강했습니다.
- **Unity 오브젝트 파괴 가드 (5회차):** `BgaBgmSyncManager.cs`, `BgaInjector.cs`, `SongTitleMarqueePatch.cs`의 `gameObject == null` 생존 가드를 보강했습니다.
- **성능·할당 점검 (6회차):** `BmsParser.Timeline.cs`에서 비유한 노트가 없는 일반 차트의 2차 순회를 건너뛰고, `FallbackFontCandidates.cs` 정렬 람다를 정적 비교자로 승격했습니다.
- **파일 I/O 방어 (7회차):** 사용자 폰트 스캔(`FallbackFontCandidates.cs`)에서 macOS `._*` 부속 파일을 제외하고, `BmsParser.ExtractHeaderMetadataFromFile`에 `FileShare.Delete` 공유 모드를 추가했으며, `SteamBuildInfo.ReadInstalledBuildId`가 공유 잠금으로 `.acf`를 읽도록 보강했습니다.

### 테스트
- `GRC2.Tests/AuditRound174Tests.cs` 14개 추가(총 1185개 통과, 게임 Mono 실행 포함). `AuditRound57Tests`의 헬퍼 이름 기대값도 `PathHelper.GetLastWriteTimeUtcOrMin`에 맞췄습니다.

## [0.15.8] - 2026-12-30

판정바를 켜고 플레이할 때, 첫 노트를 친 직후 게임이 잠깐 멈추던 문제를 고쳤습니다.

### 수정
- **첫 판정 순간의 멈춤 (`GRC2/Core/GameHud.cs`):** 판정바 옆 글자(`+3.2 ms · PERFECT`)를 첫 판정 때 처음 그리면서 글꼴을 읽느라 게임 전체가 70ms쯤 멈췄습니다. 이제 플레이 화면에 들어오자마자, 곡이 시작되기 전에 미리 읽어 둡니다. 커스텀 곡과 게임의 공식 곡 모두 해당합니다. 글자 모양, 판정, 싱크는 그대로입니다.
- 오랜만에 게임을 켠 첫 판에서 두세 번째 노트가 그냥 지나가던 일도 이 멈춤 때문으로 보입니다.

### 검증
- 단위 시험 1171개 통과. 라벨에 나올 수 있는 글자가 미리 읽는 목록에 모두 있는지 보는 시험을 넣었습니다.
- **게임에서 확인(2026-12-30, MelonLoader 0.7.5):** 곡 앞 1.2~4초에서 고치기 전에는 커스텀 곡 78ms, 공식 곡 77ms 멈췄고, 고친 뒤에는 두 곡 모두 20ms 넘게 멈춘 곳이 없습니다. 시험 곡을 끝까지 치는 자동 점검도 PASS(노트 81개, 시각 오차 최대 0.016ms, 놓침 0, 멈춤 0회).
- v0.15.7 변경 내역에는 이 멈춤이 이전 버전과 공식 곡에도 있다고만 적었습니다. 공식 곡에도 있던 까닭은 모드의 판정바가 공식 곡에도 뜨기 때문이었습니다.

## [0.15.7] - 2026-12-30

MelonLoader 0.7.5에서 뜨던 안내가 사라지고, 플레이 동작은 그대로입니다.

### 변경
- **MelonLoader 0.7.5를 확인된 버전으로 등록 (`GRC2/Core/GameCompatibility.cs`):** 0.7.5(2026-12-21 정식판)로 켜면 시작 점검이 "확인하지 않은 버전"이라고 알렸습니다. 이제 0.7.5와 0.7.3 모두 안내 없이 켜집니다.

### 리팩토링
- 마디 읽기(`BmsParser.Timeline.cs`)에서 겹친 분기와 쓰지 않는 값을 걷어내고, 막힌 훅 찾기(`ModReferenceScanner.PatchBlocking.cs`)를 두 단계로 나눴습니다. 무작위로 만들거나 일부러 망가뜨린 채보 3,000개에서 고치기 전과 결과가 모두 같습니다.

### 검증
- **게임에서 확인(2026-12-30, MelonLoader 0.7.5):** 시험 곡을 직접 치는 자동 점검 PASS(노트 81개, 시각 오차 최대 0.016ms, 놓침 0). 다섯 번 돌려 처음 두 번은 노트 2개를 놓쳤고 이어서 세 번은 놓침이 없었습니다. 곡 시작 2초쯤 첫 노트 직전에 게임이 잠깐(70ms쯤) 멈추는 일이 v0.15.6과 게임의 공식 곡에서도 똑같이 있어, 이번 변경 때문이 아닙니다.

## [0.15.6] - 2026-12-29

지금 곡의 노트와 플레이 동작은 그대로입니다. 분기 표기를 조금 더 너그럽게 읽고, 코드 구조를 정리했습니다.

### 변경
- **분기 처리 파일을 여덟 모드 공용으로 맞춤 (`GRC2/Parsers/BmsControlFlow.cs`):** `#END IF` 표기를 받고, 안쪽 `#RANDOM`이 `#ENDRANDOM` 없이 끝나도 바깥 분기 값이 유지됩니다. 다른 모드 일곱 곳도 이제 같은 파일을 씁니다.
- 쓰지 않는 함수 `RecordPatchedMethodCount`를 지웠습니다(`GRC2/Core/GameCompatibility.Contracts.cs`).
- 쓰지 않는 인자와 겹친 코드 세 곳을 정리했습니다(`FairyNoteProcessor`, `ModReferenceScanner`, `tools/CsSymbolTool`). 게임 안 동작은 같습니다.

### 리팩토링
- 한 덩어리로 길던 시작 점검(`GameCompatibility.Report.cs`)을 항목별 함수로, 곡 폴더 스캔(`AlbumManager.Scanning.cs`)을 단계별 함수로 나눴습니다. 로그 문구와 보고서 내용은 같습니다.
- 템플릿 곡을 기억하는 코드 두 벌을 `RememberTemplateSong` 하나로 합쳤습니다(`MusicScrollViewHooks.cs`).

### 검증
- **게임에서 확인(2026-12-29):** 시험 곡을 직접 치는 자동 점검 PASS(노트 81개, 시각 오차 최대 0.016ms, 놓침 0). 네 번 돌려 처음 한 번은 노트 7개를 놓쳤고 이어서 세 번은 놓침이 없었습니다. 시험 곡과 실제 곡 5개의 채보 값은 v0.15.5와 1바이트까지 같습니다.

## [0.15.5] - 2026-12-27

### 수정
- **맥에서 옮긴 곡 폴더에서 엉뚱한 파일을 고르던 문제 (`GRC2/Core/AlbumManager.FolderReader.cs`):** macOS가 USB·네트워크 폴더에 남기는 부속 파일(`._chart.bms`)은 확장자가 진짜와 같고 이름순 맨 앞이라, 진짜 대신 골라져 채보·음원·그림을 읽지 못했습니다. 이제 `._`로 시작하는 파일은 무시합니다. `tools/check_songs.ps1`도 같은 규칙입니다.
- **테스트:** `MacSidecarFileTests` 2개를 추가했습니다(총 1163개).

## [0.15.4] - 2026-12-27

### 수정
- **다른 프로그램이 열어 둔 곡 파일을 못 읽던 문제 (`GRC2/Helpers/TextFileDecoder.cs`):** 편집기나 변환기가 채보·곡 정보·아트워크를 쓰기로 열어 둔 채 곡을 고르면 "다른 프로세스에서 사용 중"으로 실패해 노트를 모두 버리거나 그림이 나오지 않았습니다. 이제 열려 있어도 읽습니다. `config.txt`는 전처럼 저장이 끝난 뒤에 읽습니다(반쯤 저장된 파일을 읽으면 아직 안 쓰인 설정이 기본값으로 바뀝니다).
- **테스트:** 1개를 추가했습니다(총 1161개).

## [0.15.3] - 2026-12-27

### 설정 파일의 켜기/끄기 낱말과 구분자를 다른 커스텀 모드와 맞춤
- **설정 파일의 켜기/끄기 낱말과 구분자를 다른 커스텀 모드와 맞춤 (`GRC2/Core/CustomKeySettings.Parsing.cs`):** 모드마다 받는 낱말이 달라, 한 모드에서 되던 `사용`·`켬`·`启用` 같은 값이 다른 모드에서는 기본값으로 돌아갔습니다. 이제 일곱 모드가 같은 낱말 목록을 쓰고, `AutoPlay: 1`과 전각 `＝`·`：`도 읽습니다. 전에는 `=`이 없는 줄을 조용히 무시했습니다.
- **테스트:** `CustomKeySettingsTests` 20개를 추가했습니다(총 1160개).

### 검증
- 무작위 변속·정지·마디 길이 채보 4,000개를 따로 만든 계산식과 대조해 가장 큰 오차 0.008ms, 깨뜨린 채보 71,000회에서 예외 0.

## [0.15.2] - 2026-12-26

### 166차 감사 (풀코스 10회차): `#BPMMAX`/`#BPMMIN` 오인 방지·UTF-32 BOM 지원·끝 구분자 캐시 적중
- **파서 3자리 BPM 표시 헤더 방어 (`GRC2/Parsers/BmsParser.cs`):** 3자리 BPM 인덱스 모드(`#BPM001` 등)에서 `#BPMMAX`/`#BPMMIN`이 `BpmIndexRegex`에 걸려 `bpmIndexTable`에 잘못 들어가던 문제를 `IsDisplayBpmKey`로 차단했습니다(`DetectIndexWidth`와 규칙 통일).
- **UTF-32 BOM 디코딩·헤더 절단 안전성 (`GRC2/Helpers/TextFileDecoder.cs`, `GRC2/Parsers/SongInfoParser.cs`, `GRC2/Parsers/BmsParser.cs`):** `TextFileDecoder`가 UTF-32 LE/BE BOM을 `UTF-32`로 인식하도록 보강하고(UTF-32 BE가 깨진 UTF-8로 떨어지던 문제 해결, C# 5 호환 유지), `SongInfoParser.ReadFileText`의 정상 인코딩 목록을 맞췄습니다. 또한 `BmsParser.ExtractHeaderMetadataFromFile`이 32KB를 넘는 UTF-32 LE/BE 파일에서 2바이트가 아닌 4바이트 경계와 4바이트 개행 기준으로 절단하도록 수정했습니다.
- **경로 정규화 (`GRC2/Core/AlbumManager.FolderReader.cs`):** `FindOrScanAlbum`에서 끝 디렉터리 구분자를 제거해 비교하도록 고쳐 `SelectAlbum` 호출 시 불필요한 재스캔을 막았습니다.
- **테스트:** `AuditRound166Tests` 7개를 추가했습니다(총 1140개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1140개 통과(게임 Mono 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.15.1] - 2026-12-26

### 165차 감사 (풀코스 10회차): 미리듣기 요청 `Dispose` 예외 격리·`CalculateTime` 비정상 `Freq` 방어
- **리소스 정리 예외 격리 (`GRC2/Harmony/CustomBgmPlayer.cs`):** `DownloadAndPlayBgmCoroutine`의 요청 생성 `catch` 블록에서 `request?.Dispose()`를 `try-catch`로 감싸 `CustomAssetManager`·`BgmLoader`와 통일했습니다. `Dispose`가 예외를 던져도 원래 예외 경고 로그를 잃지 않습니다.
- **기준 시간 계산 일관성 (`GRC2/Parsers/BmsParser.Timeline.cs`, `GRC2/Parsers/BpmTimeline.cs`):** `BpmTimeline.IsValidFreq`를 `internal static`으로 공유해 테스트 기준 구현 `BmsParser.CalculateTime`에도 비정상 `baseFreq` 폴백(`0.5f`)과 비정상 `change.Freq` 무시 가드를 적용했습니다(132차 감사에서 `BpmTimeline`만 적용됐던 불일치 해소).
- **테스트:** `AuditRound165Tests` 3개를 추가했습니다(총 1133개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1133개 통과(게임 Mono 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.15.0] - 2026-12-26

### 164차 감사 (풀코스 10회차): 판정바 평균 마커 선명도·곡이 바뀔 때 명시적 초기화
- **공통 파일 맞춤, 화면 변화 없음 (`GRC2/Core/HudMotion.cs`):** 이 모드에는 키뷰어가 없어 쓰이지 않습니다. 다섯 모드가 같은 파일을 쓰기 때문에 키 탭 하이라이트 계산도 함께 들어왔습니다. 누른 첫 순간을 홀드 유지 단계(`KeySteps = 8`)보다 선명한 `TapSteps = 10`(흰빛 강조)으로 띄운 뒤 `TapSeconds = 0.05s` 동안 `KeySteps`로 가라앉힙니다. (`StepWhileHeld` 추가, `KeyMix` 확장, `KeyGlow.Step` 갱신)
- **판정바 평균 마커 선명도 (`GRC2/Core/HudMotion.cs`, `GRC2/Core/GameHud.cs`):** 최근 판정 오차의 흔들림(MAD) 기반 `OffsetTrend.Tightness`(0..1)를 평균 마커 밝기에 은은하게 반영합니다(`0.72 + 0.28 * Tightness`). 틱 위치는 움직이지 않습니다.
- **명시적 초기화 (`Reset()`):** `OffsetTrend`·`SteadyGlow`·`KeyGlow`에 `Reset()` 메서드를 추가하고 `GameHud.ClearHits()`에서 명시적으로 호출합니다.
- **5개 레포 공통 `HudMotion.cs` 해시 일치:** `STARTRAIL`·`sxtg2`와 `namespace` 외 바이트 단위 동일 구현.
- **테스트:** `AuditRound160Tests`에 신규 3개를 추가하고 기존 `KeyGlow_PressIsInstant_ReleaseDropsAtOnceThenFades`·`KeyMix_EndsAreExact`를 갱신했습니다(총 1130개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1130개 통과(게임 Mono 실행 포함).

## [0.14.0] - 2026-12-25

### 163차 감사: 이전 곡의 판정 평균이 남던 문제·정확한 판정이 이어질 때의 빛
- **수정 — 최근 판정 평균이 다음 곡까지 남던 문제:** v0.13.0의 평균 표시가 곡을 다시 시작하거나 바꿔도 비워지지 않아, 새 곡의 첫 판정부터 이전 곡의 치우침이 표시됐습니다. 이제 틱·글자와 함께 비웁니다.
- **정확한 판정이 이어질 때의 빛:** 가장 높은 판정이 이어질수록 판정바의 0ms 기준선 뒤가 은은하게 밝아집니다. 24개쯤 이어지면 가장 밝고, 빗나간 판정이 나면 바로 줄며, 1.5초 동안 판정이 없으면 서서히 사라집니다. 번쩍이지 않고, 기준선·판정 틱의 위치와 판정 자체는 그대로입니다. 판정바를 끄면 함께 꺼집니다.
- **테스트:** `AuditRound163Tests` 2개를 더했습니다(총 1127개).

### 검증
- 테스트 1127개 통과. 게임 안 자동 점검 `PASS`: 노트 81개, 시각 오차 최대 0.016ms, 놓친 노트 0개. 판정바의 빛은 화면으로 확인했습니다.
- 다른 빌드 3개를 함께 돌리는 동안의 점검에서는 자동 연주가 노트 2개를 놓쳤고, 혼자 돌리면 0개였습니다. 점검은 PC가 한가할 때 돌립니다.

## [0.13.0] - 2026-12-25

### 162차 감사 (풀코스 10회차): 최근 판정 평균 표시·게임 안 자동 점검 도구
- **최근 판정 평균 표시:** 판정바 바깥쪽 가장자리의 작은 흰 표시가 최근 판정이 빠른 쪽인지 늦은 쪽인지를 부드럽게 따라갑니다. 판정이 4개 쌓이면 나타나고, 1.5초 동안 판정이 없으면 서서히 사라집니다. 어두운 테두리가 있어 밝은 배경에서도 보입니다. 판정 틱의 위치와 판정 자체는 그대로이고, 판정바를 끄면 함께 꺼집니다.
- **게임 안 자동 점검 (`tools/playtest`):** 타이틀부터 시작 확인 창, 플레이, 결과 화면까지 스스로 넘어가며 시험 곡을 직접 칩니다(자동 재생이 아님). 게임이 쓴 노트 시각을 따로 계산한 값과 비교합니다. 소리와 저장은 막습니다.
- **테스트:** `AuditRound162Tests` 2개를 더했습니다(총 1125개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1125개 통과(게임 Mono 실행 포함).
- 시각을 아는 무작위 차트 430곡에서 2ms를 넘는 차이 없음, 실제 채보 44곡은 v0.12.0과 결과가 같음, 망가뜨린 차트 300곡에서 예외·멈춤 없음.
- **게임에서 확인:** `tools/playtest` 통과. 변박·변속·정지가 섞인 시험 곡의 노트 81개가 모두 계산한 시각에 나와 판정됐습니다(최대 오차 0.016ms). 화면 갈무리로 평균 표시가 늦은 쪽에서 빠른 쪽으로 옮겨 가는 것을 확인했습니다. v0.12.0의 판정바 반응도 함께 확인됐습니다. 손으로 친 키 입력은 확인하지 않았습니다.

## [0.12.1] - 2026-12-24

### 161차 감사 (풀코스 10회차): `DetectIndexWidth` 무효 BPM/STOP 방어·문화권 독립 파싱·중복 스캔 제거·타임아웃 Abort
- **파서 정의 폭 판별 보강 (`BmsParser.DetectIndexWidth`):** `#BPM` 정의는 `TryParseBpm`, `#STOP` 정의는 유한한 0 이상 실수로 검증합니다. `#BPM01 -120`·`#STOP01 NaN` 같은 무효한 2자리 줄이 유효한 3자리 정의(`#BPM001`·`#STOP001`)를 무시시키거나 무효 3자리 줄을 정상 정의로 세던 틈을 막았습니다.
- **문화권 독립 파싱 통일:** `SongInfoParser` 난이도 숫자 `int.TryParse`에 `NumberStyles.None, CultureInfo.InvariantCulture`를 명시하고, `CustomSeriesFilterPatch.ComputeCustomValue`와 `MusicScrollViewHooks.TryResolveCharacter`의 `Convert.ToInt32`에도 `CultureInfo.InvariantCulture`를 명시했습니다.
- **파서 중복 스캔 제거:** `ParseBmsText`에서 `DetectIndexWidth("#BPM")`·`DetectIndexWidth("#STOP")`를 1회씩만 계산해 `CollectBpmInfo`·`ParseNotes`·`BmsStops.Build`로 전달합니다(기존 5회 전체 스캔 → 2회, 기존 호출 호환 유지).
- **리소스 수명 보강 (`BgmLoader`):** BGM 로딩 타임아웃 분기(`!request.isDone`)에서 `request.Abort()`를 명시적으로 호출해 `AbortActiveRequest`와 정리 순서를 맞췄습니다.
- **테스트:** `AuditRound161Tests` 15개 추가(총 1123개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1123개 통과(게임 Mono 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.12.0] - 2026-12-24

### 160차 감사 (풀코스 10회차): 3자리 변속·정지 정의, 판정바 반응
- **판정바 반응:** 판정이 난 순간 새 틱과 글자가 밝게 보였다가 0.12초 만에 제 색으로 돌아옵니다. 틱이 겹칠 때 방금 친 것을 알아보기 쉽습니다. 틱의 위치(오차)는 그대로입니다.
- **3자리 `#BPM001`·`#STOP001` 정의:** 변속·정지를 3자리로만 정의한 차트에서 변속과 정지가 통째로 빠지던 문제를 고쳤습니다(같은 차트를 다른 모드는 맞게 읽음). 정의 줄이 모두 3자리일 때만 채널 `08`·`09`를 3자리로 읽습니다. 2자리 정의가 있는 차트의 결과는 그대로입니다.
- **테스트:** 새로 받은 저장소에서 `Decompiled-outline`이 없어 실패하던 문서 검사를 고쳤습니다. `AuditRound160Tests` 22개를 더했습니다(총 1108개).

### 검증
- Release 빌드(경고 0), 전체 테스트 1108개 통과(게임 Mono 실행 포함).
- 시각을 아는 무작위 차트 400곡(변속·변박·정지)에서 기준 계산과 최대 0.045ms 차이, 실제 차트 29곡은 v0.11.5와 결과가 같음. 깨진 차트 900곡에서 예외·멈춤 없음.
- **인게임 실행은 하지 않았습니다.**

## [0.11.5] - 2026-12-23

### 159차 감사 (풀코스 1~5회차): `UnityWebRequest`용 `file://` URI의 `%XX` 오독 버그 수정
- **경로 내 `%XX` 보존 (`PathHelper.ToFileUri`):** `new Uri(path).AbsoluteUri`는 폴더·파일 이름 안의 `%41` 같은 조각을 이스케이프로 풀어 버려 없는 파일을 요청하는 문제가 있었습니다(STARGAZER Dead End 23 교차 확인). 세그먼트별 `Uri.EscapeDataString` 인코딩(드라이브 문자·UNC 호스트 보존)으로 직접 URI를 만들도록 `CustomAssetManager`·`CustomBgmPlayer`·`BgmLoader` 3곳을 교체했습니다. (`BgaInjector`는 Unity 2021.3/WindowsMediaFoundation 특성상 기존 원본 절대 경로 방식을 유지합니다.)
- **테스트:** `AuditRound159Tests` 7개 추가(총 1086개 통과, 게임 Mono 실행 포함).

### 검증
- Release 빌드(경고 0), 전체 테스트 1086개 통과(게임 Mono 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.11.4] - 2026-12-21

### 158차 감사 (풀코스 1~5회차): 폰트 누수 방지·BGA 생존 가드·아트워크 진단 로그·오버로드 해석 방어·커스텀 필터 할당 제거
- **폰트 생성 실패 시 자산 누수 방지:** `FontFallback.CreateDynamicFontAsset`에서 `TMP_FontAsset.CreateFontAsset` 성공 후 `material`/`atlasTextures` 설정 중 예외가 나면 `font`만 파괴되고 `asset`이 남던 누수를 막았습니다.
- **파괴된 VideoPlayer 조기 스킵:** `BgaInjector.PrepareVideoPlayers`·`StartPreparedVideoPlayers`가 `vp == null || vp.gameObject == null`을 루프 초반에 건너뛰어 파괴된 오브젝트의 `gameObject.name` 접근 및 `Prepare`/`Play` 시도를 방지합니다.
- **아트워크 로드 실패 파일명 로깅:** `CustomAssetManager.LoadArtworkCoroutine`의 로드 실패 경고에 파일명(`Path.GetFileName(imagePath)`)을 포함해 `CustomBgmPlayer`와 형식을 맞췄습니다.
- **업데이트 내성 보강:** `GameMethodResolver.Apply`에 `target != null` 가드를 추가했습니다.
- **할당 최적화:** `CustomSeriesFilterPatch.DoFilterMusicListPatch.Postfix`의 `cells.RemoveAll` 람다를 제자리 압축 루프로 바꿔 델리게이트 할당을 제거했습니다(`MusicScrollViewHooks.InjectCustomMusic`과 동일).
- **문서·테스트 정합성 복구 (`b736aca` 후속):** `GRC 리드미{,-en,-ja,-zh-CN}/maintenance/archive/알려진_문제_감사로그.md`의 상대 링크 깊이 오류를 수정하고, `TestSourceHelper.ReadKnownIssues()` 공용 헬퍼로 분리된 감사 로그를 읽도록 테스트 23곳 및 `README.md` 소스 파일 수(`145` → `146`)를 갱신했습니다.
- **테스트:** `AuditRound158Tests` 6개(총 1079개 통과, 게임 Mono 실행 포함).

### 검증
- Release 빌드(경고 0), 전체 테스트 1079개 통과(게임 Mono 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.11.3] - 2026-12-19

### 리듬게임 풀코스: BGA 경로 감사
- **특수문자 경로 BGA에 원본 절대 경로 (`BgaInjector.BuildBgaFileUrl`):** 곡 폴더·파일 이름에 `#`·`%`·`?`가 있으면 `new Uri(...).AbsoluteUri`로 만든 퍼센트 인코딩 URI를 `VideoPlayer.url`에 넘겼습니다. 같은 방식이 식스타게이트 레거시(Unity 2020.3.9f1)에서는 WindowsMediaFoundation이 `%20`·UTF-8 인코딩을 풀지 않고 문자 그대로 열어 `received empty file`과 검은 화면을 냈고, Unity의 인코딩 처리 개선은 2022.3.x·6000.2 기록뿐이라 이 게임(2021.3.31f1)에서 풀린다는 근거가 없습니다. 이제 그런 경로는 `file://` 없이 `Path.GetFullPath` 원본 경로를 넘깁니다(2020.3·2022.3·Unity 6에서 재생이 확인된 형태). 특수문자가 없는 경로는 인게임에서 확인된 기존 `file://` 형식 그대로입니다.
- 테스트 `AuditRound18Tests`·`AuditRound142Tests`·`AuditRound154Tests`의 특수문자 경로 기대값을 원본 경로로 바꿨습니다.

### 검증
- Release 빌드, 전체 테스트 통과(게임 Mono 실행 포함). **`#`·`%`가 든 곡 폴더의 BGA 인게임 재생은 확인하지 않았습니다.**

## [0.11.2] - 2026-12-18

### 157차 감사: Harmony 패치 아트워크 텍스처 생존 가드·크레딧 게터 방어
- **결과 화면 아트워크 생존 가드:** `ResultSceneUpdaterPatch.WaitAndApplyArtwork`가 최대 10초 대기 후 `image.sprite = customSprite;`를 적용하기 직전에 `customSprite.texture == null` 확인이 빠져 있었습니다. 대기 중 캐시에서 텍스처가 해제돼도 깨진 스프라이트를 대입하지 않도록 가드를 보강했습니다.
- **곡 시작 전 팝업 아트워크 생존 가드:** `GameFlowHooks.PreMusicStartWindowOpenedPostfix`의 캐시 적중 경로와 비동기 콜백 경로에 `sprite.texture != null` / `loadedSprite.texture == null` 가드를 추가해 `ArtWorkPatch`·`ArtworkUpdater`와 일관성을 맞췄습니다.
- **크레딧 게터 조회 방어:** `CreditTextPatch.CreditGetterPatch.Prefix`에서 `__originalMethod` null 체크와 `CreditByGetter.TryGetValue`를 사용해 예상치 못한 메서드 전달 시 예외 대신 원본 반환으로 안전하게 폴백합니다.
- **테스트:** `AuditRound157Tests` 3개.

## [0.11.1] - 2026-12-17

풀코스 5회 반복(152~156차 감사). 5회차에서 이 절의 제목을 새 버전으로 바꿔 릴리스합니다.

### 풀코스 1회차 (152차 감사): 미리듣기 오디오 형식 명시·아트워크 콜백 예외 격리
- **미리듣기 형식 일치:** `CustomBgmPlayer`가 `AudioType.UNKNOWN`(FMOD가 형식을 추측) 대신 플레이 경로(`BgmLoader.GetAudioType`)와 같은 확장자 → 형식 표를 씁니다. 확장자와 내용이 다른 파일이 미리듣기에서만 나오던 경로 차이를 없앴습니다.
- **조용한 실패 제거:** 미리듣기 클립이 비었거나 해석되지 않으면 파일 이름과 함께 경고를 한 번 남기고, 로드 실패 경고에도 파일 이름을 넣었습니다.
- **콜백 예외 격리:** `CustomAssetManager.RequestCustomArtwork`의 캐시 적중 경로가 완료 콜백을 감싸지 않고 부르던 것을 비동기 경로와 같은 `InvokeArtworkCallback`으로 격리했습니다.
- **테스트:** `AuditRound152Tests` 8개.

### 풀코스 2회차 (153차 감사): catch의 예외 객체 전달로 업데이트 신호 보존
- **보고서 누락 수정:** `AlbumManager`의 catch 5곳(MusicID·폴더 선택, 앨범·폴더 스캔, hwa 지문 계산)이 `ex.Message`만 로그에 찍어, 게임 업데이트로 `MissingMemberException`·`TypeLoadException`이 나도 `compat_report.txt`가 통과로 보였습니다. 예외 객체를 받는 `SafeLogError`/`SafeLogWarning` 오버로드로 바꿔 보고서 `[실행 중]`에 남깁니다.
- **조용한 실패 제거:** `NoteCreateDataBuilder.GetBmsNoteFromNoteCreateData`의 빈 catch가 말없이 null을 돌려주던 것을 줄인 경고(`note-lookup`)와 업데이트 신호 기록으로 바꿨습니다.
- **테스트:** `AuditRound153Tests` 5개.

### 풀코스 3회차 (154차 감사): 아트워크 텍스처 누수·대기 큐 고착 방지 및 BGA/BGM 루프 보강
- **동기 아트워크 텍스처 누수 방지:** `CustomAssetManager.LoadCustomArtwork`가 `CreateArtworkSprite`의 `null` 반환 시에도 `ownershipTransferred = true`를 설정해 `Texture2D`가 파괴되지 않고 누수되던 버그를 수정하고, 비동기 경로와 동일하게 실패 캐시(`MarkArtworkFailed`)를 기록합니다.
- **코루틴 시작 실패 방어:** `CustomAssetManager.RequestCustomArtwork`에서 `MelonCoroutines.Start`가 예외를 던지면 `PendingArtworkCallbacks`에 경로가 영구 고착되던 문제를 `try-catch` 정리로 해결했습니다.
- **BGA catch null 방어:** `BgaInjector.StartPreparedVideoPlayers`의 catch 블록에서 파괴된 `vp.gameObject.name` 접근 시 `NullReferenceException`이 발생하던 누락 가드를 보강했습니다.
- **대기 루프 최적화:** `BgmLoader.WaitForRequest`와 `BgaInjector.WaitForPlayersPreparedCoroutine`가 프레임당 `Time.realtimeSinceStartup` 조회를 1회로 줄이고, 긴 프레임 정지(Alt-Tab/GC) 뒤 진행 로그가 연달아 폭주하지 않도록 `nextLogAt = now + 간격`으로 재계산합니다.
- **테스트:** `AuditRound154Tests` 7개.

### 풀코스 4회차 (155차 감사): 업데이트 내성·호환성 엔진 정확성 및 시작 지문 최적화
- **상수 계약 null 오탐 방지:** `GameCompatibility.RuntimeConstValue`가 값이 `null`인 정적 참조 필드를 `Convert.ToInt32(null)`로 `0`처럼 통과시키던 잠재 버그를 `raw == null` 가드로 막고 `CultureInfo.InvariantCulture`를 명시했습니다(`RuntimeEnumValue`도 동일).
- **지문 계산 최적화·null 방어:** `MethodFingerprint.CompilerNumber`에 `RegexOptions.Compiled | RegexOptions.CultureInvariant`를 추가하고, `MethodFingerprint.Describe`의 `null` 입력 방어와 `StringBuilder` 직접 조립으로 IL 토큰마다 생기던 `Array.ConvertAll` 중간 배열·델리게이트 할당을 없앴습니다(47개 훅 지문 비트 동일).
- **오버로드 해석 중복 스캔 제거:** `GameMethodResolver.Apply`에 `null` 인자 가드를 추가하고, 오버로드 시 `GetMethods`를 두 번 호출하던 구조와 `FindPatch`의 4회 반복 리플렉션 스캔을 각각 1회로 줄였습니다.
- **테스트:** `AuditRound155Tests` 5개.

### 풀코스 5회차 (156차 감사): 원자적 파일 쓰기 임시 파일 정리·정규식 전수 컴파일 고정 및 v0.11.1 릴리즈
- **원자적 파일 쓰기 방어:** `AtomicFile.WriteAllText`에 `encoding == null` 가드(`ArgumentNullException`), `AtomicFile.ReplaceWith`에 빈 경로 가드(`ArgumentException`), `AtomicFile.WriteAllBytes` 스트림 쓰기·플러시 실패 시 반쯤 쓰인 `.grc2tmp` 임시 파일 정리(`TryDelete`)를 추가했습니다.
- **정규식 최적화 고정:** `SongInfoParser.DifficultyKeyRegex`에 `RegexOptions.Compiled`를 추가하고, `GRC2/` 전체의 모든 `Regex`가 `Compiled | CultureInvariant`를 유지하도록 회귀 테스트로 고정했습니다.
- **테스트:** `AuditRound156Tests` 5개(총 1070개 통과, 게임 Mono 포함).

## [0.11.0] - 2026-12-17

### 마이너 버전 승격 릴리즈
- **버전 승격:** 패치 번호(`0.10.20`)가 10을 넘겨 마이너 버전을 `0.11.0`으로 올렸습니다(`v0.10.20`과 코드·기능 동일).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1040개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.20] - 2026-12-17

### 전수 감사: 예외 로그 태그 보정·중복 코드 정리 (151차 감사)
- **예외 로그 보정:** `NoteProcessorHelper.AddEndNoteToConnectNodeArray`의 catch 블록에서 빈 `processorName`을 `tag`("NoteProcessorHelper")로 통일했습니다.
- **중복 제거·생존 가드:** `PlaySceneArtworkInjector`의 중복된 씬 캐시 조회 로직을 `EnsureCachedArtworkImage`로 추출하고 파괴된 `gameObject` 가드를 보강했습니다. `BgmFinishTimePolicy.CalculateFadeSamples`의 오디오 길이 클램프 분기 중복을 단일 경로로 정리했습니다.
- **테스트:** `AuditRound151Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1040개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.19] - 2026-12-16

### 20회차(131~150차) 연속 감사 마감·문서 정합성 검증 및 최종 배포 (150차 감사)
- **문서·정책 정리:** `docs/handover/session-notes.md`의 기준 빌드 확인 시점과 인게임 확인 목록 범위를 `v0.10.19` 기준으로 최신화하고, 131~150차(`v0.10.0`~`v0.10.19`) 20회차 전체 감사·개선·릴리즈 사이클을 마무리했습니다.
- **교차 검증 테스트:** `AGENTS.md`의 모든 상대 마크다운 링크 실존 여부, 버전 정책(패치 50 미만·`.dll` 직접 첨부)의 `AGENTS.md`·`build-and-release.md`·`tools/release.ps1` 일치 여부, 모든 `AuditRound*Tests.cs`의 네임스페이스 규칙을 테스트로 고정했습니다.
- **테스트:** `AuditRound150Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1036개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.18] - 2026-12-16

### 도구·스크립트 감사 및 `tools/ChartCheck.cs` 방어·C# 5 컴파일 검증 (149차 감사)
- **도구 안정성:** `tools/ChartCheck.cs`의 `Run`/`RunSongInfo`/`Clean`과 `MediaInfo.AudioSeconds`/`VideoCodec`에 null·빈 경로·파일 미존재 방어를 추가했습니다(Windows PowerShell `Add-Type`용 C# 5 문법 엄수).
- **C# 5 회귀 방지:** `CSharpCodeProvider`로 `tools/ChartCheck.cs`와 `GRC2/Helpers/TextFileDecoder.cs`가 실제 .NET Framework C# 5 컴파일러에서 오류 없이 컴파일됨을 테스트로 고정했습니다.
- **도구 실측:** `tools/check_songs.ps1`과 `tools/check_game_version.ps1`의 실기 폴더 실행을 검증했습니다.
- **테스트:** `AuditRound149Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1032개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.17] - 2026-12-16

### 병목·성능 감사 및 `CustomMusicIdAllocator`·`FormatBase36` 최적화 (148차 감사)
- **성능:** `CustomMusicIdAllocator.Allocate`의 정렬 비교 람다와 기본 예약 판별 람다를 정적 필드로 승격해 반복 할당을 제거했습니다. `BmsNoteDataParser.FormatBase36`에 2자리 BMS 토큰 빠른 경로와 `width < 1` 방어를 추가했습니다.
- **성능 측정:** 게임 폴더 Mono(`AuditRound107Tests`)로 실제 `hwa` 폴더 성능 계측을 재확인했습니다.
- **테스트:** `AuditRound148Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1028개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.16] - 2026-12-16

### 업데이트 내성 심층 감사 및 `ModReferenceScanner` null 방어 (147차 감사)
- **안정성:** `ModReferenceScanner.Scan`과 `GetLoadableTypes`에 `assembly == null` 조기 반환 방어를 추가해 예외 없이 `IsReliable == false`로 안전하게 처리되도록 개선했습니다.
- **업데이트 내성 계약 검증:** `GameCompatibility.ExpectedPatchedMethods`, `GameMethodResolver.TestedParameters`, `HookedMethodBodies.Tested` 3개 표의 1:1 키 일치와 `FieldContracts`/`ConstantContracts` 중복 없음을 테스트로 고정했습니다.
- **테스트:** `AuditRound147Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1024개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.15] - 2026-12-16

### `IlReader`·`MethodFingerprint`·`TextFileDecoder`·`VerboseLogHandler` 방어 및 최적화 (146차 감사)
- **안정성:** `IlReader.TryRead`에 `il == null`·음수 `pos` 방어를 추가하고, `MethodFingerprint.FindChanged`/`Mix`/`DropCompilerNumbers`에 null 입력·`DeclaringType == null` 방어를 보강했습니다. `VerboseLogHandler.AppendFormatted`에서 `alignment == int.MinValue`일 때 `Math.Abs` 오버플로를 방지하고 `alignment == 0` 빠른 경로를 추가했습니다.
- **성능:** `TextFileDecoder.Compose`에 순수 ASCII 문자열 빠른 경로를 추가해 `Normalize(FormC)` 호출을 건너뛰도록 개선했습니다(C# 5 호환 유지).
- **테스트:** `AuditRound146Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1020개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.14] - 2026-12-16

### `GameMethodResolver` `System.Linq` 제거 및 null/빈 이름 방어 (145차 감사)
- **성능·의존성 정리:** `GRC2/` 전체에서 유일하게 남아 있던 `GameMethodResolver`의 `using System.Linq;`를 제거하고 직접 루프로 교체했습니다. `FormatParameters`는 0·1인자 빠른 경로를 추가해 중간 배열·`string.Join` 할당을 없앴고, `Resolve`는 단일 메서드일 때 `FormatParameters` 호출 자체를 건너뜁니다.
- **안정성:** `GameMethodResolver.FormatParameters`·`Resolve`에 null·빈 이름 방어를 추가했습니다.
- **회귀 방지:** `GRC2/` 소스 전체에 `using System.Linq;`가 재유입되지 않도록 테스트로 고정했습니다.
- **테스트:** `AuditRound145Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1016개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.13] - 2026-12-16

### `NoteSwayPatch`·`NoteSpeedChaosPatch` 비유한 방어 및 `MusicScrollViewHooks` 할당 제거 (144차 감사)
- **안정성:** `NoteSwayPatch.ComputeSwayOffset`에 `amplitude`/`speed`/`dampingTimeSeconds` 비유한 수치 방어를 추가하고, `NoteSpeedChaosPatch.ComputeMultiplier`의 `unitRandom`을 `0..1` 범위로 정규화·클램프했습니다.
- **성능:** `MusicScrollViewHooks.InjectCustomMusic`의 `cellList.RemoveAll` 람다를 제자리 압축 루프로 교체해 델리게이트 할당을 제거했습니다.
- **테스트:** `AuditRound144Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1012개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.12] - 2026-12-16

### `CustomSeriesFilterPatch`·`ArtworkUpdater` 업데이트 내성 및 가드 보강 (143차 감사)
- **업데이트 내성·일관성:** `CustomSeriesFilterPatch.ComputeCustomValue`에 null/비-enum 안전 폴백을 추가하고, `LabelFor` 번체 판별에 `zh-MO`(마카오)를 포함해 `SteamLanguage`와 일관되게 맞췄습니다.
- **안정성:** `ArtworkUpdater.FindArtworkInstance`에 `sceneUpdater != null` 가드를 보강했습니다.
- **테스트:** `AuditRound143Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1008개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.11] - 2026-12-16

### `BgaInjector`·`BgmBgaInjector` 파일·생존·세대 가드 보강 (142차 감사)
- **안정성:** `BgaInjector.GetBgaFileSizeBytes`에 `!fileInfo.Exists` 조기 반환을 추가하고, `PrepareVideoPlayers` 예외 로그에 `vp.gameObject != null` 가드를 보강했습니다.
- **동시성·일관성:** `BgmBgaInjector.ResetInjectionState`에서 캐시된 BGA/BGM 경로를 함께 비우고, Windows 경로 비교를 `OrdinalIgnoreCase`로 통일했으며, 코루틴 `yield return` 이후 세대(`generation`) 불일치 시 즉시 종료하도록 보강했습니다.
- **테스트:** `AuditRound142Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1004개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.10] - 2026-12-16

### `GameHud`·`TextMarquee` 메모리·생존·비유한 가드 보강 (141차 감사)
- **안정성:** `GameHud.ReportHit`에 `IsFinitePositive(samplesPerSecond)` 방어를 추가하고, `TextMarquee.Attach`에 `text.gameObject == null` 생존 가드를 보강했습니다.
- **메모리:** `GameHud.GetCapsuleTexture`에서 `texture.Apply(false, true)`로 업로드 직후 CPU 픽셀 버퍼를 해제하고, `DrawWarning`에서 만료된 경고 문자열 참조를 즉시 비웁니다.
- **테스트:** `AuditRound141Tests` 4개(총 테스트 1,000개 달성).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 1000개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.9] - 2026-12-16

### `CustomMusicIdRegistry` 범위 가드 및 아트워크 텍스처 생존 가드 보강 (140차 감사)
- **안정성:** `CustomMusicIdRegistry.EnsureSaveSlots`가 `0..End` 범위 밖 ID로 세이브 배열을 과도하게 확장하지 않도록 가드를 추가하고, `PlaySceneArtworkInjector`·`CustomAssetManager.TryGetCustomArtwork`에 `sprite.texture == null` 텍스처 생존 검사를 보강했습니다.
- **성능:** `CustomMusicIdRegistry.CleanupLegacyPreferencesSection`의 `UTF8Encoding` 인스턴스를 정적 필드로 재사용했습니다.
- **테스트:** `AuditRound140Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 996개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.8] - 2026-12-16

### `SteamBuildInfo`·`CompatReport`·`GameCompatibility` 최적화 및 방어 (139차 감사)
- **성능:** `SteamBuildInfo.ParseBuildId`에 정적 `BuildIdRegex` 캐시를 적용하고, `CompatReport.Clean`이 줄바꿈 없는 일반 문자열에서 `Replace`를 건너뛰도록 개선했으며 `Format()`의 `StringBuilder` 초기 용량을 선할당했습니다.
- **안정성:** `GameCompatibility.RuntimeConstValue`에 `owner == null`·빈 `fieldName` 조기 반환 가드를 추가했습니다.
- **테스트:** `AuditRound139Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 992개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.7] - 2026-12-16

### `CustomKeySettings` 불리언 파싱 할당 제거 및 설정 덧붙이기 원자화 (138차 감사)
- **안정성:** `CustomKeySettings.TryAppendMissingKeys`가 `File.AppendAllText` 대신 `AtomicFile.WriteAllText`로 원자적 교체를 수행해 쓰기 도중 중단돼도 잘린 설정 파일이 남지 않게 강화했습니다.
- **성능:** `TryParseBoolKeyword`의 `ToLowerInvariant()` 문자열 할당을 대소문자 무시 정적 사전 조회(`BoolKeywords`)로 대체하고 `Utf8NoBom` 인코딩 인스턴스를 재사용했습니다.
- **테스트:** `AuditRound138Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 988개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.6] - 2026-12-16

### `AlbumManager` 정렬·미지원 파일 경고 안전성 및 할당 최적화 (137차 감사)
- **안정성:** `AlbumManager.SortByFileName`에 null 목록·null 첫 원소 방어를 추가하고, `DescribeUnsupportedFiles`에서 미등록 확장자 조회를 `TryGetValue`로 보호했습니다.
- **성능:** `WarnIfUnsupportedFiles`의 중복 `string.Join(..., ToArray())` 호출과 배열 복사를 제거하고, `GetAlbumsSortedByKey`의 정렬 람다를 정적 비교자로 캐시했습니다.
- **테스트:** `AuditRound137Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 984개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.5] - 2026-12-16

### `SongInfoParser` 할당 제거 및 `BmsSummaryPrinter` 예외 로깅 통일 (136차 감사)
- **성능:** `SongInfoParser`가 난이도 숫자를 읽을 때 `ToLowerInvariant()`로 새 문자열을 만들지 않고 `SongInfo.DifficultyKeys` 정적 상수 참조(`CanonicalDifficultyKey`)를 재사용하도록 개선하고, `LogIgnoredLines`의 `GetRange().ToArray()` 이중 할당을 `StringBuilder`로 대체했습니다.
- **관측성:** `BmsSummaryPrinter.PrintParseSummary`의 예외 로그가 `ModLog.Warning(..., ex)`로 예외 객체를 함께 전달하도록 통일했습니다.
- **테스트:** `AuditRound136Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 980개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.4] - 2026-12-16

### 프로세서 빈 홀드 조기 반환 및 null·로그 태그 방어 (135차 감사)
- **성능:** 홀드 노트가 없는 차트에서 `HoldNoteProcessor.ProcessHoldEndNotes`가 3개의 딕셔너리를 불필요하게 생성하지 않도록 조기 반환(`HasAnyHoldStart`)을 추가했습니다.
- **안정성:** `FairyNoteProcessor.ProcessFairyEndNotes` 루프에 null 원소 조기 건너뛰기를 추가하고, `NoteProcessorHelper.AddEndNoteToConnectNodeArray`의 빈 `processorName`에 기본 태그를 적용했습니다.
- **테스트:** `AuditRound135Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 976개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.3] - 2026-12-16

### `BmsNoteConverter` 후처리 오버플로우 방어 및 할당 최적화 (134차 감사)
- **안정성:** `BmsNoteConverter.PostProcessing`의 근접 플릭 판정 차이를 `long` 연산으로 바꿔 정수 오버플로우를 방어하고 `FirstConnectNode`에 null 가드를 추가했습니다.
- **성능:** `ApplyLoaderPostProcessing`의 `RemoveAll` 람다를 제자리 압축으로 교체하고, `FindMissingEndNotes`에서 끝 노트가 비었을 때 조회 테이블 할당을 건너뛰도록 개선했습니다.
- **테스트:** `AuditRound134Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 972개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.2] - 2026-12-16

### `BmsOverlaps` 방어·제자리 압축 및 `BmsNoteDataParser` 단일 조회 최적화 (133차 감사)
- **안정성:** `BmsOverlaps.Remove`에 `null`/빈 목록 가드와 레인 범위(0~2) 밖 값에 의한 비트마스크 시프트 래핑 방어를 추가했습니다.
- **성능:** `BmsOverlaps.Remove`의 `RemoveAll` 람다를 제자리 압축 루프로 바꿔 델리게이트 할당을 없애고, `BmsNoteDataParser.ParseNoteData`의 `ChannelToLaneMap` 이중 조회를 `TryGetValue` 1회로 줄였습니다.
- **테스트:** `AuditRound133Tests` 4개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 968개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.1] - 2026-12-16

### `BpmTimeline` 비정상 `Freq` 방어 및 `BmsParser.Timeline` 할당 최적화 (132차 감사)
- **안정성:** `BpmTimeline`에 `IsValidFreq` 가드를 추가해 `<= 0`·`NaN`·`Infinity` 변속 이벤트가 타임라인과 후속 노트 시각을 오염시키지 않도록 방어하고, `FreqAt`의 무한대 tick 경계 처리를 보강했습니다. `BmsParser.Timeline.ProcessBpmChange`에도 비양수/비유한 BPM 방어를 추가했습니다.
- **성능:** `BmsParser.Timeline.ParseNotes`의 롱노트 채널 중복 `Substring().Trim()` 할당을 제거하고, `isBpmChannel`/`isNoteChannel` 상호 배타 분기를 `else`로 정리했으며, `CalculateNoteTimes`의 정렬·제거 델리게이트를 정적 필드로 캐시했습니다.
- **테스트:** `AuditRound132Tests` 5개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 964개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.10.0] - 2026-12-16

### 버전 정책 전환(패치 ≥ 50 시 마이너 승급) 및 미릴리스 개선 통합 (131차 감사)
- **버전 정책:** 패치 번호가 50 이상이 되면 중간 숫자(마이너 버전)를 올리는 규칙을 도입해 `0.9.109`에서 `0.10.0`으로 전환했습니다. `tools/release.ps1`과 `AuditRound131Tests`가 50 이상 패치 번호를 자동 차단합니다.
- **리팩터링·성능·문서 통합:** 130차 이후 반영된 600줄 초과 소스 파일 분할(`BmsNoteConverter`, `AlbumManager`, `CustomKeySettings`, `GameCompatibility`, `SceneDetector`, `ModReferenceScanner`, `BmsParser`, `HoldNoteProcessor`, `CsSymbolTool`), 유효 BPM 변경이 없는 차트의 상수 BPM 고속 계산 경로(`BpmTimeline`), 커스텀 캐릭터 모델 교체 인수인계 문서(`docs/handover/custom-character.md`) 및 `tools/character/` 도구를 정식 릴리스에 포함했습니다.
- **테스트:** `AuditRound131Tests` 3개(패치 번호 상한, 릴리스 스크립트 규칙, 상수 BPM 고속 경로 검증).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 959개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.109] - 2026-12-12

### 전역 상태 테스트 경합 전수 점검과 인수인계 문서 최신화 (130차 감사)
- **테스트 경합:** 125차에 드러난 경합(병렬로 돈 곡 스캔이 다른 테스트의 등록을 지움)을 모든 전역 상태로 넓혀 봤습니다. `GameCompatibilityTests`(훅 실패 기록 개수)와 `AuditRound60Tests`(깨진 아트워크 기록)가 병렬로 돌고 있어 비병렬 컬렉션에 넣었습니다. 전역 상태를 바꾸는 테스트는 그 컬렉션에 있어야 한다는 검사를 더했습니다(알려진_문제 R50, AGENTS.md 상시 규칙 7).
- **인수인계:** session-notes 7.1의 기준 빌드 확인 범위와 인게임 확인 목록을 v0.9.109까지로 넓혔습니다(⑨ 자소 분리 폴더·곡 폴더 경고). rationale.md에 G6·G7·문화권 결정을, dead-ends.md에 116~130차의 막다른 길 5개를 적었습니다.
- **116~130차 정리:** 결함 고침 9건, 성능 1건, 점검 3건(문제 없음), 테스트 경합 2건. 인게임 실행은 하지 않았습니다.
- **테스트:** `AuditRound130Tests` 5개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 955개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.108] - 2026-12-12

### 읽지 않는 형식의 곡 파일을 알림 (129차 감사)
- **문제:** `.bmson` 차트, `.flac` BGM, `.webm` 영상, `.bmp` 그림처럼 모드가 읽지 않는 형식만 넣은 곡은 아무 말 없이 템플릿 곡의 차트·BGM·영상·그림이 나왔습니다. 그런 파일만 있는 폴더는 곡 목록에서 아예 빠졌습니다(알려진_문제 G7).
- **수정:** 흔한 다른 형식 16종을 따로 모읍니다. 같은 종류의 읽을 수 있는 파일이 없을 때만 "BGM music.flac(48kHz .ogg로 변환하세요)"처럼 모드 로그에 알리고, 폴더가 그대로면 다시 알리지 않습니다. `check_songs.ps1`도 같은 규칙으로 `[문제]`를 냅니다.
- **테스트:** `AuditRound129Tests` 6개(`check_songs.ps1` 종단 포함). 실제 hwa 곡 5개에서는 새 문제가 없었습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 950개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.107] - 2026-12-12

### zip을 풀어 한 겹 더 들어간 곡 폴더를 알림 (128차 감사)
- **문제:** "곡.zip"을 "곡" 폴더에 풀면 흔히 `hwa\곡\곡\hwa2.bms`가 됩니다. 모드는 hwa 바로 아래 폴더만 곡으로 읽어 그 곡을 건너뛰었는데, 모드 로그와 `check_songs.ps1` 모두 아무것도 알리지 않았습니다(알려진_문제 G6).
- **수정:** 곡 파일이 없는 곡 폴더 안에 곡 파일이 든 하위 폴더가 있으면 "안쪽 폴더의 파일을 한 단계 올려 주세요"라고 경고합니다. 폴더가 그대로면 다시 경고하지 않고, 평소 스캔 비용은 같습니다. `check_songs.ps1`도 `[문제]`로 알립니다.
- **점검:** 글자 입력(바이트 디코딩·info.txt·config.txt·NFC·숫자·BMS 헤더) 무작위 점검 2만 번에서 예외는 없었습니다.
- **테스트:** `AuditRound128Tests` 4개(`check_songs.ps1` 종단 포함).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 944개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.106] - 2026-12-12

### macOS에서 압축한 곡 폴더 이름의 자소 분리 (127차 감사)
- **문제:** macOS에서 만든 zip을 Windows에서 풀면 폴더 이름이 자소 분리(NFD)로 남습니다. info.txt·BMS 제목이 없을 때 제목으로 쓰는 폴더 이름이 그대로라, 곡 목록에 "ㅎㅏㄴㄱㅡㄹ"처럼 나왔습니다. 일본어는 탁점이 떨어져 나왔습니다(알려진_문제 G5).
- **수정:** 폴더를 읽을 때 이름을 합칩니다(NFC). 경로(곡 표·캐시의 키)는 디스크 그대로 둡니다.
- **테스트:** `AuditRound127Tests` 4개(NFD 폴더를 실제로 만들어 읽음, 고치기 전 코드에서 실패 확인).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 940개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.105] - 2026-12-12

### 설정 값의 쉼표 소수점·전각 숫자를 읽음 (126차 감사)
- **문제:** 실수 설정 5개(노트 흔들림 폭·속도·감쇠 시간, 속도 배율 최소·최대)는 `1.5` 모양만 읽었습니다. 쉼표 소수점 지역의 `1,5`, 일본어 입력기의 `１．５`는 경고와 함께 기본값이 됐고, 켜고 끄는 값의 전각 `１`·`０`도 읽지 못했습니다(알려진_문제 H17).
- **수정:** 전각 숫자·기호는 보통 글자로 바꾸고, 쉼표가 하나뿐이고 마침표가 없으면 소수점으로 봅니다. 모양을 바꿔 읽었으면 "1.5로 읽었습니다. 소수점은 마침표(.)로 적어 주세요"를 로그에 남깁니다. `1,000.5`처럼 애매한 값은 예전처럼 기본값을 씁니다.
- **점검:** 곡 점검 도구(`check_songs.ps1`)는 곡 400개에 3.9초(곡당 약 10 ms)로, 고칠 것이 없었습니다. 숫자를 파일에 쓰고 읽는 곳 32곳은 이미 모두 문화권과 무관했습니다.
- **테스트:** `AuditRound126Tests` 11개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 936개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.104] - 2026-12-12

### 터키어·아제르바이잔어 Windows에서 곡 정보 키를 못 읽던 문제 (125차 감사)
- **문제:** 대소문자를 무시하는 정규식 14개가 PC 문화권을 따랐습니다. 터키어·아제르바이잔어에서는 대문자 I가 점 없는 ı로 접혀 info.txt의 `TITLE:`·`ARTIST:`·`DIFFICULTY:`가 키로 읽히지 않았습니다. 제목이 "custom chart"로 나왔고, BMS의 소문자 `#title`·`#artist`도 무시됐습니다(알려진_문제 R49). 한국어·일본어 PC에서는 증상이 없습니다.
- **수정:** 모든 대소문자 무시 정규식에 `CultureInvariant`를 붙였습니다. 새로 넣는 정규식도 테스트가 막습니다(AGENTS.md 상시 규칙 3).
- **확인:** I7의 "`isLast`가 홀드 끝보다 앞에 붙음"을 게임 코드로 봤습니다. 게임은 이 표시로 일시정지 버튼만 끄고, 원본 로더도 같은 자리에 붙입니다. 영향은 원곡과 같습니다.
- **테스트:** `AuditRound125Tests` 8개(tr-TR·az-Latn-AZ로 재현, 소스 전수 검사, 테스트 경합 방지).

### 검증
- **테스트 경합:** 릴리스 중 121차 테스트가 한 번 실패했습니다. 122차 테스트의 곡 스캔이 병렬로 돌며 그 등록을 지운 탓입니다. 두 클래스를 비병렬 컬렉션에 넣고, `AlbumManager` 상태를 바꾸는 테스트는 그 컬렉션에 있어야 한다는 검사를 더했습니다.
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 925개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.103] - 2026-12-12

### 차트 변환기 무작위 점검 (124차 감사)
- **점검:** 레인 9종 × 노트 값 27종으로 만든 무작위 차트 4천 개를 게임 노트로 변환해 봤습니다. 변환된 601개에는 게임에 넘기면 안 되는 상태가 없었고 `isLast`가 정확히 하나였습니다. 취소된 3,399개는 모두 짝이 없는 홀드·페어리 값 때문이었습니다(의도한 주입 금지). 짝이 필요 없는 값만 쓴 차트는 한 번도 취소되지 않았습니다(알려진_문제 T4).
- **문서 정리:** D3의 "텍스트 setter마다 원제목 HashSet을 새로 만듦"은 이미 고쳐져 있었습니다(곡 표가 바뀔 때만 다시 만듦). 문서를 바로잡고 테스트로 고정했습니다.
- **테스트:** `AuditRound124Tests` 3개(시드 고정 무작위 차트 1천 개·짝 없는 차트 5백 개·원제목 집합 캐시).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 917개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.102] - 2026-12-12

### 터무니없는 마디 길이로 노트 시각이 무한대가 되지 않음 (123차 감사)
- **찾은 방법:** 정상 차트에 이상한 줄 하나를 끼워 넣어 3만 번 파싱하는 무작위 점검을 했습니다. 차트가 통째로 비는 경우는 없었고 한 가지가 나왔습니다(알려진_문제 E13).
- **원인:** `#00102:0101…01`(약 1e38배)처럼 큰 마디 길이가 받아들여져 그 뒤 노트 시각이 무한대로 넘쳤습니다. 그런 노트는 게임에 끝나지 않는 노트로 들어갑니다.
- **수정:** 마디 길이는 1000 이하만 받습니다(넘으면 1로 읽고 경고). 마지막 안전망으로 시각이 무한대·NaN인 노트는 빼고 경고합니다.
- **테스트:** `AuditRound123Tests` 6개(시드를 고정한 짧은 무작위 점검 포함, 게임 Mono에서도 돎).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 914개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.101] - 2026-12-12

### 곡이 많을 때의 시간을 재는 방법 (122차 감사)
- **개발:** 성능 측정에 `$env:GRC2_PERF_SONGS="1000"`을 넣었습니다. 실제 곡 모양(info.txt·BMS·BGM·아트워크)의 곡을 그만큼 만들어 게임 Mono에서 잽니다. 결과 첫 줄에 무엇을 쟀는지 적힙니다.
- **측정:** 곡 100·400·1000개에서 폴더 지문·곡 스캔 시간이 곡 수에 정확히 비례했습니다(곡당 약 0.085 ms·0.33 ms, 1000곡이면 게임 시작 때 약 0.4~0.5초, 곡 선택에 다시 들어갈 때 3 ms). 병목은 없었습니다(알려진_문제 P47).
- **함정 기록:** 막 만든 파일은 처음 열 때 백신 검사로 첫 값이 몇 배로 부풉니다(곡 400개 1381 ms → 다시 재면 165 ms). 만든 곡은 재기 전에 한 번 읽어 둡니다.
- **테스트:** `AuditRound122Tests` 2개.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 908개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.100] - 2026-12-12

### 아티스트 첫 곡 기억을 키 하나로 정리 (121차 감사)
- **정리:** 커스텀 곡의 템플릿(캐릭터별 첫 원본 곡)을 찾는 표가 같은 값을 두 키로 넣고 두 번 찾았습니다. 게임이 주는 값은 정규화해도 같아 키 하나로 줄였습니다(알려진_문제 H10b). 찾는 결과는 같습니다.
- **문서:** H10의 남은 항목 중 이미 해결된 둘(상세 로그 스위치, 노트 속도 레인 사전 키)을 해결로 적었습니다.
- **테스트:** `AuditRound121Tests` 6개(예전 조회가 받던 표기 — 대소문자·공백·한국어·일본어 별칭 — 와 별칭 표에 없는 새 캐릭터).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 906개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.99] - 2026-12-12

### 칸 폭이 안 맞는 BMS 마디 줄을 알림 (120차 감사)
- **원인:** `#00111:0100010`처럼 글자가 빠진 줄, 3자리 `#WAV` 키를 쓰는 차트에서 2자리로 쓴 레인 줄은 뒤 칸이 한 글자씩 밀려 엉뚱한 노트가 되는데 경고가 없었습니다(알려진_문제 E12).
- **수정:** 파일마다 한 번 "칸 폭의 배수가 아닌 마디 줄 n개(첫 줄 마디·채널·글자 수)"를 경고합니다. 곡 점검(`check_songs.ps1`)에도 나옵니다. 읽는 방식은 그대로입니다.
- **결정(H5):** BPM·정지 채널(03·08·09)은 3자리 모드에서도 표준대로 2자리로 읽습니다(`BmsParser.BpmChannelValueWidth`).
- **테스트:** `AuditRound120Tests` 7개. 실제 hwa 곡 5개에서는 경고가 뜨지 않았습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 900개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.98] - 2026-12-12

### 파일을 다시 쓰다 끊겨도 빈 파일·잘린 파일이 남지 않음 (119차 감사)
- **원인:** 모드는 파일을 다시 쓸 때 대상을 먼저 비우고 썼습니다. 그 사이에 게임이 꺼지거나 다른 프로그램이 읽으면 빈·잘린 파일이 남았습니다. 시작 점검 보고서(`compat_report.txt`)는 실행 중에도 다시 쓰고 `check_game_version.ps1`이 게임이 켜진 채로 읽을 수 있으며, `MelonPreferences.cfg`에는 다른 모드의 설정도 들어 있습니다(알려진_문제 R48).
- **수정:** `AtomicFile`이 옆의 임시 파일에 다 쓰고 한 번에 바꿉니다. 보고서는 바꾸면서 이전 파일을 `.prev`로 남깁니다(예전에는 먼저 옮기고 써서 끊기면 보고서가 없었음). 설정 파일 생성·`MelonPreferences.cfg` 정리·내장 폰트 꺼내기도 같은 방식입니다.
- **테스트:** `AuditRound119Tests` 7개, 게임 Mono에서도 통과.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 893개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.97] - 2026-12-12

### 옛 설정 파일에 새 키를 덧붙임 (118차 감사)
- **원인:** `savecustomkey\config.txt`는 파일이 없을 때만 만들어, 옛 버전이 만든 파일에는 새 키(`VerboseLog` 등)가 영영 생기지 않았습니다. 실제 hwa 사본의 파일도 그랬습니다(알려진_문제 H16).
- **수정:** 게임을 켤 때 빠진 키를 새 파일과 같은 설명·기본값으로 파일 끝에 덧붙입니다. 다른 줄은 그대로, 읽은 뒤 바뀌지 않은 UTF-8 파일만, 줄바꿈은 파일이 쓰던 것을 따릅니다. 오타 키가 가리키는 키는 덧붙이지 않습니다. 값은 원래 쓰던 기본값이라 동작은 바뀌지 않습니다.
- **테스트:** `AuditRound118Tests` 9개. 117차 테스트의 xUnit 경고 1개를 고쳤습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 886개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.96] - 2026-12-12

### 큰 BMS 차트를 두 배 넘게 빨리 읽음 (117차 감사)
- **원인:** 마디 줄마다 정규식(`^#([0-9]{3})([0-9]{2}):`)을 돌리고 그룹 문자열을 `int.Parse`했습니다. 차트 줄 대부분이 마디 줄이라 게임 Mono에서 큰 차트 파싱 시간의 절반 넘게가 이 머리 읽기였습니다(알려진_문제 P46).
- **수정:** `BmsParser.TryReadMeasureHeader`가 `#`·ASCII 숫자 5자리·`:`를 직접 읽습니다. 받는 줄은 예전과 같습니다(무작위 줄 2만 개를 예전 정규식과 대조).
- **측정(게임 Mono):** 마디 300개·노트 4,800개 차트 반복 파싱 7.80 ms → 3.19 ms, 첫 파싱 11.80 ms → 5.46 ms.
- **개발:** 성능 측정(`GRC2_PERF`)이 정규식 엔진의 첫 준비를 따로 재고, 큰 차트를 같이 잽니다. 예전에는 엔진 준비 19 ms가 "SongInfoParser 준비"에 섞여 보였습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 877개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.95] - 2026-12-12

### 커스텀 곡 미리듣기가 게임 음량 설정을 따름 (116차 감사)
- **원인:** 게임은 음량을 소스가 아니라 `AudioMixerGroup`에 적용합니다(`SoundGroupGetter`, 마스터 기본 0.23). 곡 선택 미리듣기는 `BGM_SUB` 그룹으로 나가는데, 모드의 커스텀 미리듣기 소스는 그룹 없이 재생돼 마스터·BGM 옵션을 모두 건너뛰었습니다. 커스텀 곡 미리듣기만 원곡보다 크게 나고 옵션 음량을 바꿔도 그대로였습니다(알려진_문제 D3·D4).
- **수정:** `PreviewAudioManager`가 원본 미리듣기를 음소거하기 전에 그 믹서 그룹을 기억하고, `CustomBgmPlayer`가 재생 전에 같은 그룹으로 보냅니다. 새 게임 형식은 쓰지 않습니다.
- **테스트:** `AuditRound116Tests` 3개. 소리는 게임에서만 들을 수 있어 **인게임 확인 목록 ⑧**에 넣었습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 863개 통과(게임 Mono 전체 실행 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.94] - 2026-12-12

### 인수인계 문서 정리와 배경 영상 실패 안내 (115차 감사, 101~115차 마무리)
- **개선:** 배경 영상 준비가 시간 안에 끝나지 않으면 로그에 흔한 원인(H.264 8비트가 아닌 영상)과 확인 방법을 같이 적습니다. 예전에는 "준비 시간 초과"만 남았습니다.
- **문서:** MelonLoader를 `net6`로 적어 둔 곳을 실제로 로드되는 `net35`로 고치고, 새 게임 빌드로 올릴 때 같이 고칠 것을 목록으로 정리했습니다. 다음 인게임 확인 목록은 게임 없이 검사할 수 있게 된 항목을 빼고 화면·소리로만 알 수 있는 7가지로 줄였습니다.
- **테스트:** `AuditRound115Tests` 10개가 인수인계 문서의 기준 빌드·Unity·MelonLoader 값이 코드의 검증 상수와 같은지 봅니다.

## [0.9.93] - 2026-12-12

### 곡 점검: BGM보다 늦은 노트와 재생되지 않을 수 있는 배경 영상을 알림 (114차 감사)
- **추가:** `tools\check_songs.ps1`이 BGM 길이(OGG·WAV)를 보여 주고, 마지막 노트가 BGM이 끝난 뒤에 있으면 알립니다. 곡이 먼저 끝나 그 노트는 칠 수 없습니다(알려진_문제 T3).
- **추가:** 배경 영상(`.mp4`)의 코덱을 봅니다. H.265(HEVC)·AV1·VP9·10비트 H.264이거나 저장이 끝나지 않은 파일이면 영상이 안 나올 수 있다고 알리고 변환 방법을 안내합니다.
- 모드 동작은 바뀌지 않았습니다.
- **테스트:** `AuditRound114Tests` 9개(깨진 파일 1,200개에서도 멈추지 않음 포함).

## [0.9.92] - 2026-12-12

### 곡 정보: 쓰지 못한 줄을 알려 주고 전각 숫자 난이도를 읽음 (113차 감사)
- **수정:** `info.txt`에서 난이도를 전각 숫자로 적으면(`expert = １０`) 조용히 무시되어 템플릿 곡의 레벨이 나왔습니다. 이제 읽습니다.
- **추가:** 키 오타(`재목 : …`), 모르는 키, 숫자가 아닌 난이도(`expert = 하`), 레벨을 난이도 목록 칸에 적은 줄(`난이도 : 10`)을 로그에 한 번 알립니다(알려진_문제 G4). 값을 비워 둔 칸과 `//` 메모는 알리지 않습니다.
- **추가:** `tools\check_songs.ps1`이 모드가 읽은 제목과 난이도 숫자, 쓰지 못한 줄, 모르는 캐릭터 이름을 보여 줍니다. 게임을 켜지 않고 확인할 수 있습니다.
- **테스트:** `AuditRound113Tests` 20개.

## [0.9.91] - 2026-12-12

### 곡 점검: 게임을 켜지 않고 차트 문제를 알려 줌 (112차 감사)
- **추가:** `tools\check_songs.ps1`이 설치된 `Mods\GRC2.dll`로 차트를 직접 읽습니다. 곡마다 노트 수와 마지막 노트 시각을 보여 주고, 홀드·페어리의 끝 노트가 빠져 게임에 넣지 못하는 차트와 노트가 하나도 없는 차트를 `[문제]`로, 겹친 노트·잘못된 마디 길이·레인이 없는 채널 같은 경고를 참고 줄로 알립니다(알려진_문제 T2). 예전에는 곡을 플레이한 뒤 로그를 봐야 알 수 있었습니다.
- 모드 DLL이 없거나 읽을 수 없으면 이유를 적고 나머지 점검(BGM 샘플레이트·곡 정보·이미지)은 그대로 합니다.
- 모드 동작은 바뀌지 않았습니다.
- **테스트:** `AuditRound112Tests` 4개.

## [0.9.90] - 2026-12-12

### 업데이트 내성: 게임 쪽 내용이 바뀐 훅을 이름으로 알림 (111차 감사)
- **추가:** 게임이 업데이트되면 시작 점검이 훅을 건 게임 메서드 47개의 내용을 검증 빌드와 비교합니다. 하나도 안 바뀌었으면 "내용은 검증 빌드와 같습니다"라고 알리고, 바뀐 것이 있으면 이름을 적어 어느 기능부터 확인할지 알려 줍니다. 예전에는 훅이 그대로 걸리면 내용이 바뀌어도 알 수 없었습니다(알려진_문제 R47).
- 검증된 빌드에서는 비교하지 않으므로 평소 시작 시간은 그대로입니다.
- **내부:** IL 읽기를 `IlReader`로 모아 참조 점검과 같이 씁니다.
- **테스트:** `AuditRound111Tests` 12개(다시 빌드만 된 게임은 "같음", 보통 메서드와 코루틴의 내용이 바뀐 게임은 그 이름만 알림. 게임의 Mono에서 확인).

## [0.9.89] - 2026-12-12

### 업데이트 내성: 패치 하나가 실패해도 모드 시작이 멈추지 않음 (110차 감사)
- **고침:** 게임 업데이트로 패치 하나가 컴파일되지 않으면, 모드가 패치를 되돌리는 과정에서 같은 오류가 다시 나 모드 시작 전체가 멈추고 호환성 보고서도 나오지 않을 수 있었습니다. 처음부터 패치 클래스를 하나씩 적용해, 실패한 것만 빠지고 나머지와 보고서는 정상으로 나옵니다(알려진_문제 R46).
- 정상일 때 걸리는 훅 47개의 순서와 우선순위는 예전과 같습니다(게임의 Mono에서 비교).
- **테스트:** 가상 업데이트 시험을 이름으로 찾는 필드 51개(이름·형식 변경)와 게임 상수 37개까지 넓혔습니다(`AuditRound110Tests` 4개). 바뀐 것을 보고서가 하나도 빠뜨리지 않고 이름으로 알립니다.

## [0.9.88] - 2026-12-12

### 겹친 정지와 읽지 못한 마디 길이 (109차 감사)
- **고침:** 정지(채널 09) 줄이 두 번 적힌 차트는 정지 시간이 두 배가 되어 그 뒤의 노트가 곡 끝까지 늦게 나왔습니다. 같은 위치에는 표준 BMS처럼 뒤에 적힌 정지 하나만 쓰고 로그에 알립니다(알려진_문제 E11).
- **알림 추가:** `#00102:0,75`처럼 읽을 수 없는 마디 길이는 조용히 무시되어 그 뒤 노트가 밀렸습니다. 이제 첫 줄을 보여 주며 경고합니다.
- 길이가 0인 `#STOPxx`를 "정의되지 않음"으로 잘못 경고하지 않습니다.
- **테스트:** `AuditRound109Tests` 11개(차트 전체를 두 번 적어도 결과가 같음 포함).

## [0.9.87] - 2026-12-12

### 겹친 노트 정리 (108차 감사)
- **고침:** 차트의 같은 칸·같은 시각에 노트가 둘 겹쳐 있으면(같은 채널 줄이 두 번 적힌 경우 등) 화면에는 하나로 보이는데 한 번 쳐서는 하나가 남아 풀콤보가 끊겼습니다. 이제 표준 BMS처럼 뒤에 적힌 노트만 남기고, 몇 개를 어디서 정리했는지 로그에 알립니다(알려진_문제 E10).
- 일반·홀드, 플릭, 페어리는 입력이 달라 같은 자리에 있어도 그대로 둡니다. 겹친 노트가 없는 차트는 변환 결과가 예전과 같습니다.
- **테스트:** `AuditRound108Tests` 17개(무작위 차트 1,500개에 겹친 노트가 남지 않음 포함).

## [0.9.86] - 2026-12-12

### 키음이 많은 곡 폴더의 스캔 속도 (107차 감사)
- **빨라짐:** 시작할 때 곡 폴더를 읽는 시간을 게임의 Mono에서 재 보니, 키음 wav가 수백 개인 곡에서는 절반이 파일 목록 정렬이었습니다. 전체 경로 대신 파일 이름만 비교해, 곡 300개(그중 100개는 wav 300개씩) 기준 약 320ms에서 약 170ms로 줄었습니다(알려진_문제 P45). 키음 파일이 없는 곡은 예전과 같습니다.
- 고르는 파일과 순서는 그대로입니다(무작위 이름 1,200묶음으로 대조).
- **개발:** 게임을 켜지 않고 게임의 Mono에서 시작·스캔·차트 변환 시간을 재는 방법을 넣었습니다(`GRC2_PERF`, build-and-release.md).
- **테스트:** `AuditRound107Tests` 5개.

## [0.9.85] - 2026-12-12

### 곡 정보 파일은 info.txt 우선 (106차 감사)
- **고침:** 곡 폴더에 txt가 여러 개면 이름순 첫 파일을 곡 정보로 읽어, `credits.txt`·`comment.txt`처럼 앞서는 이름이 있으면 `info.txt`가 무시되고 제목이 폴더 이름으로 나왔습니다. 이제 `info.txt`가 있으면 그것을 씁니다. 없으면 예전처럼 이름순 첫 파일입니다(알려진_문제 G3).
- **`check_songs.ps1`:** 같은 규칙으로 고르고, txt가 여러 개인데 `info.txt`가 없으면 어느 파일을 쓰는지 알려 줍니다.
- **테스트:** `AuditRound106Tests` 9개(무작위 곡 정보 3,000개에서 예외 없음 포함).

## [0.9.84] - 2026-12-12

### 메모장 ANSI·Shift-JIS로 저장한 곡 정보 읽기 (105차 감사)
- **고침 — 깨지던 제목:** 메모장 "ANSI"(CP949)나 Shift-JIS로 저장한 `info.txt`의 제목·작곡가가 `�`로 깨지던 것을 알아서 읽습니다. 게임의 Mono에는 이 문자표가 없어 "UTF-8로 다시 저장하세요"만 알리던 것을, Windows의 변환 함수를 직접 불러 해결했습니다(알려진_문제 G2).
- **고침 — BMS 헤더 제목:** `info.txt`가 없어 BMS의 `#TITLE`/`#ARTIST`를 쓸 때도 Shift-JIS 일본어 BMS의 제목이 제대로 나옵니다.
- 한국어·일본어 구분은 글자 통계로 하고, 몇 글자만 깨진 UTF-8 파일은 예전처럼 나머지 글자를 지킵니다. UTF-8 파일은 예전과 똑같이 읽습니다.
- **`check_songs.ps1`:** 모드와 같은 코드로 읽어 "CP949로 읽습니다(첫 줄: …)"처럼 실제로 읽힌 글자를 보여 줍니다. 문제로 세지 않습니다.
- **테스트:** `AuditRound105Tests` 9개(무작위 제목 8,000개 포함). 게임의 Mono에서도 통과합니다.

## [0.9.83] - 2026-12-12

### 게임 업데이트 내성: 실제로 고친 게임 DLL로 시험하고, 꺼지던 보호 장치 수정 (104차 감사)
- **고침 — 게임 형식이 사라지면 훅 보호가 통째로 꺼지던 문제:** 시작할 때 도는 참조 점검(R12)이 게임의 Mono에서는 `MethodBase.DeclaringType`을 읽다 예외로 멈췄습니다(.NET Framework 테스트에서는 안 남). 그러면 꺼야 할 훅을 하나도 끄지 않아, 판정·곡 데이터 같은 형식이 바뀐 업데이트에서 원본 게임 기능까지 깨질 수 있었습니다(4가지 형식에서 훅 22개). 이제 끝까지 점검합니다(알려진_문제 R45).
- **고침 — 시작 점검 보고서가 중간에 끊기던 문제:** 같은 이유로 29가지 경우에 "점검 중 예외"만 남고 무엇이 깨졌는지 이름이 사라졌습니다. 이제 이름이 나옵니다.
- **개선 — 같은 이름의 메서드가 늘어도 훅 유지:** 게임이 훅 대상과 이름이 같은 메서드를 하나 더 만들면 그 훅이 통째로 빠졌습니다. 이제 검증 빌드의 인자 목록으로 원래 메서드를 골라 겁니다(`GameMethodResolver`).
- **테스트:** 게임 DLL 사본을 고친 "가상 업데이트"마다 게임의 Mono에서 모드를 시작해 봅니다. 모드가 쓰는 게임 형식·메서드·필드 149개를 하나씩 없앤 경우 모두 모드 시작이 죽지 않고, 깨진 패치가 걸리지 않고, 보고서에 이름이 남습니다(`AuditRound104Tests`, 전체는 `GRC2_UPDATE_SWEEP=full`).

## [0.9.82] - 2026-12-12

### 게임을 켜지 않고 게임의 Mono에서 확인 (103차 감사)
- **`tools/GameMonoHost`:** 게임 폴더의 Mono 엔진만 따로 띄우는 작은 프로그램입니다(창·소리 없음). 테스트가 이것으로 실제 게임 런타임에서 아래를 확인합니다(알려진_문제 R44).
  - 모드의 모든 메서드(1,275개)가 게임 Mono에서 컴파일되는지 — 사라진 게임 멤버가 있으면 여기서 드러납니다.
  - Harmony 패치가 게임 메서드 47개에 **실제로 적용되는지** — 예전에는 대상 이름만 확인했습니다.
  - 무작위 차트 600개와 `hwa`의 실제 차트를 변환한 결과가 .NET Framework에서 돌린 테스트와 한 노트도 다르지 않은지.
  - 단위 테스트 전체가 게임 Mono에서도 통과하는지(바깥 프로그램을 띄우는 테스트 제외).
- 모드 동작은 바뀌지 않았습니다. 확인 결과 런타임 차이로 생기는 문제는 없었습니다.

## [0.9.81] - 2026-12-12

### 곡 폴더 스캔 확장자 판정 할당 제거 (102차 감사)
- **`AlbumManager.AddAlbumFile`:** `Path.GetExtension(...).ToLowerInvariant()`로 파일마다 만들던 소문자 복사본을 없애고, 확장자 집합을 `StringComparer.OrdinalIgnoreCase`로 바꿨습니다. 키음 wav가 많은 BMS 폴더의 시작·재스캔 할당이 줄어듭니다(알려진_문제 P44).
- **`BgmLoader.GetAudioType`:** 같은 규칙으로 대소문자 무시 비교만 씁니다.
- **테스트:** `AuditRound102Tests` 7개(대문자·섞인 확장자 폴더가 예전과 같은 목록으로 나뉘는지, 오디오 형식 판정).

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 731개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.80] - 2026-12-12

### 배포 누락 바로잡기 & 배포 확인 강화 (101차 감사)
- **`hwa` 사본 배포 누락 발견·해소:** 86~100차(`v0.9.65`~`v0.9.79`)는 GitHub에 게시만 되고 배포 대상 `Mods\GRC2.dll`은 `v0.9.64`에 머물러 있었습니다(2026-12-11 게임 실행도 0.9.64). 이번 릴리스부터 다시 `release.ps1 -Publish -Deploy`로 게시·배포합니다.
- **`check_game_version.ps1`:** 배포 대상 DLL이 이미 게시된 최신 태그보다 옛 버전이면 `[참고]` 대신 `[주의]`로 알리고 `-Deploy` 명령을 안내합니다(스팀 설치본은 일부러 v0.7.1에 두므로 제외).
- **`release.ps1`:** `-Publish`만 하고 `-Deploy`를 빼면 게시 끝에 배포 대상에 남은 DLL 버전을 경고합니다.
- **문서:** `gh release create` 직접 호출 금지와 배포 누락 이력을 build-and-release·session-notes·environment-and-hooks에 적었습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 724개 통과, `check_game_version.ps1`이 `[주의] 대상 Mods\GRC2.dll 0.9.64 - 이미 게시된 v0.9.79 보다 옛 버전`을 보여 주는 것을 확인. **인게임 실행은 하지 않았습니다.**

## [0.9.79] - 2026-12-10

### 오프라인 언어 매핑 최적화 & 86~100차 연속 감사 총괄 (100차 감사)
- **`SteamLanguage.FromCulture` 할당 제거:** `ToLowerInvariant()` 문자열 할당을 정적 대소문자 무시 사전(`IsoToSteamLanguage`) 조회로 대체했습니다.
- **86~100차 연속 감사(`v0.9.65`~`v0.9.79`, 15회) 총괄:**
  - **`GRC2` 본체 `System.Linq` 완전 제거 & 할당 최적화:** `CustomMusicIdAllocator`, `FallbackFontCandidates`, `GameCompatibility`, `SceneDetector`, `HoldNoteProcessor`, `BmsLnObj`, `BmsStops`, `BmsSummaryPrinter`, `SteamLanguage`의 LINQ·델리게이트·임시 배열·문자열 할당을 제거했습니다.
  - **Unity 생존·리소스·경로·수치 방어:** `TextFileDecoder` 스트림 해제, `ArtworkImageFinder`·`BgmInjector`·`BgmGameEndMonitor`·`PreviewAudioManager`·`BgaCrossfadePatch`·`RecordBlockPatch`·`JudgmentBarPatch`·`ArtWorkPatch`·`ArtworkUpdater`·`AutoPlayPatch`·`NoteSpeedChaosPatch`·`NoteSwayPatch`·`ResultSceneUpdaterPatch`·`GameHud`·`LazyFieldRef`·`ModLog`·`ErrorLogger`·`PathHelper`의 파괴 객체·비유한 수치·경로/예외 격리를 보강하고 단위 테스트를 706개 → 724개로 확충했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 724개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.78] - 2026-12-10

### 로깅 중복 제거 & 경로 조합 예외 방어 (99차 감사)
- **`ErrorLogger.BuildExceptionMessage` 통합:** `LogException`과 `LogWarning`에 중복되어 있던 예외 메시지 조립 로직을 단일 헬퍼 메서드로 추출했습니다.
- **`PathHelper.ResolveUserDataFolder` 경로 예외 방어:** `Path.Combine(gameFolder, "UserData")`를 `try-catch`로 감싸 잘못된 경로 문자가 들어와도 `null`을 안전하게 반환하도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 723개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.77] - 2026-12-10

### 리플렉션·로깅 예외 격리 (98차 감사)
- **`LazyFieldRef.TryResolve` 방어 보강:** 빈 필드명 입력 시 불필요한 `FieldRefAccess` 호출 없이 즉시 실패를 기록하고, `GameCompatibility.RecordRuntimeIssue` 호출을 `try-catch`로 감싸 보고서 기록 실패가 게임 경로로 전파되지 않도록 격리했습니다.
- **`ModLog` 태그·비교 보강:** `TagOf`가 빈 `[]` 태그를 반환하지 않도록 `end > 1`로 보강하고, `ShouldLogOnChange`의 문자열 비교에 `StringComparison.Ordinal`을 명시했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 721개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.76] - 2026-12-10

### HUD 경계값 & 비유한 수치 방어 (97차 감사)
- **`GameHud` 판정 범위·경고 비유한 방어:** `AreValidJudgeRanges` 헬퍼로 `NaN`/`Infinity`·0 이하·역순 판정 범위가 `RangeMs`를 오염시키지 않도록 막고, `ShowWarning`에도 빈 문자열·비유한 시간 조기 반환을 추가했습니다.
- **`HitHistory` 상한 보호:** `ReportHit`에서 `HitHistory`가 256개를 넘지 않도록 오래된 틱을 정리해 드로우 미호출 상태에서도 메모리가 무한 증가하지 않게 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 720개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.75] - 2026-12-10

### 결과 화면 경로 안전화 & 생존 가드 (96차 감사)
- **`ResultSceneUpdaterPatch` 경로·스프라이트·UI 생존 가드:** `QueueArtwork`의 파일 존재/경로 검사를 `PathHelper.GetExistingFullPathOrNull`로 통합하고, `cachedSprite != null && cachedSprite.texture != null` 및 비동기 콜백 시 `updater` 생존 가드를 추가했습니다.
- **UI 컴포넌트 `gameObject != null` 가드:** `InitializePreFadePostfix`·`ApplyDifficultyLevel`·`ApplyMusicNameText`에 `gameObject == null` 조기 반환을 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 719개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.74] - 2026-12-10

### 노트 속도/흔들림 생존 가드 & 수치 방어 (95차 감사)
- **`NoteSpeedChaosPatch`·`NoteSwayPatch` Unity 생존 가드:** `ReferenceEquals(__instance, null)`을 파괴된 Unity `Object`까지 감지하는 `__instance == null`로 전환하고, `NoteSwayPatch.ApplySway`에 `transform == null` 가드를 추가했습니다.
- **비유한 수치 방어 및 테스트화:** `ComputeMultiplier`·`ComputeSwayOffset` 순수 헬퍼를 추출해 `NaN`/`Infinity` 입력을 방어하고 단위 테스트 2건을 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 718개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.73] - 2026-12-10

### 아트워크 & 오토플레이 Unity 생존 가드 (94차 감사)
- **`ArtWorkPatch`·`ArtworkUpdater` 스프라이트/텍스처 생존 가드:** `customSprite != null && customSprite.texture != null` 확인으로 파괴된 텍스처를 가진 스프라이트가 UI에 전달되지 않도록 막고, `sceneUpdater.gameObject == null`·`artwork.gameObject == null` 가드를 보강했습니다.
- **`AutoPlayPatch` 생존 가드:** `createAllNote` 전처리에서 `__instance.gameObject == null`일 때 즉시 반환하도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 716개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.72] - 2026-12-10

### 세이브 차단 & 판정바 null/생존 가드 (93차 감사)
- **`RecordBlockPatch` Unity 생존 가드 & 슬롯 경계 테스트:** `InitializePreFadePatch.Finalizer`와 `ResultAnimPatch.Prefix`에 `__instance.gameObject != null` 검증을 추가하고 `HasRecordSlot` 경계값 테스트를 보강했습니다.
- **`JudgmentBarPatch` 인스턴스·생존 가드:** `ReportJudgment`에 `__instance == null` 조기 반환을 추가하고, `RefreshJudgeRanges`에 `manager.gameObject == null` 가드를 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 715개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.71] - 2026-12-10

### 프리뷰 볼륨 방어 & Unity 생존 가드 (92차 감사)
- **`PreviewAudioManager` 볼륨 방어 및 파괴 가드:** `TrySanitizePositiveVolume` 헬퍼로 `NaN`/`Infinity`/음수 음량이 `LastPreviewVolume`에 기록되지 않도록 방어하고, `RestoreMutedAudioSources`·`KeepMutedCoroutine`에 `source.gameObject == null` 가드를 추가했습니다.
- **`BgaCrossfadePatch.TryStopSwapCoroutine` 생존 가드:** `manager.gameObject == null` 검사를 추가해 파괴된 `cPlayMovieSceneManager`에 `StopCoroutine`을 호출하지 않도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 714개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.70] - 2026-12-10

### BGM 주입기 조기 반환 & Unity 생존 가드 (91차 감사)
- **`BgmInjector.TryInjectBgmCoroutine` 조기 반환 및 파괴 가드:** 이미 BGM이 주입됐거나 파일 경로가 비어 있으면 시도 횟수를 소모하지 않고 즉시 종료하며, 캐시된 `cBGMBeatManager`의 `gameObject == null` 여부를 확인해 파괴된 인스턴스를 재사용하지 않도록 보강했습니다.
- **`BgmGameEndMonitor` 생존 가드:** `GetLastNoteTime`과 `CountAllJudgeNumPatch`의 `Prefix`/`Finalizer`에서 `gameObject == null` 검사를 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 713개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.69] - 2026-12-10

### 리소스 해제 & Unity 객체 가드 (90차 감사)
- **`TextFileDecoder.Decode` 스트림 해제:** UTF-16/UTF-32 BOM 판별 분기에서 생성한 `MemoryStream`을 `using` 블록으로 감싸 결정적으로 해제되도록 개선했습니다.
- **`ArtworkImageFinder` Unity 생존/null 가드:** `IsCachedImageValid`에 `image.gameObject != null` 검증을 추가하고, `FindImageUnderSceneRoots`의 `rootObjects == null` 가드 및 `FindImageByScanningImages`의 `string.Equals` null 안전 비교를 적용했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 712개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.68] - 2026-12-10

### 파서 요약 할당 최적화 & 경로 방어 (89차 감사)
- **`BmsSummaryPrinter.AllStartNotesHaveEnd` 지연 할당:** 끝 노트가 비어 있을 때 `HashSet`·`EndNoteTimeLookup`을 생성하지 않고 즉시 판별하며, 정상 연결된 차트에서는 시간 버킷 조회기를 지연 생성(필요 시에만 초기화)하도록 최적화했습니다.
- **경로 예외 방어:** `SafeFileName`·`SafeFileNameWithoutExtension` 헬퍼로 잘못된 경로 문자나 빈 경로가 들어와도 요약 출력이 중단되지 않도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 711개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.67] - 2026-12-10

### BMS 파서 할당 최적화 & null 가드 (88차 감사)
- **`BmsLnObj` 할당 제거:** `DetectValues`의 `IndexOfAny` 구분자 배열을 정적 `SpaceOrTab` 필드로 캐시하고, `Marker.Apply`의 `RemoveAll(toRemove.Contains)`를 제자리 압축 루프로 대체해 델리게이트 할당을 없앴습니다.
- **`BmsStops` 가드 및 비교자 캐싱:** `Build`에 `tickOf`/`freqAt` null 조기 반환 가드를 추가하고, 정지 이벤트 정렬 비교자를 정적 `CompareStopByTick` 필드로 재사용했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 709개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.66] - 2026-12-10

### 핫패스 델리게이트 캐싱 & LINQ 완전 제거 (87차 감사)
- **`HoldNoteProcessor.MatchHoldNotes` 비교자 캐싱:** 레인별 끝 노트·시작 노트 정렬 시 매번 람다 델리게이트를 할당하던 것을 정적 `CompareByTick` 필드로 캐시해 재사용했습니다.
- **`GRC2` 본체 `System.Linq` 의존성 완전 제거:** `GameCompatibility`와 `SceneDetector`의 미사용 `using System.Linq;`를 제거하여 메인 모드 소스 전체에서 LINQ 의존성을 완전히 없앴습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 708개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.65] - 2026-12-10

### 헬퍼 LINQ 제거 & 경로 예외 방어 (86차 감사)
- **`CustomMusicIdAllocator` LINQ 제거:** `StripIniSection`의 `lines.ToList()`를 `new List<string>(lines)`로 대체하고 `System.Linq` 의존성을 제거했습니다.
- **`FallbackFontCandidates` LINQ 제거 및 예외 가드:** `Resolve`의 `Enumerable.Empty`·`Contains` LINQ 호출을 직접 null 체크 및 확장자 비교 헬퍼(`IsSupportedFontExtension`)로 대체해 `System.Linq` 의존성을 제거했으며, 시스템 폰트 `fileExists` 호출에도 예외 가드를 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 707개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.64] - 2026-12-10

### 문서 & 연속 감사 총괄 (85차 감사) — 71~85차 연속 감사 마무리
- **71~85차 연속 감사(`v0.9.50`~`v0.9.64`, 15회) 총괄 및 인수인계 최신화:**
  - **LINQ/할당 최적화:** `CustomMusicIdRegistry`, `GameSceneNames`, `FontFallback`, `SongInfoParser`, `CustomSeriesFilterPatch`, `BmsNoteConverter`, `AlbumManager`, `SceneDetector`, `CompatReport`, `MusicScrollViewHooks`, `BmsControlFlow`, `BmsLongNoteChannels`의 불필요한 LINQ·배열·문자열 할당을 제거했습니다.
  - **Unity 생존·리소스·경로 안전성 보강:** `FontFallback`, `BgaInjector`/`BgaBgmSyncManager`, `CustomBgmPlayer`/`BgmLoader`, `CustomAssetManager`/`PlaySceneArtworkInjector`, `SteamApiHijacker`/`SteamBuildInfo`, `GameCompatibility`, `SongTitleMarqueePatch`/`TextPatch`의 null/파괴 객체/빈 리소스/경로 가드를 보강했습니다.
  - **인수인계 문서 최신화:** `AGENTS.md`, `README.md`, `docs/handover/environment-and-hooks.md`, `docs/handover/session-notes.md`, `CHANGELOG.md`의 버전 및 감사 이력을 최신화했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.63] - 2026-12-10

### 안전성 & 문자열 조기 반환 보강 (84차 감사)
- **`SongTitleMarqueePatch` 인스턴스 null 가드:** `setDispMusicData` 후처리에서 `MusicNameText[__instance]` 접근 전에 `__instance == null` 조기 반환을 추가했습니다.
- **`TextPatch.ReplaceOriginalTitleSafely` 조기 반환 보강:** `value.Length < originalTitle.Length` 또는 `IndexOf(originalTitle) < 0`일 때 `Replace`·`StringBuilder`를 타지 않고 원본 문자열을 그대로 반환하도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.62] - 2026-12-10

### 파서 할당 최적화 (83차 감사)
- **`BmsControlFlow` 명령 매칭 할당 제거:** `TryCommand`·`IsBareCommand`에서 `"#" + name` 문자열을 매번 생성하던 것을 `string.Compare` 인덱스 비교로 대체하고, `TryParsePositive`의 구분자 배열을 정적 `SpaceOrTab`으로 캐시했습니다.
- **`BmsLongNoteChannels.BuildNotes` 할당 절감:** 결과 리스트 초기 용량을 `CellCount`로 지정하고 틱 정렬 비교자를 정적 `CompareCellByTick` 필드로 재사용했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.61] - 2026-12-10

### 성능 & 안전성 최적화 (82차 감사)
- **`MusicScrollViewHooks` LINQ 제거 및 세이브 슬롯 가드:** `GetOrAllocateIds`의 `.Values.Max()` LINQ 호출을 직접 `foreach` 루프로 대체하고 `System.Linq` 의존성을 제거했으며, `EnsureSaveSlots` 호출 전 `_lastMaxAssignedId >= 0` 가드를 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.60] - 2026-12-10

### 안전성 & 할당 최적화 (81차 감사)
- **`GameCompatibility.AdoptReport` null 가드:** `report == null`일 때 `NullReferenceException` 없이 조기 반환하도록 보강했습니다.
- **`CompatReport` 인코딩 캐싱 & 줄 파싱 할당 제거:** `TryWrite`/`TryRewrite`가 매번 `new UTF8Encoding(false)`를 생성하지 않고 정적 `Utf8NoBom`을 재사용하도록 바꾸고, `ParsePatchedMethodNames`의 `Split('\n')` 배열 할당을 `StringReader.ReadLine()` 스트리밍으로 대체했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.59] - 2026-12-10

### 오프라인 보존 & 경로 안전성 보강 (80차 감사)
- **`SteamApiHijacker.InitializePostfix` 경로 가드:** `Application.dataPath`나 상위 게임 폴더를 얻지 못했을 때 `Path.Combine` `ArgumentNullException` 없이 경고를 남기고 안전하게 반환하도록 보강했으며, 예외 로그 문구를 `{ex.Message}`로 일관화했습니다.
- **`SteamBuildInfo.ReadInstalledBuildId` 루트 경로 방어:** 구분자 제거 후 빈 문자열이 된 경우 `Directory.GetParent` 예외 없이 즉시 `null`을 반환하도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.58] - 2026-12-10

### 성능 & 안전성 최적화 (79차 감사)
- **`SceneDetector.ScanAndParseBmsFiles` 단일 패스화:** `albums.Values`를 LINQ `Count`·`Sum`으로 두 번 순회하던 것을 단일 `foreach` 루프로 합쳐 불필요한 열거·대리자 할당을 제거했습니다.
- **`SceneDetector.LogPatchedMethodCount` null 가드 & LINQ 제거:** `_harmonyInstance == null` 조기 반환을 추가하고 `.ToList()` 대신 `new List<MethodBase>(...)`를 사용했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.57] - 2026-12-10

### 리소스 안전성 & Unity 생존 가드 보강 (78차 감사)
- **`CustomAssetManager` 0 크기 텍스처 및 스프라이트 생성 실패 방어:** 비동기 아트워크 로드 시 `texture.width <= 0 || texture.height <= 0`이거나 `Sprite.Create`가 `null`을 돌려주면 미이양 `Texture2D`를 즉시 `Destroy`하고 실패 경로로 기록하도록 보강했습니다.
- **`PlaySceneArtworkInjector` Unity 생존 검사 정리:** `_cachedArtWorkImage.gameObject != null` 가드를 추가하고 중복 Unity truthiness 검사(`!= null && obj`)를 정리했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.56] - 2026-12-10

### 리소스 안전성 & 오디오 검증 보강 (77차 감사)
- **`CustomBgmPlayer.TryExtractAudioClip` 빈 클립 방어:** `samples <= 0` 또는 `length <= 0f`인 빈 프리뷰 클립을 즉시 `Destroy`하고 캐시에 넣지 않도록 수정했으며, `DownloadAndPlayBgmCoroutine`의 중복 `hideFlags` 설정을 정리했습니다.
- **`BgmLoader.GetFileSizeBytes` 존재 여부 조기 확인:** 파일이 없을 때 `FileInfo.Length` 접근으로 불필요한 `FileNotFoundException`이 발생하지 않도록 `!fileInfo.Exists` 조기 반환을 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.55] - 2026-12-10

### 안전성 & Unity 생존 검사 보강 (76차 감사)
- **`BgaBgmSyncManager` Unity 객체·인덱스 방어:** `Apply`와 `SetSpeed`에 `videoPlayer == null` 가드를 추가하고, `_lastSeekRealtime` 갱신 시 null·배열 범위 체크를 보강했습니다.
- **`BgaInjector` `gameObject` 생존 가드:** `FindActiveVideoPlayers`, `StartPreparedVideoPlayers`, `CollectPlayingVideoPlayers`에서 `vp.gameObject != null`을 확인한 뒤 이름·활성 상태에 접근하도록 보강했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.54] - 2026-12-10

### 성능 & 안전성 최적화 (75차 감사)
- **`AlbumManager` 지문·폴더 열거 LINQ 제거:** `ComputeFolderSignature`·`ComputeSingleFolderSignature`·`EnumerateAlbumFolders`의 `Where`/`OrderBy`/`ToArray`/`ToList` LINQ 체인을 `StableSort.SortInPlace`와 직접 루프로 대체해 대량 곡 스캔 시 할당을 줄였습니다.
- **`AlbumManager.MixText` null 가드:** null 문자열이 전달되어도 예외 없이 해시 구분자를 섞도록 방어했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.53] - 2026-12-10

### 안전성 & 할당 최적화 (74차 감사)
- **`BmsNoteConverter.CompareBySample` null 방어:** `NoteCreateData` 비교 시 null 요소가 들어와도 `NullReferenceException`이 나지 않도록 `ReferenceEquals`/null 가드를 추가했습니다.
- **`BmsNoteConverter` LINQ 제거:** `ChartConversionProbe`의 `Select(...).ToArray()`를 직접 배열 채우기로 대체하고 `System.Linq` 의존성을 제거했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.52] - 2026-12-10

### 성능 & 할당 최적화 (73차 감사)
- **`SongInfoParser` LINQ 제거:** 난이도 목록 파싱의 `Select`/`Where`/`ToList` 체인과 `FormatDifficultyNumbers`의 `Select`를 직접 루프 및 `StringBuilder`로 대체해 불필요한 이터레이터·문자열 할당을 줄였습니다.
- **`CustomSeriesFilterPatch.EnsureCustomButton` LINQ 제거:** `FirstOrDefault` 대리자 호출을 인덱스 루프로 대체했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.51] - 2026-12-10

### 성능 & 안전성 최적화 (72차 감사)
- **`FontFallback` LINQ 제거 및 Unity 생존 가드 추가:** `GetLoadedGameFonts`·`LogCoverageDiagnostics`·초기화 로그에서 `Select`/`Where`/`SelectMany`/`ToList` LINQ 할당을 제거하고 `StringBuilder` 헬퍼(`FormatFontNames`·`FormatLoadedGameFonts`)와 직접 루프로 대체했습니다.
- **파괴된 폰트 객체 방어:** `AttachToLoadedFontAssets` 및 로그 포맷팅 시 `font == null`(Unity 파괴 객체 포함) 가드를 추가했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.50] - 2026-12-10

### 성능 & 할당 최적화 (71차 감사)
- **`CustomMusicIdRegistry` LINQ 제거:** `Start`·`DefinedValues`의 LINQ 체인(`Where`/`DefaultIfEmpty`/`Max`, `Cast`/`Select`)을 직접 루프로 대체하고, 레거시 폴더 비어 있음 확인 시 `Directory.GetFileSystemEntries(...).Any()` 대신 `Directory.EnumerateFileSystemEntries`를 사용해 불필요한 배열 할당을 제거했습니다.
- **`GameSceneNames.FindMissing` 단일 패스화:** `Enumerable.Empty`·`Where`·`Any` LINQ 체인을 제거하고 `buildSceneNames`를 한 번만 순회하면서 누락된 씬과 `MusicSelectScene*` 존재 여부를 함께 판별하도록 개선했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.49] - 2026-12-10

### 안전성 & 할당 최적화 (70차 감사)
- **`CustomSeriesFilterPatch.ReplaceWith` null/동일 참조 가드:** `target`·`items` null 방어와 동일 참조 조기 반환을 추가하고 `.ToList()` 대신 `new List<>(items)`를 사용했습니다.
- **`AlbumManager` 스캔 캐시 정리 LINQ 제거:** 사라진 폴더 키 정리에서 `.Where(...).ToList()`를 직접 루프로 대체했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.48] - 2026-12-10

### 성능 & 할당 최적화 (69차 감사)
- **`AlbumManager.GetAlbumsSortedByKey` LINQ 정렬 제거:** `_albums.OrderBy(...).ToList()`를 `List.Sort`로 대체해 앨범 목록 정렬 시 불필요한 LINQ 할당을 줄였습니다.
- **`FontFallback` 진단 로그 정렬 최적화:** `byFont.OrderBy(...)` 대신 `List.Sort`를 사용하도록 개선했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.47] - 2026-12-10

### 성능 & 할당 최적화 (68차 감사)
- **`TextMarquee` 프레임당 TMP 프로퍼티 중복 조회 제거:** `LateUpdate()`에서 `_text.text`를 매 프레임 두 번 읽던 것을 지역 변수 한 번으로 줄이고, `OnDisable()`의 `Restore()` 호출 전 `_text != null` 가드를 추가했습니다.
- **`CustomMusicIdAllocator.Allocate` LINQ 제거:** `OrderBy`/`ThenBy`/`Where`/`Distinct` LINQ 체인을 `List.Sort`와 `HashSet` 기반 단일 패스로 바꿔 곡 스캔 시 할당과 이터레이터 오버헤드를 줄였습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.46] - 2026-12-10

### 안전성 & 방어 보강 (67차 감사)
- **`NoteArrayHooks.InjectBmsNotes` 인스턴스 null 방어:** `cFairyModeNotesManager` 인스턴스가 null이면 변환·대입 전에 조기 반환합니다.
- **`BgmFinishTimeManager.SetFinishTime` 비유한 길이 방어:** `newBgmLength`가 `NaN`·`Infinity`·음수일 때 `0f`로 보정해 `Math.Max` 결과가 오염되지 않도록 했습니다.

### 검증
- 게임 PC에서 Release 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.45] - 2026-12-09

### 문서 (66차 감사, R42) — 52~66차 연속 감사 정리
- **옛 문서의 깨진 링크 14개를 고치고 링크 검사에 넣었습니다:** `GRC 리드미/archive`의 소스 파일 링크를 그 폴더 기준으로 고쳤고, 지워진 파일 2개는 "(삭제됨)"으로 표시했습니다.
- **인수인계 문서 최신화:** 52~65차에서 생긴 작업 규칙을 AGENTS.md 상시 규칙 7, 다음 작업자 메모, 실패 이력, 설계 의도, 빌드·릴리스 문서에 옮겼습니다. 규칙은 보고서 키와 가이드 표, 테스트 독립 실행, CRLF 파일 편집입니다. 인게임 확인 목록에 ⑨~⑫를 더했습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 706개 통과. **인게임 실행은 하지 않았습니다**(52~66차 모두 같음 — 인게임 확인 목록은 `docs/handover/session-notes.md` 7.1).

## [0.9.44] - 2026-12-09

### 도구 (65차 감사, R41)
- **버전 점검(`tools\check_game_version.ps1`)이 보고서 목록을 몇 줄 잘랐는지 알립니다:** 마지막 게임 실행 보고서의 `[문제]`·`[실행 중]`을 앞 5줄만 보여 주던 것에 `… 외 n건(전체: 보고서 경로)`을 붙입니다. `[실행 중]` 아래에는 업데이트 가이드의 항목 표 위치를 안내합니다.
- 매 프레임 경로(씬 감지 `OnUpdate`·`OnGUI`, HUD, 일시정지 입력)와 로그 억제 사전의 크기를 다시 확인했습니다(고칠 것 없음).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 702개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.43] - 2026-12-09

### 테스트 (64차 감사, R40)
- **테스트가 실행 순서에 기대지 않습니다:** 게임 어셈블리 해석기를 테스트 DLL의 모듈 초기화로 옮겼습니다. 예전에는 일부 테스트 클래스만 골라 실행하면(`--filter`) 게임 형식을 못 읽어 실패했습니다.
- **전체 테스트 시간 14초 → 7초:** 퍼즈 테스트(차트 3000개)를 시드로 미리 만든 차트에 대해 병렬로 돌립니다. 변환이 스레드마다 격리되는지도 무작위 차트로 함께 검증됩니다. 측정해 보니 파서·변환기는 병목이 아니었습니다(차트당 약 2.7ms, 실제 곡 4,500노트 14ms).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 699개 통과. 테스트 파일마다 따로 실행해도 통과함을 확인했습니다. **인게임 실행은 하지 않았습니다.**

## [0.9.42] - 2026-12-09

### 문서 (63차 감사, R39)
- **업데이트 가이드에 보고서 `[실행 중]` 항목 표를 넣었습니다:** 플레이 중 저하 항목(키 12개와 `field:`·`exception:` 접두사)마다 보고서 문구, 뜻, 고칠 곳을 적었습니다. 코드에 키를 더하거나 지우면 표도 고치도록 테스트가 양쪽으로 대조합니다.
- **HOOK_MAP이 기대 패치 메서드 47개를 모두 다루는지 테스트로 고정했습니다**(지금은 전부 있음).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 694개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.41] - 2026-12-09

### 도구 (62차 감사, R38)
- **릴리스 스크립트가 중간에 멈춰도 다시 실행하면 이어서 게시합니다:** 태그를 푸시한 뒤 GitHub 릴리스 생성이 실패한 경우, 태그가 지금 커밋을 가리키고 릴리스가 아직 없으면 태그 만들기만 건너뜁니다(예전에는 "태그가 이미 있음"에서 막힘).
- **곡 점검(`tools\check_songs.ps1`)이 PNG/JPG가 아닌 아트워크 이미지를 알립니다:** 모드처럼 확장자가 아니라 파일 내용으로 가립니다. 스크립트가 고르는 확장자가 모드와 같은지도 테스트가 대조합니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 690개 통과. 릴리스 존재 판별은 실제 `gh`로 확인했습니다. **인게임 실행은 하지 않았습니다.**

## [0.9.40] - 2026-12-09

### 업데이트 내성 (61차 감사, R37)
- **커스텀 MusicID가 모자라 곡을 건너뛰면 호환성 보고서에 남깁니다:** 범위는 게임의 원본 곡 수와 `UNIQUE_TOP`에서 계산하므로, 게임 업데이트로 범위가 줄어 곡이 목록에서 사라지면 `compat_report.txt`의 `[실행 중]`에 건너뛴 곡(앞 10곡)과 함께 보입니다.
- **시작 확인 팝업이 빌려 쓸 원본 곡을 못 찾으면 보고서에 남깁니다:** 곡 목록 주입이 템플릿 곡을 등록하지 못한 신호라 로그 한 줄로는 놓치기 쉬웠습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 686개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.39] - 2026-12-09

### 병목 (60차 감사, R36)
- **깨진 아트워크를 다시 읽지 않습니다:** 해석할 수 없는 이미지(PNG/JPG가 아니거나 깨진 파일)는 처음 한 번만 경고하고, 파일을 고칠 때까지 곡을 고를 때마다 디스크에서 다시 읽고 디코딩하던 것을 멈춥니다. 플레이 씬 진입 때의 해석 실패에도 경고가 생겼습니다(예전에는 로그 없음).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 683개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.38] - 2026-12-09

### 업데이트 내성 (59차 감사, R35)
- **fallback 글꼴을 하나도 못 만들면 보고서에:** 커스텀 곡 정보의 □를 막는 대체 글꼴을 하나도 만들지 못하면(TextMeshPro가 바뀐 신호일 수 있음) `compat_report.txt`의 `[실행 중]` 절에 남깁니다. 후보 파일이 없는 경우와 후보를 모두 못 만든 경우를 나눠 적습니다.
- TMP 설정이 없을 때의 경고가 씬마다 반복되지 않습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 679개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.37] - 2026-12-09

### 병목·업데이트 내성 (58차 감사, R34)
- **해석할 수 없는 BGM을 다시 읽지 않습니다:** 파일이 없거나 오디오를 해석하지 못하거나 빈 클립이면 같은 파일을 최대 10번 다시 읽고 디코딩하던 것을 바로 멈춥니다. 곡 종료 감시도 15초를 기다리지 않고 원본 종료 시각으로 넘어갑니다. 해석 실패에는 형식·파일 손상을 확인하라는 경고가 생겼습니다(예전에는 로그 없음).
- **넣은 BGM이 안 먹으면 보고서에:** BGM을 넣은 뒤 게임이 그 클립을 돌려주지 않으면(게임 업데이트로 BGM 처리 방식이 바뀐 신호) `compat_report.txt`의 `[실행 중]` 절에 남깁니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 675개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.36] - 2026-12-09

### 안정성 (57차 감사, R33)
- **저장 도중의 설정 파일을 반영하지 않습니다:** `savecustomkey/config.txt`를 에디터가 저장하는 순간에 읽으면 일부 키가 기본값으로 돌아갈 수 있었습니다. 이제 읽기 전후 파일 수정 시각이 다르면 이전 값을 유지하고 다음 씬에서 다시 읽습니다.
- **오타 난 키에 가까운 키를 알려 줍니다:** `AutoPaly=1`처럼 쓰면 "AutoPlay을(를) 쓰려던 것이면 이름을 고치세요"를 함께 남깁니다(대소문자·밑줄·공백 무시, 두 글자까지 틀린 것).
- `NoteSpeedChaosMin`이 `NoteSpeedChaosMax`보다 크면 둘을 바꿔 쓴다고 알립니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 670개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.35] - 2026-12-09

### 업데이트 내성 (56차 감사, R32)
- **DLC 폴더 등록이 실행마다 같습니다:** `DataAddon` 아래 번호 폴더를 번호 순으로, 같은 번호(`7`과 `007`)면 게임이 쓰는 이름을 골라 등록합니다. 예전에는 폴더 나열 순서에 따라 어느 것이 남을지 정해져 있지 않았습니다.
- **DLC를 하나도 등록하지 못하면 보고서에:** `DataAddon` 폴더가 없거나 번호 폴더가 없으면 `compat_report.txt`의 `[실행 중]` 절에 남깁니다(게임 업데이트로 DLC 폴더가 옮겨져도 이렇게 보입니다). 시작 로그에 `DLC n개 등록: …` 한 줄이 생겼습니다.
- `{ex}`로 예외를 통째로 남기던 로그도 예외 객체를 넘겨, 사라진 게임 멤버 예외면 보고서에 남깁니다. 같은 빈틈을 막는 소스 규칙 테스트와, 게임 사본의 DLC 폴더가 게임 DLC 목록 안인지 보는 테스트를 넣었습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 650개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.34] - 2026-12-09

### 버그 수정 (55차 감사, R31)
- **페어리 끝이 시작보다 이른 짝을 더 이상 만들지 않습니다:** 같은 레인에서 페어리 끝(1A/1B)이 시작(11~18)보다 조금(시간 오차 0.02~0.15초 안) 앞에 있고 뒤에 다른 끝이 없으면, 그 끝을 시작과 짝지어 게임에 "끝이 시작보다 이른" 페어리를 넘겼습니다. 이제 이런 짝은 만들지 않고, 짝 없는 페어리로 남아 주입이 취소됩니다(뒤에 올바른 끝이 있으면 그 끝과 짝지어집니다).
- **변환기 마지막 방어선:** 끝이 시작보다 이른 홀드·페어리가 남으면 끝 없는 노트처럼 주입을 취소하고 오류를 남깁니다.

### 테스트 (F6)
- 무작위 BMS 3000개로 파싱·변환 전체를 두들기는 퍼즈 테스트를 넣었습니다(극단 BPM, `#STOP`·`#LNOBJ`·`#RANDOM`·`#SWITCH`, 이상한 채널·값). 위 버그는 이 테스트가 찾았습니다.
- 파싱·변환 시간은 노트 수에 비례해(약 4,500노트에 14ms 안팎) 손볼 병목이 없었습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 643개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.33] - 2026-12-09

### 업데이트 내성 (54차 감사, R30b)
- **훅·주입 코드의 모든 catch가 예외 객체를 넘깁니다:** 약 70곳의 로그 호출이 문구(`ex.Message`)만 남기던 것을 `ModLog.Warning(message, ex)`·`ModLog.Error(message, ex)`·`ModLog.WarningThrottled(key, message, ex)`로 바꿨습니다. 로그 내용은 같고, 예외가 사라진 게임 멤버(`MissingMethodException` 등)면 `compat_report.txt`의 `[실행 중]` 절에도 한 번 남습니다(53차는 `ErrorLogger`를 거치는 곳만 기록했음).
- **필터 창 구조 변경 기록:** 곡 선택 필터 창의 시리즈 줄 버튼 구조가 달라 "커스텀 곡" 버튼을 붙이지 못하면 보고서에도 남깁니다.
- 같은 빈틈이 다시 생기지 않게 소스 규칙 테스트를 넣었습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 637개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.32] - 2026-12-09

### 업데이트 내성 (53차 감사, R30)
- **사라진 게임 멤버 예외를 보고서에:** 훅 안에서 잡힌 `MissingMethodException`·`MissingFieldException`·`TypeLoadException`(감싼 예외 안에 있어도)을 `UserData/GRC2/compat_report.txt`의 `[실행 중]` 절에 위치별로 한 번 남깁니다. 예전에는 로그에만 있어, 게임 업데이트 당일 `tools\check_game_version.ps1`이 "통과"로 보였습니다.
- **이름으로 찾는 대상을 못 찾으면 보고서에:** 플레이 씬 `ArtWork` 이미지, BGA용 `VideoPlayer`, BGM용 `cBGMBeatManager`를 끝내 못 찾은 경우도 기록합니다. BGM은 매니저는 있는데 파일만 못 읽은 경우를 따로 안내합니다(보고서에는 넣지 않음).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 627개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.31] - 2026-12-09

### 업데이트 내성 (52차 감사, R29)
- **빠진 훅을 이름으로 알려 줍니다:** 시작 점검이 실제로 패치된 게임 메서드를 검증 빌드의 훅 47개 목록(`GameCompatibility.ExpectedPatchedMethods`)과 비교해, 빠진 것을 `[호환성] 패치되지 않은 훅 대상 n개: cFoo.bar, …`처럼 이름으로 적습니다. 예전에는 "47개보다 n개 적다"만 나와 어느 기능이 꺼졌는지 로그와 HOOK_MAP을 손으로 대조해야 했고, 개수가 같은 채 이름만 바뀐 경우는 통과였습니다.
- **보고서에 실제 훅 이름:** `UserData/GRC2/compat_report.txt` 맨 끝에 `[패치된 메서드]` 절이 생겨, 업데이트 뒤 직전 실행 보고서(`compat_report.prev.txt`)와 나란히 비교할 수 있습니다.
- `CompatReport`의 겹쳐 붙은 문서 주석을 바로잡고, 같은 실수를 막는 소스 규칙 테스트를 넣었습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 618개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.30] - 2026-12-07

### 총괄 및 인수인계 최신화 (51차 감사, 42~51차 10회 연속 감사 완주)
- **42~51차(v0.9.21~v0.9.30) 10회 감사 시리즈 총괄:**
  - 업데이트 내성·진단: `compat_report.txt` 시작 보고서 및 패치 수 기대값(47개, 42차), 실행 중 호환성 경고 기록(44차), 문서-코드 심볼 대조(46차).
  - 성능·곡 점검: 1000곡 규모 스캔 중복 I/O 제거(43차), `tools/check_songs.ps1`·48kHz 샘플레이트 HUD 경고(45차).
  - 안정성·안전성: 모든 Harmony 패치 IL 예외 격리 전수 보강(47차), 임시 폰트/텍스처/프리뷰 클립·경계 조건 안전성 개선(48차), BGA 동기화 `NaN` 방어·차트 후처리 폴백·오프라인 언어 매핑 정규화(49차), `README.md` 소스 수 정합성 자동화 및 도구/스크립트/로깅 커버리지 보강(50차).
- **인수인계 문서 최종 최신화:** `AGENTS.md`, `docs/handover/session-notes.md`, `docs/handover/environment-and-hooks.md`, `README.md`를 `v0.9.30` 기준으로 최종 동기화했습니다.
- 모드 런타임 동작 변경 없음.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 610개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.29] - 2026-12-07

### 도구·문서 정합성·테스트 커버리지 (50차 감사)
- **소스 파일 수 정합성 복구 및 자동 검증:** `README.md`의 오래된 C# 소스 파일 수(`GRC2` 77개, `GRC2.Tests` 43개)를 실제(`GRC2` 83개, `GRC2.Tests` 71개)로 현행화하고, `AuditRound50Tests.Readme_SourceFileCounts_MatchActualCsFiles`가 항상 대조하도록 고정했습니다.
- **도구·스크립트 일괄 점검:** `tools/` 아래 모든 PowerShell 스크립트(`.ps1`)의 구문 검증, Python 스캔 스크립트(`method_length_scan.py`, `cs_outline.py`), `CsSymbolTool` Release 빌드 및 `check_songs.ps1` 점검을 확인했습니다.
- **로깅 유틸리티 커버리지 보강:** `ModLog.ShouldLogThrottled`·`ShouldLogOnChange` 및 `ErrorLogger`의 null/중첩 예외 처리 단위 테스트를 추가했습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 610개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.28] - 2026-12-07

### 차트·BGA·오프라인 보존 (49차 감사)
- **BGA 동기화 안정화:** `BgaSyncPolicy.Decide`에서 `secondsSinceSeek`가 `NaN`일 때 안정화 대기를 건너뛰고 즉시 Seek하던 문제를 막았고, `BgaBgmSyncManager.ReadCurrentBgmTime`에 `_bgmAudioSource` null 가드를 추가했습니다.
- **차트 변환 후처리 폴백 보강:** `BmsNoteConverter.ConvertBmsNotesToNoteCreateData`의 후처리 예외 폴백이 마지막 원소가 null일 때도 뒤에서부터 유효한 마지막 노트를 찾아 `isLast`를 표시합니다.
- **오프라인 언어 매핑 견고성:** `SteamLanguage.FromCulture`가 ISO 언어 코드의 대소문자 차이에도 일관되게 Steam 언어 이름을 반환하도록 정규화했습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 606개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.27] - 2026-12-07

### 리소스·파일 I/O·메모리 안전성 (48차 감사)
- **임시 폰트 파일 정리 보장:** `BundledFonts`가 내장 폰트/라이선스를 꺼내는 도중 예외가 발생해도 `.tmp` 임시 파일이 남지 않도록 `finally`에서 정리합니다.
- **아트워크 텍스처 누수 및 요청 정리 보강:** `CustomAssetManager.LoadCustomArtwork`에서 `LoadImage` 이후 단계가 실패해도 미이양 `Texture2D`를 `Destroy`하도록 보강했고, 캐시 미스 시 불필요한 제거 호출을 줄였습니다.
- **프리뷰 BGM 캐시 축출 안전성:** `CustomBgmPlayer`의 중복 캐시 축출 로직을 `DestroyClipSafely`로 통합하고, 현재 재생 중인 `AudioClip`을 파괴하기 전에 `Stop()`을 먼저 호출하도록 개선했습니다.
- **경계 조건 가드:** `BgmLoader` 요청 생성 실패 시 `Dispose()` 예외 격리, `CustomKeySettings.Initialize`·`PathHelper.ResolveUserDataFolder`의 공백/null 경로 방어를 추가했습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 600개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.26] - 2026-12-07

### 안정성 (47차 감사)
- **모든 Harmony 패치 메서드 예외 격리 전수 점검·보강:** 판정 강제(`JudgePerfectPatch`), 오토플레이(`AutoPlayPatch`), 스팀/DLC 우회(`SteamApiHijacker`), 속도 무작위(`NoteSpeedChaosPatch`), 결과 화면(`ResultSceneUpdaterPatch`) 등 `try-catch`가 비어 있거나 조건 평가가 `try` 바깥에 있던 패치 진입점을 모두 `try-catch` 안으로 넣어, 패치 내부 예외가 게임 본체로 전파되지 않도록 막았습니다.
- **팝업 코루틴 정리 안전성 개선:** `GameFlowHooks.RestoreMusicIdAfterPopupCoroutine`의 `finally`에서 `original.Dispose()`가 예외를 던져도 임시 치환한 `mCurentMusicId` 복원 로직이 건너뛰어지지 않도록 격리했습니다.
- **IL 전수 검증 테스트 추가:** `AuditRound47Tests.AllHarmonyPatchMethods_HaveExceptionIsolation`이 모든 Harmony `Prefix`/`Postfix`/`Finalizer`의 예외 격리 여부를 자동으로 검증합니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 594개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.25] - 2026-12-07

### 문서 (46차 감사)
- **문서가 가리키는 코드 이름을 자동으로 실제 코드와 대조합니다(DOC1).** 설명·인수인계 문서에 적힌 `클래스.멤버` 이름이 모드나 게임에 실제로 있는지 테스트가 확인합니다. 처음 대조에서 바뀌거나 지워진 이름 9곳을 찾아 고쳤습니다. 게임이 업데이트되어 문서에 적힌 게임 메서드가 사라져도 이 테스트가 알려 줍니다.
- 모드 동작은 바뀌지 않았습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 590개 통과. **인게임 실행은 하지 않았습니다**(코드 동작 변경 없음).

## [0.9.24] - 2026-12-07

### 곡 점검 (45차 감사)
- **곡 폴더를 게임 없이 점검하는 `tools/check_songs.ps1`을 추가했습니다(T1).** 곡마다 모드가 실제로 쓸 BMS·BGM·BGA·이미지·정보 파일과 BGM 샘플레이트를 보여 주고, 48kHz가 아닌 BGM(노트가 점점 밀림)이나 UTF-8이 아닌 `info.txt`(제목이 깨짐)를 `[문제]`로 알려 줍니다. 파일은 바꾸지 않습니다.
- **48kHz가 아닌 BGM이면 플레이 화면 위쪽에도 경고가 뜹니다(B1b).** 예: "BGM이 44100Hz라 노트가 약 8.8% 늦게 옵니다 - 48000Hz로 다시 저장하세요". 지금까지는 로그에만 있었습니다. 게임이 48000Hz를 고정으로 쓰므로 BGM 파일을 다시 저장해야 합니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 585개 통과, 실제 곡 폴더 5곡 점검 결과 문제 0건. **인게임 실행은 하지 않았습니다.**

## [0.9.23] - 2026-12-07

### 업데이트 내성 (44차 감사)
- **플레이 중에야 드러나는 호환성 저하도 보고서에 남깁니다(R28).** 게임이 업데이트되면 일부 실패는 시작 점검을 통과하고 곡을 칠 때에야 나타납니다(게임 필드를 처음 쓸 때 못 찾음, BGA가 게임의 BGM 매니저 대신 이름으로 오디오를 고름, 글꼴 대체 필드 없음). 이제 이런 경고가 `UserData/GRC2/compat_report.txt`의 `[실행 중]` 절에 한 번씩 기록되고, `tools/check_game_version.ps1`이 게임을 켜지 않고 보여 줍니다.
- 정상 환경에서는 아무것도 기록하지 않으며 동작도 같습니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 568개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.22] - 2026-12-07

### 병목 (43차 감사)
- **곡이 많을 때 시작·곡 선택 진입이 빨라졌습니다(P43).** 곡 폴더 1000개로 처음 측정해 보니, hwa가 바뀌었는지 확인하는 지문 계산과 곡 목록 스캔이 같은 폴더를 두 번 열거했고, 곡 정보 파일마다 존재 확인을 한 번 더 했습니다. 지문 계산이 모은 파일 목록을 스캔이 그대로 쓰고, 존재 확인을 없앴습니다(1000곡 기준 약 200ms 절약). 결과는 같습니다(실제 곡 폴더 골든 비교).
- 실제 5곡 환경에서는 차트 파싱·노트 변환·재스캔이 모두 수 ms라 체감할 병목은 없었습니다.

### 정리
- `tools/release.ps1`이 `dist` 폴더에 이번 버전의 릴리즈 노트 초안만 남깁니다(지난 노트는 GitHub 릴리즈에 있음).

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 558개 통과(300곡 규모 테스트 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.21] - 2026-12-07

### 업데이트 내성 (42차 감사)
- **시작 점검 보고서 파일(R27):** 모드가 게임을 켤 때마다 시작 호환성 점검 결과(판정, 설치된 Steam Build·MVID·Unity·MelonLoader, 계약 수, 실제·기대 패치 메서드 수, 문제 목록)를 `UserData/GRC2/compat_report.txt`에 남깁니다(직전 실행은 `compat_report.prev.txt`). 지금까지는 `Latest.log`에만 있어 다음 실행이 덮어쓰면 사라졌습니다.
- **패치 수 기대값(R27):** 실제로 패치된 게임 메서드가 검증 빌드의 47개보다 적으면 시작 점검이 문제로 셉니다. 훅 대상이 조용히 빠져도 "점검 통과"가 찍히던 빈틈을 막습니다.
- **`tools/check_game_version.ps1`:** 게임을 켜지 않고도 마지막 게임 실행의 점검 결과를 보여 줍니다(`[참고] 마지막 게임 실행 … 통과` / `[주의] … 문제 n건`).

### 수정
- `check_game_version.ps1`에서 스팀 설치본이 업데이트됐을 때 새 Build ID가 빈칸으로 나오던 문제(PowerShell이 `$steamBuild로`의 한글까지 변수 이름으로 읽음). 모든 스크립트에서 같은 모양을 막는 테스트를 넣었습니다.
- `UserData` 경로를 구하던 코드 세 벌을 하나로 모았고, 결과 화면 진단 캡처는 경로를 정하지 못하면 예외 대신 건너뜁니다.

### 검증
- 게임 PC에서 빌드(경고 0)·단위 테스트 547개 통과. **인게임 실행은 하지 않았습니다.**

## [0.9.20] - 2026-12-07

### 업데이트 내성 (41차 감사)
- **릴리즈 노트에 검증한 게임 버전(R26):** `tools/release.ps1`이 릴리즈 노트에 "검증한 게임 버전"(Steam Build·Assembly-CSharp MVID·Unity·MelonLoader, `GameCompatibility` 기준 값)과 릴리즈를 만든 PC의 점검 결과를 적습니다. 게임이 업데이트됐을 때 이 DLL이 어느 빌드용인지 릴리즈 페이지에서 알 수 있습니다.
- **기준 빌드와 다르면 게시하지 않음(R26):** `-Publish`일 때 `check_game_version.ps1`이 "다름"이면 빌드 전에 멈춥니다. 기준 값을 새 빌드로 갱신하지 않고 게시해 노트가 사실과 달라지는 것을 막습니다(게시하지 않는 로컬 실행은 예전처럼 경고만).
- **업데이트 당일 분기 리허설(R26):** `AuditRound41Tests`가 가짜 게임 폴더로 `check_game_version.ps1`을 실제로 실행해 Build ID·MVID·MelonLoader·Unity "다름"과 종료 코드 1, 파일 없음 종료 코드 2를 확인하고, 임시 폴더에 복사한 `release.ps1`이 버전 불일치에서 산출물 전에 멈추는지 봅니다. 지금까지 이 분기들은 한 번도 실행된 적이 없었습니다.

### 문서
- 인수인계 세션 노트 7.1에 10회 반복 감사(32~41차)의 다음 인게임 확인 목록을 모았습니다. 업데이트 대응 가이드·빌드·릴리스 문서에 게시 차단을 적었습니다.
- 모드 코드 변경 없음. 테스트 531개.

## [0.9.19] - 2026-12-07

### 문서·테스트 (40차 감사)
- **인수인계 세션 노트 재구성(F5):** `docs/handover/session-notes.md`를 내용 손실 없이 `7.1 상시 메모`(작업 전 확인·테스트 수·릴리스·운영 메모) → `7.2 회차별 기록(최신이 위)` → `7.3 옛 인게임 확인 기록` → `감사 이력 개관(예전 머리말 원문)` 순서로 다시 놓았습니다. 문서 맨 위의 5천 자 넘는 한 줄 머리말은 맨 아래로 옮겼고, 분리 전 절 번호("1절"·"3절")에는 해당 문서 링크를 붙였습니다. 릴리스 안내를 `release.ps1 -Publish -Deploy`로 고쳤습니다.
- **문서 신선도 테스트(F5):** `AuditRound40Tests`가 AGENTS.md·README.md·환경 문서 타임라인·CHANGELOG 최상단 버전과 AssemblyInfo, session-notes 7.2 맨 위 항목과 현재 버전, "게임 PC 기준 n개"와 실제 테스트 수(리플렉션으로 [Fact]·[InlineData] 셈), "필드·상수·씬 n개"와 `GameCompatibility` 계약 수를 대조합니다. 손으로 고치던 숫자를 빠뜨리면 릴리스 테스트 단계에서 멈춥니다.
- `docs/handover/build-and-release.md`에 버전을 올릴 때 같이 고칠 자리를, AGENTS.md 문서 라우팅 표에 새 절 구성을 적었습니다.
- 모드 코드 변경 없음. 테스트 526개.

## [0.9.18] - 2026-12-07

### 업데이트 대비: 대체 경로 드러내기 (39차 감사)

- **BGA 동기화가 게임의 BGM 매니저를 못 찾을 때 엉뚱한 오디오에 맞추지 않습니다 (R25).** 게임 업데이트로 BGM 매니저(`cBGMBeatManager`)를 못 쓰게 되면 씬의 오디오 소스를 점수로 고르는데, 지금까지는 재생하지 않고 이름도 없는 소스까지 골라 BGA를 멈춘 소리에 맞출 수 있었고 로그도 없었습니다. 이제 재생 중이거나 BGM다운 이름인 소스만 고르고, 없으면 BGA를 멈춘 채 다시 찾습니다. 어떤 소스를 골랐는지(또는 없는지) 씬마다 한 번 로그로 남깁니다.
- 글꼴 대체(fallback)에 쓰는 TextMeshPro 필드를 찾지 못하면 이제 경고합니다(예전에는 조용히 다른 방식으로 넘어감).
- 평소(게임 매니저가 있을 때) 동작은 같습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 520개 통과(점수 표·최소 점수·동점·거부·TMP 경고·문서 12개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.17] - 2026-12-07

### 릴리스 도구 (38차 감사)

- **`tools\release.ps1 -Deploy`가 게임 `Mods`에 DLL을 넣고 확인까지 합니다 (R24).** 지금까지는 게시 뒤 `Mods\GRC2.dll`에 손으로 복사하고 해시를 따로 비교했습니다. 이제 `-Deploy`가 게시가 끝난 뒤(게시하지 않으면 빌드 직후) DLL을 복사하고 SHA256과 파일 버전이 같은지 확인합니다. 게임이 켜져 있으면 DLL이 잠겨 있으므로 복사하지 않고 알려 줍니다(게시는 먼저 끝남).
- 릴리스 스크립트의 PowerShell 구문 오류를 테스트가 미리 잡습니다.
- 모드 동작은 v0.9.16과 같습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 508개 통과(스위치·검사 문구·호출 순서·스크립트 구문·문서 4개 추가). `-Deploy`는 hwa 사본으로 실제 실행해 해시·버전 확인을, 게임 실행 감지는 가짜 프로세스로 확인했습니다. **인게임 실행은 하지 않았습니다.**

## [0.9.16] - 2026-12-07

### 곡 폴더 다시 읽기 줄이기 (37차 감사)

- **hwa에서 곡 하나를 추가·수정하면 그 곡 폴더만 다시 읽습니다 (P42).** 지금까지는 곡 선택 화면에 들어올 때 hwa가 조금이라도 바뀌면 모든 곡 폴더의 `info.txt`·BMS 헤더를 다시 읽고, 차트 파싱 캐시도 모두 비워 지금 곡까지 다시 파싱했습니다. 이제 폴더마다 지문(파일 이름·크기·수정 시각)을 따로 기억해 바뀌지 않은 폴더는 지난 결과를 그대로 쓰고, 캐시도 바뀐 폴더 것만 버립니다. 곡이 많을수록 곡 선택 화면 진입이 가벼워집니다.
- 게임 시작 때는 지문을 먼저 구한 뒤 스캔해, 스캔 도중 바뀐 파일도 다음 진입 때 놓치지 않습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 504개 통과(폴더별 지문·한 폴더만 바뀜·바뀐 폴더만 다시 읽기·예전 방식·사라진 폴더·다시 쓴 결과 대조·문서 6개 추가). 곡이 수천 개인 hwa로 시간을 재지는 않았습니다. **인게임 실행은 하지 않았습니다.**

## [0.9.15] - 2026-12-07

### 설정 파일 다루기 (36차 감사)

- **`config.txt` 값 뒤에 줄 끝 주석을 달 수 있습니다 (H3b).** 지금까지는 `AutoPlay=1 # 연습용`처럼 쓰면 값 전체가 알 수 없는 값이 되어 기본값으로 돌아갔습니다. 이제 공백 뒤의 `#`·`//`부터는 주석으로 떼어 냅니다. `//`로 시작하는 줄도 주석입니다.
- 같은 키가 여러 번 있으면 마지막 값을 쓰고 경고합니다(예전에는 말없이 마지막 값).
- 이전 버전이 만든 설정 파일에 새 키가 빠져 있으면 어떤 키가 기본값을 쓰는지 로그로 한 번 알려 줍니다. 파일을 지우고 게임을 켜면 모든 키가 든 새 파일이 만들어집니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 498개 통과(줄 끝 주석·주석 줄·중복 키·빠진 키·새 파일 템플릿과 키 목록 대조·문서 13개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.14] - 2026-12-07

### #SWITCH 분기 지원 (35차 감사)

- **`#SWITCH`/`#CASE` 분기 차트에서 고른 CASE의 노트만 들어갑니다 (E4b).** v0.9.5(E4)는 `#RANDOM`/`#IF`만 풀어, BMS의 다른 분기 표기 `#SWITCH`·`#SETSWITCH`·`#CASE`·`#SKIP`·`#DEF`·`#ENDSW`를 쓴 차트는 모든 CASE의 노트가 겹쳐 들어갔습니다. 이제 RANDOM과 같은 원칙(`#SETSWITCH n`이면 n, 아니면 1)으로 매번 같은 CASE를 고르고, C의 switch처럼 `#SKIP`까지 읽으며(없으면 다음 CASE로 이어 읽음), 맞는 CASE가 없으면 `#DEF`부터 읽습니다.
- SWITCH와 RANDOM/IF를 서로 중첩해도 바깥이 버려지면 안쪽도 버립니다. 짝이 맞지 않는 명령은 세어 경고합니다.
- 분기가 없는 차트는 그대로입니다(hwa 차트 골든 동일).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 485개 통과(CASE 고르기·fall-through·#DEF·첫 CASE 앞 줄·RANDOM 중첩·짝 오류·닮은 헤더·파서 끝까지·문서 12개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.13] - 2026-12-07

### #LNOBJ 롱노트 지원 (34차 감사)

- **`#LNOBJ`로 표시한 롱노트가 이제 홀드가 됩니다 (E9).** BMS 롱노트의 다른 표준 표기인 LNOBJ 방식은 헤더 `#LNOBJ ZZ`를 두고, 레인 채널의 `ZZ` 칸이 같은 채널의 바로 앞 노트를 롱노트 시작으로 만듭니다. 지금까지는 `#LNOBJ`를 읽지 않아 홀드 하나가 일반 노트 두 개가 됐습니다. 이제 앞 노트(일반 노트·키음 값·02)를 홀드 시작으로, 끝 칸을 홀드 끝으로 바꿉니다. 레인 채널에 02/19로 찍는 기존 방식과 시간·길이가 같습니다.
- 앞 노트가 플릭·페어리·끝 노트이거나 같은 채널에 앞 노트가 없는 끝 칸은 버리고 경고합니다(이 게임에는 플릭·페어리 롱노트가 없고, 시작 없는 끝은 곡 주입 전체를 취소시키므로). `#LNOBJ 01`처럼 노트 종류 표의 값은 기존 의미와 겹쳐 쓰지 않고 경고합니다.
- `#LNOBJ`가 없는 차트는 그대로입니다(hwa 차트 골든 동일).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 473개 통과(헤더 읽기·거부 값·02/19와 같은 홀드·키음 시작·플릭 뒤·앞 노트 없음·하위 호환·게임 노트 변환·문서 18개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.12] - 2026-12-07

### 에디터 롱노트 모드 지원 (33차 감사)

- **에디터의 롱노트 모드로 그린 홀드가 이제 게임에 나옵니다 (E8).** iBMSC·BMSE의 롱노트 모드(`#LNTYPE 1`, 기본값)는 홀드를 레인 채널 대신 롱노트 채널(51·52·54·55·56·58)에 시작·끝 두 칸으로 찍습니다. 지금까지는 이 채널을 읽지 않아 홀드가 통째로 빠졌습니다. 이제 두 칸씩 짝지어 같은 레인의 홀드(시작이 페어리 값 11~18, 끝이 1A/1B면 페어리)로 바꿉니다. 레인 채널에 02/19로 찍는 기존 방식과 시간·길이가 같습니다.
- 짝이 없는 마지막 칸은 일반 노트로 넣고 경고합니다(끝 없는 홀드는 곡 주입 전체를 취소시키므로). `#LNTYPE 2`는 지원하지 않아 롱노트 칸이 있으면 버린다고 경고합니다.
- 지금 hwa 차트들은 롱노트 채널을 쓰지 않아 결과가 같습니다(골든 동일).

### 테스트 안정화 (F4)

- **골든 테스트가 가끔 "변환 취소"로 실패하던 문제를 고쳤습니다.** 노트 변환 조회 캐시가 정적 필드라, 병렬로 도는 테스트끼리 서로의 캐시를 지웠습니다. 캐시를 스레드마다 따로 두고(`[ThreadStatic]`), 로그 경고 횟수 기록에 잠금을 넣었습니다. 게임은 변환을 메인 스레드에서만 하므로 인게임 동작은 같습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 455개 통과(채널 판정·LNTYPE 읽기·홀드/페어리 짝·마디 길이·짝 없는 칸·LNTYPE 2·문서·병렬 변환 27개 추가), 전체 테스트 30회 반복 실패 0. **인게임 실행은 하지 않았습니다.**

## [0.9.11] - 2026-12-06

### 레인 없는 채널의 노트 경고 (32차 감사)

- **게임 레인이 없는 채널에 찍은 노트를 알려 줍니다 (E7).** 레인은 16·11·12(왼쪽)와 14·15·18(오른쪽)뿐이라, 1P 13·17·19, 2P 21~29, 롱노트 채널 51~59·61~69에 찍은 노트는 지금까지 아무 로그 없이 사라졌습니다. 이제 이 채널에 노트 값(01~0A, 11~1B)이 있으면 차트마다 한 번 경고합니다.
- 지금 차트들처럼 2P 채널 21에 `0I`(music.ogg)를 찍어 에디터에서 BGM을 듣는 표시는 노트 값이 아니라 경고하지 않습니다. 노트 결과는 바뀌지 않습니다.
- BMS 작성 가이드의 오래된 설명(시작 때 모든 곡 요약, 테스트 목록, 기준 버전)을 현재 동작에 맞게 고쳤습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 428개 통과(채널 판정·집계·결과 불변·문서 26개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.10] - 2026-12-06

### 훅 목록 문서를 테스트로 지킴 (31차 감사)

- **모드가 패치하는 게임 메서드와 HOOK_MAP 문서를 테스트가 대조합니다 (R23).** 게임이 업데이트되면 HOOK_MAP에서 "어떤 게임 메서드에 기대나"를 먼저 찾는데, 지금까지는 이 목록을 손으로 맞췄습니다. 이제 테스트가 모든 패치 대상을 모아 문서에 `형식.메서드`로 적혀 있는지, 그리고 대상 수(47개)가 인수인계 문서의 숫자와 같은지 확인합니다.
- 처음 대조했을 때 문서에 메서드 이름만 있거나 "DLC 확인"처럼 뭉뚱그려 적힌 대상 12개가 나와, 모두 `형식.메서드`로 다시 적었습니다. 업데이트 대응 가이드에도 훅을 바꿀 때 문서를 같이 고치라는 단계를 넣었습니다.
- 모드 동작은 바뀌지 않습니다(버전만 올림).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 402개 통과(패치 대상 대조·대상 수·표기 규칙 3개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.9] - 2026-12-06

### 전체 노트 수 보정과 3자리 키 감지 (30차 감사)

- **템플릿 곡보다 긴 커스텀 곡에서 뒷부분 노트가 전체 노트 수에서 빠지던 문제 수정 (B2).** 게임은 곡을 시작하기 전에 전체 노트 수를 세는데, 템플릿 곡(원곡)의 페이드아웃 끝 뒤에 있는 노트는 세지 않습니다. 커스텀 곡의 종료 시각 보정은 그 뒤에야 들어가므로, 템플릿보다 긴 곡은 뒷부분 노트가 빠져 노트당 점수·쿠도스 배점이 커지고, 곡 도중에 올퍼펙트 점수 보정이 일어날 수 있었습니다. 이제 노트 수를 셀 때만 페이드아웃 끝을 마지막 노트까지 늘렸다가 되돌립니다. 템플릿보다 짧은 곡은 아무것도 바뀌지 않습니다. **인게임 확인이 필요합니다.**
- **36진 3자리 WAV 키 차트 감지 (E6b).** `#WAV0GZ hit.wav`처럼 G~Z가 든 3자리 키만 있는 차트도 노트 데이터를 3자리로 읽습니다. `#WAVCMD`와 헷갈리지 않도록 값이 오디오 파일 이름일 때만 셉니다.
- 문서: 낡은 기록(아트워크 조회가 선택을 바꾼다는 H7)을 현재 코드에 맞게 고치고, 새 훅(`countAllJudgeNum`)을 HOOK_MAP·종료 로직·플로우 문서에 넣었습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 399개 통과(페이드 끝 계산·패치 구조·3자리 키 감지 5개 추가, 실제 차트 5곡 골든 동일). **인게임 실행은 하지 않았습니다.**

## [0.9.8] - 2026-12-06

### 노트 변환을 읽기 전용으로 (29차 감사)

- **같은 곡의 첫 플레이와 다음 플레이에서 페어리 회전 방향이 달라질 수 있던 문제 수정 (H5).** 파싱 때 짝을 찾지 못한 페어리 끝은 변환 단계에서 대체 시작을 찾는데, 이 짝을 캐시된 BMS 노트에 직접 써 넣었습니다. 그래서 첫 변환에서는 시작 노트가 기본 회전 방향을 받고, 캐시를 다시 쓰는 두 번째 변환부터는 끝 노트(1A/1B)의 방향을 받았습니다. 이제 변환은 캐시를 바꾸지 않고, 대체 짝도 첫 변환부터 끝 노트의 회전 방향을 씁니다. 파서가 짝을 맞춘 일반 차트(실제 커스텀 곡 5곡 포함)는 결과가 그대로입니다.
- **변환 회귀 테스트가 페어리 회전 방향도 봄.** 실제 차트 골든 지문의 체크섬에 회전 방향(`turnDireciton`)을 넣었습니다. 지금까지는 회전 방향이 바뀌어도 테스트가 잡지 못했습니다. 골든 파일은 체크섬만 바뀌었습니다(노트 수·종류·연결·시각은 그대로임을 확인).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 394개 통과(대체 짝의 입력 불변·반복 변환 동일·시작 한 번만 사용·파싱된 차트의 회전 방향 4개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.7] - 2026-12-06

### BMS 36진수 표기 지원 (28차 감사)

- **레인에 찍힌 0G~ZZ 값의 노트가 사라지던 문제 수정 (E6).** 표준 BMS의 키 번호는 36진수(01~ZZ)인데 파서가 16진수만 읽어, G~Z가 든 값(`0I`, `ZZ` 등)은 빈 칸이 되어 노트가 조용히 사라졌습니다. 같은 "노트 종류 표에 없는 값"이라도 `0C`는 일반 노트가 되는 것과 어긋났습니다. 이제 이런 값도 일반 노트(터치)로 읽습니다. 노트 종류 표(01 터치, 02 홀드, 03~0A 플릭, 11~18 페어리, 19 홀드 끝, 1A·1B 페어리 끝)는 그대로이고, `0H`처럼 36진수로 페어리 번호와 같은 숫자가 되는 값이 페어리로 오인되지 않게 따로 둡니다.
- **표에 없는 레인 값을 알림.** 표에 없는 값이 레인에 있으면 차트마다 한 번 경고합니다(개수와 첫 값). 예컨대 BGM 키(`#WAV0I music.ogg`)를 레인에 잘못 찍으면 예전에는 조용히 사라졌고 이제는 노트가 생기므로, 경고를 보고 차트를 고칠 수 있습니다.
- **`#BPMxx`·`#STOPxx` 인덱스를 36진수로 읽음.** `#BPM0G 150`·`#STOPZZ 96` 같은 정의와 채널 08·09의 `0G`·`ZZ` 참조가 예전에는 조용히 무시되었습니다. 정의와 참조를 같은 식으로 읽으므로 16진수로도 읽히는 인덱스(`01`, `1A` 등)는 결과가 같습니다. BPM 값을 직접 적는 채널 03은 표준대로 16진수 그대로입니다.
- 실제 커스텀 곡 5곡은 표 안의 값만 써서 결과가 그대로입니다(골든 지문 동일).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 390개 통과(36진 레인 값·노트 종류 표 충돌 방지·경고 집계·채널 08/09 인덱스·채널 03 16진수 유지 등 10개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.6] - 2026-12-06

### BMS #STOP 지원 (27차 감사)

- **정지(#STOP, 채널 09)를 노트 시간에 반영 (E5).** 지금까지는 정지를 버려(v0.9.5부터는 경고만) 정지 뒤 노트가 정지 시간만큼 일찍 나왔습니다. 이제 `#STOPxx n`(온음표의 n/192)을 그 위치의 BPM으로 초로 바꿔(`n × 60/BPM ÷ 48`) 정지 위치보다 **뒤**의 노트만 늦춥니다. 같은 위치의 노트는 정지 전에 나오고, 같은 위치의 BPM 변화는 정지보다 먼저 적용하며, 정지를 가로지르는 홀드는 길이에 정지 시간이 들어갑니다. 정의되지 않은 `#STOPxx`를 가리키면 그 정지만 건너뛰고 경고합니다.
- 정지가 없는 차트는 결과가 그대로입니다(실제 커스텀 곡 5곡 골든 지문 동일). 쓰지 않게 된 `BmsParser.CountStopEvents`는 지웠습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 380개 통과(정지 앞·같은 위치·뒤 노트, 정지 위치 BPM, 홀드, 미정의 인덱스). **인게임 실행은 하지 않았습니다.**

## [0.9.5] - 2026-12-06

### BMS 분기(#RANDOM/#IF) 지원과 #STOP 경고 (26차 감사)

- **분기가 있는 BMS에서 노트가 겹쳐 들어가던 문제 수정 (E4).** 파서가 `#RANDOM`/`#IF`를 몰라 모든 분기의 마디 줄을 읽었고, 분기가 있는 차트는 같은 레인·같은 시각에 노트가 겹치거나 홀드 짝이 엉켰습니다. 이제 `#RANDOM`·`#SETRANDOM`·`#IF`·`#ELSEIF`·`#ELSE`·`#ENDIF`(`#IFEND`)·`#ENDRANDOM`을 풀어, 매번 같은 차트가 나오도록 분기 1(`#SETRANDOM n`이 있으면 n)만 남깁니다. 중첩 분기는 바깥이 버려지면 안쪽도 버리고, `#ENDIF`를 빠뜨린 채 `#ENDRANDOM`이 오면 함께 닫아 뒤 노트가 사라지지 않게 합니다. 짝이 맞지 않으면 경고합니다.
- **#STOP(채널 09)을 조용히 버리지 않고 알림.** 정지는 여전히 지원하지 않지만, 정지가 있는 차트는 뒤 노트가 일찍 나온다는 경고를 남깁니다.
- 분기가 없는 차트는 줄 배열을 그대로 써서 결과가 바뀌지 않습니다(실제 커스텀 곡 5곡 골든 지문 동일).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 377개 통과(분기·중첩·ELSE·짝 오류·STOP 7개 추가, 골든 5곡 변화 없음). **인게임 실행은 하지 않았습니다.**

## [0.9.4] - 2026-12-06

### 배포 상태 점검 (25차 감사)

- **`tools/check_game_version.ps1`이 `Mods` 폴더도 봅니다 (R21).** 배포된 `Mods\GRC2.dll` 버전이 저장소 버전과 같은지, 그리고 `GRC2.dll` 말고 다른 DLL이 남아 있는지 알려 줍니다. 인게임 UI 조사용 `UnityInfoBridge` DLL은 확인 뒤 빼야 한다고 인수인계 문서에만 적혀 있었고 자동으로 알려 주는 곳이 없었습니다. 스팀 설치본도 함께 보여 주므로, 스팀판 `Mods`가 아직 v0.7.1에 머물러 있다는 것도 한눈에 보입니다. 참고 정보라 종료 코드는 바뀌지 않습니다.
- 모드 DLL 동작 변경은 없습니다(버전 표기만 올라감).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 370개 통과(스크립트를 실제로 실행해 `Mods\GRC2.dll` 줄이 나오는지 확인하는 테스트 포함). **인게임 실행은 하지 않았습니다.**

## [0.9.3] - 2026-12-06

### 곡 종료 경고 정확도 (24차 감사)

- **커스텀 곡마다 찍히던 잘못된 "마지막 노트가 오디오 끝을 넘었다" 경고 수정 (P41).** 곡 종료 시각은 오디오가 끝나기 0.25초 전으로 묶이는데(원본 종료 코루틴이 오디오 끝 뒤 샘플에 도달하지 못해 멈추는 것 방지), 시작 오프셋이 0.25초보다 작으면 BGM 길이만으로도 이 보정이 일어납니다. 예전에는 그때마다 마지막 노트 탓 경고를 남겨, 차트가 정말 오디오보다 길어 노트가 잘리는 경우와 구분할 수 없었습니다. 이제 마지막 노트가 실제로 오디오 끝을 넘을 때만 경고하고(그 노트는 판정되지 않을 수 있다고 안내), 평상시 보정은 `VerboseLog=1`에서만 남깁니다. 종료 타이밍 자체는 바뀌지 않습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 368개 통과(종료 창 계산 4개 추가). **인게임 실행은 하지 않았습니다.**

## [0.9.2] - 2026-12-06

### 캐릭터 지정 보강과 곡 정보 회귀 방지 (23차 감사)

- **info.txt `캐릭터`에 "로로"를 쓰면 무시되던 문제 수정 (R20).** 별칭 표에 르호(Morpho)·룩시아(Luxair)만 있고 로로(Roro)가 없어, 한글로 적으면 조용히 템플릿 곡의 캐릭터가 됐습니다. `로로`·`모르포`와 일본어 표기 `ロロ`·`モルフォ`·`ルクシア`를 추가했습니다.
- **캐릭터 칸의 숫자를 거부 (R20).** `Enum.TryParse`가 `7` 같은 숫자도 받아 게임에 없는 캐릭터 번호가 들어갈 수 있었습니다. 숫자와 범위 밖 값(`Num`/`Invalid` 포함)은 받지 않고, 모르는 캐릭터면 앨범마다 한 번 경고합니다(쓸 수 있는 값 안내 포함).
- **실제 곡 폴더 스캔 골든 테스트 추가 (R19).** 게임 사본 `hwa`의 5곡에 대해 info.txt 파싱 결과(제목·아티스트·캐릭터·난이도 숫자), 고른 BMS·이미지·BGA·BGM 파일, 메모리 MusicID 배정을 `GRC2.Tests/Golden/hwa-albums.golden.txt`와 비교합니다. ID 54~58은 2026-11-18 인게임 로그로 확인한 값이라, 이 골든은 실측으로 뒷받침됩니다. 곡 폴더 구성이 바뀌면 비교만 건너뜁니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 364개 통과(골든 값을 일부러 바꾸면 실패하는 것 확인). **인게임 실행은 하지 않았습니다.**

## [0.9.1] - 2026-12-06

### 노트 변환 회귀 방지 (22차 감사)

- **실제 커스텀 곡 차트로 파싱→변환 전체를 검사하는 골든 테스트 추가 (R18).** 노트 변환은 감사마다 손을 댔지만 인게임 플레이로 확인한 적이 거의 없었습니다. 이제 게임 사본의 `hwa` 차트 5곡을 실제로 파싱·변환해 ① 게임에 넘기면 안 되는 상태(시각 역순·0 이하, 끝 노트 없는 홀드·페어리, `isLast` 위치)가 없는지 확인하고 ② 노트마다 시각·종류·레인·방향·끝 노트를 섞은 지문을 `GRC2.Tests/Golden/hwa-charts.golden.txt`와 비교합니다. 앞으로 리팩터링이 변환 결과를 조금이라도 바꾸면 테스트가 바로 실패합니다(차트 파일이 바뀌면 그 차트는 지문 비교만 건너뜀). 현재 5곡 모두 위반 0으로 변환됩니다(예: BMS 361개 → 게임 노트 349개, 홀드 10·페어리 2개 모두 끝 노트 연결).
- **테스트 호스트에서 MelonLogger가 던지던 문제 해결.** 게임 밖에서는 MelonLoader의 네이티브 로그 라이브러리가 비어 있어 `MelonLogger.Msg`가 `NullReferenceException`을 던졌고, 그래서 로그를 남기는 실제 변환 경로는 테스트에서 늘 "변환 취소"로만 보였습니다(알려진_문제 H11). 테스트 쪽에서만 빈 로그 대리자를 채워(`TestMelonLoggerShim`) 실제 경로를 그대로 검사할 수 있게 했습니다. 모드 DLL은 바뀌지 않습니다.
- 모드 쪽 변경은 테스트용 내부 도우미 `Converters/ChartConversionProbe` 하나뿐이며 게임 동작은 그대로입니다.

### 문서

- 인수인계 문서의 v0.9.0 항목에 남아 있던 "커밋·버전 올림은 아직 안 했다(0.8.11로 적는다)"를 실제 릴리스 내용으로 바로잡았습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 347개 통과(골든 비교 5곡, 지문을 일부러 바꾸면 실패하는 것 확인). **인게임 실행은 하지 않았습니다.**

## [0.9.0] - 2026-12-05

### 곡 선택 필터 "커스텀 곡" 항목과 내장 fallback 한글 글꼴

- **곡 선택 필터 창에 "커스텀 곡" 버튼 추가.** "시리즈" 줄 끝에 마지막 시리즈 버튼을 복제한 버튼을 붙이고, 누르면 커스텀 MusicID 범위 안의 곡만 보입니다. 키보드 이동·토글 연결을 포함하며 갤러리는 제외합니다(`Harmony/CustomSeriesFilterPatch.cs`, 값 = `FilterMethod_Series` 최댓값 + 1 = 4).
- **게임 글꼴에 없는 한글이 맑은 고딕으로 튀던 문제 해결.** 게임 한국어 글꼴(FOTK-YDBackjaeM, 942자 정적 아틀라스)과 가장 닮은 무료 글꼴 Sunflower Light(Google Fonts, SIL OFL 1.1)를 DLL에 넣고, 처음 실행할 때 `UserData\GRC2\fonts\`에 글꼴과 라이선스를 꺼내 `hwa/fonts` 다음·윈도우 글꼴 앞 순서로 TMP 전역 fallback에 붙입니다. 한자·가나가 없는 글꼴이라 중국어·일본어는 기존 글꼴이 그대로 그립니다. DLL은 약 1MB가 됩니다.
- **Harmony 패치 형식 통일.** 모든 패치를 `private static class <대상메서드>Patch` 중첩 클래스로 바꿨습니다. 대상·우선순위·동작은 그대로이며 `PatchConventionTests`가 규칙을 강제합니다.

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 통과.
- `hwa` 사본에서 인게임 확인: 커스텀 곡 버튼 표시·선택·커스텀 곡만 표시·다시 열기 유지·미지정 복귀, `fallback 폰트 6/6개 준비`, 필터 라벨 "커스텀 곡"의 "텀"이 튀지 않음. **미확인:** 곡 제목 등 다른 화면의 한글 fallback 모양.

## [0.8.10] - 2026-12-02

### 빌드·배포 도구 안정화 및 문서 일괄 현행화

- **스크립트·배치 파일 견고성 보강.** `tools/check_game_version.ps1`과 `tools/release.ps1`에서 `GamePath`·`SteamPath`의 끝 역슬래시/슬래시를 제거해 `Split-Path` 오동작을 막고, `.acf`/버전 정규식 `[0-9]+` 통일 및 MVID 대소문자 무관 비교(`-ieq`), `release.ps1` 종료 시 미설정 상태였던 `GRC2_GAME_PATH` 환경 변수 복원(`Remove-Item`)을 적용했습니다. `build_debug.bat`·`build_release.bat`은 끝 경로 구분자 정규화, `mkdir` 실패 확인, Visual Studio MSBuild 미설치 시 `dotnet build` 폴백을 지원하고, `test_debug.bat`은 `GRC2_GAME_PATH` 사용 시 안내 로그를 남깁니다.
- **분석 도구(`CsSymbolTool`, `cs_outline.py`, `method_length_scan.py`) 파싱 정확도 개선.** `CsSymbolTool`의 `--min-lines`/`--top` 정수 파싱을 `ParseIntOption`(`int.TryParse`)으로 교체해 오류 메시지를 명확히 하고, `HasBuildArtifactSegment`로 `/obj`/`/bin` 경로 제외를 정규화했습니다. `cs_outline.py`의 `extract_block`은 문자열·주석 안의 중괄호를 무시하며 대상 누락 시 종료 코드 `1`을 반환하고, `method_length_scan.py`는 다중 행 `@"..."` 축어적 문자열을 추적합니다.
- **문서 링크 파서 강화 및 비아카이브 문서 전체 현행화.** `AuditRound16Tests.ExtractRelativeMarkdownLinks`가 인라인 코드 스팬(`` `...` ``)을 제외하고 `[text](path "title")`·`<path>` 형식을 지원하도록 개선했습니다. `AGENTS.md`, `README.md`, `GRC 리드미/README.md`, `docs/handover/*`, `HOOK_MAP.md`, `알려진_문제.md`, `정리_이력.md`를 `v0.8.10` 기준으로 일괄 정돈했습니다(`AuditRound21Tests` 포함).

### 검증

- 게임 PC에서 클린 빌드(경고 0)·`CsSymbolTool` 빌드·도구 점검·단위 테스트 통과. **인게임 실행은 하지 않았습니다.**

## [0.8.9] - 2026-12-02

### 업데이트 내성·IL 참조 점검 및 씬 수명 격리 강화

- **`GameCompatibility` 단일 실패 지점(SPOF) 제거 및 정적 필드·신뢰도 판정 보강.** `BuildConstantContracts`·`BuildFieldContracts`와 어셈블리 MVID 조회에서 직접 `typeof(...)` 토큰을 제거하고 `FindLoadedOrLoadAssembly`·`ResolveType`으로 이름 기반 지연 해석을 적용해, 게임 타입 하나가 삭제·변경돼도 전체 상수/필드 계약 점검이 `TypeLoadException`으로 통째로 마비되지 않게 했습니다. 또한 `FindBrokenFieldContracts`가 null 소유 타입·null 필드 타입·`field.IsStatic` 변경을 깨짐으로 보고하도록 고쳤고, `CountModReferenceScanProblems`/`LogModReferenceScan`이 `Failures.Count == 0`이어도 `!IsReliable`이면 경고를 남기고 문제 수에 포함하도록 수정했습니다.
- **`ModReferenceScanner` 중복 카운트·계층 전파 및 `GameFlowHooks` `.cctor` 격리.** `CountedContextTokens`를 `CountedTokens`로 통일해 일반/제네릭 메서드에서 같은 토큰을 중복 집계하지 않게 하고, `RecordProblem`에 `method != null` 가드를 추가했으며, `FindBlockedPatchTypes`가 `BrokenTypes` 소속 바깥 타입의 메서드 호출·계층(`TryGetBrokenCalleeReason`·`TryGetBrokenHierarchyReason`)까지 차단하도록 보강했습니다. `GameFlowHooks.PreMusicArtworkImageRef`를 `PreMusicStartWindowOpenedPatch.ArtworkImageRef`로 옮겨 `cMusicSelectPreMusicStartWindowManager`가 사라져도 같은 클래스의 다른 패치(`BackToPreScreenPatch`, `StartRythmGamePatch` 등)가 `.cctor` 실패로 연쇄 중단되지 않도록 했습니다.
- **`SceneDetector` 초기화·훅 브릿지 격리 및 스레드/테스트 격리 보강.** `OnInitializeMelon`의 `hwa` 폴더 생성과 `CustomMusicIdRegistry.Initialize`를 초기 에셋 `try/catch` 안으로 넣어 실패 시에도 `_isInitialized = true`와 씬 라우팅을 보장하고, `OnSceneWasLoaded`·`RouteSceneLoaded`가 `TextPatch`·`JudgmentBarPatch`·`NoteSpeedChaosPatch`·`AudioClipPatch`를 `[MethodImpl(NoInlining)]` 단발 비활성화 도우미로 감싸 호출하게 했습니다. `ModLog.VerboseOverride`에 `[ThreadStatic]`을 적용했고, `AlbumManager.ResetForTest()`·`MusicScrollViewHooks.ResetForTest()`와 `AuditRound13~16Tests` 전역 상태 복원을 보강했습니다.
- **테스트 규칙 확장 및 `AuditRound20Tests` 추가.** `TestSourceHelper`로 주석 제거·소스 열거를 일원화하고 `GameCompatibilityTests`에 `Assembly-CSharp` 전수 enum 동적 수집·`[HarmonyTargetMethod]`/`[HarmonyTargetMethods]` 지원·`TargetMethod(s)` 매개변수/`__instance`/`___필드` 타입 검증·`CharacterNames_CanonicalNamesExistInMainCharactorEnum`을 추가했습니다. `SourceRulesTests`는 변수 인자 `StartsWith`/`EndsWith`/`IndexOf`/`LastIndexOf`·3인자 `string.Compare`·문자열 `.CompareTo("...")`·멀티라인 `Regex` `\d`·루프 내 `WaitForSeconds` 할당·`GetActiveScene().name` 직접 접근까지 검사합니다(`AuditRound20Tests` 포함 325개 테스트).

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 통과(325개). **인게임 실행은 하지 않았습니다.**

## [0.8.8] - 2026-12-02

### 파서·변환기·프로세서 버그 수정

- **`BmsParser` `#WAVCMD`/`#WAVVOL` 오인·공백 콜론·극소 BPM·경계 엣지 케이스 수정.** `WavKeyRegex`를 16진수(`[0-9A-Fa-f]{2,3}`)로 제한해 `#WAVCMD`/`#WAVVOL`이 3자리 노트 폭으로 오인되어 차트 전체 노트가 망가지는 버그를 해결했습니다. 또한 `BpmRegex`·`BpmIndexRegex`·`TitleHeaderRegex`·`ArtistHeaderRegex`에 원자 그룹 `(?>\s*:\s*|\s+)`을 적용해 `#BPM : 140`이나 빈 `#TITLE :` 줄의 백트래킹 오파싱을 막았고, `TryParseBpm`에서 `240f / bpm` 오버플로(`1e-39`) 차단, `BuildMeasureStartTicks` `Infinity`/`NaN` 클램프, 32KB 헤더 트렁케이션의 `\r` 줄 경계 지원, `BpmTimeline.ToSeconds`/`BmsParser.CalculateTime`의 음수 `tick <= 0f` 일관 반환(`0f`)을 적용했습니다.
- **`SongInfoParser` 빈 템플릿 줄 백트래킹 수정 및 할당 정리.** 메타·크레딧 정규식에 원자 그룹 `(?>\s*[:=：]\s*|\s+)(.+)`을 적용해 `제목 :`·`작곡 =` 같은 빈 템플릿 줄이 `:`를 값으로 캡처해 폴백을 덮어쓰던 문제를 수정했습니다. 또한 `KeyValueSeparators` 정적 배열 승격과 중복 NFC 정규화 제거를 반영했습니다.
- **`BmsNoteConverter`·`BmsSummaryPrinter` 음수 오프셋 페어리 오탐 및 2차 패스 중복 방문 수정.** `FindMissingEndNotes`와 `AllStartNotesHaveEnd`가 `startNote.EndNote` 참조 연결을 직접 인정해 허용 오차 안쪽의 `FairyEnd < Fairy` 차트가 잘못 거부되지 않게 했으며, `ApplyLoaderPostProcessing`의 홀드 끝 샘플 2차 패스에서 이미 시작 샘플 패스에서 처리된 반대 레인 홀드를 건너뛰어 원본 O(N²) 대칭성을 보존했습니다.
- **`HoldNoteProcessor`·`FairyNoteProcessor` 매칭 안전성 및 GC 병목 해결.** `HoldNoteProcessor`가 `noteList`에 없는 `null` 시작 노트를 `holdStartMap`에 넣지 않도록 고쳐 같은 버킷/레인의 정상 홀드 차단을 해소했고, `BuildNoteListBySample`에 `IsHoldNoteCreateData` 사전 필터링(80~95% 할당 절감), `0, -1, +1, -2, +2` 오프셋 우선순위, `FindIndex` 클로저→`for` 루프 전환을 적용했습니다. `FairyNoteProcessor`는 `fairyEndNotes.Count == 0` 조기 반환, `BuildFairyStartLookup` `NoteTypeId.Fairy` 필터, LINQ 체인 제거·`StableSort` 전환 및 `NaN`/`Infinity` 방어를 적용했습니다. `BmsParser.ParseNotes`의 비관련 채널 `Substring` 생략, `SongInfoParser` 정적 구분자 배열·중복 정규화 제거, `NoteCreateDataBuilder` 초기 용량 지정, `NoteProcessorHelper` 미사용 `copyTurnDirection` 정리를 함께 반영했습니다.

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 통과(`AuditRound19Tests` 포함). **인게임 실행은 하지 않았습니다.**

## [0.8.7] - 2026-12-02

### 인젝터·코루틴 수명 및 리소스 안정성 강화

- **`BgmBgaInjector` 재시도·느린 씬 전환 상태 리셋 누락 수정.** `StartInjection`이 `_injectionCoroutine != null` 조건 없이 항상 `StopInjection()`과 `PlaySceneArtworkInjector.ResetCache()`를 먼저 수행하도록 고쳐, 일시정지 Retry나 `PlayMovieScene` 지연 로드 시 이전 곡의 `IsInjected` 상태와 낡은 아트워크 캐시가 남아 BGM/BGA 재주입을 건너뛰던 문제를 해결했습니다.
- **`BgaInjector` 무응답 소진 누락 및 `BgmInjector` 도달 불가 로그 수정.** `BgaInjector`에 `_emptySearchCount`(상한 `MaxEmptySearchCount = 10`)를 추가해 활성 `VideoPlayer`가 0개인 씬에서도 `IsExhausted`가 정상 동작하도록 고쳤으며, `BgmInjector`의 도달 불가였던 소진 경고 로그를 시도 완료 시점으로 이동하고 미사용 `AttemptCount` 속성을 제거했습니다.
- **`BgaBgmSyncManager` 파괴된 `VideoPlayer` 누수 및 초기 `AudioSource == null` 중단 수정.** `StartSync`가 `_nextManagerSearchTime = 0f`를 초기화한 뒤 초기 `AudioSource`가 아직 없어도 `SyncCoroutine`을 시작하고, 대기 중 준비된 영상을 일시정지(`HoldPreparedVideoPlayers`)로 유지하며, 모든 `VideoPlayer`가 파괴된 씬 이탈 시 루프와 상태를 자동 정리하도록 수정했습니다.
- **`BgmLoader`·`BgmFinishTimePolicy`·`BgmGameEndMonitor` 곡 종료 안전성 보강.** `BgmLoader`가 `samples <= 0 || length <= 0`인 손상 오디오 클립 주입을 거부·해제하게 막았고, `BgmFinishTimePolicy.CalculateFadeSamples`의 `maxReachable < 2` 분기에서 `endSample`이 `desiredEnd`보다 위로 덮어써지던 버그를 수정했습니다. `BgmGameEndMonitor`는 `BgmInjector.IsExhausted` 시 즉시 15초 대기를 중단하고 `ApplyTargetTime`에서 `lastNoteTime <= 0f`면 노트 배열로부터 재계산합니다.

### 코어 UI·아트워크·앨범·설정 상태 누수 수정

- **`GameHud`·`CustomAssetManager`·`PlaySceneArtworkInjector`·`TextMarquee` 수정.** `GameHud.Reset()`을 추가해 Retry 진입 시 이전 판정 틱/라벨/경고를 비우고 `0.0 ms` 표기에 `FAST`/`LATE`가 붙지 않게 수정했습니다. `CustomAssetManager`는 비선택(`SetCustomChartSelected(false)`)·무이미지 곡 전환(`ClearRequestedArtwork`) 시 `requestedArtworkPath`를 정리하고 웹 요청 완료 전후 모두 활성 요청 여부를 확인합니다. `PlaySceneArtworkInjector`에 `_injectionGeneration`·`StopInjection()`·`IsPlayScene()` 가드를 추가했고, `TextMarquee`는 기존 게임 소유 `RectMask2D`의 원래 `enabled`·`padding`을 보존·복원합니다.
- **`AlbumManager`·`SceneDetector`·`CustomKeySettings`·`ResultScreenDiagnostics` 수정.** `AlbumManager.RootAlbumKey`를 `":root"`로 변경해 `hwa/root` 하위 폴더 충돌을 제거하고 `ScanAlbumFolder`의 후행 구분자를 정규화했습니다. `SceneDetector.RescanAlbumsIfChanged()`가 `NoteArrayHooks.UpdateBmsNotes`와 빈 앨범 상태 해제를 동기화하며, `CustomKeySettings.Load`는 알 수 없는 키만 있는 파일에서 전체 설정 초기화를 막고, `ResultScreenDiagnostics`에 `InvariantCulture`를 적용했습니다.

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 통과(`AuditRound18Tests` 포함). **인게임 실행은 하지 않았습니다.**

## [0.8.6] - 2026-12-02

### 버그 수정 및 안정성 강화

- **곡 선택 첫 진입 커스텀 곡 동기화 누락 및 소프트락 수정 (`AudioClipPatch`, `PreviewAudioManager`).** `lastPlayedMusicID`가 커스텀 곡인 상태로 곡 선택에 진입하면 `noticeChangedMusic`이 불리지 않아 프리뷰 무음·아트워크·커스텀 플래그가 어긋나고 시작 창에서 `IndexOutOfRangeException`으로 멈추던 문제를 `initalizeForFirstScreen` Postfix 추가로 해결했습니다. 또한 `NoticeChangedMusicPrefix`에서 `clip == null`로 남은 프리뷰 `AudioSource`를 비워 `coChangePreviewBGM`의 `NullReferenceException`을 차단하고, 0.12초 미만 빠른 스크롤 복귀 시 `WasPlaying` 추적 기반 `source.Play()` 복원 및 `MuteSource` 풀 재사용 조기 반환 가드를 추가했습니다.
- **튜토리얼·무비 플레이어 커스텀 상태 누출 및 팝업 옵션 아트워크 덮어쓰기 차단 (`GameFlowHooks`, `TextPatch`, `SceneDetector`).** `backToPreScreen` Postfix에서 `lastPlayedMusicID` 저장이 끝난 뒤 `CustomAssetManager.SetCustomChartSelected(false)`·`TextPatch.EnableTextReplacement(false)`·`AudioClipPatch.ResetHandledSelection()`을 정리하고 `TextPatch.SetTextPrefix`에 `CustomAssetManager.IsCustomChartSelected()` 가드를 추가했습니다. `PlayMovieScene`은 `BgmBgaInjector.IsPlayScene()`일 때만 플레이 BGA로 취급해 `MoviePlayer_MovieSelect`에서 커스텀 제목/HUD가 끼어드는 현상을 막았으며, `PreMusicStartWindowOpenedPatch`를 `updateDispParam`으로 옮겨 팝업 내 옵션 창을 닫아도 커스텀 아트워크가 유지되도록 수정했습니다.
- **결과 화면 `coLoadAssets` 잘못된 키 조회 및 `Finalizer` 안전성 보강 (`ResultSceneUpdaterPatch`, `RecordBlockPatch`).** `coLoadAssets` Prefix에서 구조체 복사본의 `musicData.id`를 템플릿 원본 ID로 되돌려 `"ArtWork_<customId>"` `InvalidKeyException`과 무이미지 곡 빈 아트워크 덮어쓰기를 방지했습니다. `ResultSceneUpdaterPatch`와 `RecordBlockPatch`의 `initializePreFade` 복원을 `[HarmonyFinalizer]`로 이동해 중간 예외 시에도 템플릿 ID와 4개 세이브 필드가 안전히 복원되도록 했으며, `ResultSceneUpdaterPatch`의 불필요한 `mSceneInitializeParam` 리플렉션을 제거했습니다.
- **일본어 로케일 곡명 정렬 복구 및 핫 훅 최적화 (`MusicScrollViewHooks`, `JudgmentBarPatch`, `NoteSpeedChaosPatch`, `NoteSwayPatch`, `CustomBgmPlayer`, `NoteArrayHooks`, `SteamApiHijacker`).** `ApplyTitleFields`에서 `songTitleRubyDirect`에 제목을 유지해 `SortMethod.MusicName` 정렬이 뭉개지지 않게 고쳤고, `JudgmentBarPatch`에 `!BgmBgaInjector.IsPlayScene()` 가드를 추가해 옵션 미리보기 노트의 헛된 문자열 할당을 막았습니다. `NoteSpeedChaosPatch`·`NoteSwayPatch`의 `ReferenceEquals` 전환, `CustomBgmPlayer`·`NoteArrayHooks`·`SteamApiHijacker` 주석·데드코드를 정리했습니다.

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 통과(`AuditRound17Tests` 신규 5개 포함). **인게임 실행은 하지 않았습니다.**

## [0.8.5] - 2026-12-01

### 테스트 게이트 및 빌드·도구 정비

- **프로젝트 파일 및 빌드 출력 경량화 (`GRC2.csproj`, `GRC2.Tests.csproj`).** `GRC2.csproj`의 `MelonLoader`, `0Harmony`, `UnityEngine.*.dll`, `Unity.*.dll` 참조에 `<Private>false</Private>`를 추가해 `bin\Release\net472\`에 불필요한 게임/로더 DLL이 복사되지 않고 `GRC2.dll`만 남도록 정리했습니다. 또한 두 `.csproj`가 `/p:GamePath` 미지정 시 `GRC2_GAME_PATH` 환경 변수를 우선 참조하고, 레거시 중복 속성을 제거했습니다.
- **릴리즈·검증·분석 도구 강화 (`tools/`, `build_*.bat`, `.gitignore`).** `tools\release.ps1`이 `dotnet test` 실행 시 `$env:GRC2_GAME_PATH`를 `-GamePath`와 동기화하고, `TestedMelonLoaderVersion`을 `GameCompatibility.cs`에서 읽어 노트에 반영하며, `check_game_version.ps1` 종료 코드 `2`(파일 없음) 구분·`git describe` stderr/빈 섹션 방어·`local` 원격 태그 푸시를 자동 수행하도록 고쳤습니다. `check_game_version.ps1`에 기준 상수 누락 검사, `CsSymbolTool`에 `--path` 파싱 및 `skeleton` 출력 폴더 삭제 안전 가드·단일 파일 상대 경로 보정, `method_length_scan.py`에 연속 백슬래시(`\\"`)·다중 행 블록 주석 처리, `cs_outline.py`에 `=>` 메서드 인식, `build_debug.bat`/`build_release.bat`에 `GRC2_GAME_PATH` 우선 및 `Restore` 실패 처리, `.gitignore`에 `TestResults/`·`*.user`·`*.suo`를 추가했습니다.
- **테스트 격리 및 검사 정밀도 향상 (`GameCompatibilityTests`, `AuditRound13Tests`).** `AuditRound13Tests`에 `[Collection("ModLog 전역 상태")]`를 적용하고, `GameCompatibilityTests.RecordHookFailure_KeepsEachDescriptionOnce`가 테스트 더미 문자열을 정리하도록 고쳤으며, `StripComments`가 문자열 리터럴 안의 `//`(`"https://..."`)를 주석으로 오인하지 않도록 보강하고 `FieldContracts`/`ConstantContracts` 스캔에 `StripComments`·`\bin\` 제외·`Singleline`을 적용했습니다.

### 런타임 안정성 및 문서 현행화

- **BGA·BGM·노트·아트워크 안전성 보강 (`BgaInjector`, `BgaBgmSyncManager`, `CustomBgmPlayer`, `NoteArrayHooks`, `ArtworkImageFinder`, `SceneDetector`).** `BgaInjector`에 `_generation` 취소 토큰·`WaitForSecondsRealtime`·null 가드를 적용하고 LINQ `Where().ToArray()` 할당을 제거했으며, `BgaBgmSyncManager.StopSync`가 `_videoPlayers != null`일 때만 `RestoreNormalSpeed()`(`NoInlining`)를 호출하도록 개선했습니다. `CustomBgmPlayer.AddToCache`의 LRU 축출 시 재생 중인 클립 참조 해제를 추가하고, `NoteArrayHooks.UpdateBmsNotes(null)`이 이전 곡 노트를 남기지 않고 비우도록 했으며, `ArtworkImageFinder`의 씬 유효성·빈 이름 가드와 `SceneDetector` 서수 비교(`StringComparison.OrdinalIgnoreCase`)를 적용했습니다.
- **문서·상대 링크 전수 정비 (`AuditRound16Tests`).** `docs/handover/rationale.md`, `docs/handover/session-notes.md`, `GRC2/Harmony/README.md`, `GRC 리드미/README.md`, `업데이트_대응_가이드.md`, `정리_이력.md`, `알려진_문제.md`, `README.md`, `GameSceneNames.cs`의 깨진 상대 링크와 구버전 수치·참조를 현행화하고, 비아카이브 전체 마크다운 상대 링크를 검증하는 `AuditRound16Tests`를 추가했습니다.

### 검증

- 게임 PC에서 클린 빌드(경고 0)·단위 테스트 297개 통과(`AuditRound16Tests` 신규 6개 포함)·`CsSymbolTool` 빌드·파이썬 분석 스크립트 실행 통과. **인게임 실행은 하지 않았습니다.**

## [0.8.4] - 2026-12-01

### 버그 및 엣지 케이스 수정

- **`HoldNoteProcessor` 홀드 매칭 정확성 보강.** `MatchHoldNotes` 재호출 시 낡은 링크를 초기화하고, `AttachExplicitStartReference`가 같은 버킷 전체를 덮어쓰지 않고 `ReferenceEquals`로 일치하는 시작 1개만 매칭·실패 시 `NotMatched`를 반환하게 수정했습니다. 또한 동일 `(Lane, IsLeft, endSample)` 버킷의 두 번째 홀드가 조기 완료 처리로 누락되던 버그, `holdEndNotes` null 원소 NRE, `FindMatchingHoldStartNote` 중복 바인딩(`claimedStartNotes`), `TryAttachNearestFallback` 소비 항목 오매칭을 모두 해결했습니다.
- **`EndNoteTimeLookup` / `BmsSummaryPrinter` / `BmsNoteConverter` 0-길이 미매칭 노트 오탐 수정.** `Duration <= 0`인 미매칭 홀드/페어리가 이전 끝노트 시각과 겹칠 때 `AllStartNotesHaveEnd`가 통과하던 버그를 수정하고, `BmsNoteConverter` null 원소·`connectNodeDataArray[0] == null`·후처리 예외 시 `isLast` 누락·`NoteFieldInitializer` null 인자를 보강했습니다.
- **`BmsParser` / `BpmTimeline` / `SongInfoParser` 파싱 정확성 개선.** 채널 08 미정의 `#BPMxx` 참조 시 `baseBpm`으로 무단 리셋하지 않고 경고 후 건너뛰며, `#BPM:` 콜론 표기·들여쓰기 줄·UTF-16 32KB 경계 정렬·200줄 이상 `#WAV` 뒤 `#TITLE/#ARTIST` 추출·`EndNote.Tick` 직접 사용을 반영했습니다. `BpmTimeline.ToSeconds(NaN)`가 변속 0건일 때도 `0f`를 반환하고, `SongInfoParser`가 값 영역의 `//`(`Chronomia // Lime`)을 보존하며 macOS NFD 한글 키와 `Character` 값을 NFC로 정규화합니다.
- **헬퍼·코어 안정성 개선.** `FallbackFontCandidates` 단독 서로게이트 스킵·null 방어, `BgaSyncPolicy` 비유한값 방어 및 `!videoPlaying` 탐색 안정화 대기(`SeekSettleSeconds`), `MarqueeTimeline` `PositiveInfinity`/음수·0 생성자 인자 정규화, `ErrorLogger` `ex == null` 폴백, `CustomMusicIdAllocator` null/`int.MaxValue`/`StripIniSection` 주석 헤더 처리, `NoteSampleTime.ToSamples` 오버플로 클램프, `FairyNoteProcessor` 테스트 호스트 안전 로그를 적용했습니다.
- **앨범 재스캔 커서 유지 및 진단 제한 (`AlbumManager`, `SceneDetector`, `ResultScreenDiagnostics`, `GameHud`, `SteamBuildInfo`, `FontFallback`).** `hwa` 재스캔 시 기존 `(앨범 키 -> MusicID)` 매핑을 유지해 `lastPlayedMusicID` 커서 리셋을 막고 폴더 삭제·하위 폴더 권한 오류에 대응했습니다. `ResultScreenDiagnostics`를 `VerboseLog=1` 전용으로 제한하고, `GameHud` `-0.0 ms`/`InvariantCulture`·`RemoveRange`·불필요 정리 방지 및 `FontFallback` `UnityEngine.Object` `?.` 제거·`SteamBuildInfo` 후행 슬래시 정규화를 적용했습니다.

### 업데이트 내성 강화

- **`ModReferenceScanner` / `HarmonyPatchClasses` / `LazyFieldRef` 강화.** 타입 선언 필드·`BaseType`·`GetInterfaces()` 검사, iterator/async 상태 머신 `MoveNext()` 간선, `MemberRef` 정적 필드 `.cctor` 간선, `LoaderExceptions` 중복 제거, 제네릭 문맥 중복 집계 방지를 추가했습니다. `HarmonyPatchClasses`가 `HarmonyPatchAll`/`HarmonyReversePatch`/`HarmonyILManipulator`/`HarmonyTargetMethod` 등 확장 특성을 인식하며, `LazyFieldRef`에 null 인스턴스 가드와 `TryResolve` 로그 예외 방어를 넣었습니다.

### 성능 최적화 및 정리

- **`FairyNoteProcessor` / `BmsParser` / `ModReferenceScanner` / `StableSort` 최적화.** `FairyNoteProcessor` `ByBmsNote` O(1) 역매핑·단일 패스 폴백 탐색·`bool[]` 사용 배열 전환, `BmsParser` `#WAV`/`#xxx02:` 빠른 사전 필터, `ModReferenceScanner` `MethodsByType` 캐시로 O(T²) 제거, `StableSort.SortedCopy` 불필요한 `ToArray()` 제거, `NoteCreateDataBuilder` 루프화 및 `AlbumManager.RegisterOriginalTitle` 단건 추가를 적용했습니다. 미사용 `ModLog.Info`·`LazyFieldRef.FieldName`·`BmsSummaryPrinter` 옵션 인자를 정리하고 BMS·시스템 문서를 현행화했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 291개 통과(`AuditRound15Tests` 신규 15개 포함). **인게임 실행은 하지 않았습니다.**

## [0.8.3] - 2026-12-01

### 버그 수정 및 안정성 강화

- **결과 화면 리트라이(Retry) 시 Addressables 크래시 해결 (`ResultSceneUpdaterPatch`).** `initializePreFade` 진입 시 커스텀 `MusicID`를 세이브 갱신에만 쓴 뒤 `Postfix`에서 원본 템플릿 `MusicID`로 복원해, 리트라이 시 `FairyModeScene`이 존재하지 않는 `"PCD_RHYTHM_54"` Addressable 키를 조회하며 멈추던 문제를 해결했습니다. 또한 `PathHelper.GetFullPathOrNull` 적용 및 코루틴 내 아트워크 대기/적용 구간 `try/catch` 격리를 추가했습니다.
- **곡 종료 무한 대기(`coMonitorGameEnd`)·BGM 조기 재생·BGA 준비 중 BGM 타임아웃 해결 (`BgmFinishTimePolicy`, `BgmGameEndMonitor`, `BgmLoader`, `BgmBgaInjector`).** 마지막 노트가 BGM 길이를 넘거나 오프셋이 음수일 때도 오디오 종료 샘플 안전 여유(`SafetyMarginSamples = 12000`) 안쪽에서 `currentJudgeSample > screenFadeEndSample`이 반드시 성립하도록 클램프하고 1.5초 미만 곡의 0-나눗셈을 방지했습니다. 또한 `BgmLoader`가 프리게임 화면 중 조기 재생하지 않도록 `wasPlaying`일 때만 재개하며, `BgmBgaInjector`가 BGM 주입을 BGA 디코더 준비 대기보다 먼저 실행하도록 순서를 바로잡았습니다.
- **플레이 씬 아트워크 캐시 히트 불일치·무이미지 앨범 누수·CPU RAM 점유 수정 (`CustomAssetManager`, `PlaySceneArtworkInjector`).** `GetCurrentAlbumArtwork()`를 도입해 캐시 히트 시에도 선택 참조를 갱신하고, 이미지가 없는 앨범은 이전 곡 아트워크를 비우며, 80ms 디바운스 전 빠른 진입 시 즉시 로드합니다. `LoadCustomArtwork`에 `LoadImage(..., true)`(`markNonReadable`)를 적용해 CPU 측 비압축 픽셀 버퍼를 즉시 해제했습니다.
- **곡 선택 프리뷰·팝업 취소·씬 전환 정적 참조 누수 수정 (`AudioClipPatch`, `PreviewAudioManager`, `GameFlowHooks`, `JudgmentBarPatch`, `NoteSpeedChaosPatch`, `SceneDetector`).** BGM 없는 커스텀 곡 선택 시 `CustomBgmPlayer.Cleanup()` 호출, `RestoreMutedAudioSources()`의 재사용 풀 `AudioSource` 덮어쓰기 가드, 시작 확인 팝업 취소 시 `mCurentMusicId` 원복 코루틴 래퍼를 적용했습니다. 플레이 씬 이탈 시 `JudgmentBarPatch`/`NoteSpeedChaosPatch`의 씬 객체 참조를 비우고, `MelonColor` ARGB 인자 순서를 `(255, 0, 255, 255)`(불투명 Cyan)로 바로잡았습니다.

### 업데이트 내성 강화

- **`GameCompatibility` 정적 생성자(`.cctor`) 연쇄 마비 격리 및 `SceneDetector` 진입점 분리.** `ConstantContracts`/`FieldContracts`를 `Lazy` 지연 생성으로 전환하고 `LogStartupReport` 각 단계를 개별 `try/catch`로 격리해 게임 타입 하나가 삭제돼도 `SetModReferenceScan`·`RecordHookFailure`·나머지 진단이 마비되지 않게 했습니다. `PauseInputHelper`를 `SceneDetector` 밖으로 분리해 `MelonMod` 진입점의 게임 타입 결합을 제거하고, `FairyNoteEditorLoader.MusicData` 5개 필드를 `FieldContracts`(총 51개)에 등록했습니다.
- **초기화 로그 순서 및 훅 방어 보강.** `CustomKeySettings.Initialize`를 `InitializeHarmony()` 앞으로 옮겨 `VerboseLog=1`이 Harmony·호환성 스캔 로그에도 적용되게 했고, `FontFallback.EnsureInstalled`를 `_isInitialized` 이후로 이동했습니다. `SteamApiHijacker.GetCurrentGameLanguagePatch`가 `SteamInitResult == null`에서도 OS 언어로 폴백하게 수정하고, `AutoPlayPatch`/`RecordBlockPatch`/`SongTitleMarqueePatch` 예외 방어를 보강했습니다.

### 성능 최적화 및 정리

- **`TextPatch` 원제목 조회 캐싱 및 단축 검사.** 앨범/ID별 원제목을 캐시해 점수·콤보 갱신마다 반복되던 딕셔너리 3회 조회와 짧은 문자열 부분 검색을 제거했습니다.
- **`SceneDetector.OnUpdate` 폴링 경량화.** 플레이 씬 중 `CustomKeySettings.PollFileChange()`를 건너뛰고 단일 `GetLastWriteTimeUtc` 호출로 이중 파일 stat을 줄였으며, `ParseBool` 중복 파싱·일반 씬 `BgmBgaInjector` 무의미 코루틴 시작·미사용 `using` 지시문을 정리했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 276개 통과(`AuditRound14Tests` 신규 8개 포함: `BgmFinishTimePolicy` 클램프/오프셋/짧은 곡/NaN, `SteamApiHijacker` null/false/true 폴백, `TextPatch` 캐시 무효화, `MusicData` 5개 필드 계약, `MelonColor` ARGB). **인게임 실행은 하지 않았습니다.**

## [0.8.2] - 2026-11-30

### 버그 수정 및 안정성 강화

- **`AlbumManager.CreateFallbackSongInfo` 폴백 무력화(dead-code) 수정.** `SongInfo.Title` 기본값이 `"custom chart"`여서 `info.txt`가 제목을 생략하거나 빈 경우에도 `string.IsNullOrWhiteSpace(info.Title)`가 거짓이 되어 BMS `#TITLE`·폴더명 폴백이 실행되지 않던 문제를 해결했습니다. `SongInfo.HasExplicitTitle`로 명시 설정 여부를 추적해, `info.txt`에 `title: custom chart`를 직접 적은 경우는 그대로 유지하고 제목 미지정·빈 제목은 BMS `#TITLE` 및 폴더명 폴백이 정상 동작합니다.
- **`TextPatch` 부분 제목 치환 조회 대상 수정 및 이중 치환 방지.** `AlbumManager.GetOriginalTitle`이 커스텀 `MusicID`를 조회해 부분 치환이 동작하지 않던 문제를 `MusicScrollViewHooks.TryGetTemplateSong` 기반 템플릿 매핑 조회로 바로잡고, `!string.Equals(value, songTitle, StringComparison.Ordinal)` 가드 및 커스텀 제목이 원제목을 포함할 때의 이중 치환 방지(`ReplaceOriginalTitleSafely`)를 적용했습니다.
- **`AudioClipPatch.NoticeChangedMusicPrefix` 중복 호출 시 프리뷰 음소거 유지.** 이미 처리된 같은 커스텀 곡에 대해 `noticeChangedMusic`이 다시 불릴 때 `RestoreMutedAudioSources()`를 건너뛰어 음소거 모니터 코루틴이 끊기거나 원본 프리뷰 음소거가 풀리지 않게 수정했습니다.
- **`CustomAssetManager.TryGetCustomArtwork` 전역 선택 부작용 제거.** 캐시 조회 함수가 `customArtworkSprite`를 즉시 덮어쓰던 부작용을 제거하고, 호출자(`LoadCustomArtwork`, `RequestCustomArtwork`, `LoadArtworkCoroutine`)에서 `requestedArtworkPath == imagePath` 검증 후에만 선택하도록 분리했습니다.
- **`CustomBgmPlayer` 프리뷰 캐시·네트워크 요청 방어.** 캐시된 프리뷰 `AudioClip`에 `HideFlags.DontUnloadUnusedAsset`를 설정하고 `LastWriteTimeUtc` 기반 캐시 무효화를 추가했으며, `new Uri` / `GetAudioClip` 예외 방어 및 `AddToCache` 중복 키 삽입 시 새 클립 `Destroy` 처리를 적용했습니다.
- **`BgmBgaInjector` 비플레이 씬 루프 종료 및 `BgmLoader` 진행 요청 중단.** `bgaDone` 조건에 `|| !_isPlayScene`을 추가해 일반 씬에서 쓸모없이 대기 루프를 돌지 않게 하고, `BgmLoader`가 `_activeRequest`를 추적해 `ReleaseLoadedClip`/`Reset` 시 `Abort()` + `Dispose()`로 즉시 정리합니다.

### 업데이트 내성 및 정리

- **`SceneDetector.OnUpdate` 일시정지 키 처리 예외 격리.** `HandlePauseKeyInput()` 호출부를 `try/catch`와 `_pauseInputDisabled` 플래그로 감싸 일시정지 멤버 JIT 실패가 `OnUpdate` 전체를 깨뜨리지 않게 보호했습니다.
- **Unity `?.` 정리 및 경계 `try/catch` 보강.** `BgaBgmSyncManager`·`ResultScreenDiagnostics`의 `UnityEngine.Object`에 대한 `?.` 연산자를 명시적 null 검사로 교체하고, `ArtworkUpdater`(`PathHelper.GetFullPathOrNull`), `ActiveSceneName`, `RecordBlockPatch.RequestSavePatch`에 `try/catch`, `SteamApiHijacker.InitializePostfix`에 `__instance == null` 조기 반환을 추가했습니다.
- **`GameCompatibilityTests` 계약 검증 강화.** `FieldContracts_CoverEveryNamedFieldRefInSource`가 단순 필드명이 아닌 `(Owner, Name)` 쌍을 검사하도록 강화하고, `gameEnums`에 `cRythmGamePauseMenuHud.State`를 추가했으며, `FieldContracts`와 중복되던 `NoteCreateData_KeyFieldsExistInGameAssembly`를 제거했습니다.
- **데드코드 및 스크립트 정리.** 미사용 `CustomMusicIdAllocator.Parse`/`Format`과 관련 테스트를 제거하고, 불필요한 `using System.Linq;`·중복 XML 주석·빈 줄을 정리했으며, `build_release.bat`·`test_debug.bat`의 비대화형 대기(`Wait60Seconds`)와 `.gitignore`(`.claude/`, `/GRC2-outline/`)를 정비했습니다.

### 성능 최적화

- **홀드/페어리 끝 노트 검증 O(N)화 (`EndNoteTimeLookup`).** `BmsNoteConverter.CheckMissingEndNotes`와 `BmsSummaryPrinter.AllStartNotesHaveEnd`의 O(Starts × Ends) 이중 루프를 `(Lane, IsLeft, 10ms 시간 버킷)` 기반 O(N) 조회로 통합했습니다.
- **`ApplyProximityFlags` 이분 탐색 전환.** 페어리 끝 샘플을 정렬된 리스트에 모아 `BinarySearch`로 O(Flick log Fairy)에 근접 플래그를 판정합니다.
- **메모리·할당 절감.** `BmsNoteConverter.ConvertBmsNotesToNoteCreateData`의 `finally`에서 `NoteCreateDataBuilder.ClearCache()`를 호출해 변환 후 역매핑 캐시를 즉시 해제하고, `FairyNoteProcessor` 중복 조회 제거, `TextMarquee` 상태 미변경 시 보간 문자열 할당 제거, `BmsParser` 정적 개행 구분 배열 추출을 적용했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 268개 통과(`AuditRound13Tests` 신규 8개 포함: `CreateFallbackSongInfo` BMS/폴더 폴백 및 명시 `"custom chart"` 유지, `TextPatch` 템플릿 매핑·이중 치환 방지, O(N) 끝 노트 버킷 경계/대규모 검증, 이분 탐색 근접 플래그 경계). **인게임 실행은 하지 않았습니다.**

## [0.8.1] - 2026-11-29

### 버그 및 리소스 누수 수정

- **아트워크 비동기 로드 영구 고착(Hang) 및 네이티브 리소스 누수 수정.** `CustomAssetManager.LoadArtworkCoroutine`에 `try/finally`를 적용해 예외가 나도 대기 콜백 목록(`PendingArtworkCallbacks`)이 반드시 정리되게 하고, 디바운스 후 유효 캐시를 먼저 확인해 중복 디스크 읽기를 막았습니다. 같은 경로 덮어쓰기 시 기존 `Sprite`/`Texture2D`를 파괴하고, `EvictCachedArtwork` 시 현재 선택 참조 정리, 동적 생성 아트워크·HUD 텍스처에 `HideFlags.DontUnloadUnusedAsset`를 설정해 씬 전환 시 캐시 증발을 막았습니다. `FontFallback` 폰트 생성 실패 시 네이티브 `Font` 해제도 보강했습니다.
- **BGM/BGA 네이티브 `AudioClip` 누수, 파괴 객체 2차 예외, 실패 후 무한 재시도·로그 도배 수정.** `BgmLoader`가 주입한 커스텀 `AudioClip`을 추적해 교체/`Reset` 시 `Destroy`하고, 로딩 완료 시 `cBGMBeatManager` 파괴를 확인합니다. `BgaInjector`가 대기 중 파괴된 `VideoPlayer`의 `catch` 2차 예외를 방어하고, `BgmInjector`/`BgaInjector`에 `IsExhausted`를 도입해 최대 시도 횟수 초과 후 2초마다 무한 재시도·로그를 찍지 않게 막았습니다. `BgaBgmSyncManager`의 `_videoPlayers == null` NRE와 실패 시 참조 잔류도 바로잡았습니다.
- **프리뷰 음소거 코루틴 경합 및 훅 안정성 보강.** `PreviewAudioManager`에 `_monitorVersion` 세대 카운터를 도입해 커스텀 곡 연속 전환 시 이전 코루틴이 새 코루틴을 조기 종료하던 경합을 해결했습니다. `MusicScrollViewHooks`의 `RemoveAll` 직후 빈 목록 방어, `TextPatch` 빈 제목 방어, `GameFlowHooks`/`ResultSceneUpdaterPatch` 비동기 아트워크 null·파괴 재검사, `NoteSpeedChaosPatch` 기능 해제 시 캐시 정리, `PlaySceneArtworkInjector` `finally` 및 `WaitForSecondsRealtime` 전환, `AlbumManager` 역방향 ID 사전 정리·`OrdinalIgnoreCase` 통일, `CustomKeySettings` UTF-8 인코딩 경고(`TextFileDecoder`), `ResultScreenDiagnostics` 음수 아틀라스 인덱스 방어, `SteamApiHijacker` DLC 폴더명 정수 파싱 엄격화를 적용했습니다.
- **파서·프로세서·동기화 수치 엣지 케이스 수정.** `BmsParser.CollectMeasureLengths`의 `Infinity`/오버플로 방어, `BmsNoteDataParser.ParseHexData` 불완전 토큰 내 비16진 문자 `0` 처리, `NoteProcessorHelper.CalculateTimeTolerance`의 `NaN`/`Infinity` 방어, `FairyNoteProcessor` 동일 Tick `Fairy`/`FairyEnd` 시 유효 시작 노트 유실 수정, `BgaSyncPolicy.WrapDrift` O(1) `%` 전환 및 `NaN`/`Infinity` 방어, `MarqueeTimeline` `NaN` 방어, `ModLog` null 키 방어를 추가했습니다.

### 업데이트 내성 강화

- **`ModReferenceScanner` 강화 (R15).** 타입의 메서드 목록 조회 자체가 실패(`TypeLoadException` 등)할 때 삼키지 않고 문제 기록 및 패치 클래스 격리 대상에 포함합니다. 메서드 지역 변수 `LocalType`과 `catch` 절 `CatchType`까지 검사하고, `InlineSwitch` 경계 오버플로 방어와 정적 필드 `.cctor` 간선의 제네릭 문맥 전달을 보강했습니다. `HarmonyPatchClasses.IsPatchClass`가 메서드 단위 `[HarmonyPatch]`도 인식합니다.
- **게임 계약 커버리지 확대 (R16).** `FairyNoteEditorLoader.NoteCreateData`의 나머지 사용 필드 6개(`noteSize`, `slideEndFlickDirection`, `isSimultaneouslyNoteConnectNote`, `isSameTimingWithFlick`, `isNearByFrontFlick4TapOrHold`, `isNearByFrontSlideEnd4Flick`)를 `FieldContracts`(총 46개)에, `cRythmGamePauseMenuHud.State.Active`와 `soRythmGameMusicDataMap.SorceTitleID.OTHER`를 `ConstantContracts`(총 31개)에 등록했습니다.
- **훅 예외 격리 및 `LazyFieldRef.IsAvailable` 보강 (R17).** `BgmGameEndMonitor`, `BgaCrossfadePatch`, `GameFlowHooks`, `MusicScrollViewHooks`, `ResultSceneUpdaterPatch`에 `IsAvailable` 검사를 추가하고, `UnityEngine.Object`에 대한 C# `?.` 오용을 명시적 null 검사로 교체했으며, 반복 호출 훅(`SongTitleMarqueePatch`, `CreditTextPatch`, `NoteSwayPatch`, `NoteSpeedChaosPatch`, `GameFlowHooks`)에 `try/catch`와 `ModLog.WarningThrottled`를 적용했습니다.

### 성능 및 병목 해결

- **`BmsNoteConverter.ApplyLoaderPostProcessing` O(N²) → O(N) 최적화 (P36).** 동시 노트 연결 루프에 `perfectSample`/홀드 끝 샘플 버킷과 2-pointer 병합 순회를 도입해 원본과 동일한 연결 결과를 유지하면서 고밀도 차트 변환 비용을 대폭 줄였습니다. `ApplyProximityFlags` 조기 `break`, `StableSort.SortInPlace` 전환, `HoldNoteProcessor` 미사용 역매핑 캐시 빌드 제거 및 `StableSort` 통일, `FairyNoteProcessor` 미사용 정렬·LINQ 제거, `BmsParser.CalculateNoteTimes` `StableSort` 전환을 함께 적용했습니다.
- **`TextPatch` 전역 `set_text` 훅 조건 순서 최적화 (P37).** 모든 텍스트 갱신에서 비싼 `string.IsNullOrWhiteSpace`보다 싼 상태 플래그(`!_isTextReplacementEnabled || !IsPlayOrLoadingScene()`)를 먼저 검사합니다.
- **`PreviewAudioManager.KeepMutedCoroutine` 할당 제거 (P38).** 0.1초 루프의 `WaitForSeconds`를 정적 재사용하고 `AudioSource[]` 배열 할당을 `out` 파라미터로 없앴습니다.
- **`SongInfoParser.LogParsedSummary` `VerboseLog=0` 시 LINQ 할당 제거 (P39)** 및 **`AlbumManager.CreateFallbackSongInfo` BMS 헤더 32KB 스트림 읽기 (P40)**, **`TextMarquee` 컴포넌트 조회 캐싱**을 적용했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 262개 통과(12차 감사 신규 12개 추가: 대용량 BMS 헤더 스트림 추출, 마디 길이 Infinity 방어, 불완전 16진 토큰, BPM NaN 허용치, 동일 Tick 페어리 시작 유지, O(N) 동시 노트 버킷 후처리, WrapDrift 비유한값, MarqueeTimeline NaN, ModLog null 키, 메서드 단위 HarmonyPatch, BgmLoader GetAudioType null, R16 계약 등록 확인). **인게임 실행은 하지 않았습니다.**

## [0.8.0] - 2026-11-29

### 업데이트 내성 강화 (게임이 업데이트돼도 원본 게임은 지킴)

- **모드 IL 참조 점검과 훅 격리 (R12).** 시작할 때 Harmony를 적용하기 전에, 모드가 코드로 직접 쓰는 게임·엔진 멤버(`mIsPausing`, `mCurentMusicId`, `judgeType` 등 약 350개 — 기존 필드 계약에 없던 것)를 지금 설치된 게임에서 전부 해석해 봅니다. 스팀 자동 업데이트로 그중 하나가 사라지면 그 멤버를 쓰는 메서드는 처음 불릴 때 통째로 실패하고, 그게 패치 메서드면 예외가 원본 게임 메서드로 새어 **원본 곡까지 시작·판정이 깨질** 수 있었습니다(시작 점검은 "통과"). 이제 시작 로그에 `[호환성] 모드 코드가 찾지 못한 참조: …`로 정확한 메서드와 멤버를 남기고, 사라진 멤버에 닿는 **패치 클래스만 적용하지 않아** 그 기능만 꺼지고 게임은 원본대로 동작합니다. 점검 결과가 비정상적으로 많이 실패하면(런타임 차이 의심) 아무 훅도 끄지 않습니다. 점검 시간은 테스트 호스트 기준 약 7ms입니다.
- **패치 대상 게임 타입이 사라졌을 때 모드 초기화 전체가 멈추던 문제 수정 (R13).** `[HarmonyPatch(typeof(게임타입))]`의 타입이 없어지면 특성 읽기 예외가 초기화 밖으로 새어 시작 점검·곡 스캔까지 실행되지 않았습니다. 이제 그 패치 클래스만 실패로 기록하고 나머지는 계속합니다.
- 시작 점검 통과 줄에 확인한 게임 참조 수가 나옵니다: `[호환성] 점검 통과 (필드 40개, 상수 29개, 씬 7개, 게임 참조 N개, 훅 클래스 전부 적용).`

### 버그 수정

- **같은 시각 노트의 순서가 뒤섞이던 회귀 수정 (P34).** 0.7.7~0.7.8에서 정렬을 `OrderBy`에서 `List.Sort`로 바꾸면서 정렬이 불안정해져, 같은 Tick의 왼쪽·오른쪽 동시 노트가 파일 순서와 반대로 놓일 수 있었고, 노트 변환이 캐시된 차트 목록을 매번 다시 정렬했습니다. 원본 로더처럼 안정 정렬로 되돌리고(이미 정렬된 차트는 할당 없이 그대로), 변환은 캐시를 바꾸지 않습니다.
- **기록 차단 원복의 배열 확인 보강 (R14).** BlockSave가 기록을 되돌릴 때 하이스코어·콤보·플레이 수·클리어 뱃지 배열을 모두 확인합니다(하나라도 짧으면 일부만 되돌아가던 가능성 제거).
- **결과 화면 아트워크 대기 시간 제한을 실제 시간으로 (P35).** `timeScale`이 0인 구간에서도 10초 제한이 끝납니다.

### 문서

- `업데이트_대응_가이드.md`에 새 시작 로그 줄(`모드 코드가 찾지 못한 참조`, `패치 클래스 … 적용 안 함`)을 읽는 법, `HOOK_MAP.md`·`Harmony/README.md`에 격리 규칙(게임 멤버를 쓰는 로직은 패치 클래스와 같은 최상위 클래스 안에 둘 것), `알려진_문제.md` U절을 추가했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 250개 통과(모드 참조 점검 13개: 설치 게임 대상 실패 0, 멤버 사라짐 흉내 시 해당 패치만 격리, 정적 초기화 경로, 신뢰도 안전장치, IL 명령 정렬 / 정렬 안정성 3개 추가). **인게임 실행은 하지 않았습니다** — 다음 실행 때 시작 로그의 `게임 참조 N개`(0이 아니어야 함)와 `패치된 게임 메서드 42개`가 그대로인지 확인하세요.

## [0.7.9] - 2026-11-28

### 기능 및 편의성 강화

- **info.txt 없는 커스텀 차트 BMS 헤더(#TITLE, #ARTIST) 자동 추출 및 폴백 (F1).** info.txt를 작성하지 않고 BMS 파일만 넣은 경우에도 첫 번째 BMS의 `#TITLE`과 `#ARTIST` 헤더를 자동으로 읽어 인게임 곡명 및 크레딧에 반영합니다. `#TITLE`이 없는 경우 폴더 이름을 곡명으로 활용하여 원본 일본어 곡명이 노출되는 문제를 방지합니다.

### 업데이트 내성 및 계약 강화

- **`FairyNoteEditorLoader.NoteCreateData` 핵심 필드 계약 9개 등록 (R11).** 모드가 생성하여 게임에 직접 주입하는 핵심 노트 구조체인 `NoteCreateData`의 주요 필드(`perfectSample`, `laneLeftRightID`, `subLaneID`, `noteTypeID`, `directionIndex`, `turnDireciton`, `connectNodeDataArray`, `simultaneouslyNote`, `isLast`)를 `GameCompatibility.FieldContracts`에 정식 등록하여 게임 업데이트에 따른 구조 변경을 조기 감지합니다.

### 성능 및 안정성 최적화

- **`HoldNoteProcessor` LINQ 체인 및 이중 해시 룩업 제거 (P31).** `BuildHoldStartMap`의 `allBmsNotes.Where` 이터레이터 제거, `Sum` 람다를 단순 루프로 전환, `BuildNoteListBySample`의 `ContainsKey` + 인덱서 2회 조회를 `TryGetValue` 1회 조회로 단축하여 해시 룩업 및 메모리 가비지를 절감했습니다.
- **`BmsNoteConverter` 주입 검증 시 가비지 할당 제거 (P32).** `CheckIncompleteConnectedNotes`에서 `noteList.Where(...).ToList()`를 인덱스 루프로 개편하여 정상 변환 시 힙 할당 0을 달성하고, `CheckMissingEndNotes`의 `Any` 람다 클로저를 전용 정적 헬퍼 `HasMatchingEndNote`로 분리하여 $O(N)$ 클로저 할당을 제거했습니다.
- **`AlbumManager` 경로 대소문자 방어 및 앨범 선택 최적화 (P33).** `FindOrScanAlbum`에서 Windows 경로 대소문자 불일치를 방어하고 LINQ `FirstOrDefault` 가비지를 제거했으며, `SelectDefaultAlbum`에서 불필요한 전체 앨범 재정렬 대신 캐시된 `GetAlbumsSortedByKey()`를 재사용하도록 개선했습니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 234개 통과(BMS 헤더 추출 검증, 대소문자/콜론 지원, 마디 영역 진입 시 중단, NoteCreateData 필드 계약 등록 및 런타임 일치 검증 등 5개 추가).

## [0.7.8] - 2026-11-28

### 기능 및 파서 완전성 (숙제 해결)

- **BMS 채널 02 마디 길이 변경(#xxx02:factor) 지원 (E1 완전 해결).** 기존에 미지원 숙제로 남아 있던 채널 02 마디 길이 배율을 파싱 및 누적 Tick 계산에 완벽 반영했습니다. 3/4박, 5/4박, 6/8박 등 변박 마디가 포함된 BMS 차트에서도 이후 마디의 모든 노트와 BPM 타이밍이 정확하게 계산됩니다.

### 성능 및 안정성

- **`FairyNoteProcessor` 시작 노트 탐색 단일 패스 최적화 (P29).** `FindStartNoteObject`에서 `Where`, `OrderBy`, `ThenBy` LINQ 체인으로 매번 발생하던 람다 및 힙 할당을 단일 for 루프로 교체하여 가비지 생성을 $O(1)$ 수준으로 제거했습니다.
- **`BmsParser` 노트 리스트 정렬 무결성 보장 (P30).** 마디 정의 순서가 뒤섞인 BMS 파일이라도 파싱 완료 시 `notes` 리스트가 Tick 순으로 완벽하게 오름차순 정렬되도록 보장했습니다.

### 업데이트 내성 및 계약 강화

- **`soRythmGameMusicDataMap.MusicData` 핵심 필드 계약 등록 (R10).** 원본 곡 데이터의 핵심 식별자 및 필드인 `id`, `charactorID`, `movieClipFileName`을 `FieldContracts`에 등록하여 게임 업데이트 시 구조 변경을 즉시 감지합니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 229개 통과(마디 길이 배율 파싱 및 타이밍 검증, 마디 역순 정렬 검증, MusicData 필드 계약 등 3개 추가).

## [0.7.7] - 2026-11-27

### 성능 및 최적화

- **`BmsNoteConverter` 인플레이스 정렬 및 `OrderBy` 람다 할당 제거 (P26).** `ClassifyAndConvertNotes`에서 `bmsNotes.OrderBy(...)`로 매 변환마다 발생하던 람다 인스턴스, 정렬 버퍼, 열거자 할당을 `List.Sort` 인플레이스 정렬과 인덱서 루프로 전환하여 힙 가비지를 $O(1)$ 수준으로 제거했습니다.

### 견고성 및 파서 안전성

- **`BmsParser` 인코딩 안전성 및 `TextFileDecoder` 적용 (P27).** BMS 파일을 `File.ReadAllBytes`와 `TextFileDecoder.Decode`를 통해 읽도록 개선하여 BOM 및 다양한 환경에서의 인코딩 무결성을 보장하고, 메모리 기반 파싱 메서드 `ParseBmsText`를 추가했습니다.
- **`BmsNoteDataParser` 홀수 자릿수 패딩 안전성 강화 (P28).** 마디 데이터가 `valueWidth`의 정수배가 아닐 때 남은 자투리 토큰을 조용히 버리지 않고 상위 비트 0 패딩을 수행하여 슬롯 정렬 오프셋을 안전하게 유지합니다.

### 업데이트 내성 및 계약 강화

- **`PlayerMusicPlayData` 세이브 핵심 필드 계약 등록 (R9).** 세이브 슬롯 확장 시 사용되는 `sSaveDataDirector.PlayerMusicPlayData`의 핵심 필드 5개(`highScoreArray`, `maxComboArray`, `playCountArray`, `playFlagArray`, `isNew`)를 `FieldContracts`에 등록하여 게임 업데이트 시 세이브 직렬화 구조 변경을 즉시 감지합니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 226개 통과(BmsParser 메모리 텍스트 파싱, ParseHexData 홀수 자릿수 패딩, PlayerMusicPlayData 필드 계약 등 3개 추가).

## [0.7.6] - 2026-11-27

### 성능 및 최적화

- **`SongInfoParser` 텍스트 분할 메모리 할당 제거 (P24).** 기존 `text.Split`으로 인한 거대 문자열 배열 힙 할당을 `StringReader` 스트림 기반 순회로 변경하여 O(1) 수준의 최소 메모리로 줄바꿈 및 주석을 파싱합니다.
- **결과 씬 아트워크 적용 코루틴 수명 주기 검사 강화 (P25).** `ResultSceneUpdaterPatch` 코루틴 루프에서 `updater == null || !updater` 검사를 추가하여 씬 전환 중 네이티브 객체가 파괴된 경우 즉시 탈출하도록 보강했습니다.
- **`SceneDetector.HandlePlayScene` 로직 정리.** 플레이 씬 진입 시의 중복된 앨범/아트워크 주입 로직을 단일 진입점으로 통합했습니다.

### 업데이트 내성 및 계약 강화

- **`TurnDirection` 및 `NoteSize` enum 계약 추가 (R8).** `NoteFieldInitializer`와 `NoteCreateDataBuilder`에서 사용하는 `IntiCreates.RythmGame.TurnDirection`(Right=0, Left=1) 및 `NoteSize`(Scale1=0)를 `GameCompatibility.ConstantContracts`와 검증 테스트에 추가하여 게임 업데이트 시 enum 멤버 값 변동을 즉시 감지합니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 223개 통과(SongInfoParser 스트림 및 개행 처리 테스트, ConstantContracts TurnDirection/NoteSize 계약 검증 등 3개 추가).

## [0.7.5] - 2026-11-26

### 성능

- **아트워크 캐시 순서를 LRU(`RecentKeys`)로 전환하고 stale 경로를 즉시 제거했습니다.** 예전의 큐 방식은 다시 선택한 곡의 캐시 순서가 갱신되지 않았고 파일 수정으로 무효화될 때 큐에 찌꺼기가 남았습니다. 이제 BMS·프리뷰 캐시와 동일한 LRU로 일관화되어 가장 오래 쓰지 않은 텍스처를 안전하게 해제합니다.
- **BGA 준비 대기 루프에서 매 프레임 LINQ 람다 할당을 없앴습니다.** 비디오가 준비될 때까지 60fps로 `All(vp => vp.isPrepared)` 람다를 생성하던 것을 인덱서 루프로 바꿨고, URL 인코딩 여부 판단에 쓰던 `#%?` 문자 배열도 재사용하도록 캐시했습니다.
- **BGM 파일 선택을 단일 패스(Single Pass) 탐색으로 최적화했습니다.** 후보 목록을 `OrderBy`로 새로 정렬하고 `FirstOrDefault`를 3번 돌던 대신 한 번의 루프로 ogg, mp3, wav 우선순위와 파일명 순서를 판별해 불필요한 힙 할당을 제거했습니다.

### 업데이트 내성 및 견고성

- **문자열 서수 비교를 일관화했습니다.** `TextPatch`와 `BgaBgmSyncManager`에서 문화권에 영향받을 수 있는 문자열 포함 여부 검사를 `StringComparison.Ordinal[IgnoreCase]` 기반으로 바꿨습니다.
- **`FairyNoteEditorLoader.NoteCreateData` 핵심 필드를 계약 테스트로 보호합니다.** `perfectSample`, `laneLeftRightID`, `directionIndex`, 게임 오타인 `turnDireciton` 등 9개 필드의 존재를 단위 테스트에서 검증합니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 220개 통과(BGM 선택 단일 패스, RecentKeys 제거 및 용량 관리, NoteCreateData 필드 계약 등 6개 추가). **게임에서 실행해 확인하지는 않았습니다.**

## [0.7.4] - 2026-11-26

### 고침

- **스팀 없이 처음 실행하면 한국어 OS에서도 게임이 영어로 시작하던 문제.** 모드가 대신 알려 주는 언어 이름이 `korean`이었는데
  게임은 스팀 정식 이름 `koreana`만 알아 영어를 골랐습니다. 일본어·중국어(간체/번체)·프랑스어·독일어·이탈리아어·포르투갈어(브라질)·스페인어도
  이제 OS 언어대로 시작합니다. 세이브가 없는 첫 실행에만 해당합니다.
- 곡 선택 프리뷰 음악 캐시가 드물게 방금 불러온 곡을 놓치던 순서 버그를 고쳤습니다(다시 고른 곡은 가장 최근으로 기억).

### 성능

- 곡 선택 화면에 들어갈 때 곡 목록을 만들면서 전체 곡 정렬과 ID 배정을 4번씩 반복하던 것을, 곡 폴더가 바뀌지 않았으면 한 번만 하도록 줄였습니다.
  곡이 많을수록 곡 선택 진입이 가벼워집니다.

### 진단

- `info.txt`가 UTF-8이 아니면(메모장 ANSI 저장 등) 제목이 깨지는 이유를 알 수 있게 경고를 남깁니다. 게임에 한국어/일본어 ANSI 디코더가 없어
  자동으로 고쳐 읽을 수는 없으니, 메모장에서 인코딩을 UTF-8로 골라 다시 저장하세요.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 214개 통과(설치된 게임의 언어 판정 문자열과 대조하는 테스트 포함). **게임에서 실행해 확인하지는 않았습니다.**

## [0.7.3] - 2026-11-25

### 업데이트 내성

- **게임 씬 이름도 시작 점검에 넣었습니다.** 모드는 씬 이름으로 BGM/BGA 주입·결과 화면 기록 차단·제목 치환을 켜고 끄는데,
  게임 업데이트로 씬 이름이 바뀌면 이 기능들이 아무 로그 없이 꺼졌습니다. 이제 시작할 때 게임 빌드 설정의 씬 목록과 대조해
  없는 이름을 `[호환성] 게임 씬 '…'이(가) 없습니다` 오류로 남기고 문제 수에 셉니다. 씬 이름은 `GameSceneNames` 한 곳에만 둡니다.

### 성능

- 같은 예외가 매 프레임·매 판정·매 글자 설정마다 반복될 때 경고가 초당 수백 줄 찍히던 것을 1·10·100·1000…번째만 남기도록 줄였습니다
  (판정바 HUD, 판정바 갱신, 제목 치환, BGA 동기화). 콘솔 출력 자체가 게임을 느리게 만들 수 있었습니다.
- 한 번 실행하는 동안 플레이한 곡의 BMS 노트를 전부 메모리에 들고 있던 것을 최근 8곡까지만 남깁니다. 곡을 많이 넣고 오래 플레이해도 메모리가 계속 늘지 않습니다.

### 문서

- 0.7.2 변경 내역의 진단 캡처 경로를 `UserData\GRC2\result_screen_last.png`로 바로잡았습니다(역슬래시가 빠져 있었음).

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 194개 통과. **게임에서 실행해 확인하지는 않았습니다**(다음 실행 때 시작 로그의 `[호환성] 점검 통과 (… 씬 7개 …)` 줄을 확인).

## [0.7.2] - 2026-11-25

### 고침

- **커스텀 곡 플레이를 시작할 때 화면이 끊기던 문제(BGA 렉).** 게임은 BGM을 약 2초 늦게 흘려 보내는데 영상은 먼저 재생됐다가
  2초를 되감았고, 그 뒤로도 0.1초만 어긋나면 1초마다 mp4를 다시 탐색해 영상이 계속 끊겼습니다. 이제 BGM이 실제로 흐를 때까지 영상을
  멈춰 두고, 작은 차이(0.04~0.5초)는 재생 속도(0.9~1.1배)로 천천히 맞추며, 0.5초 이상 어긋날 때만 탐색합니다.
  게임을 일시정지하면 영상도 멈춥니다.
- BMS 마디 번호(`#00111:` 등)에 전각·아랍 숫자가 섞이면 파서가 예외를 내고 그 차트의 노트를 전부 버릴 수 있던 것을 막았습니다.
  숫자는 ASCII `0-9`만 읽습니다(곡 정보 난이도 숫자, Steam Build ID도 같음).

### 로그

- 부팅·메뉴 씬이 바뀔 때마다 찍히던 `[BGAPlayerHook] 오디오 동기화 모니터링 중지`를 실제로 동기화하던 때만 남깁니다.

### 진단 (결과 화면 제목 한자 □)

- 결과 화면 곡 제목의 간체 한자가 □로 보이는 문제를 조사하기 위해, **게임을 켠 뒤 첫 커스텀 곡 결과 화면에서 한 번만**
  화면의 글자 칸 정보를 `[결과 화면 진단]` 줄로 남기고 `UserData\GRC2\result_screen_last.png`로 화면을 캡처합니다(같은 파일에 덮어씀).
  원인을 찾아 고치면 이 진단은 지웁니다. 로그와 캡처 이미지를 보내 주시면 도움이 됩니다.

### 검증

- 게임 PC에서 빌드(경고 0)·단위 테스트 184개 통과, 설치본 Build ID·MVID·MelonLoader·Unity가 검증 기준과 같음.
- BGA 수정은 게임에서 커스텀 곡을 두 번 끝까지 플레이해 확인했습니다(시작 때 탐색 한 번, 이후 끊김 없음, 일시정지 때 영상도 멈춤).
  숫자 정규식·로그·진단 1회 제한 변경은 빌드·테스트로만 확인했습니다.

## [0.7.1] - 2026-11-24

### 성능

- BPM이 바뀌는 차트에서 노트 시간을 계산할 때 노트마다 BPM 변화 목록을 처음부터 훑던 것을 이분 탐색으로 바꿨습니다.
  변속이 많은 곡일수록 플레이 진입이 빨라집니다. 결과 값은 예전과 비트 단위로 같습니다(테스트로 고정).
- BMS·곡 정보(info.txt)·설정 파일을 읽을 때 줄마다 하던 문화권 의존 문자열 비교를 서수 비교로 바꿨습니다.

### 업데이트 내성

- 시작 점검(`[호환성]`)과 `tools/check_game_version.ps1`이 MelonLoader 버전(검증 0.7.3)과 Unity 버전(검증 2021.3.31f1)도 비교합니다.
  게임은 그대로인데 MelonLoader만 올렸을 때도 알 수 있습니다.
- 플레이 화면의 아트워크 이미지(이름으로 찾음)를 못 찾으면 씬마다 한 번 로그를 남깁니다. 예전에는 게임 UI 이름이 바뀌어도 아무 표시가 없었습니다.
- 문화권 의존 문자열 비교와 상세 로그 보간 구멍의 부작용을 소스 검사 테스트로 막습니다.

### 검증

- 게임 PC에서 빌드·단위 테스트 169개 통과(설치본 Build ID·MVID·MelonLoader·Unity가 검증 기준과 같음). **인게임 확인은 아직 하지 않았습니다.**
  0.7.0의 확인 항목(아래)과 함께, 시작 로그에 MelonLoader·Unity 경고가 없는지 봅니다.

## [0.7.0] - 2026-11-23

### ⚠ 꼭 읽어 주세요: 커스텀 곡 MusicID 배정 방식 변경

- 0.6.0의 `UserData\GRC2\musicid_map.txt`(폴더 → MusicID 표)를 없앴습니다. MusicID는 이제 실행할 때마다 `hwa` 폴더 이름순으로
  메모리에서만 정합니다. 남아 있는 맵 파일과 `MelonPreferences.cfg`의 `[GRC2_MusicID]` 섹션은 시작할 때 자동으로 지웁니다.
- 그래서 **앞 이름의 곡 폴더를 추가·삭제하면 뒤 곡들의 ID가 밀립니다.** `BlockSave=0`으로 남긴 기록과 마지막 선택 곡이
  다른 곡에 붙어 보일 수 있습니다. 기록을 남기는 분은 폴더를 이름 끝에 추가하세요. 한 실행 안에서는 ID가 바뀌지 않습니다.

### 고침

- **모든 훅이 두 번씩 걸리던 문제.** MelonLoader가 모드의 Harmony 패치를 자동으로 한 번, 모드가 직접 한 번 더 적용하고 있었습니다
  (`HarmonyDontPatchAll` 누락). 그 결과
  - 플레이 시작 때 BMS 노트 변환이 두 번 돌았고(알려진_문제 P4, 로딩 약 8~17ms 낭비),
  - 판정바 틱·라벨이 판정마다 두 번 들어갔고,
  - 노트 속도 카오스(`NoteSpeedChaos`)의 배율이 두 번 곱해졌고(설정한 범위보다 훨씬 크거나 작게),
  - 커스텀 제목에 원곡 제목이 들어 있으면(예: 원곡 `A`, 커스텀 `A (Remix)`) 제목이 두 번 치환될 수 있었습니다.
  이제 모드 쪽 적용(실패 시 클래스별 격리)만 남깁니다.
- 시작 시 점검하던 게임 enum/const 값이 빌드 때 숫자로 박혀 업데이트를 못 잡던 문제(이름으로 런타임 조회).
- 게임 업데이트로 훅 대상 메서드가 사라져 일부 기능이 꺼져도 시작 로그가 `[호환성] 점검 통과`라고 찍히던 문제.
  이제 `[호환성] 훅 적용 실패: …`로 문제 수에 들어갑니다.
- `AutoPlay=1`일 때 게임 업데이트로 오토플레이 필드가 사라지면 곡 로딩 자체가 실패할 수 있던 문제.

### 새 기능

- 곡 선택 화면에서 잘리던 긴 곡 제목이 옆으로 흘러갑니다(넘칠 때만, 원본 곡 포함).

### 업데이트 내성

- 게임 필드에 이름으로 접근하는 19곳을 `LazyFieldRef`로 바꿨습니다. 예전에는 게임 업데이트로 필드 하나가 사라지면 그 패치 클래스의
  정적 초기화가 실패해 같은 클래스의 다른 기능(예: 결과 화면의 제목·아트워크·난이도 전부)까지 멈췄습니다. 이제 그 필드를 쓰는 기능만
  꺼지고 `[호환성] … 필드를 찾지 못해` 경고가 한 번 남습니다. 필드가 없을 때 대체 경로가 있는 곳(곡 선택 아트워크, 프리뷰 음소거)은
  대체 경로로 넘어가고, BMS 차트를 넣지 못하면 플레이 화면에 경고를 띄웁니다.
- 노트 변환·판정이 쓰는 게임 enum 멤버 26개를 시작 점검(`[호환성]`)에 넣었습니다. 원본 곡 추가로 커스텀 ID 시작 번호가 바뀌면 경고합니다.
- `tools/check_game_version.ps1`: 게임을 켜지 않고 설치본의 Build ID·어셈블리 MVID를 검증 기준과 비교합니다.

### 성능

- BGA 동기화 루프가 BGM 매니저·오디오 소스를 못 찾을 때 0.1초마다 씬 전체를 훑던 것을 1초 간격으로 줄였습니다.
- 노트 속도 카오스의 레인 배율 조회 키를 열거형 튜플에서 정수로 바꿨습니다(노트마다 매 프레임, 박싱 제거 — P5).
- 상세 로그(`VerboseLog=0`, 기본)가 꺼져 있으면 로그 문자열을 아예 만들지 않습니다. 홀드 노트마다·곡마다·곡 목록 갱신마다 버려지던
  문자열 할당이 사라졌습니다.
- 곡 선택 화면에 처음 들어갈 때 모든 커스텀 곡 제목·크레딧의 한자·가나를 폰트 아틀라스에 미리 굽던 진단을 상세 로그 전용으로 바꿨습니다
  (곡이 많을수록 첫 진입이 느려지고 아틀라스 메모리가 늘던 부분). 화면에 나오는 글자는 그대로 그려집니다.
- 커스텀 콘텐츠 주입 여부를 볼 때마다 활성 씬 이름 문자열을 새로 만들던 것을 씬이 바뀔 때만 읽게 했습니다.
- BMS 16진 파서·홀드/페어리 매칭·폴더 지문 계산의 할당 제거, 상시 코루틴의 `WaitForSeconds` 재사용, 정규식 캐싱, 현재 곡 BGM 선택 결과 캐시 등.

### 검증

- 게임 PC에서 `tools/release.ps1`로 빌드·단위 테스트 158개 통과(설치본 Build ID·MVID가 검증 기준과 같음). **인게임 확인은 아직 하지 않았습니다.**
- 인게임 확인할 것: 플레이 시작 로그에 `[NoteArrayHooks] BMS 노트 교체 완료`가 **한 번만** 찍히는지, 시작 로그
  `[SceneDetector] 패치된 게임 메서드 N개`와 `[호환성] 점검 통과 (필드 23개, 상수 26개, 훅 클래스 전부 적용).`
- 대상 게임: GUNVOLT RECORDS Cychronicle (Steam Build 13530823, Unity 2021.3.31f1), MelonLoader 0.7.3
