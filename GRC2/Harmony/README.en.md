[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean document.

# Harmony (Mod Hooking Layer)

## Test/Verified Environment

- Game name: GUNVOLT RECORDS Cychronicle
- Developer: INTI CREATES
- Unity version: 2021.3.31f1
- Game version: 1.1.0

All files in this folder use the single namespace `GRC2.Harmony`.
`GRC2.csproj` directly references the game's `Assembly-CSharp.dll`.
At mod initialization, `InitializeHarmony()` in `Core/SceneDetector.cs` discovers
all Harmony attributes declared in the mod assembly and applies them per class via `PatchTypesOneByOne(skip)` (if one class fails, the rest are still applied, H4·R46).

Before that, `Helpers/ModReferenceScanner` resolves all game references in the mod's IL (2026-11-29, R12).
Any patch class touching a member removed by a game update is skipped (applying it would leak JIT failures into the original game method).
Therefore, when writing a new patch:

- Keep logic that uses game members **inside the patch class itself or the same top-level class** (e.g., an outer static method of `GameFlowHooks`).
  If a helper in another top-level class breaks, it is only reported and the hook is not disabled.
- Smaller patch classes shrink the blast radius disabled on updates (Prefix/Postfix in the same class are disabled together).
- Attribute checks use only `Helpers/HarmonyPatchClasses.IsPatchClass` (per-class application and reference scanning share the exact same criteria).

## Patch Authoring Rules (Unified 2026-12-02)

Every patch follows a single shape. `GRC2.Tests/PatchConventionTests` enforces these rules.

- **Top-level `public static class FeatureName`** holds only state, helpers, and APIs called from elsewhere. Do not put `[HarmonyPatch]` on the top-level class.
- Place one **nested `private static class <OriginalMethodName>Patch` per game method**, with `[HarmonyPatch(typeof(Target), "method")]` on it.
- Patch method names must only be `Prefix` / `Postfix` / `Finalizer` (or `TargetMethods` for dynamic targets), and must be `private static`.
- If the body is short, write it directly inside the nested class; if long or called by tests/other code, place it in an outer method (e.g. `InitializePreFadePrefix`) and delegate to it.
- When multiple features patch the same game method (`createAllNote` ×3, `onJudgeMent` ×2, `initializePreFade` ×2), write them to be order-independent. If ordering is required, state it explicitly with `[HarmonyPriority]` like `JudgmentBarPatch`.
- File and class names (`*Patch`, `*Hooks`, `SteamApiHijacker`) were kept because log tags, docs, and tests use those names. Name new files `FeatureNamePatch.cs`.

## File Layout

Under `Harmony/` live `[HarmonyPatch]` classes attached to game methods along with
helper classes they use (`CustomBgmPlayer`, `PreviewAudioManager`, `ArtworkUpdater`).

Before 2026-08-09, this folder was split into `Hooks/` and `Handlers/`,
but no rule in code separated the two folders (both contained `[HarmonyPatch]` classes)
and it only added an extra namespace level, so they were merged into one.
In the same cleanup, `SteamApiHijacker.cs` containing 11 Steam/DLC patches was also moved here from `Helpers/`.

Since 2026-07-26, a separate `Registration/` layer, delayed registration coroutines,
and manual `Harmony.Patch(...)` calls are no longer used.

## Patches Outside This Folder

Only `BgmGameEndMonitor` in `Injectors/BgmGameEndMonitor.cs` is an exception,
holding patches on `cRythmGameManager.coMonitorGameEnd` and `cFairyModeNotesManager.countAllJudgeNum` (v0.9.9, B2) directly.
Because these patches exchange state in the same file with the monitor that uses the end time (`BgmFinishTimePolicy`) computed by BGM injection,
splitting them out would fragment one feature across two files.

| Subfolder under `GRC2/` | Summary |
|-------------------------|---------|
| **`Core/`** | Mod startup (`SceneDetector`), album/asset/settings/HUD state |
| **`Harmony/`** | Game method hook targets and Prefix/Postfix implementations |
| **`Injectors/`** | Runtime resource injection for BGM/BGA, etc. |
| **`Parsers/` `Builders/` `Converters/` `Processors/`** | BMS parsing → game `NoteCreateData` conversion pipeline |
| **`Helpers/`** | enum mapping, exception logging, sample/second conversion, character name/path normalization |

The current hook list and cleanup history follow
[`GRC 리드미-en/maintenance/HOOK_MAP.md`](../../GRC%20리드미-en/maintenance/HOOK_MAP.md) as the canonical reference.
