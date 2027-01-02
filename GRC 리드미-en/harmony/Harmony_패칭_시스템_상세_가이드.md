[한국어](../../GRC%20리드미/harmony/Harmony_패칭_시스템_상세_가이드.md) · [English](Harmony_패칭_시스템_상세_가이드.md) · [日本語](../../GRC%20리드미-ja/harmony/Harmony_패칭_시스템_상세_가이드.md) · [简体中文](../../GRC%20리드미-zh-CN/harmony/Harmony_패칭_시스템_상세_가이드.md)

> This is a translation of the Korean document.

# Harmony Patching System Detailed Guide

## Overview

GRC2 directly references the game's `Assembly-CSharp.dll` at compile time and
declares patch targets with Harmony attributes. At mod startup,
`SceneDetector.InitializeHarmony()` applies patch classes one by one; no separate
Patcher initialization or delayed-registration coroutine is used afterward.

**MelonLoader auto-patching is disabled** (`[assembly: MelonLoader.HarmonyDontPatchAll]` in `AssemblyInfo.cs`). Without this attribute,
MelonLoader automatically applies `[HarmonyPatch]` in the mod assembly first, and then the mod applies them a second time under a different Harmony ID, causing **every hook to run twice**
(which actually happened until 2026-11-23: note conversion ran twice, judgment bar ticked twice, note speed chaos multiplier squared, double title replacement — Known Issue P4).
Do not remove this attribute.

**Game fields are accessed via `LazyFieldRef`** (`Helpers/LazyFieldRef.cs`, 2026-11-23). If `AccessTools.FieldRefAccess` is called inside a `static readonly`
field initializer on a patch class, when an update removes a single field the static initializer throws and halts other features in the same class.
`LazyFieldRef` resolves on first use, logs a `[호환성]` warning once if not found, and only the code path using that field receives an exception.
Frequently called paths such as notes and cursors check `IsAvailable` first so exceptions/warnings do not repeat. `LazyFieldRefTests`
prevents reintroduction of `AccessTools.FieldRefAccess` in static initializers (regardless of `readonly`), and `GameCompatibilityTests` checks names against `FieldContracts`. Furthermore, per-patch `LazyFieldRef` instances such as `GameFlowHooks.PreMusicStartWindowOpenedPatch.ArtworkImageRef` are placed inside their nested patch class rather than the outer class `.cctor` so other patches do not cascade-fail.

## Project References

References the following assemblies based on the `GameManaged` path in `GRC2/GRC2.csproj`:

- `Assembly-CSharp.dll`: `IntiCreates.*` game types
- `com.rlabrecque.steamworks.net.dll`: Steamworks patch types
- `UnityEngine.*.dll`, `Unity.*.dll`: Unity and TextMeshPro types
- `0Harmony.dll`: Harmony attributes and runtime patcher

The two game DLLs specify `<Private>false</Private>`. Because these DLLs
belong to the game installation, they must not be copied into the mod distribution.

## Initialization Flow

```text
SceneDetector.OnInitializeMelon()
  -> SceneDetector.InitializeHarmony()
     -> new Harmony("GRC2.MusicInjector")
     -> ScanModReferences()                 (find patch classes touching broken game references, R12)
     -> PatchTypesOneByOne(classesToSkip)   (apply per class, H4·R46)
  -> Prepare hwa folder, CustomKeySettings.Initialize (savecustomkey/config.txt)
  -> Load album and BMS data
  -> NoteArrayHooks.UpdateBmsNotes(...)
```

`Assembly-CSharp.dll` is already loaded into the game process before MelonLoader initializes the mod.
Therefore, the former 1-second wait coroutine and `Assembly.LoadFrom()` path search are unnecessary.

## Patch Declaration Style

Even when there is only one target, do not put the attribute on the top-level class; instead, place a nested
`private static class <OriginalMethodName>Patch` per game method (unified on 2026-12-02; see
"Patch Authoring Rules" in [`GRC2/Harmony/README.en.md`](../../GRC2/Harmony/README.en.md)).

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
        // Patch body
    }
}
```

When a single feature class handles multiple game methods, it similarly defines a nested patch class per target
and delegates to a handler method.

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

This structure makes the 1:1 relationship between one target and one Prefix/Postfix explicit,
allowing the mod startup code to discover and apply them automatically from attributes alone.

## Current Patch Groups

| Group | Owning File | Main Targets |
|-------|-------------|--------------|
| Song list | `MusicScrollViewHooks.cs` | `cMusicSelectScrollView.initializeMusicDataByDefault` |
| Song select / start window | `AudioClipPatch.cs`, `GameFlowHooks.cs` | `cMusicSelectSceneUIUpdater`, `cMusicSelectPreMusicStartWindowManager`, `soRythmGameMusicDataMap.getIsUsableMusicID` |
| Song select long title scroll | `SongTitleMarqueePatch.cs` | `cMusicSelectSceneSelectingMusicUI.setDispMusicData` |
| Credit text | `CreditTextPatch.cs` | `soRythmGameMusicDataMap.MusicData.get*Text`, `cMusicSelectArtWorkManager.requestSetMusicData` |
| Note array | `NoteArrayHooks.cs` | `cFairyModeNotesManager.createAllNote` |
| Cover / text | `ArtWorkPatch.cs`, `TextPatch.cs` | `cMusicSelectArtWork`, Unity UI/TMP text setter |
| Result screen | `ResultSceneUpdaterPatch.cs` | `cRythmGameResultSceneUpdater.initializePreFade` |
| Game end | `Injectors/BgmGameEndMonitor.cs` | `cRythmGameManager.coMonitorGameEnd`, `cFairyModeNotesManager.countAllJudgeNum` (fade-end adjustment during note total count, B2) |
| BGA crossfade | `BgaCrossfadePatch.cs` | `cPlayMovieSceneManager.requestPlay` |
| Auto-play / judgment / save block | `AutoPlayPatch.cs`, `JudgePerfectPatch.cs`, `RecordBlockPatch.cs` | `cFairyModeNotesManager`, `cNotecWorkBase.onJudgeMent`, `cRythmGameResultSceneUpdater`, `sSaveDataDirector.requestGameDataSaveToFile` |
| Judgment bar / effects | `JudgmentBarPatch.cs`, `NoteSwayPatch.cs`, `NoteSpeedChaosPatch.cs` | `cNotecWorkBase.onJudgeMent`/`simulate`/`getNoteSpeed`, `createAllNote` |
| Steam / DLC | `SteamApiHijacker.cs` | Steamworks API and game DLC checks |

Multiple classes patch the same method (`createAllNote` in 3 places; `onJudgeMent` and `initializePreFade` in 2 places each).
Because no `HarmonyPriority`/`HarmonyBefore` is specified between patch classes, they must be written without relying on mutual execution order.

The full target list is maintained in
[`maintenance/HOOK_MAP.md`](../maintenance/HOOK_MAP.md).

## Note Array Patch Caveat

There is only one target for note injection:
`IntiCreates.cFairyModeNotesManager.createAllNote`.
`loadFairyNoteDatasJsonToArray` is not a method of `cFairyModeNotesManager`,
but a static method of `FairyNoteEditorLoader`, so do not attempt to locate and patch that name on the manager type.
The converted array is assigned to `mFairyNoteCreateDataArray` in the `createAllNote` Prefix.

## Adding a New Patch

1. Verify the target type and method signature in `Assembly-CSharp.dll` or the Steamworks DLL.
2. Create a per-target `[HarmonyPatch(typeof(...), "methodName")]` class.
3. Annotate the patch method with `[HarmonyPrefix]` or `[HarmonyPostfix]`.
4. Do not add a separate registration call in `SceneDetector.InitializeHarmony()`.
5. Record the owning file, purpose, and removal risk in `HOOK_MAP.md`.
6. Run Debug build and tests.

```powershell
dotnet build GRC2.sln --no-restore --configuration Debug
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --configuration Debug
```

`GRC2.sln` also includes the `GRC2.Tests` project, so `dotnet test GRC2.sln` runs tests too (added 2026-10-08).
New `.cs` files do not need to be manually registered in `GRC2.csproj`. Because the csproj does not set `EnableDefaultCompileItems` and has no `<Compile Include>` list, SDK default rules include all `.cs` files under `GRC2/` (2026-10-08, [알려진_문제.md](../maintenance/알려진_문제.md) H11).

When a game update changes types or methods, it surfaces as a compile error or as a
`패치 클래스 적용 실패` ("patch class apply failed") / `적용 안 함` ("not applied") log at startup.

Caution: Do not use Harmony's `PatchAll()`. It stops on the first failure, skipping subsequent hooks (H4), and `UnpatchSelf()` during rollback can re-throw on the same method and halt mod startup (through v0.9.88, [알려진_문제.md](../maintenance/알려진_문제.md) R46). Apply per class and record failed class names in the `Error` log and compatibility report. Failure cases are verified on the game's Mono runtime by simulated-update tests (`VirtualUpdateOverloadsTests`, `VirtualUpdateFieldsTests`).
