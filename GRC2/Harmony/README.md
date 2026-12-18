[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# Harmony (모드 후킹 계층)

## 테스트/확인 환경

- 게임 이름: GUNVOLT RECORDS Cychronicle
- 게임 개발사: INTI CREATES
- 유니티 버전: 2021.3.31f1
- 게임 버전: 1.1.0

이 폴더의 모든 파일은 네임스페이스 `GRC2.Harmony` 하나를 씁니다.
`GRC2.csproj`가 게임의 `Assembly-CSharp.dll`을 직접 참조합니다.
`Core/SceneDetector.cs`의 `InitializeHarmony()`가 모드 초기화 때 모드 어셈블리에 선언된
모든 Harmony 특성을 찾아 `PatchTypesOneByOne(skip)`으로 클래스마다 따로 적용합니다(한 클래스가 실패해도 나머지는 적용, H4·R46).

그 전에 `Helpers/ModReferenceScanner`가 모드 IL의 게임 참조를 전부 해석해 봅니다(2026-11-29, R12).
게임 업데이트로 사라진 멤버에 닿는 패치 클래스는 적용하지 않습니다(적용하면 JIT 실패가 원본 게임 메서드로 새어 나감).
그래서 패치를 새로 만들 때는:

- 게임 멤버를 쓰는 로직은 **패치 클래스 자신이나 같은 최상위 클래스 안**(예: `GameFlowHooks`의 바깥 정적 메서드)에 둡니다.
  다른 최상위 클래스의 도우미가 깨진 경우는 보고만 하고 훅을 끄지 않습니다.
- 패치 클래스를 잘게 나눌수록 업데이트 때 꺼지는 범위가 작아집니다(같은 클래스의 Prefix/Postfix는 함께 꺼짐).
- 특성 판정은 `Helpers/HarmonyPatchClasses.IsPatchClass` 하나만 씁니다(클래스별 적용과 참조 점검이 같은 기준).

## 패치 작성 규칙 (2026-12-02 통일)

모든 패치가 한 가지 모양을 따릅니다. `GRC2.Tests/PatchConventionTests`가 이 규칙을 검사합니다.

- **최상위 `public static class 기능명`** 에는 상태, 도우미, 다른 곳에서 부르는 API만 둡니다. 최상위 클래스에는 `[HarmonyPatch]`를 붙이지 않습니다.
- **게임 메서드 하나당 중첩 `private static class <원본메서드명>Patch`** 하나를 두고, 여기에 `[HarmonyPatch(typeof(대상), "메서드")]`를 붙입니다.
- 패치 메서드 이름은 `Prefix` / `Postfix` / `Finalizer`(동적 대상이면 `TargetMethods`)만 쓰고 `private static`으로 둡니다.
- 본문이 짧으면 중첩 클래스 안에 그대로 쓰고, 길거나 테스트·다른 코드가 부르는 로직은 바깥 메서드(예: `InitializePreFadePrefix`)로 두고 위임합니다.
- 같은 게임 메서드를 여러 기능이 패치할 때(`createAllNote` ×3, `onJudgeMent` ×2, `initializePreFade` ×2)는 순서와 무관하게 작성합니다. 순서가 필요하면 `JudgmentBarPatch`처럼 `[HarmonyPriority]`로 밝힙니다.
- 파일·클래스 이름(`*Patch`, `*Hooks`, `SteamApiHijacker`)은 로그 태그, 문서, 테스트가 그 이름을 쓰므로 바꾸지 않았습니다. 새 파일은 `기능명Patch.cs`로 짓습니다.

## 파일 구성

`Harmony/` 아래에는 게임 메서드에 붙는 `[HarmonyPatch]` 클래스와, 그 패치가
쓰는 보조 클래스(`CustomBgmPlayer`, `PreviewAudioManager`, `ArtworkUpdater`)가 함께 있습니다.

2026-08-09 이전에는 이 폴더가 `Hooks/`와 `Handlers/` 둘로 나뉘어 있었지만
두 폴더를 가르는 규칙이 코드상 존재하지 않았고(양쪽 모두 `[HarmonyPatch]`
클래스를 담고 있었음), 네임스페이스도 한 단계 더 깊어지기만 해서 하나로
합쳤습니다. 같은 정리에서 Steam/DLC 패치 11개를 담은
`SteamApiHijacker.cs`도 `Helpers/`에서 이곳으로 옮겼습니다.

2026-07-26부터 별도 `Registration/` 계층, 지연 등록 코루틴, 수동
`Harmony.Patch(...)` 호출은 사용하지 않습니다.

## 이 폴더 밖에 있는 패치

`Injectors/BgmGameEndMonitor.cs`의 `BgmGameEndMonitor`만 예외로
`cRythmGameManager.coMonitorGameEnd`·`cFairyModeNotesManager.countAllJudgeNum`(v0.9.9, B2) 패치를 직접 들고 있습니다. 이 패치들은
BGM 주입이 계산한 종료 시각(`BgmFinishTimePolicy`)을 쓰는 모니터 상태와 같은 파일에서
주고받기 때문에 떼어내면 오히려 한 기능이 두 파일로 쪼개집니다.

| `GRC2/` 하위 폴더 | 한 줄 |
|-------------------|-------|
| **`Core/`** | 모드 기동(`SceneDetector`), 앨범/에셋/설정/HUD 상태 |
| **`Harmony/`** | 게임 메서드 후킹 대상과 Prefix/Postfix 구현 |
| **`Injectors/`** | BGM/BGA 등 런타임 리소스 주입 |
| **`Parsers/` `Builders/` `Converters/` `Processors/`** | BMS 파싱 → 게임 `NoteCreateData` 변환 파이프라인 |
| **`Helpers/`** | enum 매핑, 예외 로깅, 샘플/초 변환, 캐릭터 이름·경로 정규화 |

현재 훅 목록과 정리 이력은
[`GRC 리드미/maintenance/HOOK_MAP.md`](../../GRC%20리드미/maintenance/HOOK_MAP.md)를
기준으로 봅니다.
