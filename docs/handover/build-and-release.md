# GRC2 — 빌드·테스트·배포 및 릴리스 규칙

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

---

## 6. 빌드 명령 및 배포 경로

- **솔루션:** `GRC2.sln`
- **`GRC2\GRC2.csproj`:**
  ```powershell
  dotnet build "GRC2\GRC2.csproj" -c Release
  ```
  - 게임 경로 속성: `H:\GUNVOLT RECORDS Cychronicle hwa`(독립 사본, 2026-11-24부터 기본). `-p:GamePath=…`로 다른 설치 경로(예: 스팀 설치본)를 지정할 수 있다.
- **`GRC2.Tests\GRC2.Tests.csproj`:**
  ```powershell
  dotnet build "GRC2.Tests\GRC2.Tests.csproj" -c Release
  dotnet test "GRC2.Tests\GRC2.Tests.csproj"
  ```
  - `GamePath` 덮어쓰기는 `-p:GamePath=…` 또는 `$env:GRC2_GAME_PATH`로 지정한다.
- **게임 Mono 확인(2026-12-12 v0.9.82, R44):** `dotnet test`가 `tools\GameMonoHost`(net8.0)를 같이 빌드해 게임 폴더의 Mono 엔진에서 JIT·Harmony 패치 적용·차트 변환·단위 테스트 전체를 돌린다
  (`GameMonoRunTests`·`VirtualUpdateOverloadsTests`, 약 20초, 게임을 켜지 않음·소리 없음). 104차부터는 게임 DLL 사본을 고친 "가상 업데이트"로 업데이트 내성도 시험한다(`GRC2_UPDATE_SWEEP=full`이면 참조 전부). 게임이 켜져 있어도 된다. 이것만 돌리려면 `dotnet test "GRC2.Tests\GRC2.Tests.csproj" --filter GameMonoRunTests`.
- 게임의 Mono에서 시간 재기(P45, 게임을 켜지 않음): `$env:GRC2_PERF="<hwa 폴더>"; dotnet test GRC2.Tests -c Release --filter SongSortSpeedTests` → `dist\game-mono-perf.txt`. 병목을 고칠 때는 .NET Framework가 아니라 이 값으로 전후를 비교한다(문자열 비교·정규식 비용이 서로 크게 다르다). 117차부터 정규식 엔진 자체의 첫 준비를 따로 재고(예전에는 "SongInfoParser 준비"에 섞임), 마디 300개·노트 4,800개짜리 큰 차트(`SongSortSpeedTests.LargeChart`)를 "차트 2"로 같이 잰다. 곡이 많을 때는 `$env:GRC2_PERF_SONGS="1000"`(폴더 대신 실제 곡 모양의 곡을 그만큼 만들어 잼, 122차)을 쓴다. 결과 첫 줄에 무엇을 쟀는지 적힌다. 막 만든 파일은 처음 열 때 백신 검사가 붙어 "처음" 값이 몇 배로 부풀므로(곡 400개 1381 ms → 다시 재면 165 ms), 만든 곡은 재기 전에 모두 한 번 읽어 둔다.
- **빌드/배포 스크립트:** `build_debug.bat`, `build_release.bat`, `test_debug.bat`(테스트 전에 `tools\check_game_version.ps1`로 설치본 버전을 먼저 비교, 다르면 경고만)
- **게임 버전 점검만:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_game_version.ps1
  ```
  - 기준 값은 `GameCompatibility.cs`에서 읽으며 다르면 종료 코드 `1`을 반환한다.
  - 2026-12-06(v0.9.4)부터 대상·스팀 설치본의 `Mods\GRC2.dll` 버전을 저장소 버전과 비교하고, `GRC2.dll` 외 DLL(조사용 `UnityInfoBridge` 등)이 남아 있으면 `[주의]`로 알린다(종료 코드에는 넣지 않음).
  - 2026-12-07(v0.9.21, R27)부터 `<GamePath>\UserData\GRC2\compat_report.txt`(모드가 게임 시작마다 쓰는 시작 점검 결과)를 읽어 마지막 게임 실행의 판정·패치 수를
    `[참고]`(통과) 또는 `[주의]`(문제 n건 + 앞 5줄)로 보여 준다(종료 코드에는 넣지 않음). 파일이 없으면 v0.9.21 이상으로 아직 게임을 켜지 않은 것이다.
    목록이 5줄을 넘으면 `… 외 n건(전체: 보고서 경로)`을 붙이고, `[실행 중]` 아래에 업데이트 가이드의 "보고서 `[실행 중]` 항목 표" 위치를 알린다(2026-12-09 v0.9.44, R41).
  - 기본 `-GamePath`는 `H:\GUNVOLT RECORDS Cychronicle hwa`이며, 사본에 `.acf`가 없어 Build ID를 건너뛰고 대신 `-SteamPath`(기본 스팀 설치본)의 Build ID를 `[참고]`로 보여 준다(종료 코드에는 포함하지 않음).
- **곡 폴더 점검(2026-12-07 v0.9.24, B1b/T1):**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1
  ```
  - `<GamePath>\hwa`의 곡마다 모드가 고를 BMS·BGM·BGA·이미지·정보 파일과 BGM 샘플레이트를 보여 주고, 48000Hz가 아닌 BGM(노트가 밀림, B1)이나 글자가 깨진 info.txt(G2)를 `[문제]`로 알린다.
  - 종료 코드 0 = 문제 없음, 1 = 문제 있음, 2 = hwa 없음. 게임을 켜지 않고 돌리며 파일을 바꾸지 않는다. 곡을 새로 넣었을 때 먼저 돌린다.
  - 2026-12-09(v0.9.41, R38)부터 모드가 고를 이미지의 머리 8바이트가 PNG·JPG가 아니면 참고(·) 줄로 알린다(아트워크만 빠지고 곡은 플레이되므로 종료 코드는 그대로). 고르는 BMS·이미지 확장자는 `ToolsSongCheckImagesTests`가 모드(`AlbumManager`)와 대조한다.
  - 2026-12-12(v0.9.91, T2)부터 `Mods\GRC2.dll`이 있으면 차트도 읽는다. `tools/ChartCheck.cs`(Add-Type으로 컴파일, 리플렉션만 사용)가 모드의 `BmsParser`·`BmsNoteConverter`를 그대로 불러 노트 수·마지막 노트 시각을 보여 주고,
    주입이 취소되는 차트(끝 노트 없음)와 노트 0개는 `[문제]`, 모드가 로그에 남길 경고는 참고(·) 줄로 적는다. 아직 배포하지 않은 빌드로 보려면 `-ModDll GRC2\bin\Release\net472\GRC2.dll`, 게임·MelonLoader DLL을 다른 설치본에서 읽으려면 `-LibraryPath`.
  - 2026-12-12(v0.9.92, G4)부터 곡 정보도 같은 방법(`SongInfoParser.ParseTxtFile`)으로 읽어 제목·난이도 숫자와 쓰지 못한 줄·모르는 캐릭터를 보여 준다.
  - 2026-12-12(v0.9.93, T3)부터 `tools/ChartCheck.cs`의 `MediaInfo`가 BGM 길이(OGG·WAV)와 BGA 코덱을 파일 구조로 읽어, BGM보다 늦은 노트와 H.265·AV1·10비트 H.264 영상을 참고(·) 줄로 알린다. 모드 DLL 없이도 한다(노트 비교만 DLL 필요).
- **배포 처리 및 위치:**
  - 배포는 `build_debug.bat`, `build_release.bat` 스크립트가 처리한다(내용에 `Mods\` 경로 복사 포함).
  - 기본 배포 위치: `H:\GUNVOLT RECORDS Cychronicle hwa\Mods\`(스크립트 기본값, 바탕화면 바로가기가 실행하는 독립 사본).
  - 스팀 설치본 `H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle\Mods\`에는 `v0.7.1`이 그대로 있고 이후로는 자동으로 갱신되지 않는다. 스팀 설치본에 빌드·배포하려면 `-p:GamePath=…`, `$env:GRC2_GAME_PATH`, `-GamePath`로 덮어쓴다.

---

## GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- **버전 번호 정책 (2026-12-16, v0.10.0):** 마지막 패치 번호가 50 이상이 되면 중간 숫자(마이너 버전)를 올리고 패치를 0으로 초기화한다(예: `0.9.109` → `0.10.0`, 향후 `0.10.50` 대신 `0.11.0`). `tools/release.ps1`과 `ReleaseVersionPolicyTests`가 50 이상을 자동 차단한다.
- `dist\`에는 이번 버전의 `GRC2.dll`과 노트 초안 하나만 남는다(2026-12-07 v0.9.22, 43차 감사: `release.ps1`이 지난 `release-notes-v*.md`를 지움 — 지난 노트는 GitHub 릴리즈에 있음).
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)
- 릴리스 절차: `GRC2/Properties/AssemblyInfo.cs`(AssemblyVersion·AssemblyFileVersion·MelonInfo)와 `CHANGELOG.md` 최상단 `## [버전]`을 같이 올리고 `main`에 머지한 뒤 `.\tools\release.ps1 -Publish -Deploy` 실행. 첨부는 `GRC2.dll` 하나.
- `-Deploy`(2026-12-07 v0.9.17, 38차 감사, R24): 게시가 끝난 뒤(게시하지 않으면 산출물 직후) `dist\GRC2.dll`을 `<GamePath>\Mods\GRC2.dll`로 복사하고
  SHA256과 파일 버전(`<버전>.0`)이 같은지 확인합니다. `GamePath` 아래 경로의 프로세스(게임)가 실행 중이면 복사하지 않고 실패하므로, 게임을 끄고 `-Deploy`만 다시 실행합니다
  (게시는 이미 끝났으므로 `-Publish`는 빼야 태그 중복 오류가 나지 않음). 예전에는 게시 뒤 손으로 복사하고 해시를 비교했습니다.
- **`gh release create`를 직접 부르지 않는다(2026-12-12 v0.9.80, 101차 감사):** 86~100차(v0.9.65~v0.9.79)는 `release.ps1` 없이 직접 게시해
  릴리즈 노트에 SHA256·검증한 게임 빌드가 빠졌고, `hwa` 사본 `Mods\`에는 v0.9.64가 그대로 남았다(문서에는 "배포"로 적혔음). 이제 `-Publish`만 하고
  `-Deploy`를 빼면 게시 끝에 배포 대상에 남은 버전을 경고하고, `check_game_version.ps1`은 배포 대상 DLL이 최신 게시 태그보다 옛 버전이면 `[주의]`로 알린다.
- 게임 빌드 확인(2026-12-07 v0.9.20, 41차 감사, R26): `-Publish`일 때 `check_game_version.ps1`이 "다름"(종료 코드 1)이면 빌드 전에 멈춥니다.
  게임이 업데이트됐으면 업데이트_대응_가이드 3단계를 마치고 `GameCompatibility`의 기준 값을 갱신한 뒤 게시합니다. 릴리즈 노트에는 "검증한 게임 버전"
  (Steam Build·MVID·Unity·MelonLoader)과 이 PC의 점검 결과가 자동으로 들어갑니다.
- 문서 버전·수치(2026-12-07 v0.9.19, 40차 감사, F5): 버전을 올릴 때 AGENTS.md 첫 줄·README.md 테스트 안내·environment-and-hooks.md 타임라인과 MelonInfo 줄·
  CHANGELOG 최상단·session-notes 7.2 맨 위 항목을 같이 고칩니다. 테스트를 추가·삭제하면 session-notes 7.1의 "게임 PC 기준 n개"도 같은 커밋에서 고칩니다.
  `DocsVersionsAndCountsTests`가 이 값들을 코드(AssemblyInfo·실제 테스트 수·`GameCompatibility` 계약 수)와 대조하므로, 빠뜨리면 `release.ps1`의 테스트 단계에서 멈춥니다.
- **게시가 중간에 멈췄을 때(2026-12-09 v0.9.41, R38):** `-Publish`가 태그를 푸시한 뒤 `gh release create`에서 실패했다면 그대로 다시 실행한다. 태그가 지금 HEAD를 가리키고 GitHub 릴리스가 없으면 태그 만들기만 건너뛰고 이어서 게시한다. 태그가 다른 커밋에 있거나 릴리스가 이미 있으면 예전처럼 멈추므로 버전을 올린다.
