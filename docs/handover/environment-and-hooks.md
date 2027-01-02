# GRC2 — 환경·버전·런타임·훅 파이프라인

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

---

## 0. 프로젝트 개요 및 릴리스 타임라인

- **무엇인가:** GUNVOLT RECORDS Cychronicle 커스텀 차트 모드(v0.16.3, 2027-01-02. v0.16.2·v0.16.1·v0.16.0·v0.15.15도 2027-01-02, v0.15.14·v0.15.13은 2027-01-01, v0.15.12·v0.15.11·v0.15.10·v0.15.9도 2026-12-31, v0.15.8·v0.15.7은 2026-12-30, v0.15.6은 2026-12-29, v0.15.5·v0.15.4·v0.15.3도 2026-12-27, v0.15.1·v0.15.0은 2026-12-26, v0.14.0·v0.13.0은 2026-12-25, v0.12.0·v0.12.1은 2026-12-24, v0.11.0~v0.11.5는 2026-12-17~23, v0.10.0~v0.10.20은 2026-12-16~17, v0.9.80~v0.9.109는 2026-12-12, v0.9.46~v0.9.79는 2026-12-10(v0.9.65~v0.9.79는 게시만 하고 배포를 빠뜨려 2026-12-12 v0.9.80에서 배포), v0.9.31~v0.9.45는 2026-12-09, v0.9.12~v0.9.30은 2026-12-07, v0.9.1~v0.9.11은 2026-12-06 GitHub 릴리즈 게시, v0.9.0은 2026-12-05, v0.8.6~v0.8.10은 2026-12-02, v0.8.3~v0.8.5는 2026-12-01, v0.8.2는 2026-11-30, v0.8.1·v0.8.0은 2026-11-29, v0.7.9·v0.7.8은 2026-11-28, v0.7.7·v0.7.6은 2026-11-27, v0.7.5·v0.7.4는 2026-11-26, v0.7.3·v0.7.2는 2026-11-25, v0.7.1은 2026-11-24, v0.7.0은 2026-11-23). BMS 차트·BGM·BGA·아트워크·메타데이터를 주입하고, 스팀/DLC 체크(`SteamAPI.Init`, `SteamApps.BIsDlcInstalled`, `IntiCreates.Application.isDLCEnable`)를 우회. 테스트 프로젝트 `GRC2.Tests`, 심볼 도구 `tools/CsSymbolTool`.
- **종류:** 게임 모드
- **git 원격:** `origin`(GitHub `magjangin/GRC2`), `local`(`H:\local-repos\GRC2.git`) — 둘 다 `main`을 밀어 둔다.
- **최근 커밋:** `git log --oneline -8`로 본다(문서에 복사해 두면 금방 낡는다). 2026-11-18 작업은 `feat/font-fallback-and-cleanup` 브랜치를 `main`에 병합한 것이다.

---

## 1. 게임 버전 및 고정 여부

| 게임 | 설치 경로 | AppID | Steam Build ID (실측) | AutoUpdateBehavior | .acf 읽기 전용 |
| --- | --- | --- | --- | --- | --- |
| GUNVOLT RECORDS Cychronicle | `H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle` | 2585040 | **13530823** | 0 | 아니오 |

- **고정 여부:** 스팀 설치본은 고정 안 됨 — `AutoUpdateBehavior`가 `0`(항상 자동 업데이트)이고 `.acf`가 읽기 전용이 아니면 스팀이 게임을 업데이트할 수 있다. 업데이트되면 위 Build ID와 달라지므로 먼저 Build ID를 비교할 것.
- **독립 사본(2026-11-24):** `H:\GUNVOLT RECORDS Cychronicle hwa`에 스팀 설치본 전체를 `robocopy`로 복사했다(파일 1,608개·4,815,027,179바이트 일치, exe·`UnityPlayer.dll`·`Assembly-CSharp.dll`·`Mods\GRC2.dll`(v0.7.1)·`MelonLoader.dll` 해시 일치). 스팀이 모르는 폴더라 **Build 13530823으로 고정**된다. 바탕화면 `C:\Users\화평\Desktop\게임들\GUNVOLT_RECORDS_Cychronicle.exe - 바로 가기.lnk`는 이 사본을 실행한다(원래 대상은 스팀 설치본의 같은 exe). 주의:
  - **세이브는 공유된다.** 게임은 `Application.persistentDataPath`(`%USERPROFILE%\AppData\LocalLow\INTI CREATES\…`)에 저장하므로 사본과 스팀 설치본이 같은 세이브를 쓴다. `hwa`·`savecustomkey`·`Mods`·`UserData`는 폴더별로 따로다.
  - 사본 위에는 `.acf`가 없어 시작 점검이 `Steam Build ID를 읽지 못했습니다 … MVID로만 점검`을 찍는다(정상). 버전 비교는 MVID·MelonLoader·Unity로 한다.
  - **빌드·테스트·배포 기본 경로는 이 사본이다**(2026-11-24 변경). `GRC2.csproj`·`GRC2.Tests.csproj`의 `GamePath`, `GameCompatibilityTests`, `build_*.bat`의 `GAME_PATH`, `tools\release.ps1`·`check_game_version.ps1`의 `-GamePath` 기본값이 모두 `H:\GUNVOLT RECORDS Cychronicle hwa`다. 스팀 설치본에 빌드·배포하려면 `-p:GamePath=…`, `$env:GRC2_GAME_PATH`, `-GamePath`로 덮어쓴다. `check_game_version.ps1`은 사본에 `.acf`가 없어 Build ID를 건너뛰고, 대신 `-SteamPath`(기본 스팀 설치본)의 Build ID를 `[참고]`로 보여 준다(종료 코드에는 안 넣음) — 스팀판이 업데이트되면 여기서 안다.
- **DepotDownloader 다운그레이드:** 이 폴더에서 다운그레이드 기록은 찾지 못했다(**미확인**). 버전을 고정하려면 DepotDownloader로 위 Build ID의 매니페스트를 받아 두고, `.acf`를 읽기 전용으로 바꿔 업데이트를 막는다.

---

## 2. 런타임 백엔드 및 디컴파일 경로

- **GUNVOLT RECORDS Cychronicle:** Unity / **Mono** / Unity `2021.3.31f1` / x64 (실측)
  - 설치된 MelonLoader: `0.7.5`(2026-12-30 확인, 그 전은 `0.7.3`. 둘 다 검증 버전). 폴더에 `net35`·`net6`가 같이 있고 이 게임(Mono)은 `net35`를 쓴다(2026-12-11 `Latest.log`의 `Runtime Type: net35`). 참조·리플렉션도 `MelonLoader\net35`의 DLL로 한다.
  - 참조 어셈블리: `H:\GUNVOLT RECORDS Cychronicle hwa\GUNVOLT_RECORDS_Cychronicle_Data\Managed\`(독립 사본, 1절. 스팀 설치본과 같은 빌드)
- 모드/앱 프로젝트 `GRC2\GRC2.csproj` 타깃 프레임워크: `net472` (SDK 스타일), `LangVersion` 10.0(보간 문자열 처리기용, [rationale.md](rationale.md) 참고)
- 모드/앱 프로젝트 `GRC2.Tests\GRC2.Tests.csproj` 타깃 프레임워크: `net472` (SDK 스타일)
- **이 폴더 안의 디컴파일/덤프 자료:** `Decompiled/`, `Decompiled-outline/`
- **보조 프로젝트(디컴파일본·덤퍼):** `tools\CsSymbolTool\CsSymbolTool.csproj`

---

## 4. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성:** `[assembly: MelonInfo(typeof(GRC2.Core.SceneDetector), "GUNVOLT RECORDS Cychronicle", "0.16.3", "화영왕")]`, `[assembly: MelonLoader.HarmonyDontPatchAll]`, `MelonGame("INTI CREATES", "GUNVOLT RECORDS Cychronicle")`
- **시작 순서(`SceneDetector.OnInitializeMelon`):** 게임 폴더 계산 → `CustomKeySettings.Initialize`(VerboseLog 결정) → 모드 IL 참조 점검(`ModReferenceScanner.Scan`, 결과는 `GameCompatibility.ModReferenceScan`) → Harmony 패치 적용(`PatchTypesOneByOne(skip)`, 클래스마다 하나씩. 격리·실패 클래스는 `RecordHookFailure`) → `GameCompatibility.LogStartupReport`(훅 실패·빌드·MelonLoader·Unity·MVID·필드·상수·씬·모드 참조) → `CustomMusicIdRegistry.Initialize` → 앨범 스캔(+hwa 지문) → 곡 정보 → 아트워크 → 현재 곡 BMS만 파싱 → `NoteArrayHooks.UpdateBmsNotes`. 끝에 단계별 ms를 한 줄로 남긴다.
- **씬 로드마다:** `FontFallback.EnsureInstalled`(첫 회에 폰트 생성). 곡 선택 씬이면 `RescanAlbumsIfChanged` → (약 200ms 뒤) 곡 목록 postfix가 ID 배정·세이브 칸 확장·주입.
- **노트 주입:** `cFairyModeNotesManager.createAllNote` 훅(`NoteArrayHooks`)이 `mFairyNoteCreateDataArray`를 `BmsNoteConverter` 결과로 교체한다. 곡 선택 씬에서는 주입하지 않는다(H1).
- **BGM/BGA:** `BgmBgaInjector`가 현재 앨범 경로를 매 틱 읽어 주입한다. 커스텀 곡 종료는 `BgmGameEndMonitor`가 감시한다.
- **곡 선택/결과 화면:** `cMusicSelectScrollView.initializeMusicDataByDefault`, `cMusicSelectSceneUIUpdater.*`, `cMusicSelectSceneSelectingMusicUI.setDispMusicData`(제목 스크롤), `cRythmGameResultSceneUpdater.coUpdateResultAnim` 등을 훅한다. 전체 목록은 [HOOK_MAP.md](../../GRC%20리드미/maintenance/HOOK_MAP.md).
- **Harmony 대상 전수:** `[HarmonyPatch]` 소스를 훑거나 `GameCompatibilityTests.EveryPatchTarget_ResolvesInReferencedGameAssembly`가 해석하는 대상을 본다(문서에 복사해 두면 금방 낡는다).
- **씬 이름 주의:** 곡 선택 씬의 실제 이름은 `MusicSelectScene_Hasegawa`다. 정확 일치로 비교하면 분기가 한 번도 실행되지 않는다(`StartsWith("MusicSelectScene")` 사용).
