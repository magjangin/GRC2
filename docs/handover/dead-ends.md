# GRC2 — 시도했다가 실패한 것들 (Dead Ends)

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

---

## 5. 시도했다가 실패한 것들 (Dead Ends)

- **`SteamAPI.Init` 실패를 true로 바꾸기** → 부팅 영구 대기(A3). 하지 말 것.
- **`BlockSave=1`로 모든 저장 차단** → 세이브 없는 부팅이 무한 반복되고 옵션도 저장되지 않음(A1/A2).
- **Space/Esc 일시정지에서 `setPauseButtonPusable(true)` 강제** → 로딩·클리어 연출 중에도 메뉴가 열림(H13). 지금은 원본 `requestPause()` 판단에 맡긴다.
- **결과 화면 폴백으로 난이도 4개를 이어 붙여 `mDifficultyText`에 쓰기** → 덮어쓰기 버그(`ResultSceneUpdaterPatch.cs`). 폴백을 쓰지 않는다.
- **`MusicSelectScene` 정확 일치 비교** → 실제 씬 이름이 달라 `ResetPlaySceneState()`가 호출되지 않고, 곡 선택 화면에 직전 커스텀 곡의 제목·아트워크가 남음.
- **프레임 수 기준 BGM/BGA 로딩 타임아웃** → 144Hz에서 2.4배 짧아짐. 실제 시간(초) 기준으로 바꿈(F).
- **Harmony 패치를 xUnit 테스트 호스트에서 실제로 적용하기** → Unity ECall 때문에 `SecurityException: ECall 메서드는 시스템 모듈에 패키지되어 있어야 합니다`. .NET Framework 안에서는 대상 해석만 테스트한다. **실제 적용은 2026-12-12(103차, R44)부터 게임의 Mono를 따로 띄우는 `tools/GameMonoHost`로 확인한다.**
- **게임 Mono를 .NET Framework 프로세스에 올리기**(2026-12-12, 103차) → `mono_jit_init_version`에서 CLR이 "Exception.ToString()이 실패하여…"를 찍고 죽는다(두 런타임의 예외 처리가 충돌). .NET 8 프로세스에서는 된다. 같은 작업에서 걸린 것: Mono 안의 `Console.WriteLine`은 CP949 코드 페이지가 없어 던지므로 결과는 파일로 쓴다 / Mono는 참조 어셈블리(`Reference Assemblies\…\Facades`)를 로드하지 않으므로 형식 전달 DLL은 GAC 것을 쓴다 / xUnit은 테스트 DLL을 임시 폴더로 복사해 돌리므로 `Assembly.Location`이 아니라 `AppDomain.BaseDirectory`를 넘긴다.
- **`Steam 업데이트 차단`(`SteamManifestLocker`)** → 2026-06-06 커밋 `a1bff38`에서 삭제됨. 되살릴지는 사용자가 정할 일(A5).
- **`Font.CreateDynamicFontFromOSFont`로 TMP 폰트 만들기** → 쓰지 않음. TMP의 `FontEngine.LoadFontFace(Font)`는 폰트 데이터가 필요하므로 `new Font(전체경로)`(내부적으로 `Internal_CreateFontFromPath`)를 쓴다. 이 방식은 `.ttc`도 게임에서 로드되는 것을 확인했다(2026-11-17).
- **`吉`이 한글처럼 보여 폰트 매핑 오류를 의심** → 아니었다. 게임 `PCDMainfont`의 둥근 글씨체 `吉`이 작게 보인 것(곡 선택 진입 시 `[폰트]` 진단 로그로 확인). 게임 폰트가 가진 글자는 fallback으로 넘어가지 않는다.
- **커스텀 MusicID 맵을 외부 파일이나 설정에 두기** → 모두 폐기(2026-11-18). `hwa/`에 두면 루트 앨범의 txt로 읽혀 가짜 곡이 생기고, `savecustomkey/`·`UserData/GRC2/musicid_map.txt`·`UserData/MelonPreferences.cfg`의 `[GRC2_MusicID]`는 사용자가 외부 맵 데이터 자체를 원치 않아 모두 없앴다. 시작할 때 남아 있는 레거시 맵 파일과 `[GRC2_MusicID]` 섹션은 자동으로 지우고, 메모리에서만 배정한다.
- **커스텀 ID에 512나 8000 이상 쓰기** → 512는 `SAVEABLE_ID_END`라는 이름 붙은 값(`ToString`·`Enum.TryParse` 경로가 이름으로 바뀜), 8000~8999는 튜토리얼 판정(`id >= UNIQUE_TOP`). 배정기는 이름 붙은 enum 값을 전부 건너뛴다.
- **게임의 `cUICommonScrollText`로 제목 스크롤** → 이 빌드에서는 `Update`가 비어 있는 미완성 컴포넌트라 쓸 수 없다. 직접 `TextMarquee`를 붙인다.
- **리플렉션 기반 필드 접근 시스템** → 현재 코드와 맞지 않아 `GRC 리드미/archive/`로 옮김. 지금은 컴파일 타임 타입 참조 + `LazyFieldRef`(내부적으로 `AccessTools.FieldRefAccess`).
- **`HarmonyDontPatchAll` 없이 직접 `PatchAll`** → MelonLoader 자동 패치와 겹쳐 모든 훅이 두 번 돌았다(노트 변환 2회, 판정바 틱 2회, 노트 속도 카오스 배율 제곱, 원제목을 포함한 커스텀 제목 이중 치환). 로그에서 "같은 메서드가 두 번 불림"처럼 보여 P4는 오래 원인 미상이었다. 2026-11-23 수정.
- **`GRC2.Tests`를 솔루션에 넣지 않기** → `test_debug.bat`이 테스트 0개로 "성공"했다(F). 지금은 솔루션에 포함.
- **게임 없는 환경에서 만든 `tools/release.ps1`을 그대로 믿기** → 2026-11-23 첫 실행에서 두 버그가 나왔다. `MelonInfo` 버전 정규식이 `typeof(...)`의 `)`에서 멈춰 항상 "버전 불일치", 릴리즈 노트를 PS 5.1 `Set-Content -Encoding utf8`로 써서 BOM 때문에 GitHub 본문 첫 `###`가 제목이 안 됨. 둘 다 고쳤다. 스크립트를 고치면 `-Publish` 없이 먼저 한 번 돌려 `dist\release-notes-*.md`를 확인한다. 2026-11-25에는 Windows PowerShell 5.1에서 `-Publish`가 `git fetch`의 stderr 진행 메시지("From …")를 `$ErrorActionPreference='Stop'` 때문에 예외로 받아 멈췄다(태그 전 단계라 부작용 없음). 게시 단계의 git·gh 호출은 `Invoke-Native`(그 구간만 Continue, 종료 코드로 판단)로 감쌌다.
- **\"로그 멈춤\"을 모드·MelonLoader 콘솔 버그로 의심**(2026-11-24) → 아니었다. 게임을 켜면 `Latest.log`가 0바이트·CPU 0으로 멈추거나, 같은 함수 안의 연속된 두 줄 사이가 4~20초씩 벌어졌다. 스팀판도 똑같이 멈췄고 `--melonloader.hideconsole`로도 느렸다. 원인은 **같은 H: 드라이브에서 다른 세션이 돌리던 `robocopy /MT:16`**(PUMP IT UP RISE 40GB 복사)로 디스크 사용률이 2000%를 넘은 것. 게임·로그가 디스크를 기다리며 멈춘 것이다. 증상이 다시 보이면 코드보다 먼저 `Get-Counter '\PhysicalDisk(*)\% Disk Time'`과 실행 중인 복사·설치 작업을 본다.
- **역슬래시가 든 문서를 셸 heredoc 속 파이썬 문자열로 고치기**(2026-11-25) → `\\`가 `\` 하나로 줄어 `\r`·`\'`가 이스케이프로 먹혔다. `CHANGELOG.md` 0.7.2의 `UserData\GRC2\result_screen_last.png`가 `GRC2esult…`로, 알려진_문제 I1의 `Replace('\\','/')`가 `Replace('','/')`로 깨진 채 커밋·게시까지 됐다. 역슬래시가 있으면 Edit 도구나 스크립트 파일(`chr(92)`)을 쓰고, 고친 뒤 `grep`으로 결과를 확인한다.
- **게임 enum·const를 코드로 읽어 상수 계약 점검하기**(`new ConstantContract(..., 512, (int)MusicID.SAVEABLE_ID_END)`) → 컴파일러가 둘 다 숫자로 박아 넣어 "기대 512, 현재 512"를 영원히 비교했다. 테스트도 다시 빌드할 때만 새 값을 보므로 배포된 DLL의 시작 점검은 업데이트를 못 잡았다(2026-11-20 수정, 이름으로 런타임 조회).
- **`OrderBy`를 `List.Sort`로 바꾸는 "할당 최적화"**(8·9차 감사 P26·P30) → `List.Sort`는 불안정 정렬이라 같은 Tick의 동시 노트가 파일 순서와 반대로 놓였고(테스트로 재현), 변환기가 캐시된 차트를 제자리 정렬했다. 감사 문서는 "✅ 코드 확인"이었지만 같은 키를 가진 입력으로 시험하지 않았다. 2026-11-29 `StableSort`로 되돌림(P34). 정렬을 바꿀 때는 같은 키가 17개 이상인 입력으로 순서를 확인하는 테스트부터 쓴다.
- **패치 메서드 안의 `try`로 게임 멤버 변경을 견딘다고 믿기** → 사라진 멤버를 쓰는 메서드는 JIT 컴파일에서 실패하므로 그 `try`는 실행되지도 않는다. 그래서 "try가 있으니 안전"한 패치도 원본 게임 메서드를 깨뜨릴 수 있었다(R12). 시작할 때 IL을 해석해 격리한다.
- **곡 선택 필터 버튼 라벨을 "커스텀"/"自訂"으로 쓰기**(2026-12-02) → 게임 글꼴은 정적 아틀라스(`m_AtlasPopulationMode = 0`)라 한국어 FOTK-YDBackjaeM(942자)에 "텀", 번체 FTTC-ARYenRoundExtraBold에 "訂"이 없다. 없는 글자만 모드 fallback 글꼴(시스템 글꼴)로 그려져 모양이 튀었다. 새 UI 글자는 번들의 `m_CharacterTable`로 먼저 확인한다(파이썬 `UnityPy`로 `StreamingAssets/aa/StandaloneWindows64/*.bundle`의 TMP 폰트 MonoBehaviour를 읽음). 한때 "추가 곡"으로 피했으나, 같은 날 모양이 닮은 무료 글꼴 Sunflower Light(OFL)를 내장 fallback으로 넣어 "커스텀 곡"으로 되돌렸다(`Core/BundledFonts`). 번체는 "自定義" 유지. 비교한 후보 중 Do Hyeon·Dongle·Gothic A1·Gugi·Jua·Orbit·Sunflower Medium/Bold는 획이 굵거나 네모꼴이라 탈락.
- **Git Bash `sed -i`로 CRLF 파일 고치기**(2026-12-09, 62·63차) → 이 환경의 `sed -i`는 고친 파일의 CR을 모두 지워 `.ps1`·문서가 LF가 됐다(git이 커밋 때 되돌려 저장소는 무사했지만 작업 사본이 섞임). CRLF 파일은 Edit 도구나 줄바꿈을 지키는 파이썬 스크립트 파일로 고치고, 고친 뒤 `tr -cd '\r' < 파일 | wc -c`로 CR 수를 확인한다. 역슬래시가 많은 `.ps1`(정규식 `\[`·`\r?\n`)은 heredoc 파이썬 치환이 원문을 아예 못 찾았다(65차) — Edit 도구로 고친다.
- **테스트 클래스마다 정적 생성자에서 게임 어셈블리 해석기 등록하기** → 등록을 빠뜨린 25개 클래스가 다른 클래스 덕에만 통과했고, `--filter`로 그 클래스만 돌리면 실패했다(64차, 알려진_문제 R40). 지금은 테스트 DLL의 모듈 초기화(`TestModuleInitializer`)가 등록한다. 테스트가 "전체 실행에서만 통과"하면 먼저 순서 의존을 의심한다.
- **정규식의 `RegexOptions.Compiled`를 빼서 시작 시간을 줄이려던 것**(107차, 2026-12-12): 게임의 Mono에서 재니 있으나 없으나 같았다(곡 정보 파서 준비 약 22ms + 첫 줄 13ms, 차트 파싱도 같음). 정규식 자체의 첫 사용 비용이라 옵션으로는 줄지 않는다.
- **테스트 프로젝트에서 `AudioMixerGroup`을 직접 쓰거나 Unity 객체를 `==`로 비교하기**(116차) → 테스트 프로젝트는 `UnityEngine.AudioModule`을 참조하지 않아 CS0012, 리플렉션으로 바꾸면 Unity의 `==` 연산자가 게임 밖에서 ECall `SecurityException`을 던진다. 소스 순서·문서 검사로만 확인한다.
- **리플렉션으로 부르는 비공개 메서드의 매개변수 수 바꾸기**(118차) → `SettingsAndFinishTimeLimitsTests`가 `Load(string, out bool)`을 매개변수 2개로 찾아 `TargetParameterCountException`. 옛 시그니처를 남기고 `LoadCore`를 새로 만들었다.
- **막 만든 테스트 곡으로 첫 스캔 시간을 재기**(122차) → Windows 백신이 처음 여는 파일을 검사해 곡 400개 1381 ms(다시 재면 165 ms). `SongSortSpeedTests.MakeRealisticSongs`는 만든 뒤 한 번 읽어 둔다.
- **전역 상태를 바꾸는 테스트를 아무 컬렉션 없이 두기**(125차) → xUnit이 클래스마다 병렬로 돌려 122차의 곡 스캔이 121차의 아티스트 첫 곡 등록을 지웠고, 릴리스 스크립트의 두 번째 테스트 실행에서만 실패했다. `InfraGlobalStateIsolationTests`가 전수 검사한다.
- **한 겹 더 들어간 곡 폴더를 자동으로 읽기, .flac BGM 지원하기**(128·129차) → 하지 않았다. 이유는 rationale.md 3절 끝(G6·G7).
