[한국어](Harmony_패칭_시스템_상세_가이드.md) · [English](../../GRC%20리드미-en/harmony/Harmony_패칭_시스템_상세_가이드.md) · [日本語](../../GRC%20리드미-ja/harmony/Harmony_패칭_시스템_상세_가이드.md) · [简体中文](../../GRC%20리드미-zh-CN/harmony/Harmony_패칭_시스템_상세_가이드.md)

# Harmony 패칭 시스템 상세 가이드

## 개요

GRC2는 게임의 `Assembly-CSharp.dll`을 컴파일 타임에 직접 참조하고,
Harmony 특성으로 패치 대상을 선언합니다. 모드 시작 시
`SceneDetector.InitializeHarmony()`가 패치 클래스를 하나씩 적용하며, 이후 별도
Patcher 초기화나 지연 등록 코루틴은 사용하지 않습니다.

**MelonLoader 자동 패치는 꺼 둡니다** (`AssemblyInfo.cs`의 `[assembly: MelonLoader.HarmonyDontPatchAll]`). 이 특성이 없으면
MelonLoader가 모드 어셈블리의 `[HarmonyPatch]`를 먼저 자동 적용하고, 모드가 다른 Harmony ID로 한 번 더 적용해 **모든 훅이 두 번**
돕니다(2026-11-23까지 실제로 그랬음: 노트 변환 2회, 판정바 틱 2회, 노트 속도 카오스 배율 제곱, 제목 이중 치환 — 알려진_문제 P4).
이 특성을 지우지 마세요.

**게임 필드는 `LazyFieldRef`로 접근합니다** (`Helpers/LazyFieldRef.cs`, 2026-11-23). 패치 클래스의 `static readonly` 필드 초기화에서
`AccessTools.FieldRefAccess`를 부르면, 업데이트로 필드 하나가 사라졌을 때 정적 초기화가 던져 같은 클래스의 다른 기능까지 멈춥니다.
`LazyFieldRef`는 처음 쓸 때 조회하고, 못 찾으면 `[호환성]` 경고를 한 번 남긴 뒤 그 필드를 쓰는 경로만 예외를 받습니다.
노트·커서처럼 자주 불리는 경로는 `IsAvailable`로 먼저 확인해 예외·경고가 반복되지 않게 합니다. `LazyFieldRefTests`가
정적 초기화의 `AccessTools.FieldRefAccess`(`readonly` 여부 무관) 재도입을 막고, `GameCompatibilityTests`가 이름을 `FieldContracts`와 대조합니다. 또한 `GameFlowHooks.PreMusicStartWindowOpenedPatch.ArtworkImageRef`처럼 패치별 `LazyFieldRef`는 바깥 클래스 `.cctor`가 아닌 해당 중첩 패치 클래스 안에 두어 다른 패치가 연쇄 중단되지 않게 합니다.

## 프로젝트 참조

`GRC2/GRC2.csproj`의 `GameManaged` 경로를 기준으로 다음 어셈블리를
참조합니다.

- `Assembly-CSharp.dll`: `IntiCreates.*` 게임 타입
- `com.rlabrecque.steamworks.net.dll`: Steamworks 패치 타입
- `UnityEngine.*.dll`, `Unity.*.dll`: Unity와 TextMeshPro 타입
- `0Harmony.dll`: Harmony 특성과 런타임 패처

게임 DLL 두 개에는 `<Private>false</Private>`를 지정합니다. 이 DLL들은
게임 설치본이 소유하므로 모드 배포물에 복사하는 대상이 아닙니다.

## 초기화 흐름

```text
SceneDetector.OnInitializeMelon()
  -> SceneDetector.InitializeHarmony()
     -> new Harmony("GRC2.MusicInjector")
     -> ScanModReferences()                 (깨진 게임 참조를 쓰는 패치 클래스 찾기, R12)
     -> PatchTypesOneByOne(건너뛸 클래스)   (클래스마다 따로 적용, H4·R46)
  -> hwa 폴더 준비, CustomKeySettings.Initialize (savecustomkey/config.txt)
  -> 앨범과 BMS 데이터 로드
  -> NoteArrayHooks.UpdateBmsNotes(...)
```

`Assembly-CSharp.dll`은 MelonLoader가 모드를 초기화하기 전에 게임
프로세스에 로드되어 있습니다. 따라서 이전의 1초 대기 코루틴과
`Assembly.LoadFrom()` 경로 탐색은 필요하지 않습니다.

## 패치 선언 방식

대상이 하나뿐이어도 최상위 클래스에는 특성을 붙이지 않고, 게임 메서드마다 중첩
`private static class <원본메서드명>Patch`를 둡니다(2026-12-02 통일, 규칙은
[`GRC2/Harmony/README.md`](../../GRC2/Harmony/README.md)의 "패치 작성 규칙").

```csharp
public static class ArtWorkPatch
{
    [HarmonyPatch(typeof(cMusicSelectArtWork), "requestSetArtworkSprite")]
    private static class RequestSetArtworkSpritePatch
    {
        [HarmonyPrefix]
        private static void Prefix(ref Sprite useSprite)
        {
            RequestSetArtworkSpritePrefix(ref useSprite);
        }
    }

    private static void RequestSetArtworkSpritePrefix(ref Sprite useSprite)
    {
        // 패치 본문
    }
}
```

한 기능 클래스가 여러 게임 메서드를 다룰 때도 같은 방식으로 대상별 중첩 패치
클래스를 두고 처리 메서드로 위임합니다.

```csharp
[HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "backToPreScreen")]
private static class BackToPreScreenPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        BackToPreScreenPrefix();
    }
}
```

이 구조는 대상 하나와 Prefix/Postfix 하나의 관계를 명시하며,
모드 시작 코드가 특성만 보고 자동으로 찾아 적용할 수 있습니다.

## 현재 패치 그룹

| 그룹 | 소유 파일 | 주요 대상 |
|------|-----------|-----------|
| 곡 목록 | `MusicScrollViewHooks.cs` | `cMusicSelectScrollView.initializeMusicDataByDefault` |
| 곡 선택/시작 창 | `AudioClipPatch.cs`, `GameFlowHooks.cs` | `cMusicSelectSceneUIUpdater`, `cMusicSelectPreMusicStartWindowManager`, `soRythmGameMusicDataMap.getIsUsableMusicID` |
| 곡 선택 긴 제목 스크롤 | `SongTitleMarqueePatch.cs` | `cMusicSelectSceneSelectingMusicUI.setDispMusicData` |
| 크레딧 텍스트 | `CreditTextPatch.cs` | `soRythmGameMusicDataMap.MusicData.get*Text`, `cMusicSelectArtWorkManager.requestSetMusicData` |
| 노트 배열 | `NoteArrayHooks.cs` | `cFairyModeNotesManager.createAllNote` |
| 커버/텍스트 | `ArtWorkPatch.cs`, `TextPatch.cs` | `cMusicSelectArtWork`, Unity UI/TMP text setter |
| 결과 화면 | `ResultSceneUpdaterPatch.cs` | `cRythmGameResultSceneUpdater.initializePreFade` |
| 게임 종료 | `Injectors/BgmGameEndMonitor.cs` | `cRythmGameManager.coMonitorGameEnd`, `cFairyModeNotesManager.countAllJudgeNum`(노트 총수 계산 동안 페이드 끝 보정, B2) |
| BGA 크로스페이드 | `BgaCrossfadePatch.cs` | `cPlayMovieSceneManager.requestPlay` |
| 오토플레이/판정/기록 차단 | `AutoPlayPatch.cs`, `JudgePerfectPatch.cs`, `RecordBlockPatch.cs` | `cFairyModeNotesManager`, `cNotecWorkBase.onJudgeMent`, `cRythmGameResultSceneUpdater`, `sSaveDataDirector.requestGameDataSaveToFile` |
| 판정바/연출 | `JudgmentBarPatch.cs`, `NoteSwayPatch.cs`, `NoteSpeedChaosPatch.cs` | `cNotecWorkBase.onJudgeMent`/`simulate`/`getNoteSpeed`, `createAllNote` |
| Steam/DLC | `SteamApiHijacker.cs` | Steamworks API와 게임 DLC 검사 |

같은 메서드를 여러 클래스가 패치합니다(`createAllNote` 3곳, `onJudgeMent`·`initializePreFade` 각 2곳).
패치 클래스 사이에 `HarmonyPriority`/`HarmonyBefore`를 두지 않았으므로, 서로 실행 순서에 의존하지 않게 작성해야 합니다.

전체 대상 목록은
[`maintenance/HOOK_MAP.md`](../maintenance/HOOK_MAP.md)에서 관리합니다.

## 노트 배열 패치 주의점

노트 주입 대상은
`IntiCreates.cFairyModeNotesManager.createAllNote` 하나입니다.
`loadFairyNoteDatasJsonToArray`는 `cFairyModeNotesManager`의 메서드가 아니라
`FairyNoteEditorLoader`의 정적 메서드이므로 해당 이름을 manager 타입에서
찾아 패치하면 안 됩니다. 변환된 배열은 `createAllNote` Prefix에서
`mFairyNoteCreateDataArray`에 넣습니다.

## 새 패치 추가 절차

1. `Assembly-CSharp.dll` 또는 Steamworks DLL에서 대상 타입과 메서드
   서명을 확인합니다.
2. 대상별 `[HarmonyPatch(typeof(...), "methodName")]` 클래스를 만듭니다.
3. 패치 메서드에 `[HarmonyPrefix]` 또는 `[HarmonyPostfix]`를 붙입니다.
4. `SceneDetector.InitializeHarmony()`에 별도 등록 호출을 추가하지 않습니다.
5. `HOOK_MAP.md`에 소유 파일, 목적, 제거 위험을 기록합니다.
6. Debug 빌드와 테스트를 실행합니다.

```powershell
dotnet build GRC2.sln --no-restore --configuration Debug
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --configuration Debug
```

`GRC2.sln`에는 `GRC2.Tests` 프로젝트도 들어 있어 `dotnet test GRC2.sln`으로도 테스트가 실행됩니다(2026-10-08 추가).
새 `.cs` 파일은 `GRC2.csproj`에 따로 등록하지 않아도 됩니다. csproj는 `EnableDefaultCompileItems`를 설정하지 않고 `<Compile Include>` 목록도 없으므로 SDK 기본 규칙으로 `GRC2/` 아래 모든 `.cs`를 포함합니다(2026-10-08, [알려진_문제.md](../maintenance/알려진_문제.md) H11).

게임 업데이트로 타입이나 메서드가 바뀌면 컴파일 오류 또는 시작 시
`패치 클래스 적용 실패`(또는 `적용 안 함`) 로그로 드러납니다.

주의: Harmony의 `PatchAll()`은 쓰지 않습니다. 첫 실패에서 멈춰 뒤의 훅이 빠지고(H4), 실패 뒤 되돌리는 `UnpatchSelf()`가 같은 메서드에서
다시 던져 모드 시작이 멈출 수 있습니다(v0.9.88까지, [알려진_문제.md](../maintenance/알려진_문제.md) R46). 클래스마다 따로 적용하고 실패한 클래스 이름을
`Error` 로그와 호환성 보고서에 남깁니다. 실패하는 경우는 가상 업데이트 시험(`VirtualUpdateOverloadsTests`, `VirtualUpdateFieldsTests`)이 게임의 Mono에서 확인합니다.
