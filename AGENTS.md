# GRC2 — 인수인계 허브 (AGENTS.md)

> **GUNVOLT RECORDS Cychronicle** 커스텀 차트 모드 (v0.16.2, 2027-01-02). BMS·BGM·BGA·아트워크 주입 및 스팀/DLC 우회 (`GRC2.sln`).

## 핵심 환경 & 기준 버전

- **런타임:** Unity `2021.3.31f1` / **Mono** / x64 · MelonLoader `0.7.5` (0.7.3도 검증됨, Mono 게임이라 `MelonLoader\net35` 쪽이 로드됨) · 프로젝트 `net472` (`LangVersion` 10.0)
- **Steam:** AppID `2585040` · Build **`13530823`** (스팀판 `AutoUpdateBehavior=0`, `.acf` 미고정)
- **디컴파일:** 게임 `Assembly-CSharp.dll`을 푼 C#은 레포 루트 `Decompiled\`(요약본 `Decompiled-outline\`), 둘 다 `.gitignore` 대상(게임 원본이라 커밋 금지)
- **기본 경로:** 독립 사본 `H:\GUNVOLT RECORDS Cychronicle hwa` (Build `13530823` 고정, `Mods\` 기본 배포; 세이브 `persistentDataPath`는 스팀판과 공유)

## 상시 불변 규칙 (Always-On Invariants)

1. **Harmony 이중 패치 금지 & IL 격리:** `[assembly: MelonLoader.HarmonyDontPatchAll]` 유지. `PatchAll`·`UnpatchSelf`를 쓰지 않고 `PatchTypesOneByOne`으로 클래스마다 적용 + `GameCompatibility.RecordHookFailure`(R46), 깨진 참조는 `ModReferenceScanner`로 격리. 모든 패치 메서드는 예외를 게임으로 흘리지 않도록 `try-catch`로 격리(`HookExceptionIsolationTests`가 IL로 전수 검사).
2. **필드·상수·씬 계약:** 필드는 `LazyFieldRef<T, F>`(`IsAvailable` 확인, `static readonly FieldRefAccess` 금지) + `FieldContracts`, enum/const는 `RuntimeEnumValue`/`RuntimeConstValue` + `ConstantContracts` 검증. 씬 이름은 `GameSceneNames` 전용(`MusicSelectScene_Hasegawa` → `StartsWith("MusicSelectScene")`).
3. **안전성·성능:** 문자열 비교는 `Ordinal[IgnoreCase]`, 정규식 숫자는 `[0-9]`만, 대소문자 무시 정규식은 `CultureInvariant`도 함께(125차, 터키어 I). 상세 로그는 `ModLog.Verbose($"...")`(부작용 금지), 반복 경고는 `ModLog.WarningThrottled`, 동시 노트는 `StableSort`. catch의 로그는 예외 객체를 넘긴다(`ModLog.Warning(msg, ex)`·`ErrorLogger.LogException` — 사라진 게임 멤버 예외가 `compat_report.txt`에 남음, 54차).
4. **우회·세이브·ID:** `SteamAPI.Init` 실패를 `true`로 강제 금지. `BlockSave`는 결과 씬 4필드 복원으로만 좁힘. MusicID(`54~7999`)는 외부 맵 파일 없이 메모리(`_sessionMap`) 배정.
5. **릴리스 에셋 및 버전 정책 (2026-12-01, 2026-12-16):** GitHub 릴리스에는 `.zip` 대신 빌드된 **`.dll` 파일 자체**를 개별 첨부. 패치 번호가 50 이상이 되면 중간 숫자(마이너 버전)를 올린다(예: `0.10.50` 대신 `0.11.0`, `release.ps1`과 `ReleaseVersionPolicyTests`가 자동 검증).
6. **문서의 코드 이름·수치 검증 (2026-12-07):** 살아 있는 문서의 `` `형식.멤버` ``는 `DocsCodeReferencesTests`가 모드·게임 어셈블리와 대조하고, 버전·테스트 수·소스 파일 수는 `DocsVersionsAndCountsTests`·`DocsReadmeAndToolsTests`가 대조한다. 이름을 바꾸면 문서도 고치고, 지운 이름을 기록할 때는 백틱 없이 쓴다.
7. **보고서 키·테스트 독립 (2026-12-09):** 새 `RecordRuntimeIssue` 키는 업데이트 가이드의 `[실행 중]` 항목 표에 같이 적는다(`DocsRuntimeIssueKeysTests`). 새 테스트는 회차 번호가 아니라 다루는 주제로 이름 지은 파일에 넣는다(`BmsStopTimingTests`처럼. 2027-01-02에 `AuditRound번호Tests` 145여 개를 주제 이름으로 바꿨고, 옛 번호는 파일 머리말의 "번호차"로 찾는다). 테스트는 클래스 하나만 골라 돌려도 통과해야 한다(해석기는 `TestModuleInitializer`). CRLF 파일은 `sed -i` 대신 Edit 도구로 고친다. 모드의 전역 상태(곡 표·설정·호환성 기록)를 바꾸는 테스트 클래스는 `[Collection("ModLog 전역 상태")]`에 넣는다(병렬 경합, 125·130차 `InfraGlobalStateIsolationTests`).

## 핵심 빌드·테스트·배포 명령

```powershell
dotnet build "GRC2\GRC2.csproj" -c Release
dotnet test "GRC2.Tests\GRC2.Tests.csproj"   # 게임 폴더의 Mono에서도 JIT·패치 적용·전체 테스트를 돌림(게임은 안 켬, 소리 없음)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_game_version.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1   # 곡 폴더 점검(48kHz·UTF-8·차트 경고, 게임 없이)
python tools\playtest\run.py --dll "GRC2\bin\Release\net472\GRC2.dll"   # 게임을 켜서 시험 곡을 직접 치고 노트 시각 대조(약 2분, 소리·저장 없음, 끝나면 설정과 시험 곡을 되돌림). v0.16.0부터 진행은 모드 안의 Core\SmokeTest.cs가 하고, 스크립트는 config.txt에 SmokeTest=1만 켭니다
build_debug.bat   # 또는 build_release.bat / test_debug.bat
.\tools\release.ps1 -Publish -Deploy   # 게시 + hwa 사본 Mods 배포·해시 확인(게임이 꺼져 있어야 함, 기준 빌드와 다르면 게시 중단)
```

## 주제별 상세 문서 라우팅

| 작업 영역 | 문서 | 포함 내용 |
|---|---|---|
| 환경·버전·훅 | [environment-and-hooks.md](docs/handover/environment-and-hooks.md) | 릴리스 이력, git 원격, Steam/사본, Mono/디컴파일, `SceneDetector` 시작·훅 시그니처 |
| 빌드·배포·릴리스 | [build-and-release.md](docs/handover/build-and-release.md) | `GamePath` 덮어쓰기, 스크립트(`build_*.bat`, `test_debug.bat`, `check_game_version.ps1`, `check_songs.ps1`, `release.ps1`), 게임 Mono 확인(`tools/GameMonoHost`), `.dll` 규칙 |
| 설계 의도·우회 | [rationale.md](docs/handover/rationale.md) | 스팀/DLC 우회, 세이브, BGA/BGM, 폰트 fallback, MusicID, `GameCompatibility`·최적화 |
| 실패 이력 | [dead-ends.md](docs/handover/dead-ends.md) | 금지 패턴, Harmony/IL/리소스·빌드 트러블슈팅 |
| 커스텀 캐릭터(계획) | [custom-character.md](docs/handover/custom-character.md) | 캐릭터 3D 모델 추출·Blender 도구(`tools/character/`)와 막혔던 것, 로딩 코드·프리팹 구조·뼈대·표정·흔들림·재질, 모델 교체 방법 A/B (아직 모드 코드·인게임 검증 없음) |
| 감사·다음 작업 | [session-notes.md](docs/handover/session-notes.md) | 7.1 상시 메모(작업 전 확인·테스트 수·릴리스), 7.2 회차별 기록(최신이 위), 7.3 옛 인게임 확인 범위 — 버전·수치는 `DocsVersionsAndCountsTests`가 코드와 대조 |
| 업데이트·아키텍처 | [업데이트_대응_가이드.md](GRC%20리드미/maintenance/업데이트_대응_가이드.md) · [README.md](GRC%20리드미/README.md) | [아키텍처](GRC%20리드미/architecture/게임_아키텍처_개요.md) · [코드분석](GRC%20리드미/architecture/게임_코드_분석.md) · [클래스](GRC%20리드미/architecture/게임_클래스_구조.md) · [플로우](GRC%20리드미/architecture/게임_플로우_및_메서드.md) · [씬관리](GRC%20리드미/architecture/씬_관리_및_라이프사이클.md) · [HOOK_MAP](GRC%20리드미/maintenance/HOOK_MAP.md) · [알려진문제](GRC%20리드미/maintenance/알려진_문제.md) |
| 레거시 참고 | [README_legacy.md](GRC%20리드미/archive/README_legacy.md) | [리플렉션·필드](GRC%20리드미/archive/리플렉션_및_필드_접근_시스템.md) · [비유·수식](GRC%20리드미/archive/비유와_수학공식_가이드.md) · [성능분석](GRC%20리드미/archive/성능_분석_및_최적화_권장사항.md) |
