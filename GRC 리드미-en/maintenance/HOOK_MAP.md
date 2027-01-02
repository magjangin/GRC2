[한국어](../../GRC%20리드미/maintenance/HOOK_MAP.md) · [English](HOOK_MAP.md) · [日本語](../../GRC%20리드미-ja/maintenance/HOOK_MAP.md) · [简体中文](../../GRC%20리드미-zh-CN/maintenance/HOOK_MAP.md)

> This is a translation of the Korean document.

# GRC2 Hook Map

This document is the maintenance map for Harmony and MelonLoader entry points.
Every hook should have a clear owner, purpose, and removal condition.

Every patched game method must appear in this file as `<Type>.<Method>` (a namespace or outer
type in front is fine; `*` matches part of a name, e.g. `MusicData.get*Text`).
`DocsHookMapTests` (R23, 2026-12-06) compares this file with the mod's patch classes
(`TargetMethod(s)` included), so a hook added without a line here fails the tests, and the
count must match "`패치된 게임 메서드 n개`" in `docs/handover/session-notes.md`.

## Entry Points

### `SceneDetector.OnInitializeMelon`

File: `GRC2/Core/SceneDetector.cs`

Main startup path. It:

- **before patching**, runs `ModReferenceScanner.Scan` (2026-11-29, Known Issue R12): every external IL token in the mod
  (game/engine/library types, fields, methods) is resolved against the loaded assemblies with the method's own generic
  context, exactly as the JIT would. A `MissingMemberException`/`TypeLoadException`/`FileNotFoundException` means that
  method will fail to JIT on first call. If such a failure is reachable from a patch class (its own methods and nested
  types, plus calls / static-field reads that stay inside the same outermost class — e.g. `GameFlowHooks.<Nested>Patch`
  → `GameFlowHooks.CoOpenPreMusicStartWindowPrefix`), that patch class is **not applied** and is recorded as a hook
  failure: applying it would throw into the original game method (a JIT failure happens before the patch's own `try`).
  If failures + unknowns exceed 10 % of resolved references the scan is treated as unreliable and nothing is skipped.
  The result is kept in `GameCompatibility.ModReferenceScan` for the startup report. The scanner records each method's declaring
  type itself: on the game's Mono, reading `MethodBase.DeclaringType` throws when a game type in that method's signature is gone
  (2026-12-12, v0.9.83, Known Issue R45 — until then the scan stopped there and nothing was blocked);
- when a hooked name has become overloaded, `GameMethodResolver` picks the overload whose parameters match the tested build
  (`GameMethodResolver.TestedParameters`); with a single method of that name the parameters are ignored (R45);
- applies every `[HarmonyPatch]` in the mod assembly through `SceneDetector.InitializeHarmony()`
  (MelonLoader's own auto-patch is disabled by `[assembly: HarmonyDontPatchAll]`; without it every hook ran twice
  until 2026-11-23 — see Known Issue P4). `PatchTypesOneByOne(skip)` always patches class by class; `PatchAll` plus
  `UnpatchSelf` on failure was dropped in v0.9.89 because the undo could throw again and abort the whole mod start (R46). Reading `[HarmonyPatch(typeof(GameType))]` itself throws
  when `GameType` is gone; that call is inside the per-class `try` since 2026-11-29 (before, it escaped and aborted the
  whole `OnInitializeMelon`, R13);
- locates the game `hwa` folder;
- logs startup compatibility (`GameCompatibility.LogStartupReport`: Build ID, `Assembly-CSharp` MVID, `FieldContracts`, `ConstantContracts`,
  and every hook that failed to apply — `GameCompatibility.RecordHookFailure`, filled by the per-class retry and by
  `CreditTextPatch.CreditGetterPatch.TargetMethods`; since 2026-11-23 a missing hook target no longer prints `점검 통과`);
- reads `savecustomkey/config.txt` first (it decides `VerboseLog`), then runs
  `CustomMusicIdRegistry.Initialize` (resets the in-memory session map and deletes
  any leftover `musicid_map.txt` or `[GRC2_MusicID]` section in `MelonPreferences.cfg`);
- scans albums and song metadata, records the `hwa` folder signature, loads the
  current album's artwork, and parses **only the current album's BMS** (others are
  parsed on first play by `GetOrParseBms`, re-parsed when the file's write time
  changes; 2026-11-18);
- supplies parsed BMS data to the already-registered note-array hook;
- logs one line with per-phase timings (`모드 초기화 완료 146ms (Harmony 71ms, …)`);
- (the BGM/BGA injection loop needs no initialisation: it reads the current
  album's paths every tick; the old `Initialize` entry point of `BgmBgaInjector` was removed 2026-10-04).

### `SceneDetector.OnSceneWasLoaded`

File: `GRC2/Core/SceneDetector.cs` (scene-routing section)

Scene routing path. It starts or stops custom BGM/BGA/artwork injection depending on
the loaded scene.

It also calls `FontFallback.EnsureInstalled` on every scene load (before the
initialisation check) and `FontFallback.LogCoverageDiagnostics` on the first Music
Select load. See `FontFallback` below.

On every Music Select load it calls `RescanAlbumsIfChanged()`: if
`AlbumManager.ComputeFolderSignature(hwa)` (FNV hash of folder/file names, sizes
and write times; `hwa/fonts` excluded) differs from the last scan, it re-runs
`AlbumManager.ScanAlbums`. This runs before the list-injection postfix (about
200 ms later in the log), so new or edited songs appear without restarting.
Safe only because MusicIDs are now pinned per folder (C4).
Since v0.9.16 (P42) the signature call also fills per-folder signatures keyed by
album key (`:root` for the hwa root), and `ScanAlbums(hwa, perFolder)` reuses the
previous `AlbumInfo` of every folder whose signature did not change; only changed
folders are re-read, and only their BMS parse-cache entries are dropped.

### `FontFallback` (not a Harmony hook)

File: `GRC2/Core/FontFallback.cs`, candidate list in `GRC2/Helpers/FallbackFontCandidates.cs`

Purpose: custom song text with glyphs missing from the game's Static TMP atlases
(e.g. simplified Chinese `麦`, `盖` in the Korean locale) rendered as `□`. The game
swaps per-locale Static font assets (`cLocalizedTMPFontEvent`, `PCDMainFontAssetTable`)
that only contain the game's own characters.

How: on the first scene load it builds Dynamic `TMP_FontAsset`s from font files
(`hwa/fonts/*.ttf|otf|ttc` first, then the bundled `Sunflower-Light.ttf`, then `msyh`, `msjh`, `YuGothM`, `meiryo`, `malgun`,
`seguisym` from the Windows font folder) with `new Font(path)` +
`TMP_FontAsset.CreateFontAsset(..., AtlasPopulationMode.Dynamic)`, and appends them to
`TMP_Settings.fallbackFontAssets`. TMP searches current font → its fallbacks → this
global list, so game glyphs are untouched and only missing ones come from these fonts.
Locale font swaps need no hook because the global list survives them. If
`TMP_Settings.instance` is missing it falls back to appending to every loaded
`TMP_FontAsset.fallbackFontAssetTable`.

- `new Font(path)` (path with a directory → `Internal_CreateFontFromPath`) is used
  instead of `Font.CreateDynamicFontFromOSFont`, because TMP's `FontEngine.LoadFontFace(Font)`
  needs the font data. Confirmed in game 2026-11-17: 5/5 fonts loaded, `.ttc` included.
- The global fallback list was empty in this build (`전체 5개` after adding 5).
- A glyph the game font *does* have is never replaced. `吉` looked like a Hangul
  syllable in a screenshot but is the game's own rounded `PCDMainfont` glyph (log:
  `PCDMainfont: 吉…`), not a mis-mapping.
- `LogCoverageDiagnostics` (first Music Select load) only counts how many non-ASCII glyphs of the custom song
  metadata the game fonts already have (one `[폰트] 곡 정보의 비ASCII 글자 …` line). The per-glyph owner list,
  which asks each fallback with `HasCharacter(..., tryAddCharacter: true)` and therefore rasterises every glyph into
  the dynamic atlas, now runs only with `VerboseLog=1` (2026-11-23, Known Issue P12).
- Bundled font (2026-12-02, `GRC2/Core/BundledFonts.cs`): the Korean game font
  `FOTK-YDBackjaeM SDF` is a thin, out-of-square (`탈네모꼴`) static atlas of 942 glyphs, so
  syllables such as `텀`, `탬`, `블` were drawn with Malgun Gothic and stood out.
  `GRC2/Fonts/Sunflower-Light.ttf` (Google Fonts "Sunflower", SIL OFL 1.1, closest
  shape and stroke weight among the tried free fonts) is embedded in the DLL and
  extracted with its `Sunflower-OFL.txt` to `UserData/GRC2/fonts/` (rewritten only
  when the size differs). It has no Han or kana glyphs, so Chinese/Japanese text still
  goes to YaHei/JhengHei/Yu Gothic. Confirmed in game: `fallback 폰트 6/6개 준비`, and the
  filter label `커스텀 곡` renders `텀` without a visible style break.
- Removal: safe to delete; text simply falls back to `□` again.

The Music Select scene's actual Unity scene file name is `MusicSelectScene_Hasegawa`,
not `MusicSelectScene` (confirmed from `Latest.log`). The scene-name check here uses
`StartsWith("MusicSelectScene")` rather than an exact match for that reason. An exact
match previously meant this branch never ran, so returning to Music Select from the
pause menu mid-play (`cRythmGameManager.backToMusicSelectScene`, which loads
`SceneId.MusicSelect` directly and does not pass through `RythmGameResultScene`) never
called `BgmBgaInjector.ResetPlaySceneState()`. `_isPlayScene` stayed `true`, so
`TextPatch.IsPlayOrLoadingScene()` (which trusts `BgmBgaInjector.IsPlayScene()`) and
the scene-routing fallback's `PlaySceneArtworkInjector.StartArtworkInjection()` both
kept treating Music Select as a play scene and kept forcing the just-played custom
chart's title/artwork onto whatever the scene displayed, regardless of which song was
actually selected.

Removal risk: reverting to an exact `"MusicSelectScene"` match reintroduces the stuck
`_isPlayScene` state and the title/artwork bleed-through described above whenever
Music Select is reached by any path other than the result scene.

### `SceneDetector.OnUpdate`

File: `GRC2/Core/SceneDetector.cs`

Runs every frame after initialization. It:

- calls `CustomKeySettings.PollFileChange()` once a second (log only, see the
  config reload section below);
- in play scenes (`BgmBgaInjector.IsPlayScene()`), handles **Space/Esc** as a pause
  toggle: if the pause menu is open and active it calls
  `cRythmGamePauseMenuHud.requestPushContinueButton()`, otherwise it calls the public
  `requestPause()` (which checks `isAblePause()` itself; the old forced
  `setPauseButtonPusable(true)` was removed 2026-10-08, H13). `mPauseMenuWork` is
  read lazily through `LazyFieldRef`, and the `HandlePauseKeyInput()` call site is
  wrapped in `try/catch` with a disable-on-failure flag so a JIT error on pause
  members cannot break `OnUpdate`.

Removal risk: keyboard pause/resume in play scenes stops working.

### `SceneDetector.OnGUI`

File: `GRC2/Core/SceneDetector.cs` → `GRC2/Core/GameHud.cs`

Draws the judgment bar with IMGUI in play scenes only (see the GameHud section below).

## Required Hook Groups

### Music select list injection

Owner files:

- `GRC2/Core/SceneDetector.cs` (`InitializeHarmony`)
- `GRC2/Harmony/MusicScrollViewHooks.cs`

Patched game targets:

- `IntiCreates.cMusicSelectScrollView.initializeMusicDataByDefault` (postfix)

Purpose:

- make custom albums appear in the music select list;
- inject custom items after the game rebuilds its default list and before its
  normal filter/sort pipeline runs;
- register original artist first-song mappings used by custom artist handling;
- provide a stable original-song template for the pre-play window.

MusicID assignment (2026-11-18): `CustomMusicIdRegistry.Allocate` gives each album
folder key an ID purely in memory (range 54..7999, skipping every named `MusicID`
enum value such as `SAVEABLE_ID_END = 512`; no external map file or config entry is
written, and any leftover `musicid_map.txt` or `[GRC2_MusicID]` section is deleted
at startup), then `CustomMusicIdRegistry.EnsureSaveSlots` grows
`SavableGameData.playerMusicData` past its default 512 entries so the result scene
can index any custom ID, and `ApplyPerSongProgress` links each item's
`highScoreArray`/`clearBadgeArray` to `playerMusicData[customId]`. The save is
JsonUtility JSON, so the longer array round-trips; game loops either stop at 512 or
filter with `getIsUsableMusicID`. Do not use 8000+ (`UNIQUE_TOP`, tutorial and
preview IDs). Logged once per change via `ModLog.InfoOnChange` because this postfix
runs about four times per Music Select entry.

Removal risk:

- custom songs may disappear from the music select UI;
- removing `EnsureSaveSlots` while IDs ≥ 512 are assigned makes the result scene
  throw `IndexOutOfRangeException` on `playerMusicData[id]`.

### Selection and pre-play state tracking

Owner files:

- `GRC2/Harmony/GameFlowHooks.cs`
- `GRC2/Harmony/AudioClipPatch.cs`

Patched game targets:

- `IntiCreates.cMusicSelectSceneUIUpdater.noticeChangedMusic`
- `IntiCreates.cMusicSelectSceneUIUpdater.initalizeForFirstScreen` (postfix)
- `IntiCreates.cMusicSelectSceneUIUpdater.startRythmGame`
- `IntiCreates.cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow`
- `IntiCreates.cMusicSelectSceneUIUpdater.backToPreScreen` (prefix + postfix)
- `IntiCreates.cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData`
- `IntiCreates.cMusicSelectSceneUIUpdater.initializePreDataLoad` (prefix + finalizer;
  only raises/clears the flag below)
- `IntiCreates.cMusicSelectPreMusicStartWindowManager.updateDispParam` (postfix)
- `IntiCreates.soRythmGameMusicDataMap.getIsUsableMusicID`

Purpose:

- detect the currently selected custom chart;
- mute the `mPreviewAudioSorce` and `mAmbientAudioSorce` fields owned by the
  active `cMusicSelectSceneUIUpdater`;
- stop preview audio before gameplay;
- map a custom id to a valid original song only while the game opens its
  pre-play window;
- replace the artwork after the real pre-play window has opened;
- fix up `lastPlayedMusicID`/`isNew` after the original write, and make
  `getIsUsableMusicID` accept registered custom ids (see below).

`coOpenPreMusicStartWindow` needs a real `MusicID` to look up `MusicData`, so
its prefix temporarily points `mCurentMusicId` at the selected artist's real
first song ("template song") for the rest of the pre-play flow, and nothing
in the original game reverts that swap. This means `startRythmGame`'s and
`backToPreScreen`'s calls to `setCurrentSelectDataToGameData(...)` write
`lastPlayedMusicID` and `playerMusicData[(int)mCurentMusicId].isNew` against
the template song instead of the custom chart. A prefix/postfix attempt to
swap `mCurentMusicId` back to the real custom id only for that one call
caused the game to hang on the pre-game cut-in scene (`_isPlayScene` never
flipped to `true`, so `BgmBgaInjector` polled forever) and was reverted.

The fix instead leaves `mCurentMusicId` alone and patches around it:

- a `setCurrentSelectDataToGameData` **postfix** re-reads
  `AlbumManager.GetCurrentMusicID()` and overwrites the just-written
  `lastPlayedMusicID` (and, on `isRhythmGameStart`, `playerMusicData[id].isNew`)
  with the real custom id, so the wrong write never reaches disk;
- but custom ids have no entry in `mMusicDataList`, so
  `getIsUsableMusicID` always returns `false` for them, and
  `initializePreDataLoad`'s `getMusicIDUsable(lastPlayedMusicID)` call falls
  back to `MusicID.FIRST_VER_DATA_TOP` on the next Music Select entry even
  after the save fix above — a `getIsUsableMusicID` **postfix** returns `true`
  for ids `AlbumManager.IsCustomChartMusicID` recognizes, so the scene's own
  `getNeedsScrollCountUntilID`-based selection logic finds and scrolls to the
  actual injected cell unmodified.

The `getIsUsableMusicID` postfix is **gated to `initializePreDataLoad`**: a
prefix on that method raises `_inMusicSelectPreDataLoad` and a `[HarmonyFinalizer]`
(which also runs when the original throws; a `void` finalizer lets the original
exception propagate — checked against the bundled Harmony 2.10.2) clears it.
Before 2026-10-04 the postfix was only skipped in `SoundPlayerScene` /
`MoviePlayer_MovieSelect`, so it also ran for the Gallery's record/statistics
screens (`cGallerySceneRecodeMusicUIWindowManager.initMusicDataMap` and
`cGallerySceneRecodeStatisticalUIWindowManager.updateRacodeData` loop over every
id 0–511 and call it) and for the save-data defaults, making unregistered song
slots look like real songs there. The only Music Select consumer is
`initializePreDataLoad`'s `getMusicIDUsable(lastPlayedMusicID)`. See
[알려진_문제.md](알려진_문제.md) H14.

Removal risk of the two new postfixes: cursor/highscore attribution reverts
to landing on the borrowed template song instead of the custom chart when
returning to Music Select, and result-scene high scores/clear badges may
again be written against the template song's save slot. Removing the
`initializePreDataLoad` prefix/finalizer pair (or the flag check) either
disables the cursor restore or reintroduces the Gallery leak.

`PreviewAudioManager` mutes by stopping the source, zeroing its volume, and
clearing `clip` (never `.mute = true`). `sSoundManager2D` pools every
`AudioSource` across BGM, ambient, and judge SE, and reclaims a slot once its
`clip` is `null`; leaving `clip` set would strand the slot, and leaving
`.mute = true` would silently mute whatever unrelated sound the pool later
hands that slot to, since nothing in the original assembly ever clears
`.mute` back to `false`. The saved volume/clip pair is restored on
`RestoreMutedAudioSources()`.

Removal risk:

- the mod may fail to know which custom chart is selected;
- reverting the mute path to `.mute = true` reintroduces silent, unrelated
  sounds (including judge SE) whenever the pool later reuses that slot.

### Note array replacement

Owner files:

- `GRC2/Harmony/NoteArrayHooks.cs`
- `GRC2/Converters/BmsNoteConverter.cs`
- `GRC2/Builders/*`
- `GRC2/Processors/*`

Patched game targets:

- `IntiCreates.cFairyModeNotesManager.createAllNote`

Purpose:

- convert parsed BMS notes into game `NoteCreateData` objects;
- replace `mFairyNoteCreateDataArray` before the game creates notes.

`createNote` dereferences `createData.connectNodeDataArray[0]` with no null
check for both `NoteTypeId.Fairy` and `NoteTypeId.Hold`, so any such note that
reaches the array without an end note attached crashes `createAllNote`.
`BmsNoteConverter` guards this in two places, and both are needed:

- `CheckMissingEndNotes` works on the parsed BMS notes and catches charts that
  are missing 19 / 1A / 1B entries outright;
- `CheckIncompleteConnectedNotes` works on the final `NoteCreateData` list and
  catches what the first one structurally cannot see — fairy starts whose
  `Duration` stayed `0` because no partner was ever matched (the BMS-level check
  filters on `Duration > 0`), and notes that passed the BMS check but lost their
  end during `HoldNoteProcessor`/`FairyNoteProcessor` matching.

Both cancel the whole injection and return `null`; `NoteArrayHooks` then leaves
`mFairyNoteCreateDataArray` alone, so the original chart plays under the custom
BGM/BGA instead of the game crashing. Nothing is shown in-game when this
happens; the only notice is in the log ([알려진_문제.md](알려진_문제.md) H2).

`createAllNote` is **not** only a play-scene call. The Music Select scene's
option preview window (`cMusicSelectPreviewWindowManager.coUpdateNote`) calls
`loadNoteData4OptionPreview` and then `requestSetCreatableCreateData(false)`
(which calls `createAllNote`) on open and again at every loop point. Until
2026-10-04 the hook only checked `ShouldInjectCustomContent()` (custom chart
selected, not in `SoundPlayerScene`/`MoviePlayer_MovieSelect`), so it also
replaced the preview's note array with the BMS chart there — and at that point
`ReloadCurrentAlbumAssets` had not run yet, so the chart was the previously
loaded album's, not the selected one. Log evidence (2026-08-03 build,
`MelonLoader/Logs/26-8-3_9-50-11.log` lines 318–341): two conversions in Music
Select of the 361-note startup chart while the selected album had 362 notes.

`NoteArrayHooks.TryInjectBmsNotes` now returns first unless
`BgmBgaInjector.IsPlayScene()` is true. `SceneDetector` raises that flag when
`FairyModeScene`/`PlayMovieScene`/`RenderCutinScene` loads (Unity fires
`sceneLoaded` before the new scene's `Start` coroutines, which is where the
play-scene `createAllNote` comes from — the 2026-08-03 log shows the scene-load
line at 32.696 before the first play conversion at 32.959) and clears it when
Music Select or the result scene loads. See [알려진_문제.md](알려진_문제.md) H1.

Removal risk:

- custom charts may load custom music but keep original note data;
- removing either check lets a `Fairy`/`Hold` note with an empty
  `connectNodeDataArray` reach `createAllNote`, which is an immediate
  `NullReferenceException` during song load.

### Cover, title, and text replacement

Owner files:

- `GRC2/Harmony/ArtWorkPatch.cs`
- `GRC2/Harmony/TextPatch.cs`
- `GRC2/Harmony/ArtworkUpdater.cs` (`ArtworkUpdater`, not a patch: applies an
  asynchronously loaded sprite through `mArtWorkAndMusicDetail.mArtWork`)
- `GRC2/Core/PlaySceneArtworkInjector.cs` (not a patch: name-based `ArtWork`
  image lookup in play scenes, started from `SceneDetector`)

Patched game targets:

- `IntiCreates.cMusicSelectArtWork.requestSetArtworkSprite` (prefix)
- `UnityEngine.UI.Text.set_text` (prefix)
- `TMPro.TMP_Text.set_text` (prefix)

Purpose:

- display custom title and artwork instead of the original song assets.
  `TextPatch` only rewrites text in play/loading/result scenes while its switch
  is on, replacing the whole string on an exact match or only the borrowed
  template title substring (resolved via `MusicScrollViewHooks.TryGetTemplateSong`)
  on a partial match (D3), with guards against equal strings and double-replacement
  when the custom title contains the template title.

Removal risk:

- gameplay may still function, but UI may show original song data.

### Long song title scrolling (music select)

Owner files:

- `GRC2/Harmony/SongTitleMarqueePatch.cs`
- `GRC2/Core/TextMarquee.cs` (MonoBehaviour added to the title TMP; not a patch)
- `GRC2/Helpers/MarqueeTimeline.cs` (pure timing math, tested by `MarqueeTimelineTests`)

Patched game targets:

- `IntiCreates.cMusicSelectSceneSelectingMusicUI.setDispMusicData` (postfix):
  attaches `TextMarquee` once to `mMusicNameText` (field contract).

Purpose:

- the selected-song bar title (`SongTitle`, TMP overflow `Overflow`, left aligned,
  auto size on, 813 wide) is clipped by the parent mask `曲名`, so long titles were
  cut. When the text is wider than the visible area, `TextMarquee` waits 1.5 s,
  scrolls left at 80 units/s until the end is visible, holds 1.5 s and restarts.
  It moves the text by a negative left `margin`, not the RectTransform, so the
  bar's open/close animation is untouched. If a title TMP clips itself (overflow
  mode other than `Overflow`) it adds a `RectMask2D` padded vertically.
- the game's own `cUICommonScrollText` has an empty `Update` in this build, so it
  cannot be reused.

Removal risk:

- long titles are cut again; nothing else depends on it.

### Custom songs filter (music select filter window)

Owner files:

- `GRC2/Harmony/CustomSeriesFilterPatch.cs`
- `GRC2/Core/GameCompatibility.cs` (enum contracts `FilterMethodKind.Sorce_Series`,
  `FilterMethod_Series.VARAETY`, `cUICommonSelectableUIManager.SelectMoveDirection`)

Patched game targets:

- `IntiCreates.cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow` (prefix):
  when `firstFilterMap` is not null (music select, not the gallery), clones the
  last series button (`フィルター/作品/GVA`) once as `GRC2_CustomSeriesFilter`,
  registers its toggle as index `CustomValue` in the series layer, links
  keyboard navigation (Left/Right/Up/Bottom) and replaces the clone's
  `gui_changeFilterEnable_*` persistent call with `gui_changeFilterEnable_Sorce(CustomValue)`.
  The game's own `requestSetOnDirect` then lights the clone when the saved value
  is `CustomValue`.
- `IntiCreates.cMusicSelectScrollView.doFilterMusicList` (postfix): when the
  call changed the list (`__result`) and the series slot is `CustomValue`,
  removes every cell whose `musicID` is outside `CustomMusicIdRegistry`'s range.

Purpose:

- adds a `커스텀 곡` / `カスタム` / `自定义` / `自定義` / `Custom` item to the series row of
  the filter tab, so only custom charts are listed.
- `CustomValue` = largest `FilterMethod_Series` value + 1 (4 in Build `13530823`).
  The game's series lambda returns `false` (keep everything) for unknown values,
  so the postfix does all the filtering; the value is saved with the filter map.

Removal risk:

- a save that still holds series = 4 shows no lit series toggle and the full
  list (the game ignores the unknown value); nothing breaks.
- if the game adds a series value, `CustomValue` moves up by itself; a saved 4
  would then mean the new game series.

### Credit text (artist, lyricist, composer, arranger, charter, CD, game)

Owner file:

- `GRC2/Harmony/CreditTextPatch.cs`

Patched game targets:

- `IntiCreates.soRythmGameMusicDataMap.MusicData.getArtistText`,
  `MusicData.getLylicistText`, `MusicData.getComposerText`,
  `MusicData.getArrangerText`, `MusicData.getNoteCreaterText`,
  `MusicData.getCDTitleText`, `MusicData.getGameTitleText` (one prefix through
  `TargetMethods`; `MusicData` is a struct and the prefix does not use
  `__instance`)
- `IntiCreates.cMusicSelectArtWorkManager.requestSetMusicData` (prefix +
  `[HarmonyFinalizer]`, scope only)

Purpose:

- the game draws credits in exactly two places, both through these getters:
  the Music Select detail panel (`requestSetMusicData` → all 7 on
  `getMusicDataFromId(musicID)`) and the play scene's pre-start screen
  (`cPreRythmnGameStartScreen.coInitialize` → lyricist/composer/arranger);
- Music Select: `getMusicDataFromId` returns `new MusicData { id = Invalid }`
  for a custom id, so every credit enum is 0 and the panel showed the first
  entry of each credit table (real people's names) for every custom song. That
  struct cannot tell which custom song it is, so the prefix on
  `requestSetMusicData` looks up the album for its `musicID` argument
  (`AlbumManager.GetAlbumByMusicID`) and the finalizer closes the scope even if
  the original throws. Inside the scope the decision is by that id only — an
  original song keeps its own credits whatever the custom-selection flags say;
- pre-start screen: its `musicData` is the template song borrowed by
  `GameFlowHooks` (`coOpenPreMusicStartWindow`), so the template song's credits
  were shown. Outside the panel scope the getters return the current album's
  values when `BgmBgaInjector.IsPlayScene()` and
  `CustomAssetManager.ShouldInjectCustomContent()` (no other caller exists in
  play scenes);
- values come from `info.txt` (`SongInfo.Artist`/`Lyricist`/`Composer`/
  `Arranger`/`Charter`/`CdTitle`/`GameTitle`); missing values and albums
  without `info.txt` show the game's own placeholder
  `soRythmGameMusicDataMap.INVALID_MUSIC_INFO_DISP` (`"-"`). Because only the
  getters change, labels, layout and the per-locale separator are the game's.

Removal risk:

- custom songs show unrelated real credits in the Music Select detail panel and
  the template song's credits on the pre-start screen.

### BGM and game-end timing

Owner files:

- `GRC2/Injectors/BgmInjector.cs`
- `GRC2/Injectors/BgmGameEndMonitor.cs`

Patched game targets:

- `IntiCreates.cRythmGameManager.coMonitorGameEnd`
- `IntiCreates.cFairyModeNotesManager.countAllJudgeNum` (prefix + finalizer, 2026-12-06 v0.9.9, B2:
  raises `musicFadeOutEndSample` to the last custom note only while the total judge count is computed, then restores it)

Purpose:

- replace gameplay BGM;
- keep custom track timing from ending too early;
- wrap the original game-end coroutine so the game's score, clear animation,
  fade, and scene transition remain intact.

Removal risk:

- custom audio may not play correctly or the song may end at the original timing.

### Result scene replacement

Owner file:

- `GRC2/Harmony/ResultSceneUpdaterPatch.cs`

Patched game target:

- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade` (prefix + postfix + finalizer)
- `IntiCreates.cRythmGameResultSceneUpdater.coLoadAssets` (prefix)

Purpose:

- replace the result title, difficulty level, and artwork at the updater's real
  initialization point;
- **prefix**: `initializePreFade` reads `sceneInitParam.musicData.id` (still the
  "template song" id borrowed by `coOpenPreMusicStartWindow`, see above) to
  index `playerMusicData[]`, compare/update `highScoreArray`/`playFlagArray`,
  and call `mSaveDirector.setDirty()` — all before the postfix below ever
  runs. The prefix rewrites `sceneInitParam.musicData.id` to the real custom
  id so the score/clear-badge read-compare-write targets the custom chart's
  own save slot instead of overwriting an unrelated real song's saved score.
- **coLoadAssets prefix + finalizer**: `coLoadAssets` receives a struct copy of
  `MusicData`; its prefix restores the template id so Addressables does not
  query `"ArtWork_<customId>"` (and coverless songs keep template artwork), while
  the `initializePreFade` finalizer guarantees `sceneInitParam.musicData.id` is
  restored to the template id even on exceptions so Retry never crashes.

Removal risk:

- the result screen may show the original song metadata and artwork;
- removing the prefix makes custom chart results silently overwrite the
  high score/clear badge of whichever real song was borrowed as the
  template.

### AutoPlay / judge manipulation / record blocking

Owner files:

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Harmony/AutoPlayPatch.cs`
- `GRC2/Harmony/JudgePerfectPatch.cs`
- `GRC2/Harmony/RecordBlockPatch.cs`

Patched game targets:

- `IntiCreates.cFairyModeNotesManager.createAllNote` (also owned by note-array
  replacement above; forces `mIsCurrentAutoPlay` when AutoPlay is enabled,
  since that field is set directly from `InitializeParam.isAutoPlay` in
  `coInitialize` and never goes through `setIsAutoPlay`)
- `IntiCreates.cFairyModeNotesManager.setIsAutoPlay`
- `IntiCreates.cNotecWorkBase.onJudgeMent` (every note-work subclass override
  calls `base.onJudgeMent(judgeParam)` first, so patching the base method
  alone covers score/combo reporting, sound, and visual effects for all note
  types)
- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade`
- `IntiCreates.cRythmGameResultSceneUpdater.coUpdateResultAnim`
- `IntiCreates.sSaveDataDirector.requestGameDataSaveToFile`

Purpose:

- ported from the standalone `GRC auto` and `GRC judge` MelonLoader mods,
  reimplemented against compile-time decompiled types (the originals used
  runtime reflection/string-based member lookup because they predated the
  direct `Assembly-CSharp.dll` reference);
- `AutoPlayPatch`/`JudgePerfectPatch` are off when the `AutoPlay`/`AllPerfect`
  keys are missing (code fallback is `false`), but the config file generated on
  first launch (`CustomKeySettings.DefaultLines`) writes `AutoPlay=0` and
  `AllPerfect=0` (changed from `1` on 2026-10-08 so the generated file matches the
  code fallback; a config file that already exists is not rewritten). The keys
  in `savecustomkey/config.txt` (created next to the `hwa` folder on first
  launch) are the only way to change them — there is no in-game toggle key.
  See [알려진_문제.md](알려진_문제.md) H3. Both patches read `CustomKeySettings` on every call
  instead of caching a copy, and `CustomKeySettings.Reload()` re-reads the file
  on every scene load, so a config edit takes effect from the next play
  (retry included) without a game restart — see the section below;
- `RecordBlockPatch` snapshots `playerMusicData[id].{highScoreArray,
  maxComboArray, playCountArray, playFlagArray}` for the played difficulty
  before `initializePreFade` runs and restores them afterward, zeroes the
  displayed old high score, and makes `requestGameDataSaveToFile` a no-op.
  It is gated on its own `BlockSave` config key (`CustomKeySettings.BlockSave`,
  **default `true`**), *not* on `AutoPlayPatch`/`JudgePerfectPatch` — so record
  blocking stays on even with both cheats off, and turning the cheats on
  without also setting `BlockSave=0` never reaches the save file.
- `RecordBlockPatch` resolves the played `MusicID` itself
  (`CustomAssetManager.IsCustomChartSelected()` +
  `AlbumManager.GetCurrentMusicID()`) instead of reading
  `sceneInitParam.musicData.id` directly, so its snapshot/restore does not
  depend on Harmony prefix ordering relative to
  `ResultSceneUpdaterPatch.InitializePreFadePrefix` (which rewrites that same
  field for the borrowed-template-song fix documented above).

Scope of the save block (updated 2026-10-08, A1/A2):
`requestGameDataSaveToFile` is the game's only save entry point, and
`SavableGameData` also holds `optionData`. `RecordBlockPatch.RequestSavePatch`
restricts blocking to `RythmGameResultScene` (`IsResultScene()`), so options menu,
gallery, sound player, and the boot scene's first-save loop
(`cBootSceneManageObject.coSaveInitializeGameData`) save normally while result-scene
disk writes are skipped and in-memory score/combo/playCount/badge fields are
restored by `InitializePreFadePatch`. See [알려진_문제.md](알려진_문제.md) A1/A2.

Removal risk:

- removing `AutoPlayPatch`/`JudgePerfectPatch` only removes the cheat
  features; removing `RecordBlockPatch` (or setting `BlockSave=0`) while
  keeping the other two would let AutoPlay/judge-forced results write real
  best scores/clear badges to the save file.

### config.txt reload (no game restart)

Owner files:

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Core/SceneDetector.cs`

No game targets are patched — this is mod-side plumbing only.

Purpose:

- `savecustomkey/config.txt` is read in `OnInitializeMelon` and then re-read by
  `CustomKeySettings.Reload()` at the top of `SceneDetector.OnSceneWasLoaded`,
  so editing the file takes effect **from the next play** with no game restart;
- **why scene load and not a timer or `createAllNote`**: every consumer already
  reads the `CustomKeySettings` properties live (per frame or per call), so the
  only thing that decides "when does a change land" is when the properties get
  reassigned. A scene load is by definition not mid-song, and it runs well
  before `createAllNote`, so values that are latched at song start (AutoPlay's
  `mIsCurrentAutoPlay` force, NoteSpeedChaos's multiplier cache reset) are not
  a play behind. Patching `createAllNote` instead would put the reload prefix in
  an undefined order against the `AutoPlayPatch`/`NoteSpeedChaosPatch` prefixes
  already on that method (no `HarmonyPriority`/`HarmonyBefore` between separate
  patch classes), which is exactly the "one play late" bug this avoids;
- **`RythmGameResultScene` is excluded** (`SceneDetector.ResultSceneName`).
  `BlockSave` is the one key whose effect lands *after* the song, in
  `RecordBlockPatch`'s hooks on `initializePreFade`/`requestGameDataSaveToFile`.
  Reloading on the result scene would apply a mid-song edit to the play that
  already finished; skipping it keeps `BlockSave` pinned to its play-entry value
  for the whole play → result → save cycle;
- retry is covered: `cRythmGameManager.gui_requestRetry` goes through
  `changeNextScene(SceneId.RythmGame_Fairy, …)`, a real scene change;
- `Reload()` no-ops when the file's `LastWriteTimeUtc` is unchanged, and keeps
  the previous values when `Load()` finds zero `key=value` entries — an editor
  mid-write would otherwise read as an empty file and silently reset everything
  to defaults (e.g. `AllPerfect` flipping to `false`). It is also wrapped in
  try/catch so a bad read cannot break scene routing;
- `CustomKeySettings.PollFileChange()` runs from `OnUpdate` once a second
  (`SettingsPollIntervalSeconds`, on `Time.unscaledTime` so it still ticks while
  paused). It **only logs** `설정 파일 변경 감지 - 다음 플레이부터 적용됩니다.`
  once per distinct write time; it never touches the values.

Removal risk:

- dropping the `Reload()` call returns the mod to restart-only config edits;
  dropping the `ResultSceneName` exclusion makes a `BlockSave` edit made during
  a song apply to that song's own result/save.

### Custom BGA crossfade suppression

Owner file:

- `GRC2/Harmony/BgaCrossfadePatch.cs`

Patched game target:

- `IntiCreates.cPlayMovieSceneManager.requestPlay` (postfix)

Purpose:

- `requestPlay` starts `coUpdateMovieInARow()` whenever
  `mBackGroundSceneInitParam.mvType == BackGroundMVType.GamePlay &&
  mLoadMoviePathList.Count > 1`. That coroutine swaps to the *next original*
  clip once the current one is within `mPreCrossFadeFrame` (40 frames, ~0.67s)
  of its end, and it keeps running even after `BgaInjector` has pushed a custom
  clip into the `VideoPlayer` — which made custom-BGA songs flip back to the
  original video right at the end of the song;
- the postfix stops that coroutine and clears `mUpdateSwapCoroutine`, but only
  when `BgaInjector.IsInjected` is true, so songs playing the original BGA are
  untouched. `BgaCrossfadePatch.TryStopSwapCoroutine` is also called directly by
  `BgaInjector` for the case where injection finishes *after* `requestPlay`.

Removal risk:

- custom BGA songs revert to the original clip in the last ~0.67s of playback.

### Judgment bar / note sway / note speed chaos (GameHud overlays)

Owner files:

- `GRC2/Core/GameHud.cs`
- `GRC2/Harmony/JudgmentBarPatch.cs`
- `GRC2/Harmony/NoteSwayPatch.cs`
- `GRC2/Harmony/NoteSpeedChaosPatch.cs`

Patched game targets:

- `IntiCreates.cNotecWorkBase.onJudgeMent` (judgment-bar data source; a
  `Priority.First` Prefix records the real `judgeType` before
  `JudgePerfectPatch`'s Prefix can force `PERFECT`, and the Postfix forwards it
  with `subSample`. MISS (the original passes `subSample = 0`) only updates the
  label; Hold_Middle notes, hold continue/end judgments
  (`cFairyHoldNoteWork.mIsJudgedFirst` already set) and slide starts
  (`cFairySlideNoteWork.mIsJudgedFirstNote` not yet set, position-judged with
  `subSample = 0`) are skipped; slide ends only update the label because their
  300–450ms windows dwarf the bar. Tap ranges are read from the live
  `cFairyModeNotesManager.tap_*JudgeRange` fields)
- `IntiCreates.cNotecWorkBase.simulate` (NoteSway; only the base implementation
  — slide/fairy-cursor notes and the post-touch phase of hold notes have their
  own position code and are not covered)
- `IntiCreates.cNotecWorkBase.getNoteSpeed` (NoteSpeedChaos; non-virtual single
  definition, so one patch covers Touch/Flick/Hold/Hold_Middle/Slide/SlideGuide)
- `IntiCreates.cFairyModeNotesManager.createAllNote` (also owned by note-array
  replacement and AutoPlay above; NoteSpeedChaosPatch clears its per-note/
  per-lane multiplier cache here so each song re-randomizes)

Purpose:

- `GameHud` draws directly in `MelonMod.OnGUI()` (IMGUI) rather than building a
  `Canvas`/`Image` object tree, so there is nothing to create/destroy across
  scene loads besides a couple of cached `Texture2D`s;
- all three effects (judgment bar marker, note sway offset, note speed
  multiplier) only ever touch rendering — `mCurrentPos`/`getNoteSpeed()` output
  or an IMGUI draw call — never `perfectSample`/lane fields, so none of them
  can change judgment outcome;
- `config.txt` keys: `EnableJudgmentBar`/`JudgmentBarVertical`/
  `JudgmentBarCapsule`/`JudgmentBarLeft`, `NoteSway`/`NoteSwayAmplitude`/
  `NoteSwaySpeed`/`NoteSwayDamping`/`NoteSwayDampingTime`, `NoteSpeedChaos`/
  `NoteSpeedChaosMin`/`NoteSpeedChaosMax`/`NoteSpeedChaosPerLane`.

Removal risk:

- purely cosmetic; removing any of the three loses that visual only.

Planned (not implemented yet):

- a judgment-bar-style **live per-grade hit counter** (running PERFECT/GREAT/
  GOOD/BAD/MISS tally, updated the same way `JudgmentBarPatch` already gets
  `judgeType` from `onJudgeMent`'s Postfix);
- **per-box customization** of the 3 rectangular touch hit-zones per side
  (`cFairyJudgeCircleTouchAreas.mTouchRect`, `NoteSubLaneType.Lane_1/2/3`) —
  see [터치_판정_영역_시스템_분석.md](../systems/터치_판정_영역_시스템_분석.md).
  `cEditorVisualRect.Rect` is recomputed from its `RectTransform` on every read,
  so a future patch has to move/resize the `RectTransform`, not `mRect`.

### Steam and DLC bypass

Owner file:

- `GRC2/Harmony/SteamApiHijacker.cs`

Patched targets:

- `Steamworks.SteamAPI` initialization/lifecycle methods: `SteamAPI.RestartAppIfNecessary`,
  `SteamAPI.Init`, `SteamAPI.RunCallbacks`, `SteamAPI.Shutdown`;
- `Steamworks.SteamApps.BIsDlcInstalled`, `Steamworks.SteamApps.GetCurrentGameLanguage`;
- `IntiCreates.Application.isDLCEnable`;
- `IntiCreates.sAddressableDirector` DLC checks: `sAddressableDirector.isUsableDlc`,
  `sAddressableDirector.isNotYetPurchased`;
- `IntiCreates.cDlcDirector` purchase check and initialization: `cDlcDirector.IsNotYetPurchased`,
  `cDlcDirector.Initialize`.

Purpose:

- preserve the existing Steam fallback and local `DataAddon` mount behavior.
- `cDlcDirector.Initialize` postfix registers every numeric folder under
  `DataAddon/` (relative to the game folder `Application.dataPath/..`, A6) in
  `cDlcDirector.DlcList` with its full path pre-filled, so the game's
  `coMount` treats it as already mounted and `coCheckDLC` loads its
  `catalog.json`.

Current behavior (updated 2026-10-08 / 2026-12-01, A3/A4b): `InitPostfix` leaves
`SteamAPI.Init` returning `false` untouched and only records `SteamInitResult`,
skipping `RunCallbacks`/`Shutdown` when `SteamInitResult != true` and returning OS
culture language (`SteamLanguage.FromCulture`, e.g., `"koreana"`) from
`GetCurrentGameLanguage` whenever `SteamInitResult != true` (`null` or `false`).
See [알려진_문제.md](알려진_문제.md) A3–A6.

Removal risk:

- startup without Steam or local DLC asset mounting may stop working.

### BGA and BGM sync

Owner files:

- `GRC2/Injectors/BgmBgaInjector.cs`
- `GRC2/Injectors/*`

Runtime entry:

- `BgmBgaInjector.StartInjection()`
- `BgmBgaInjector.StopInjection()`

Purpose:

- load custom video and audio assets;
- start injection only in play scenes;
- sync BGA playback with the current BGM time.

Removal risk:

- custom video may not play, or audio/video may drift.

## Review Candidates

Historical 2026-09-28 high-risk review candidates (A1, A3, H4, H13) and 2026-10-04
items (C1, H1, H14) have all been resolved and are tracked in [알려진_문제.md](알려진_문제.md):

- Fixed 2026-10-08: `RecordBlockPatch.RequestSavePatch` restricted to `RythmGameResultScene` (A1/A2);
  `SteamApiHijacker.InitPostfix` preserves `false` result without hanging boot (A3);
  `SceneDetector.InitializeHarmony` falls back to per-class patching on `PatchAll` failure (H4);
  Space/Esc pause handler delegates to `manager.requestPause()` without bypassing game locks (H13).
- Fixed 2026-10-04: `BgmBgaInjector` no longer keeps the previous album's BGA/BGM
  path (C1); `NoteArrayHooks` no longer injects into the Music Select option
  preview (H1); the `getIsUsableMusicID` postfix no longer leaks into the Gallery
  (H14).
- Remaining active items: result-scene CJK `□` diagnostic (`ResultScreenDiagnostics`, gated by `VerboseLog` in upcoming cleanups; see L2 in [알려진_문제.md](알려진_문제.md)).

## Removed Diagnostic Code

The following names may still appear in archived documents, but they are not part
of the current source baseline:

- `HarmonyHookManager`
- `BgaVideoHooks`
- `FairyModeNotesManagerPatcher`
- `AssemblySearcher`
- `GameTypeInspector`
- `GameFlowDebugger`
- `MusicInjectionDebugger`
- `NoteArrayJsonDumper`
- `ProcessorDebugHarness`
- `CharactorLoadPatcher`
- `MusicTitlePatch`
- `CustomChartHandler`
- `BgmAudioStateChecker`
- `BgmFormattingUtils`
- `BgmMethodCallHooks`
- `BgmMonitorCoroutine`
- `SteamApiHijacker.CoCheckDLCPostfix` and its `sAddressableDirector.coCheckDLC`
  patch (removed 2026-08-09; log-only, and fired before the coroutine body ran)
- `BgmInjectorHooks` (removed 2026-08-09; folded into `BgmGameEndMonitor`)
- `BgmLoader.TrySetClipName` (removed 2026-08-09; `AudioClip` has no `m_Name`
  field, so the reflection lookup was always null)
- `Helpers/SteamManifestLocker` (removed 2026-06-06 in `a1bff38`; it marked
  `appmanifest_2585040.acf` read-only on startup to stop Steam updates. Nothing
  replaces it, so the manifest is currently writable)

## Cleanup Log

### 2026-12-02 (custom songs filter, after v0.8.10)

- Added `CustomSeriesFilterPatch` (2 hooks, patched methods 44 → 46). In-game check on the `hwa` copy: button appears at the right end of the series row, pressing it lights only the custom toggle, closing shows custom songs only (filter label "`유`"), reopening keeps it lit, and choosing Unspecified (`미지정`) restores the full list. Keyboard navigation was wired but not pressed in game.

### 2026-12-02 (patch style unification, after v0.8.10)

- Every Harmony patch is now a nested `private static class <TargetMethod>Patch` with `Prefix`/`Postfix`/`Finalizer` methods; top-level classes no longer carry `[HarmonyPatch]`. Converted: `ArtWorkPatch`, `AudioClipPatch` (`noticeChangedMusic`), `BgaCrossfadePatch`, `JudgePerfectPatch`, `JudgmentBarPatch`, `MusicScrollViewHooks`, `NoteArrayHooks`, `NoteSwayPatch`, `ResultSceneUpdaterPatch` (`initializePreFade`), `SongTitleMarqueePatch`, `BgmGameEndMonitor`. Hook targets, priorities and behavior are unchanged; `GRC2.Tests/PatchConventionTests` enforces the rule.
- Verified against a fresh ilspycmd 11.2 dump of Build `13530823`: all 29 `Assembly-CSharp` targets exist with a single overload, and injected parameter names match. `JudgePerfectPatch` comment corrected (`cFairyHoldMiddleNoteWork` calls base only on its first judgment; `cOptionLanePreviewNoteWork` is an empty preview override).

### 2026-12-02 (18th–21st audits, v0.8.7–v0.8.10)

- **v0.8.7 (18th):** `BgmBgaInjector.StartInjection` always stops previous injection and resets artwork cache; `BgaInjector` adds `MaxEmptySearchCount = 10` exhaustion; `BgaBgmSyncManager` tolerates delayed `AudioSource`, holds prepared `VideoPlayer` instances, and self-cleans when players are destroyed; `BgmLoader` rejects zero-length/sample clips; `BgmFinishTimePolicy` keeps clamped `endSample`; `BgmGameEndMonitor` exits wait loop when `BgmInjector.IsExhausted` and recalculates `lastNoteTime`; `CustomAssetManager` / `ArtworkUpdater` / `PlaySceneArtworkInjector` cancel stale requests by generation/scene; `TextMarquee` preserves existing `RectMask2D`; `AlbumManager` isolates root key `":root"` and trims trailing separators; `GameHud.Reset()` clears bar state across retries.
- **v0.8.8 (19th):** `BmsParser` restricts `WavKeyRegex` to hex (`[0-9A-Fa-f]{2,3}`), prevents `#BPM :` / empty header backtracking with atomic groups, guards `240f / bpm` overflow and `\r` 32KB header boundaries, and normalizes `tick <= 0f -> 0f`; `SongInfoParser` adds atomic groups and static separators; `BmsNoteConverter` / `BmsSummaryPrinter` respect linked `EndNote` references and skip duplicate 2nd-pass visits; `HoldNoteProcessor` / `FairyNoteProcessor` remove closure/LINQ allocations and guard `NaN`/`Infinity`.
- **v0.8.9 (20th):** `GameCompatibility` resolves contract/MVID types lazily by name (removing single-type SPOF), rejects static/null `FieldContracts`, and counts `!IsReliable` scans; `ModReferenceScanner` unifies `CountedTokens` and propagates `BrokenTypes` callers; `GameFlowHooks` moves `PreMusicArtworkImageRef` into `PreMusicStartWindowOpenedPatch` to isolate `.cctor`; `SceneDetector` wraps early init in `try/catch` and isolates `TextPatch`/`JudgmentBarPatch`/`NoteSpeedChaosPatch`/`AudioClipPatch` bridges via `[MethodImpl(NoInlining)]`; `ModLog.VerboseOverride` is `[ThreadStatic]`; `GameCompatibilityTests` (dynamic enum sweep, `TargetMethod(s)` params, `__instance`/`___field`, `CharacterNames`) and `SourceRulesTests` rules expanded.
- **v0.8.10 (21st):** Hardened `check_game_version.ps1`, `release.ps1`, `build_*.bat`, `test_debug.bat`, `CsSymbolTool`, `cs_outline.py`, `method_length_scan.py`, and `DocsLinksAndNullGuardsTests` markdown link extraction; synchronized all non-archive documentation.

### 2026-12-02 (17th audit, v0.8.6)

- `AudioClipPatch` / `PreviewAudioManager`: adds `initalizeForFirstScreen` postfix so re-entering Music Select on a custom song syncs preview/artwork/selection state; clears null `clip` `AudioSource` before `coChangePreviewBGM`; tracks `WasPlaying` to resume stopped previews on fast `<0.12s` switches; guards pooled `AudioSource` reuse inside `MuteSource`.
- `GameFlowHooks` / `TextPatch` / `SceneDetector`: adds `backToPreScreen` postfix to clear custom state after saving `lastPlayedMusicID`; guards `TextPatch.SetTextPrefix` with `IsCustomChartSelected()`; isolates standalone `PlayMovieScene` (`MoviePlayer_MovieSelect`) from gameplay injection; retargets `PreMusicStartWindowOpenedPatch` to `updateDispParam`.
- `ResultSceneUpdaterPatch` / `RecordBlockPatch`: restores template `MusicID` in `coLoadAssets` prefix and moves `initializePreFade` restoration (template ID and 4 save fields) to `[HarmonyFinalizer]`.
- `MusicScrollViewHooks` / hot hooks: preserves `songTitleRubyDirect` for Japanese title sort; adds `IsPlayScene()` guard in `JudgmentBarPatch`; switches `NoteSpeedChaosPatch` / `NoteSwayPatch` to `ReferenceEquals`.

### 2026-12-01 (14th–16th audits, v0.8.3–v0.8.5)

- `ResultSceneUpdaterPatch.InitializePreFadePrefix/Postfix`: restores borrowed template `MusicID` after `initializePreFade` so Retry loads valid Addressables keys.
- `GameFlowHooks.CoOpenPreMusicStartWindowPrefix/Postfix`: restores `mCurentMusicId` when the pre-start popup is canceled instead of launching the rhythm game.
- `BgmGameEndMonitor` / `BgmFinishTimePolicy` / `BgmLoader` / `BgmBgaInjector`: clamps fade samples inside reachable audio length (`SafetyMarginSamples = 12000`), starts BGM injection before BGA prepare, and avoids premature `requestPlayAudio()` during the pre-game card.
- `AudioClipPatch` / `PreviewAudioManager`: cleans up `CustomBgmPlayer` when switching to a BGM-less custom song and guards reused pooled `AudioSource` slots on restore.
- `GameCompatibility` / `SceneDetector` / `PauseInputHelper`: lazy-initializes contract arrays outside `.cctor`, isolates `LogStartupReport` steps, separates `PauseInputHelper` from the `MelonMod` entrypoint, initializes `CustomKeySettings` before Harmony/compatibility logging, and registers `FairyNoteEditorLoader.MusicData` fade/offset fields (51 field contracts total).
- `SteamApiHijacker.GetCurrentGameLanguagePatch`: falls back whenever `SteamInitResult != true`.
- `TextPatch`: caches resolved original title per album/ID and skips short HUD numeric updates.

### 2026-11-25 ~ 2026-11-30 (3rd–13th audits, v0.7.2–v0.8.2)

- **v0.7.2 (3rd):** BGA sync stutter fix (`BgaSyncPolicy`), `[0-9]` regex rule (`SourceRulesTests`), one-shot result-screen `□` diagnostics (`ResultScreenDiagnostics`).
- **v0.7.3 (4th):** Startup scene-name validation (`GameSceneNames`), throttled warning logs (`ModLog.WarningThrottled`), BMS LRU cache cap (`MaxCachedBmsFiles = 8`).
- **v0.7.4 (5th):** Offline Korean Steam language `"koreana"` (`SteamLanguage`), `MusicScrollViewHooks` song-list reuse across unchanged `AlbumsVersion`, preview cache LRU, UTF-8 warning (`TextFileDecoder`).
- **v0.7.5 (6th):** Artwork LRU (`RecentKeys`), BGA wait loop allocation removal, single-pass `ChooseBgmFile`.
- **v0.7.6–v0.7.8 (7th–9th):** `TurnDirection`/`NoteSize`/`PlayerMusicPlayData`/`soRythmGameMusicDataMap.MusicData` contracts; `cRythmGameResultSceneUpdater` lifetime checks; `BmsParser` channel 02 variable measure length support and note sort guarantee.
- **v0.7.9–v0.8.0 (10th–11th):** BMS `#TITLE`/`#ARTIST` header fallback; `ModReferenceScanner` IL verification & `PatchTypesOneByOne` isolation (R12/R13); `StableSort` regression fix (P34); `RecordBlockPatch` array checks (R14).
- **v0.8.1–v0.8.2 (12th–13th):** Native `AudioClip`/`Sprite`/`Texture2D` leak fixes, `PreviewAudioManager` `_monitorVersion`, `ModReferenceScanner` `LocalType`/`CatchType` & `BrokenTypes` (R15), full `NoteCreateData` contracts (R16, 46 fields / 31 constants), `TextPatch` template lookup & double-replacement guard, `CustomAssetManager.TryGetCustomArtwork` side-effect removal, O(N) `EndNoteTimeLookup`, and `TextPatch` fast-path condition ordering.

### 2026-11-24 (second audit, v0.7.1)

- No hook was added, removed or changed.
- Startup report also compares the loaded MelonLoader assembly version and `Application.unityVersion` with
  `GameCompatibility.TestedMelonLoaderVersion` / `TestedUnityVersion` (Known Issue R4); `tools/check_game_version.ps1` does the same from the DLLs.
- `PlaySceneArtworkInjector` logs once per scene when the name-based `"ArtWork"` image lookup finds nothing (R3).
- Parser-side only: BPM-change timing via `BpmTimeline` (P8) and ordinal string comparisons (P14, enforced by `SourceRulesTests`).

### 2026-11-23 (full audit: update resilience and bottlenecks)

- No hook target was added or removed. Patch bodies changed only to degrade instead of throwing:
  `AutoPlayPatch` (`createAllNote` prefix, no try — a missing `mIsCurrentAutoPlay` would have broken song loading),
  `ArtworkUpdater.FindArtworkInstance` (now reaches its `FindObjectOfType` fallback), `PreviewAudioManager.GetUpdaterSources`,
  `NoteArrayHooks` (checks `mFairyNoteCreateDataArray` before converting and shows a HUD warning),
  `ResultSceneUpdaterPatch.WaitAndApplyArtwork`. Rule: check `LazyFieldRef.IsAvailable` before the indexer in try-less
  patch methods, per-frame/per-note paths, and wherever a fallback path follows (Known Issue R2).
- Hook failures now count in the startup report (`[호환성] 훅 적용 실패: …`, Known Issue R1).
- `ModLog.Verbose($"...")` binds to an interpolated-string handler (`VerboseLogHandler`, `LangVersion` 10.0): when
  `VerboseLog=0` the message is never built (P10). `CustomAssetManager.IsSceneWhereInjectionDisallowed` / `RecordBlockPatch`
  read the active scene name through `ActiveSceneName` (cached per scene handle, P11).
- `MelonLoader.HarmonyDontPatchAll` (same day, v0.7.0): MelonLoader no longer auto-applies the mod's patches, so each hook
  runs once (P4).

### 2026-11-20 (constant contracts read at runtime)

- No hook was added, removed or changed.
- `GameCompatibility.ConstantContracts` now reads each game enum member / `const` **by name at runtime**
  (`RuntimeEnumValue`, `RuntimeConstValue`). Before this, the check compared `(int)MusicID.SAVEABLE_ID_END` with a literal;
  the C# compiler inlines both, so a shipped DLL could never notice a changed game value.
- The contract list now covers every game enum member the note converter and judge patches use
  (`NoteTypeId`, `NoteDirectionIndex`, `NoteSubLaneType`, `NoteLaneLeftRight`, `JudgeType`, `MusicID`; 26 entries).
  `ConstantContracts_CoverEveryGameEnumMemberInSource` fails when source uses a member that is not listed.
- `CustomMusicIdRegistry.End` / `Start` read `UNIQUE_TOP` / `SAVEABLE_ID_END` at runtime, so the custom range follows the game.
- Startup report warns when the custom MusicID start differs from `TestedCustomMusicIdStart` (54), i.e. official songs were added
  and custom IDs (and their `BlockSave=0` records) shifted.
- `tools/check_game_version.ps1` compares the installed build ID / MVID with `GameCompatibility` without launching the game;
  `test_debug.bat` runs it before the tests (warning only).

### 2026-11-18 (in-memory MusicID allocation, save progress link, title scrolling)

- Removed external MusicID map persistence (`UserData/GRC2/musicid_map.txt`,
  `savecustomkey/musicid_map.txt`, and `[GRC2_MusicID]` in `UserData/MelonPreferences.cfg`);
  any leftover files or config section are deleted at startup, and IDs are assigned
  purely in memory (`_sessionMap` keeps IDs stable across live `hwa` rescans within one run).
- `MusicScrollViewHooks.ApplyPerSongProgress` now links each custom item's
  `highScoreArray` and `clearBadgeArray` to `playerMusicData[customId]` instead of
  overwriting with empty arrays.
- `CustomAssetManager` invalidates cached artwork when the image file's write time changes;
  `AlbumManager.GetAlbumKey` distinguishes the `hwa` root from a subfolder named `hwa` (I4);
  `SceneDetector.OnInitializeMelon` wraps asset-scan phases so `_isInitialized` still flips true on non-fatal errors (H12);
  `GameCompatibility.ConstantContracts` checks `SAVEABLE_ID_END`, `UNIQUE_TOP`, and `defaultFrequency`.
- added long song title scrolling on the music select bar (`SongTitleMarqueePatch`).

### 2026-11-16 (update resilience)

Added `GameCompatibility` / `SteamBuildInfo` (`GRC2/Core`): a read-only startup report (`[호환성]` log lines) that compares the
installed Steam build ID and `Assembly-CSharp` MVID with the verified ones and checks every field the mod reads by name
(`FieldContracts`). No hook was added, removed or changed. `SceneDetector` now also logs how many game methods were patched, and
resolves `mPauseMenuWork` lazily so a renamed field can no longer abort the entry-point class. `GameCompatibilityTests` re-runs
the field and patch-target checks offline against the referenced game DLL. See `업데이트_대응_가이드.md`.

### 2026-10-09 (documentation refresh)

Documentation-only pass; no source changes. Corrected statements that no longer matched the code:
the test project is in `GRC2.sln` (2026-10-08), `GRC2.csproj` has no `<Compile Include>` list so new `.cs`
files need no csproj entry, `test_debug.bat` runs tests, `PatchAll` failures fall back to per-class patching
(H4), and the known-issues header no longer says nothing was changed.

### 2026-10-08 (credit text)

Added `CreditTextPatch` (see "Credit text" above) and six `info.txt` credit keys
(lyricist, composer, arranger, charter, CD, game); `작곡가`/`composer` now fill
`Composer` instead of `Artist`. Build: 0 warnings; tests: 103 passing (31 new in
`SongInfoParserTests`). Checked outside Unity against the installed
`Assembly-CSharp` with the game's HarmonyX 2.10.2: the 7 getters and
`requestSetMusicData(bool isInstant, MusicID musicID)` resolve, HarmonyX patches
the 7 struct methods, the getters return album values inside the panel scope
and in the play context and fall through to the original otherwise, and the
scope is open inside the real `requestSetMusicData` and closed after both a
normal return and an exception (which still propagates). Not yet seen in game.

### 2026-10-04 (verified fixes)

Only issues that were confirmed against `Decompiled/`, the logs and tests were
changed (build: 0 warnings; tests: 71 passing, 16 new). Checked against the
installed game DLLs with reflection: all 36 `[HarmonyPatch]` targets resolve
without ambiguity, all 39 prefix/postfix/finalizer methods match their target's
parameter names and types, all 51 static initialisers (including every
`FieldRefAccess`) run, and the new gate logic and the `void` finalizer behave as
documented (`PatchAll` itself cannot run outside Unity: patching a method that
contains an internal call throws `ECall methods must be packaged into a system
module`).

- H1: `NoteArrayHooks.TryInjectBmsNotes` returns unless `BgmBgaInjector.IsPlayScene()`
  — the Music Select option preview keeps its own sample notes.
- H14: `getIsUsableMusicID` postfix is gated to `initializePreDataLoad` through a
  prefix/finalizer pair (first use of `[HarmonyFinalizer]` in this mod); the
  Gallery's record/statistics screens no longer see custom ids as songs.
- C1: the BGA/BGM injection loop follows the current album's paths, `null`
  included, so an album without BGA/BGM no longer gets another album's files.
  That made `BgmBgaInjector.Initialize` (whose values were never read after the
  first loop tick) dead, so it and its `SceneDetector` call were removed, and
  `AlbumManager.PickBgmFile` — added in the previous cleanup only for it — was
  inlined back.
- G: `BgmLoader` builds its URL with `new Uri(...).AbsoluteUri` like the preview
  player does. `BgaInjector`'s `VideoPlayer.url` is unchanged because whether
  `VideoPlayer` accepts percent-encoded URLs is unverified.
- E2: `BmsParser.TryParseBpm` (invariant culture, rejects non-numbers, <= 0,
  infinity); a bad BPM line is skipped with a warning instead of failing the chart.
- Not changed on purpose: the Space/Esc pause handler (H13, needs in-game
  verification), `BlockSave`/`AllPerfect` defaults and the Steam fallback
  (policy decisions), `PatchAll` per-class isolation (H4, Harmony failure
  behaviour unverified).

### 2026-09-29 (structure cleanup)

Behavior-preserving cleanup of duplicated and dead code (build: 0 warnings;
tests: 55 passing, 23 of them new characterization tests for the shared helpers).
No hook, hook target or patch behavior changed.

- De-duplicated: character-name aliases → `Helpers/CharacterNames.cs`
  (was `AlbumManager.NormalizeArtistId` + `MusicScrollViewHooks.NormalizeCharacterName`);
  difficulty keys → `SongInfo.DifficultyKeys`; hold/fairy match tolerance →
  `NoteProcessorHelper.CalculateTimeTolerance`; the judgment bar's 48000 →
  `NoteSampleTime.SampleRate`; path normalisation → `Helpers/PathHelper.cs`;
  BGM pick rule (ogg first) → `AlbumManager.PickBgmFile`;
  `BgmBgaInjector.Initialize` now reuses the root album from `AlbumManager`
  instead of re-scanning the folder (same initial values as before, so the
  stale-path problem in `알려진_문제.en.md` C1 is unchanged).
  (Superseded 2026-10-04: C1 was fixed, `Initialize` and `PickBgmFile` were
  removed again — see the entry above.)
- Split single files that held unrelated classes: `ArtworkUpdater.cs`,
  `BgmSearcher.cs`, `ArtworkImageFinder.cs`, `NoteFieldInitializer.cs`,
  `SongInfo.cs` (same namespaces). `BgmFinishTimeManager` stays in
  `BgmGameEndMonitor.cs` on purpose (shared state, see above).
- Removed dead code: `PlaySceneArtworkInjector.TryInjectArtworkImmediately`
  (always returned `false`; now the void `ApplyArtworkImmediately`), the
  never-enabled `EnableDetailedHoldNoteLogging` block with its two helpers in
  `BmsNoteConverter`, `BmsParser.EnableBpmLogging`, `BgmInjector.LogShown`,
  an unused local in `BgaInjector`, a no-op assignment in
  `BgmBgaInjector.StartInjection`, an empty `catch` in `FairyNoteProcessor`,
  and `GameHud.ReportJudgment`'s unused `judgeType` parameter.
- `GRC2.csproj` lists the seven new source files (`EnableDefaultCompileItems`
  is still `false`).
- Left alone: the `BmsNote → NoteCreateData` reverse-mapping redesign (needs
  in-game verification), `RegisterArtistFirstSong`'s double registration, the
  `BgaBgmSyncManager` log tags, and the tuple-keyed dictionary in
  `NoteSpeedChaosPatch`. See [알려진_문제.md](알려진_문제.md) H10.

### 2026-09-29 (documentation pass)

Documentation-only pass; no source changes.

- Full re-read of `GRC2/`, `GRC2.Tests/`, build scripts and documents. Added
  section H (new findings, with fix directions) and fix directions for the older
  items to [알려진_문제.md](알려진_문제.md).
- Corrected the AutoPlay/AllPerfect default description above (the generated
  `config.txt` has `AllPerfect=1`).
- Documented that `createAllNote` also fires in the Music Select option preview.
- Verified and left alone: patches are **not** applied twice (per-selection hook
  logs appear once); `NoteSwayPatch` does not accumulate x offsets because
  `cNotecWorkBase.simulate` reassigns `localPosition` every frame
  (`Decompiled/IntiCreates/cNotecWorkBase.cs:213`).
- Moved the change history that lived in `GRC 리드미/README.md` to
  [정리_이력.md](정리_이력.md); added missing `[보관]` banners to four archive
  documents.

### 2026-09-28

Documentation-only pass; no source changes.

- Rewrote the `systems/`, `bms/`, `architecture/`, and most `maintenance/`
  documents against the current source and `Decompiled/`; they previously
  described the removed reflection layer (`FieldAccessHelper`,
  `NoteConstructorHelper`, `GameTypeLoader`, `SceneHandler`, `CoOpenPrefix`,
  `PatchApplier`, …).
- Moved four historical documents to `archive/`: the reflection guide and the
  three performance reports.
- Added `OnUpdate`/`OnGUI` entry points, the save-block scope, the Steam/DLC
  environment note, and `SteamManifestLocker` to the removed list here.
- Added [알려진_문제.md](알려진_문제.md) with the issues found in the review.

### 2026-08-09

Audit of the whole hook surface against `Decompiled/`, plus the structural
cleanup that came out of it.

Verified correct and left alone: all 21 string-named patch targets exist with no
overload ambiguity, all 17 `AccessTools.FieldRefAccess` field names *and* types
match, and every game enum member the mod names exists. The build resolves
against the real `Assembly-CSharp.dll` with 0 warnings, so only the string-keyed
lookups needed hand-checking.

Correctness fixes:

- Added `BmsNoteConverter.CheckIncompleteConnectedNotes`, a final check on the
  array that actually goes to the game. `createNote` reads
  `connectNodeDataArray[0]` with no null check for `NoteTypeId.Fairy` and
  `NoteTypeId.Hold`, and the existing `CheckMissingEndNotes` runs on *BMS* notes
  filtered by `Duration > 0`, so a fairy start (11-18) with no 1A/1B partner
  kept `Duration == 0`, skipped the check, and reached the game with a null
  `connectNodeDataArray` — a guaranteed `NullReferenceException` inside
  `createAllNote`. Matching failures inside `HoldNoteProcessor`/
  `FairyNoteProcessor` could produce the same state. Injection is now cancelled
  (original chart plays) with a log listing the offending notes.
- Unified sample/second conversion in `Helpers/NoteSampleTime.cs`.
  `NoteCreateDataBuilder` truncated (`(int)`) while the processors rounded
  (`Math.Round(AwayFromZero)`), so the same instant could differ by one sample;
  the processors' ±2-sample search had been absorbing that.
- `BgmLoader.TrySetClipName` was a permanent no-op: `AudioClip` has no `m_Name`
  field (`UnityEngine.Object` declares only `m_CachedPtr`; `name` is an extern
  property), so the reflection lookup always returned null and the
  `nameField?.SetValue` silently did nothing. Replaced with `audioClip.name =`,
  which `CustomBgmPlayer` was already using.
- Removed the `sAddressableDirector.coCheckDLC` postfix. It only logged
  "`실행 완료됨`", and because the target returns `IEnumerator` the postfix fires
  when the enumerator is *created*, before the coroutine body runs — the message
  was wrong and nothing else depended on it.
- Removed a dead `if (currentScene != null)` guard in `TextPatch`
  (`SceneManager.GetActiveScene()` returns a struct) and the unused
  `object __instance` parameters in `TextPatch`/`ArtWorkPatch`. Those three were
  the exceptions to the 2026-07-26 entry's "every patch method receives
  `__instance` as its concrete game type" claim, which was not true as written.

Structural cleanup (no behavior change):

- Removed `partial` from all 7 classes that used it. None of them spanned more
  than one file — 27 class-declaration blocks collapsed into 7 (`AlbumManager`
  6→1, `SceneDetector` 5→1, `BmsNoteConverter`/`HoldNoteProcessor`/
  `BgaBgmSyncManager` 4→1, `NoteCreateDataBuilder`/`FairyNoteProcessor` 2→1),
  with `#region` markers kept where the old blocks carried section comments.
  This was leftover from the 2026-07-21 file merge, which concatenated the files
  without collapsing the class headers.
- Typed the 9 `AlbumManager` MusicID APIs as
  `soRythmGameMusicDataMap.MusicID` (nullable where "no mapping" is a real
  answer) instead of `object`. That removed the boxing plus six defensive
  `is soRythmGameMusicDataMap.MusicID x` casts at the call sites, and makes the
  backing dictionaries use the non-boxing enum comparer.
- Flattened the 8 single-file folders that carried no namespace of their own:
  `Core/{Album,Assets,CustomKey,Hud,Scene}` -> `Core/`, and
  `Injectors/{Bga,Bgm,GameEnd,Shared}` -> `Injectors/`. `Core/Hud` was also the
  only one of the five that had its own namespace (`GRC2.Core.Hud`); `GameHud`
  now sits in `GRC2.Core` with its neighbours.
- Merged `Harmony/Handlers/` and `Harmony/Hooks/` into `Harmony/`
  (namespace `GRC2.Harmony`). Nothing in the code distinguished the two — both
  held `[HarmonyPatch]` classes. Moved `SteamApiHijacker.cs` (11 patches) there
  from `Helpers/`.
- Dropped two single-target `[HarmonyPatch]` wrapper classes that only existed
  to hold one method: `BgmInjectorHooks` (now `[HarmonyPatch]` on
  `BgmGameEndMonitor` itself) and `BgaCrossfadePatch.RequestPlayPatch`. Nested
  wrappers are still used where one class patches several targets.

Documented, not changed:

- `BgmGameEndMonitor` keeps its own `coMonitorGameEnd` patch instead of moving
  to `Harmony/`; it shares state with `BgmFinishTimeManager` in the same file.
- `Builders/`, `Converters/` and `Processors/` remain three namespaces for one
  BMS→`NoteCreateData` pipeline. Their folders and namespaces at least agree,
  which was the property the flattened folders lacked.

### 2026-05-12

- Removed the no-op `FairyModeNotesManagerPatcher` registration and source file.
- Reduced `NoteArrayHooks` to the two note-array hooks that actually inject BMS data.
- Removed no-op note-array hook registrations for `createNote`, `addFairyNoteCreateDataArray`, and `updateFromSample`.
- Removed `HarmonyHookManager`, which broadly patched BGA end and pause/stop methods with no-op prefixes.
- Removed unused diagnostic `BgaVideoHooks`.
- Removed development-only inspection/dump helpers: `AssemblySearcher`, `GameTypeInspector`, `GameFlowDebugger`, `MusicInjectionDebugger`, `NoteArrayJsonDumper`, and `ProcessorDebugHarness`.
- Simplified `NoteArrayHooks.Initialize` by removing unused `hwaFolderPath` and `debugMode` parameters.
- Removed disabled sort/filter/update/get-cell music-scroll logging hooks.
- Reduced `CharactorLoadPatcher` to the dynamic prefix factory still used by `AudioClipPatcher`.

### 2026-07-21

- Merged all partial-class file sets into one file per class and removed the empty
  `NoteArrayHooks.MusicDataAdjust.cs`.
- Flattened single-class folders (`Hooks/GameFlow/`, `Hooks/MusicScrollView/`,
  `Hooks/NoteArray/`, `Handlers/PreviewAudio/`, and similar folders outside `Harmony/`).
- Merged the six `Harmony/Registration/*Patcher.cs` files into
  `Harmony/Registration/Patchers.cs`; class names and hook behavior are unchanged.

### 2026-07-26

- Reduced every hook-focused source file over 500 lines below that threshold.
- Moved music-list injection to the default-list postfix so the game's normal
  filtering and sorting still run.
- Removed unregistered, logging-only, and no-op selection/BGM hooks.
- Replaced the game-end prefix override with a postfix coroutine wrapper that
  preserves the original end-of-song flow.
- Removed the unreachable character-load/title/custom-chart helpers and the
  obsolete BGM diagnostic helper cluster.
- Added a direct non-copying `Assembly-CSharp.dll` project reference.
- Replaced delayed reflection registration and every manual `Harmony.Patch(...)`
  call with `[HarmonyPatch]` declarations and one `PatchAll()` startup call.
- Removed `Harmony/Registration/Patchers.cs` and
  `Injectors/PatchApplier.cs`.
- Removed the invalid
  `cFairyModeNotesManager.loadFairyNoteDatasJsonToArray` target; that method
  belongs to `FairyNoteEditorLoader`, while note injection is correctly owned by
  the `createAllNote` prefix.
- Removed `SceneHandler.cs`; its `cSoundManager` target does not exist in the
  current `Assembly-CSharp.dll`, and play-scene preview cleanup already belongs
  to `SceneDetector`.
- Removed the polling `ResultSceneInjector.cs`; its async artwork preparation is
  now retained inside the direct `initializePreFade` patch.
- Removed `ReflectionHelper.cs` and `GameTypeSearcher.cs`; their remaining
  targets are direct compile-time `Assembly-CSharp` references.
- Replaced dynamic note type discovery with direct mappings to
  `FairyNoteEditorLoader.NoteCreateData` and the actual game enums.
- Made `StopInjection()` reset BGM/BGA injection state so the next song can be
  injected after leaving the result scene.
- Removed every remaining string-based member lookup from the hook surface.
  Private game fields are now reached through cached
  `AccessTools.FieldRefAccess` delegates created once per field, and public
  members are called directly:
  - `cMusicSelectScrollView.mCellHaviableMusicDataList` (music list injection)
  - `cFairyModeNotesManager.mFairyNoteCreateDataArray` (note array replacement,
    also used for the last-note time)
  - `cMusicSelectSceneUIUpdater.mPreviewAudioSorce` / `mAmbientAudioSorce`
    (preview muting) and `mArtWorkAndMusicDetail` -> `mArtWork` (artwork)
  - `cRythmGameResultSceneUpdater.mSceneInitializeParam`, `mMusicLVUI`,
    `mMusicNameText`, `mArtWorkImage` (result scene)
  - `cRythmGameManager.mPauseMenuWork` and `mRythmGameMusicData`; `mIsPausing`
    and `requestPause()` are public and used directly
  - `cMusicSelectPreMusicStartWindowManager.mArtworkImage`
- Removed `NoteConstructorHelper.cs`, `Helpers/FieldAccessHelper.cs`, and
  `Loaders/GameTypeLoader.cs`; removed `BgmLoader`'s `_sorce` fallback path
  (unreachable because `cBGMBeatManager.setClip` always exists).
- Every Harmony patch method now receives `__instance` as its concrete game
  type instead of `object`.

### 2026-05-15

- Moved project documentation into `docs/` by topic.
- Added root `README.md` and `docs/README.md` as the current documentation entry points.
- Updated this hook map to reflect the post-cleanup music-scroll hook surface.
