[한국어](HOOK_MAP.md) · [English](HOOK_MAP.en.md) · [日本語](HOOK_MAP.ja.md) · [简体中文](HOOK_MAP.zh-CN.md)

> 本文档为韩语原版的翻译。

# GRC2 Hook 映射

本文档是 Harmony 与 MelonLoader 入口点的维护映射表。
每个 Hook 都应有明确的所有者、目的以及移除条件。

所有被打补丁的游戏方法都必须在本文件中以 `<Type>.<Method>` 形式列出（前面可带命名空间或外层类型名；`*` 可匹配名称的一部分，例如 `MusicData.get*Text`）。
`AuditRound31Tests`（R23，2026-12-06）会将本文件与模组的补丁类（包括 `TargetMethod(s)`）逐一比对，因此新增 Hook 若未在此记录会导致测试失败，且数量必须与 `docs/handover/session-notes.md` 中的 `` `패치된 게임 메서드 n개` `` 一致。

## 入口点

### `SceneDetector.OnInitializeMelon`

文件：`GRC2/Core/SceneDetector.cs`

主启动路径。它会：

- **在打补丁前**运行 `ModReferenceScanner.Scan`（2026-11-29，已知问题 R12）：使用该方法自身的泛型上下文，对照已加载程序集解析模组中的每一个外部 IL token（游戏/引擎/库的类型、字段、方法），行为与 JIT 完全一致。`MissingMemberException`/`TypeLoadException`/`FileNotFoundException` 意味着该方法在首次调用时必然发生 JIT 失败。若此类失败可从某个补丁类触及（其自身方法及嵌套类型，加上停留在同一最外层类内部的调用/静态字段读取 — 例如 `GameFlowHooks.<Nested>Patch` → `GameFlowHooks.CoOpenPreMusicStartWindowPrefix`），则该补丁类**不会被应用**，并记录为 Hook 失败：若强行应用会向原版游戏方法内抛出异常（JIT 失败发生在补丁自身的 `try` 之前）。若失败 + 无法判断超过已解析引用的 10 %，则认为扫描不可靠而不跳过任何补丁。结果保存在 `GameCompatibility.ModReferenceScan` 中供启动报告使用。扫描器也会记录每个方法的声明类型本身：在游戏 Mono 上，当该方法签名中的某个游戏类型消失时，读取 `MethodBase.DeclaringType` 就会抛异常（2026-12-12，v0.9.83，已知问题 R45 — 在那之前扫描会停在那里且不会拦截任何补丁）；
- 当挂钩的名称出现重载时，`GameMethodResolver` 会挑选参数与基准构建匹配的那个重载（`GameMethodResolver.TestedParameters`）；若该名称只有一个方法，则忽略参数检查（R45）；
- 通过 `SceneDetector.InitializeHarmony()` 应用模组程序集中的全部 `[HarmonyPatch]`（MelonLoader 自身的自动补丁已由 `[assembly: HarmonyDontPatchAll]` 禁用；若无此特性，直到 2026-11-23 之前每个 Hook 都会运行两次 — 见已知问题 P4）。`PatchTypesOneByOne(skip)` 始终逐类打补丁；失败时 `PatchAll` 加 `UnpatchSelf` 的做法已在 v0.9.89 废弃，因为撤销操作可能再次抛异常并中止整个模组启动（R46）。当 `GameType` 消失时，读取 `[HarmonyPatch(typeof(GameType))]` 本身就会抛异常；自 2026-11-29 起该调用位于逐类 `try` 内部（此前会逃逸并中止整个 `OnInitializeMelon`，R13）；
- 定位游戏的 `hwa` 文件夹；
- 记录启动兼容性日志（`GameCompatibility.LogStartupReport`：Build ID、`Assembly-CSharp` MVID、`FieldContracts`、`ConstantContracts` 以及所有应用失败的 Hook — `GameCompatibility.RecordHookFailure`，由逐类重试与 `CreditTextPatch.CreditGetterPatch.TargetMethods` 填充；自 2026-11-23 起缺少 Hook 目标时不再输出 `점검 통과`）；
- 先读取 `savecustomkey/config.txt`（它决定 `VerboseLog`），再运行 `CustomMusicIdRegistry.Initialize`（重置内存会话映射表，并删除残留的 `musicid_map.txt` 或 `MelonPreferences.cfg` 中的 `[GRC2_MusicID]` 配置节）；
- 扫描专辑与曲目元数据，记录 `hwa` 文件夹签名，加载当前专辑的插图，并**仅解析当前专辑的 BMS**（其余曲目在首次游玩时由 `GetOrParseBms` 解析，文件修改时间变化时重新解析；2026-11-18）；
- 将解析后的 BMS 数据提供给已注册的音符数组 Hook；
- 输出一行包含各阶段耗时的日志（`모드 초기화 완료 146ms (Harmony 71ms, …)`）；
- （BGM/BGA 注入循环无需初始化：它每轮都会读取当前专辑路径；`BgmBgaInjector` 旧的 `Initialize` 入口已于 2026-10-04 移除。）

### `SceneDetector.OnSceneWasLoaded`

文件：`GRC2/Core/SceneDetector.cs`（场景路由部分）

场景路由路径。根据加载的场景启停自制 BGM/BGA/插图注入。

同时在每次场景加载时（初始化检查之前）调用 `FontFallback.EnsureInstalled`，并在首次加载选曲界面时调用 `FontFallback.LogCoverageDiagnostics`。参见下文 `FontFallback`。

每次加载选曲界面时调用 `RescanAlbumsIfChanged()`：若 `AlbumManager.ComputeFolderSignature(hwa)`（文件夹/文件名、大小、修改时间的 FNV 哈希；排除 `hwa/fonts`）与上次扫描不同，则重新运行 `AlbumManager.ScanAlbums`。这在列表注入 postfix 之前执行（日志中早约 200 ms），因此新增或编辑的曲目无需重启即可出现。由于现在 MusicID 固定绑定在文件夹上，因此可以安全运行（C4）。自 v0.9.16（P42）起，计算签名时还会按专辑键填充逐文件夹指纹（hwa 根目录为 `:root`），`ScanAlbums(hwa, perFolder)` 会复用指纹未变文件夹先前的 `AlbumInfo`；仅重新读取发生变更的文件夹，并仅丢弃其 BMS 解析缓存条目。

### `FontFallback`（非 Harmony Hook）

文件：`GRC2/Core/FontFallback.cs`，候选列表位于 `GRC2/Helpers/FallbackFontCandidates.cs`

目的：包含游戏 Static TMP 图集中缺失字形的自制曲目文本（例如韩文区域设置下的简体汉字 `麦`、`盖`）会渲染成 `□`。游戏会按语言切换 Static 字体资源（`cLocalizedTMPFontEvent`、`PCDMainFontAssetTable`），其中只包含游戏自身用到的字符。

方式：在首次场景加载时，从字体文件（优先 `hwa/fonts/*.ttf|otf|ttc`，其次内置 `Sunflower-Light.ttf`，再其次 Windows 字体文件夹中的 `msyh`、`msjh`、`YuGothM`、`meiryo`、`malgun`、`seguisym`）通过 `new Font(path)` + `TMP_FontAsset.CreateFontAsset(..., AtlasPopulationMode.Dynamic)` 创建 Dynamic `TMP_FontAsset`，并追加到 `TMP_Settings.fallbackFontAssets`。TMP 按“当前字体 → 其后备字体 → 此全局列表”顺序查找，因此游戏原本的字形不受影响，仅缺失字符从这些字体获取。语言字体切换时全局列表仍会保留，无需额外 Hook。若缺少 `TMP_Settings.instance`，则回退为向所有已加载的 `TMP_FontAsset.fallbackFontAssetTable` 追加。

- 使用 `new Font(path)`（带目录的路径 → `Internal_CreateFontFromPath`）而非 `Font.CreateDynamicFontFromOSFont`，因为 TMP 的 `FontEngine.LoadFontFace(Font)` 需要字体数据本身。2026-11-17 已在游戏中确认：5/5 字体加载成功（含 `.ttc`）。
- 在此构建中全局后备列表原本为空（添加 5 个后为 `전체 5개`）。
- 游戏字体*本身拥有*的字形绝不会被替换。截图里 `吉` 看起来像韩语音节，但那其实是游戏自带圆润风格的 `PCDMainfont` 字形（日志：`PCDMainfont: 吉…`），并非映射错误。
- `LogCoverageDiagnostics`（首次加载选曲界面时）仅统计自制曲目元数据中的非 ASCII 字形已有多少存在于游戏字体中（输出一行 `[폰트] 곡 정보의 비ASCII 글자 …`）。通过 `HasCharacter(..., tryAddCharacter: true)` 询问每个后备字体并因此把每个字形光栅化进动态图集的逐字形归属列表，现仅在 `VerboseLog=1` 时运行（2026-11-23，已知问题 P12）。
- 内置字体（2026-12-02，`GRC2/Core/BundledFonts.cs`）：游戏韩文字体 `FOTK-YDBackjaeM SDF` 是纤细且非方块风格（`탈네모꼴`）的 942 字形静态图集，因此 `텀`、`탬`、`블` 等音节此前用 Malgun Gothic 绘制而显得很突兀。将尝试过的免费字体中字形和笔画粗细最接近的 `GRC2/Fonts/Sunflower-Light.ttf`（Google Fonts “Sunflower”，SIL OFL 1.1）嵌入 DLL，并连同 `Sunflower-OFL.txt` 解压到 `UserData/GRC2/fonts/`（仅当文件大小不同时重写）。它不含汉字或假名字形，因此中日文文本仍交由 YaHei/JhengHei/Yu Gothic 处理。已在游戏中确认：`fallback 폰트 6/6개 준비`，筛选标签 `커스텀 곡` 中的 `텀` 绘制自然无违和感。
- 移除：可安全删除；文本只是会重新退回显示 `□`。

选曲场景实际的 Unity 场景文件名是 `MusicSelectScene_Hasegawa`，而不是 `MusicSelectScene`（已从 `Latest.log` 确认）。这里的场景名检查采用 `StartsWith("MusicSelectScene")` 而非精确匹配正是出于这个原因。此前采用精确匹配导致该分支从未执行，因此在游玩途中从暂停菜单返回选曲时（`cRythmGameManager.backToMusicSelectScene` 会直接加载 `SceneId.MusicSelect` 而不经过 `RythmGameResultScene`）从未调用 `BgmBgaInjector.ResetPlaySceneState()`。`_isPlayScene` 保持为 `true`，于是 `TextPatch.IsPlayOrLoadingScene()`（信任 `BgmBgaInjector.IsPlayScene()`）与场景路由回退处的 `PlaySceneArtworkInjector.StartArtworkInjection()` 都继续把选曲界面当作游玩场景，无论实际选了哪首歌，都持续强行把刚才游玩的自制谱面标题/插图覆盖到界面显示上。

移除风险：改回精确匹配 `"MusicSelectScene"` 会使上述卡死的 `_isPlayScene` 状态以及通过非结算场景路径返回选曲时的标题/插图串扰重新出现。

### `SceneDetector.OnUpdate`

文件：`GRC2/Core/SceneDetector.cs`

初始化后每帧运行。它会：

- 每秒调用一次 `CustomKeySettings.PollFileChange()`（仅打日志，见下文配置重载节）；
- 在游玩场景（`BgmBgaInjector.IsPlayScene()`）中将 **Space/Esc** 作为暂停开关处理：若暂停菜单已打开且处于激活状态，则调用 `cRythmGamePauseMenuHud.requestPushContinueButton()`，否则调用公开的 `requestPause()`（该方法自行检查 `isAblePause()`；旧版强制调用 `setPauseButtonPusable(true)` 已于 2026-10-08 移除，H13）。`mPauseMenuWork` 通过 `LazyFieldRef` 延迟读取，`HandlePauseKeyInput()` 调用点包在带失败禁用标志的 `try/catch` 中，使暂停相关成员上的 JIT 错误不会破坏 `OnUpdate`。

移除风险：游玩场景中的键盘暂停/继续功能失效。

### `SceneDetector.OnGUI`

文件：`GRC2/Core/SceneDetector.cs` → `GRC2/Core/GameHud.cs`

仅在游玩场景中用 IMGUI 绘制判定条（见下文 GameHud 节）。

## 必需 Hook 分组

### 选曲列表注入

所属文件：

- `GRC2/Core/SceneDetector.cs`（`InitializeHarmony`）
- `GRC2/Harmony/MusicScrollViewHooks.cs`

打补丁的游戏目标：

- `IntiCreates.cMusicSelectScrollView.initializeMusicDataByDefault`（postfix）

目的：

- 让自制专辑出现在选曲列表中；
- 在游戏重建默认列表之后、常规筛选/排序管线运行之前注入自制条目；
- 注册供自制艺术家处理使用的原版艺术家首曲映射；
- 为游玩前弹窗提供稳定的原版曲目模板。

MusicID 分配（2026-11-18）：`CustomMusicIdRegistry.Allocate` 纯粹在内存中为每个专辑文件夹键分配 ID（范围 54..7999，跳过所有具名 `MusicID` 枚举值，如 `SAVEABLE_ID_END = 512`；不写任何外部映射文件或配置项，并在启动时删除任何残留的 `musicid_map.txt` 或 `[GRC2_MusicID]` 配置节），随后 `CustomMusicIdRegistry.EnsureSaveSlots` 将 `SavableGameData.playerMusicData` 扩充到默认 512 项之后以便结算场景能索引任意自制 ID，`ApplyPerSongProgress` 则将每个条目的 `highScoreArray`/`clearBadgeArray` 链接到 `playerMusicData[customId]`。存档为 JsonUtility JSON，因此更长的数组可以无损往返序列化；游戏自身的循环要么在 512 停止，要么用 `getIsUsableMusicID` 过滤。不要使用 8000 及以上（`UNIQUE_TOP`、教程与预览 ID）。由于该 postfix 每次进入选曲约运行四次，因此通过 `ModLog.InfoOnChange` 仅在变化时记录一次日志。

移除风险：

- 自制曲目可能从选曲 UI 中消失；
- 在分配了 ≥ 512 的 ID 时移除 `EnsureSaveSlots`，会导致结算场景在访问 `playerMusicData[id]` 时抛出 `IndexOutOfRangeException`。

### 选中与游玩前状态追踪

所属文件：

- `GRC2/Harmony/GameFlowHooks.cs`
- `GRC2/Harmony/AudioClipPatch.cs`

打补丁的游戏目标：

- `IntiCreates.cMusicSelectSceneUIUpdater.noticeChangedMusic`
- `IntiCreates.cMusicSelectSceneUIUpdater.initalizeForFirstScreen`（postfix）
- `IntiCreates.cMusicSelectSceneUIUpdater.startRythmGame`
- `IntiCreates.cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow`
- `IntiCreates.cMusicSelectSceneUIUpdater.backToPreScreen`（prefix + postfix）
- `IntiCreates.cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData`
- `IntiCreates.cMusicSelectSceneUIUpdater.initializePreDataLoad`（prefix + finalizer；仅负责抬起/清除下方标志）
- `IntiCreates.cMusicSelectPreMusicStartWindowManager.updateDispParam`（postfix）
- `IntiCreates.soRythmGameMusicDataMap.getIsUsableMusicID`

目的：

- 检测当前选中的自制谱面；
- 静音当前活跃 `cMusicSelectSceneUIUpdater` 持有的 `mPreviewAudioSorce` 和 `mAmbientAudioSorce` 字段；
- 在进入游玩前停止试听音频；
- 仅在游戏打开游玩前弹窗期间将自制 ID 映射到有效的原版曲目；
- 在真正的游玩前弹窗打开后替换插图；
- 在原版写入之后修正 `lastPlayedMusicID`/`isNew`，并让 `getIsUsableMusicID` 认可已注册的自制 ID（见下文）。

`coOpenPreMusicStartWindow` 需要一个真实的 `MusicID` 来查找 `MusicData`，因此其 prefix 会为后续游玩前流程把 `mCurentMusicId` 临时指向选中艺术家的真实首曲（“模板曲目”），而原版游戏里没有任何逻辑会恢复这次替换。这意味着 `startRythmGame` 和 `backToPreScreen` 调用 `setCurrentSelectDataToGameData(...)` 时，会把 `lastPlayedMusicID` 和 `playerMusicData[(int)mCurentMusicId].isNew` 写入模板曲目而非自制谱面。此前曾尝试用 prefix/postfix 仅在该次调用期间把 `mCurentMusicId` 换回真实自制 ID，但导致游戏卡死在游玩前切入场景（`_isPlayScene` 从未翻转为 `true`，`BgmBgaInjector` 一直轮询），遂被回退。

替代方案是保持 `mCurentMusicId` 不变并在外围打补丁：

- `setCurrentSelectDataToGameData` 的 **postfix** 重新读取 `AlbumManager.GetCurrentMusicID()`，并用真实自制 ID 覆盖刚刚写入的 `lastPlayedMusicID`（以及在 `isRhythmGameStart` 时覆盖 `playerMusicData[id].isNew`），使错误写入永远不会落盘；
- 但自制 ID 在 `mMusicDataList` 中没有条目，因此 `getIsUsableMusicID` 对它们始终返回 `false`，即使有了上述存档修复，下次进入选曲时 `initializePreDataLoad` 调用 `getMusicIDUsable(lastPlayedMusicID)` 仍会回退到 `MusicID.FIRST_VER_DATA_TOP` — `getIsUsableMusicID` 的 **postfix** 对 `AlbumManager.IsCustomChartMusicID` 识别的 ID 返回 `true`，从而使场景自身基于 `getNeedsScrollCountUntilID` 的选中逻辑能无需改动地找到并滚动到实际注入的单元格。

`getIsUsableMusicID` postfix **被门控限定在 `initializePreDataLoad` 期间**：该方法的 prefix 抬起 `_inMusicSelectPreDataLoad`，`[HarmonyFinalizer]`（原版抛异常时也会运行；`void` finalizer 会让原异常继续向上传播 — 已对照内置 Harmony 2.10.2 验证）将其清除。2026-10-04 之前该 postfix 仅在 `SoundPlayerScene` / `MoviePlayer_MovieSelect` 中跳过，因此它也会在图鉴的记录/统计界面（`cGallerySceneRecodeMusicUIWindowManager.initMusicDataMap` 和 `cGallerySceneRecodeStatisticalUIWindowManager.updateRacodeData` 遍历 0–511 的每个 ID 调用它）以及存档默认值初始化中运行，使未注册曲目槽位在那里看起来像真实曲目。选曲中唯一的调用者就是 `initializePreDataLoad` 的 `getMusicIDUsable(lastPlayedMusicID)`。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) H14。

这两个新 postfix 的移除风险：返回选曲时，光标/最高分归属会退回到落在借来的模板曲目上而非自制谱面，且结算场景的最高分/通关徽章可能再次写入模板曲目的存档槽位。移除 `initializePreDataLoad` 的 prefix/finalizer 配对（或标志检查）要么使光标恢复失效，要么重新引入图鉴泄漏。

`PreviewAudioManager` 通过停止音频源、将其音量置零并清空 `clip` 来静音（绝不使用 `.mute = true`）。`sSoundManager2D` 在 BGM、环境音和判定音效之间池化所有 `AudioSource`，并在 `clip` 为 `null` 时回收槽位；保留 `clip` 会让槽位滞留，而保留 `.mute = true` 会静默静音池子之后分配给该槽位的任何无关声音，因为原版程序集中没有任何代码会把 `.mute` 改回 `false`。保存的音量/clip 对会在 `RestoreMutedAudioSources()` 中恢复。

移除风险：

- 模组可能无法获知当前选中了哪首自制谱面；
- 把静音方式改回 `.mute = true` 会重新导致每当对象池之后复用该槽位时，无关声音（含判定音效）变成静音。

### 音符数组替换

所属文件：

- `GRC2/Harmony/NoteArrayHooks.cs`
- `GRC2/Converters/BmsNoteConverter.cs`
- `GRC2/Builders/*`
- `GRC2/Processors/*`

打补丁的游戏目标：

- `IntiCreates.cFairyModeNotesManager.createAllNote`

目的：

- 将已解析的 BMS 音符转换为游戏的 `NoteCreateData` 对象；
- 在游戏创建音符之前替换 `mFairyNoteCreateDataArray`。

`createNote` 对 `NoteTypeId.Fairy` 和 `NoteTypeId.Hold` 都会不作 null 检查直接解引用 `createData.connectNodeDataArray[0]`，因此任何未附带终点音符就进入数组的此类音符都会让 `createAllNote` 崩溃。`BmsNoteConverter` 在两处做了防护，两者缺一不可：

- `CheckMissingEndNotes` 作用于已解析的 BMS 音符，捕获彻底缺少 19 / 1A / 1B 条目的谱面；
- `CheckIncompleteConnectedNotes` 作用于最终的 `NoteCreateData` 列表，捕获第一处从结构上看不到的情况 — 由于从未匹配到配对而使 `Duration` 保持为 `0` 的妖精起点（BMS 层检查按 `Duration > 0` 过滤），以及虽通过 BMS 检查但在 `HoldNoteProcessor`/`FairyNoteProcessor` 匹配过程中丢失终点的音符。

两者都会取消整次注入并返回 `null`；随后 `NoteArrayHooks` 保留 `mFairyNoteCreateDataArray` 不变，从而在自制 BGM/BGA 上播放原版谱面而不会让游戏崩溃。发生这种情况时游戏内不会显示任何提示，唯一通知在日志中（[알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) H2）。

`createAllNote` **并非**只在游玩场景调用。选曲场景的选项预览窗口（`cMusicSelectPreviewWindowManager.coUpdateNote`）在打开窗口时以及每次循环点都会先调用 `loadNoteData4OptionPreview`，再调用 `requestSetCreatableCreateData(false)`（内部调用 `createAllNote`）。直到 2026-10-04 为止，该 Hook 只检查 `ShouldInjectCustomContent()`（选中自制谱面，且不在 `SoundPlayerScene`/`MoviePlayer_MovieSelect` 中），因此也在那里把预览的音符数组替换成了 BMS 谱面 — 而且当时 `ReloadCurrentAlbumAssets` 尚未运行，所以替换进去的是上一个已加载专辑的谱面，而非当前选中的那首。日志证据（2026-08-03 构建，`MelonLoader/Logs/26-8-3_9-50-11.log` 第 318–341 行）：当前选中专辑有 362 个音符，但选曲界面却两次转换了 361 个音符的启动曲目谱面。

现在 `NoteArrayHooks.TryInjectBmsNotes` 会在 `BgmBgaInjector.IsPlayScene()` 不为 true 时直接返回。`SceneDetector` 会在加载 `FairyModeScene`/`PlayMovieScene`/`RenderCutinScene` 时抬起该标志（Unity 会在新场景的 `Start` 协程之前触发 `sceneLoaded`，而游玩场景的 `createAllNote` 正是来自 `Start` 协程 — 2026-08-03 日志显示场景加载行在 32.696，早于首次游玩转换 32.959），并在加载选曲或结算场景时清除该标志。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) H1。

移除风险：

- 自制谱面可能只加载自制音乐，却保留原版音符数据；
- 移除任意一处检查，都会让 `connectNodeDataArray` 为空的 `Fairy`/`Hold` 音符到达 `createAllNote`，在加载曲目时立即抛出 `NullReferenceException`。

### 封面、标题与文本替换

所属文件：

- `GRC2/Harmony/ArtWorkPatch.cs`
- `GRC2/Harmony/TextPatch.cs`
- `GRC2/Harmony/ArtworkUpdater.cs`（`ArtworkUpdater`，非补丁：通过 `mArtWorkAndMusicDetail.mArtWork` 应用异步加载的精灵图）
- `GRC2/Core/PlaySceneArtworkInjector.cs`（非补丁：在游玩场景中基于名称查找 `ArtWork` 图片，由 `SceneDetector` 启动）

打补丁的游戏目标：

- `IntiCreates.cMusicSelectArtWork.requestSetArtworkSprite`（prefix）
- `UnityEngine.UI.Text.set_text`（prefix）
- `TMPro.TMP_Text.set_text`（prefix）

目的：

- 显示自制标题与插图，替代原版曲目资源。`TextPatch` 仅在开关开启期间于游玩/加载/结算场景重写文本，完全匹配时替换整个字符串，部分匹配（D3）时仅替换借用的模板标题子串（通过 `MusicScrollViewHooks.TryGetTemplateSong` 解析），并带有相同字符串判断及自制标题包含模板标题时的防双重替换保护。

移除风险：

- 游玩本身可能仍能运行，但 UI 会显示原版曲目数据。

### 长曲目标题滚动（选曲）

所属文件：

- `GRC2/Harmony/SongTitleMarqueePatch.cs`
- `GRC2/Core/TextMarquee.cs`（挂载到标题 TMP 的 MonoBehaviour；非补丁）
- `GRC2/Helpers/MarqueeTimeline.cs`（纯时机数学计算，由 `MarqueeTimelineTests` 测试）

打补丁的游戏目标：

- `IntiCreates.cMusicSelectSceneSelectingMusicUI.setDispMusicData`（postfix）：向 `mMusicNameText`（字段契约）挂载一次 `TextMarquee`。

目的：

- 选中曲目栏的标题（`SongTitle`，TMP 溢出模式 `Overflow`，左对齐，自动字号开启，宽度 813）会被父级遮罩 `曲名` 裁剪，导致长标题被截断。当文本宽于可见区域时，`TextMarquee` 等待 1.5 s，以 80 units/s 向左滚动直至显示末尾，停留 1.5 s 后重新开始。它通过负的左 `margin` 移动文本而非移动 RectTransform，因此不影响栏位的展开/收起动画。若标题 TMP 自身裁剪（溢出模式不是 `Overflow`），则会添加一个带纵向内边距的 `RectMask2D`。
- 游戏自带的 `cUICommonScrollText` 在本构建中 `Update` 为空，无法复用。

移除风险：

- 长标题会再次被截断；没有其他功能依赖它。

### 自制曲目筛选（选曲筛选弹窗）

所属文件：

- `GRC2/Harmony/CustomSeriesFilterPatch.cs`
- `GRC2/Core/GameCompatibility.cs`（枚举契约 `FilterMethodKind.Sorce_Series`、`FilterMethod_Series.VARAETY`、`cUICommonSelectableUIManager.SelectMoveDirection`）

打补丁的游戏目标：

- `IntiCreates.cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow`（prefix）：当 `firstFilterMap` 不为 null 时（选曲界面，非图鉴），将最后一个系列按钮（`フィルター/作品/GVA`）克隆一次为 `GRC2_CustomSeriesFilter`，将其开关注册为系列层的索引 `CustomValue`，连接键盘导航（Left/Right/Up/Bottom），并将克隆体的 `gui_changeFilterEnable_*` 持久化调用替换为 `gui_changeFilterEnable_Sorce(CustomValue)`。当保存值为 `CustomValue` 时，游戏自身的 `requestSetOnDirect` 便会点亮该克隆按钮。
- `IntiCreates.cMusicSelectScrollView.doFilterMusicList`（postfix）：当调用修改了列表（`__result`）且系列槽位为 `CustomValue` 时，移除所有 `musicID` 超出 `CustomMusicIdRegistry` 范围的单元格。

目的：

- 在筛选标签页的系列一行添加“`커스텀 곡` / カスタム / 自定义 / 自定義 / Custom”项，使列表只显示自制谱面。
- `CustomValue` = 最大的 `FilterMethod_Series` 值 + 1（Build `13530823` 中为 4）。游戏的系列 lambda 对未知值返回 `false`（全部保留），因此筛选全部由 postfix 完成；该值随筛选映射一并保存。

移除风险：

- 仍保存着 series = 4 的存档不会点亮任何系列开关并显示完整列表（游戏忽略未知值）；不会有任何崩溃。
- 若游戏新增系列值，`CustomValue` 会自动顺延；届时保存的 4 将代表那个新的游戏系列。

### 制作人员文本（艺术家、作词、作曲、编曲、谱师、CD、游戏）

所属文件：

- `GRC2/Harmony/CreditTextPatch.cs`

打补丁的游戏目标：

- `IntiCreates.soRythmGameMusicDataMap.MusicData.getArtistText`、`MusicData.getLylicistText`、`MusicData.getComposerText`、`MusicData.getArrangerText`、`MusicData.getNoteCreaterText`、`MusicData.getCDTitleText`、`MusicData.getGameTitleText`（通过 `TargetMethods` 共用一个 prefix；`MusicData` 是结构体，且 prefix 不使用 `__instance`）
- `IntiCreates.cMusicSelectArtWorkManager.requestSetMusicData`（prefix + `[HarmonyFinalizer]`，仅作用域控制）

目的：

- 游戏仅在两处绘制制作人员信息，且均通过这些获取器：选曲详情面板（`requestSetMusicData` → `getMusicDataFromId(musicID)` 上的全部 7 个）以及游玩场景的开始前界面（`cPreRythmnGameStartScreen.coInitialize` → 作词/作曲/编曲）；
- 选曲：`getMusicDataFromId` 对自制 ID 返回 `new MusicData { id = Invalid }`，因此每个制作人员枚举都是 0，导致所有自制曲目在详情面板中都显示各自信息表的第一项（真人的名字）。该结构体无法分辨自己是哪首自制曲目，因此 `requestSetMusicData` 的 prefix 按其 `musicID` 参数查找对应专辑（`AlbumManager.GetAlbumByMusicID`），finalizer 则确保即使原版抛异常也会关闭作用域。在作用域内仅按该 ID 决定 — 无论自制选中标志为何，原版曲目都保持自身的制作人员信息；
- 开始前界面：其 `musicData` 是由 `GameFlowHooks`（`coOpenPreMusicStartWindow`）借用的模板曲目，因此会显示模板曲目的信息。在面板作用域之外，当 `BgmBgaInjector.IsPlayScene()` 且 `CustomAssetManager.ShouldInjectCustomContent()` 时，获取器返回当前专辑的值（游玩场景中没有其他调用者）；
- 值来自 `info.txt`（`SongInfo.Artist`/`Lyricist`/`Composer`/`Arranger`/`Charter`/`CdTitle`/`GameTitle`）；缺失值及没有 `info.txt` 的专辑显示游戏自身的占位符 `soRythmGameMusicDataMap.INVALID_MUSIC_INFO_DISP`（`"-"`）。因为只改变获取器，标签、布局与按语言区分的分隔符均沿用游戏原版。

移除风险：

- 自制曲目会在选曲详情面板显示无关的真人制作人员信息，并在开始前界面显示模板曲目的信息。

### BGM 与游戏结束时机

所属文件：

- `GRC2/Injectors/BgmInjector.cs`
- `GRC2/Injectors/BgmGameEndMonitor.cs`

打补丁的游戏目标：

- `IntiCreates.cRythmGameManager.coMonitorGameEnd`
- `IntiCreates.cFairyModeNotesManager.countAllJudgeNum`（prefix + finalizer，2026-12-06 v0.9.9，B2：仅在计算总判定数期间将 `musicFadeOutEndSample` 提高到最后一个自制音符，随后恢复）

目的：

- 替换游玩 BGM；
- 防止自制音轨时机过早结束；
- 包装原版游戏结束协程，使游戏的分数、通关动画、淡出与场景切换保持完整。

移除风险：

- 自制音频可能无法正常播放，或曲目按原版时机结束。

### 结算场景替换

所属文件：

- `GRC2/Harmony/ResultSceneUpdaterPatch.cs`

打补丁的游戏目标：

- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade`（prefix + postfix + finalizer）
- `IntiCreates.cRythmGameResultSceneUpdater.coLoadAssets`（prefix）

目的：

- 在更新器真正的初始化点替换结算标题、难度等级与插图；
- **prefix**：`initializePreFade` 会在下方 postfix 运行之前就读取 `sceneInitParam.musicData.id`（此时仍为 `coOpenPreMusicStartWindow` 借用的“模板曲目”ID，见上文）来索引 `playerMusicData[]`、比较/更新 `highScoreArray`/`playFlagArray` 并调用 `mSaveDirector.setDirty()`。prefix 将 `sceneInitParam.musicData.id` 改写为真实自制 ID，使分数/通关徽章的读取-比较-写入作用于自制谱面自身的存档槽位，而不是覆盖无关真实曲目的已存分数。
- **coLoadAssets prefix + finalizer**：`coLoadAssets` 接收 `MusicData` 的结构体拷贝；其 prefix 恢复模板 ID 使 Addressables 不会去查询 `"ArtWork_<customId>"`（且无封面的曲目保留模板插图），而 `initializePreFade` 的 finalizer 保证即使发生异常也会将 `sceneInitParam.musicData.id` 恢复为模板 ID，从而确保重试永不崩溃。

移除风险：

- 结算界面可能显示原版曲目的元数据与插图；
- 移除 prefix 会导致自制谱面结算静默覆盖被借作模板的那首真实曲目的最高分/通关徽章。

### 自动游玩 / 判定修改 / 记录屏蔽

所属文件：

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Harmony/AutoPlayPatch.cs`
- `GRC2/Harmony/JudgePerfectPatch.cs`
- `GRC2/Harmony/RecordBlockPatch.cs`

打补丁的游戏目标：

- `IntiCreates.cFairyModeNotesManager.createAllNote`（也由上方音符数组替换持有；启用 AutoPlay 时在此强制设置 `mIsCurrentAutoPlay`，因为该字段在 `coInitialize` 中直接由 `InitializeParam.isAutoPlay` 赋值，从不经过 `setIsAutoPlay`）
- `IntiCreates.cFairyModeNotesManager.setIsAutoPlay`
- `IntiCreates.cNotecWorkBase.onJudgeMent`（所有音符工作子类的重写均首先调用 `base.onJudgeMent(judgeParam)`，因此仅给基类方法打补丁即可覆盖所有音符类型的分数/连击上报、声音与视觉特效）
- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade`
- `IntiCreates.cRythmGameResultSceneUpdater.coUpdateResultAnim`
- `IntiCreates.sSaveDataDirector.requestGameDataSaveToFile`

目的：

- 从独立的 `GRC auto` 与 `GRC judge` MelonLoader 模组移植而来，并针对编译期反编译类型重新实现（原版因早于直接引用 `Assembly-CSharp.dll` 而使用了运行时反射/字符串成员查找）；
- `AutoPlayPatch`/`JudgePerfectPatch` 在缺少 `AutoPlay`/`AllPerfect` 键时关闭（代码回退为 `false`），但首次启动生成的配置文件（`CustomKeySettings.DefaultLines`）写入 `AutoPlay=0` 与 `AllPerfect=0`（2026-10-08 从 `1` 修改而来，使生成文件与代码回退一致；已存在的配置文件不会重写）。首次启动时创建在 `hwa` 文件夹旁的 `savecustomkey/config.txt` 中的键是更改它们的唯一途径 — 没有游戏内切换按键。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) H3。两个补丁都在每次调用时直接读取 `CustomKeySettings` 而不缓存副本，且 `CustomKeySettings.Reload()` 在每次场景加载时重新读取文件，因此修改配置无需重启游戏即可从下一次游玩（含重试）起生效 — 见下一节；
- `RecordBlockPatch` 在 `initializePreFade` 运行前对所游玩难度的 `playerMusicData[id].{highScoreArray, maxComboArray, playCountArray, playFlagArray}` 快照并在之后恢复，将显示的历史最高分置零，并使 `requestGameDataSaveToFile` 成为空操作。它受其自身的 `BlockSave` 配置键（`CustomKeySettings.BlockSave`，**默认为 `true`**）控制，而*不是*受 `AutoPlayPatch`/`JudgePerfectPatch` 控制 — 因此即使两个作弊开关都关闭，记录屏蔽也保持开启；而仅开启作弊却不将 `BlockSave=0` 写入配置，结果绝不会落入存档文件；
- `RecordBlockPatch` 自行解析所游玩的 `MusicID`（`CustomAssetManager.IsCustomChartSelected()` + `AlbumManager.GetCurrentMusicID()`），而不直接读取 `sceneInitParam.musicData.id`，因此其快照/恢复不依赖于与 `ResultSceneUpdaterPatch.InitializePreFadePrefix`（它会因上文所述的借用模板曲目修复而改写同一个字段）之间的 Harmony prefix 执行顺序。

存档屏蔽范围（2026-10-08 更新，A1/A2）：
`requestGameDataSaveToFile` 是游戏唯一的保存入口，且 `SavableGameData` 也持有 `optionData`。`RecordBlockPatch.RequestSavePatch` 将屏蔽限定在 `RythmGameResultScene`（`IsResultScene()`），因此选项菜单、图鉴、音乐播放器以及启动场景的首次存档循环（`cBootSceneManageObject.coSaveInitializeGameData`）都会正常保存，而仅跳过结算场景的磁盘写入，并由 `InitializePreFadePatch` 恢复内存中的 score/combo/playCount/badge 字段。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) A1/A2。

移除风险：

- 移除 `AutoPlayPatch`/`JudgePerfectPatch` 只会去掉作弊功能；在保留另外两者的情况下移除 `RecordBlockPatch`（或设置 `BlockSave=0`）会让 AutoPlay/强制判定的结果把真实的最佳成绩/通关徽章写入存档文件。

### config.txt 重载（无需重启游戏）

所属文件：

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Core/SceneDetector.cs`

未给任何游戏目标打补丁 — 这仅是模组内部的串联逻辑。

目的：

- `savecustomkey/config.txt` 在 `OnInitializeMelon` 中读取，随后在 `SceneDetector.OnSceneWasLoaded` 顶部由 `CustomKeySettings.Reload()` 重新读取，因此编辑该文件无需重启游戏即可**从下一次游玩起**生效；
- **为何放在场景加载而非定时器或 `createAllNote`**：所有使用方都已经实时读取 `CustomKeySettings` 属性（每帧或每次调用），因此唯一决定“改动何时生效”的是属性何时被重新赋值。场景加载按定义必然不在曲目中途，且运行时间远早于 `createAllNote`，因此曲目开始时锁存的值（AutoPlay 的 `mIsCurrentAutoPlay` 强制、NoteSpeedChaos 的倍率缓存重置）也不会滞后一局。若改为给 `createAllNote` 打补丁，就会让重载 prefix 与早已挂在该方法上的 `AutoPlayPatch`/`NoteSpeedChaosPatch` prefix 处于未定义顺序（不同补丁类之间没有 `HarmonyPriority`/`HarmonyBefore`），这正是本设计所避免的“慢一局”缺陷；
- **排除了 `RythmGameResultScene`**（`SceneDetector.ResultSceneName`）。`BlockSave` 是唯一一个效果落在曲目*之后*的键（位于 `RecordBlockPatch` 对 `initializePreFade`/`requestGameDataSaveToFile` 的 Hook 中）。在结算场景重载会让游玩途中的修改套用到已经结束的这一局；跳过它则能让 `BlockSave` 在整个游玩 → 结算 → 保存周期中固定为进入游玩时的值；
- 重试已覆盖：`cRythmGameManager.gui_requestRetry` 会经过 `changeNextScene(SceneId.RythmGame_Fairy, …)`，这是一次真正的场景切换；
- `Reload()` 在文件 `LastWriteTimeUtc` 未变时为空操作，且当 `Load()` 读到零个 `key=value` 条目时保留先前的配置值 — 否则编辑器写入到一半时会被读成空文件并静默全部重置为默认值（例如 `AllPerfect` 翻转为 `false`）。它也包在 try/catch 中，使错误的读取不会破坏场景路由；
- `CustomKeySettings.PollFileChange()` 从 `OnUpdate` 中每秒运行一次（`SettingsPollIntervalSeconds`，基于 `Time.unscaledTime` 使暂停时也照常计时）。它对每个不同的写入时间**仅输出日志** `설정 파일 변경 감지 - 다음 플레이부터 적용됩니다.`，绝不修改配置值。

移除风险：

- 去掉 `Reload()` 调用会让模组退回只有重启才生效的配置方式；去掉 `ResultSceneName` 排除会让游玩途中对 `BlockSave` 的修改直接套用到该局自身的结算/存档上。

### 自制 BGA 交叉淡入淡出抑制

所属文件：

- `GRC2/Harmony/BgaCrossfadePatch.cs`

打补丁的游戏目标：

- `IntiCreates.cPlayMovieSceneManager.requestPlay`（postfix）

目的：

- 每当 `mBackGroundSceneInitParam.mvType == BackGroundMVType.GamePlay && mLoadMoviePathList.Count > 1` 时，`requestPlay` 都会启动 `coUpdateMovieInARow()`。该协程会在当前片段距离结束 `mPreCrossFadeFrame`（40 帧，约 0.67 秒）以内时切换到*下一个原版*片段，而且即使 `BgaInjector` 已经把自制片段推进 `VideoPlayer` 它仍继续运行 — 导致带有自制 BGA 的曲目在曲末切回原版视频；
- postfix 会停止该协程并清空 `mUpdateSwapCoroutine`，但仅在 `BgaInjector.IsInjected` 为 true 时执行，因此播放原版 BGA 的曲目不受影响。为应对注入在 `requestPlay` *之后*才完成的情况，`BgaInjector` 也会直接调用 `BgaCrossfadePatch.TryStopSwapCoroutine`。

移除风险：

- 带有自制 BGA 的曲目会在播放末尾约 0.67 秒处切回原版片段。

### 判定条 / 音符摇摆 / 音符速度混沌（GameHud 叠加层）

所属文件：

- `GRC2/Core/GameHud.cs`
- `GRC2/Harmony/JudgmentBarPatch.cs`
- `GRC2/Harmony/NoteSwayPatch.cs`
- `GRC2/Harmony/NoteSpeedChaosPatch.cs`

打补丁的游戏目标：

- `IntiCreates.cNotecWorkBase.onJudgeMent`（判定条数据源；`Priority.First` 的 Prefix 在 `JudgePerfectPatch` 的 Prefix 强行改为 `PERFECT` 之前记录真实 `judgeType`，Postfix 连同 `subSample` 一并转发。MISS（原版传入 `subSample = 0`）仅更新标签；Hold_Middle 音符、长按持续/终点判定（已设置 `cFairyHoldNoteWork.mIsJudgedFirst`）和滑动起点（尚未设置 `cFairySlideNoteWork.mIsJudgedFirstNote`，以 `subSample = 0` 进行位置判定）会跳过；滑动终点因其 300–450ms 窗口远大于判定条而仅更新标签。点击判定区间从实时的 `cFairyModeNotesManager.tap_*JudgeRange` 字段读取）
- `IntiCreates.cNotecWorkBase.simulate`（NoteSway；仅基类实现 — 滑动/妖精光标音符及长按音符的触碰后阶段有各自的位置代码，不在此覆盖范围）
- `IntiCreates.cNotecWorkBase.getNoteSpeed`（NoteSpeedChaos；非虚的单一定义，因此一个补丁即可覆盖 Touch/Flick/Hold/Hold_Middle/Slide/SlideGuide）
- `IntiCreates.cFairyModeNotesManager.createAllNote`（也由上方音符数组替换与 AutoPlay 持有；NoteSpeedChaosPatch 在此处清空按音符/按轨道的倍率缓存，使每首曲目重新随机）

目的：

- `GameHud` 直接在 `MelonMod.OnGUI()`（IMGUI）中绘制，而非构建 `Canvas`/`Image` 对象树，因此除了几个缓存的 `Texture2D` 之外，跨场景加载无需创建/销毁对象；
- 三种效果（判定条标记、音符摇摆偏移、音符速度倍率）都只触及渲染 — `mCurrentPos`/`getNoteSpeed()` 输出或 IMGUI 绘制调用 — 从不修改 `perfectSample`/轨道字段，因此绝不可能改变判定结果；
- `config.txt` 键：`EnableJudgmentBar`/`JudgmentBarVertical`/`JudgmentBarCapsule`/`JudgmentBarLeft`、`NoteSway`/`NoteSwayAmplitude`/`NoteSwaySpeed`/`NoteSwayDamping`/`NoteSwayDampingTime`、`NoteSpeedChaos`/`NoteSpeedChaosMin`/`NoteSpeedChaosMax`/`NoteSpeedChaosPerLane`。

移除风险：

- 纯粹视觉效果；移除三者中的任意一个只会失去对应视觉展示。

计划中（尚未实现）：

- 判定条风格的**实时各判定等级计数器**（累计 PERFECT/GREAT/GOOD/BAD/MISS 计数，按 `JudgmentBarPatch` 已从 `onJudgeMent` Postfix 获取 `judgeType` 的相同方式更新）；
- 每侧 3 个矩形触摸判定区（`cFairyJudgeCircleTouchAreas.mTouchRect`、`NoteSubLaneType.Lane_1/2/3`）的**按框自定义** — 参见 [터치_판정_영역_시스템_분석.zh-CN.md](../systems/터치_판정_영역_시스템_분석.zh-CN.md)。由于 `cEditorVisualRect.Rect` 每次读取都会从 `RectTransform` 重新计算，未来的补丁必须移动/缩放 `RectTransform`，而非 `mRect`。

### Steam 与 DLC 绕过

所属文件：

- `GRC2/Harmony/SteamApiHijacker.cs`

打补丁的游戏目标：

- `Steamworks.SteamAPI` 初始化/生命周期方法：`SteamAPI.RestartAppIfNecessary`、`SteamAPI.Init`、`SteamAPI.RunCallbacks`、`SteamAPI.Shutdown`；
- `Steamworks.SteamApps.BIsDlcInstalled`、`Steamworks.SteamApps.GetCurrentGameLanguage`；
- `IntiCreates.Application.isDLCEnable`；
- `IntiCreates.sAddressableDirector` DLC 检查：`sAddressableDirector.isUsableDlc`、`sAddressableDirector.isNotYetPurchased`；
- `IntiCreates.cDlcDirector` 购买检查与初始化：`cDlcDirector.IsNotYetPurchased`、`cDlcDirector.Initialize`。

目的：

- 保留现有的 Steam 回退与本地 `DataAddon` 挂载行为。
- `cDlcDirector.Initialize` postfix 会将 `DataAddon/`（相对于游戏文件夹 `Application.dataPath/..`，A6）下的每个数字文件夹预填好完整路径并注册到 `cDlcDirector.DlcList`，从而使游戏的 `coMount` 将其视为已挂载，并由 `coCheckDLC` 加载其 `catalog.json`。

当前行为（2026-10-08 / 2026-12-01 更新，A3/A4b）：`InitPostfix` 保持返回 `false` 的 `SteamAPI.Init` 原样不变而仅记录 `SteamInitResult`，在 `SteamInitResult != true` 时跳过 `RunCallbacks`/`Shutdown`，并在 `SteamInitResult != true`（`null` 或 `false`）时始终从 `GetCurrentGameLanguage` 返回系统区域语言（`SteamLanguage.FromCulture`，例如 `"koreana"`）。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) A3–A6。

移除风险：

- 无 Steam 启动或本地 DLC 资源挂载可能停止工作。

### BGA 与 BGM 同步

所属文件：

- `GRC2/Injectors/BgmBgaInjector.cs`
- `GRC2/Injectors/*`

运行时入口：

- `BgmBgaInjector.StartInjection()`
- `BgmBgaInjector.StopInjection()`

目的：

- 加载自制视频与音频资源；
- 仅在游玩场景启动注入；
- 将 BGA 播放与当前 BGM 时间同步。

移除风险：

- 自制视频可能无法播放，或音画不同步。

## 审查候选

2026-09-28 的历史高风险审查候选（A1、A3、H4、H13）及 2026-10-04 条目（C1、H1、H14）均已解决，并记录在 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) 中：

- 2026-10-08 修复：`RecordBlockPatch.RequestSavePatch` 限定为 `RythmGameResultScene`（A1/A2）；`SteamApiHijacker.InitPostfix` 保留 `false` 结果而不卡死启动（A3）；`SceneDetector.InitializeHarmony` 在 `PatchAll` 失败时回退为逐类打补丁（H4）；Space/Esc 暂停处理委托给 `manager.requestPause()` 而不绕过游戏锁定（H13）。
- 2026-10-04 修复：`BgmBgaInjector` 不再保留上一张专辑的 BGA/BGM 路径（C1）；`NoteArrayHooks` 不再向选曲选项预览注入（H1）；`getIsUsableMusicID` postfix 不再泄漏到图鉴（H14）。
- 剩余有效项：结算场景 CJK `□` 诊断（`ResultScreenDiagnostics`，后续清理中将由 `VerboseLog` 控制；参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) L2）。

## Removed Diagnostic Code（已移除的诊断代码）

以下名称可能仍会出现在归档文档中，但已不属于当前源码基线：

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
- `SteamApiHijacker.CoCheckDLCPostfix` 及其 `sAddressableDirector.coCheckDLC` 补丁（2026-08-09 移除；仅打日志，且在协程体运行前就触发）
- `BgmInjectorHooks`（2026-08-09 移除；已并入 `BgmGameEndMonitor`）
- `BgmLoader.TrySetClipName`（2026-08-09 移除；`AudioClip` 没有 `m_Name` 字段，反射查找结果恒为 null）
- `Helpers/SteamManifestLocker`（2026-06-06 于 `a1bff38` 移除；曾在启动时将 `appmanifest_2585040.acf` 设为只读以阻止 Steam 更新。现无替代，因此清单目前可写）

## 清理日志

### 2026-12-02（自制曲目筛选，v0.8.10 之后）

- 新增 `CustomSeriesFilterPatch`（2 个 Hook，已补丁方法 44 → 46）。在 `hwa` 副本上的游戏内实测：按钮出现在系列行最右端，按下仅点亮自制开关，关闭后仅显示自制曲目（筛选标签 `유`），重新打开保持点亮，选择 `미지정`（未指定）则恢复完整列表。已连接键盘导航但在游戏内未实际按键测试。

### 2026-12-02（补丁写法统一，v0.8.10 之后）

- 每个 Harmony 补丁现在都成为带有 `Prefix`/`Postfix`/`Finalizer` 方法的嵌套 `private static class <TargetMethod>Patch`；顶层类不再标注 `[HarmonyPatch]`。已转换：`ArtWorkPatch`、`AudioClipPatch`（`noticeChangedMusic`）、`BgaCrossfadePatch`、`JudgePerfectPatch`、`JudgmentBarPatch`、`MusicScrollViewHooks`、`NoteArrayHooks`、`NoteSwayPatch`、`ResultSceneUpdaterPatch`（`initializePreFade`）、`SongTitleMarqueePatch`、`BgmGameEndMonitor`。Hook 目标、优先级与行为不变；`GRC2.Tests/PatchConventionTests` 负责检查此规则。
- 已对照 Build `13530823` 的新 ilspycmd 11.2 转储验证：29 个 `Assembly-CSharp` 目标全部以单一重载存在，且注入参数名一致。修正了 `JudgePerfectPatch` 注释（`cFairyHoldMiddleNoteWork` 仅在首次判定时调用 base；`cOptionLanePreviewNoteWork` 为空预览重写）。

### 2026-12-02（第 18~21 轮审计，v0.8.7–v0.8.10）

- **v0.8.7（第 18 轮）：** `BgmBgaInjector.StartInjection` 总是停止先前的注入并重置插图缓存；`BgaInjector` 新增 `MaxEmptySearchCount = 10` 耗尽判定；`BgaBgmSyncManager` 容忍延迟的 `AudioSource`、持有已准备的 `VideoPlayer` 实例并在播放器销毁时自我清理；`BgmLoader` 拒绝零长度/零采样片段；`BgmFinishTimePolicy` 保持钳制后的 `endSample`；`BgmGameEndMonitor` 在 `BgmInjector.IsExhausted` 时退出等待循环并重算 `lastNoteTime`；`CustomAssetManager` / `ArtworkUpdater` / `PlaySceneArtworkInjector` 按世代/场景取消过期请求；`TextMarquee` 保留既有的 `RectMask2D`；`AlbumManager` 隔离根键 `":root"` 并裁剪末尾分隔符；`GameHud.Reset()` 在重试间清空判定条状态。
- **v0.8.8（第 19 轮）：** `BmsParser` 将 `WavKeyRegex` 限定为十六进制（`[0-9A-Fa-f]{2,3}`）、用原子组防止 `#BPM :` / 空文件头回溯、防护 `240f / bpm` 溢出与 `\r` 32KB 文件头边界、并将 `tick <= 0f -> 0f` 规范化；`SongInfoParser` 新增原子组与静态分隔符；`BmsNoteConverter` / `BmsSummaryPrinter` 尊重已链接的 `EndNote` 引用并跳过重复的二遍访问；`HoldNoteProcessor` / `FairyNoteProcessor` 移除闭包/LINQ 分配并防护 `NaN`/`Infinity`。
- **v0.8.9（第 20 轮）：** `GameCompatibility` 按名称延迟解析契约/MVID 类型（消除单类型单点故障）、拒绝静态/null `FieldContracts`、并统计 `!IsReliable` 扫描；`ModReferenceScanner` 统一 `CountedTokens` 并传播 `BrokenTypes` 调用方；`GameFlowHooks` 将 `PreMusicArtworkImageRef` 移入 `PreMusicStartWindowOpenedPatch` 以隔离 `.cctor`；`SceneDetector` 将早期初始化包入 `try/catch` 并通过 `[MethodImpl(NoInlining)]` 隔离 `TextPatch`/`JudgmentBarPatch`/`NoteSpeedChaosPatch`/`AudioClipPatch` 桥接；`ModLog.VerboseOverride` 改为 `[ThreadStatic]`；扩展了 `GameCompatibilityTests`（动态枚举遍历、`TargetMethod(s)` 参数、`__instance`/`___field`、`CharacterNames`）与 `SourceRulesTests` 规则。
- **v0.8.10（第 21 轮）：** 加固 `check_game_version.ps1`、`release.ps1`、`build_*.bat`、`test_debug.bat`、`CsSymbolTool`、`cs_outline.py`、`method_length_scan.py` 以及 `AuditRound16Tests` 的 Markdown 链接提取；同步了所有非归档文档。

### 2026-12-02（第 17 轮审计，v0.8.6）

- `AudioClipPatch` / `PreviewAudioManager`：新增 `initalizeForFirstScreen` postfix，使在自制曲目上重新进入选曲界面时同步试听/插图/选中状态；在 `coChangePreviewBGM` 前清空 null `clip` 的 `AudioSource`；追踪 `WasPlaying` 以在 `<0.12s` 快速切换时恢复被停下的试听；在 `MuteSource` 内防护池化 `AudioSource` 复用。
- `GameFlowHooks` / `TextPatch` / `SceneDetector`：新增 `backToPreScreen` postfix，在保存 `lastPlayedMusicID` 后清除自制状态；用 `IsCustomChartSelected()` 保护 `TextPatch.SetTextPrefix`；将独立的 `PlayMovieScene`（`MoviePlayer_MovieSelect`）从游玩注入中隔离；将 `PreMusicStartWindowOpenedPatch` 重定向到 `updateDispParam`。
- `ResultSceneUpdaterPatch` / `RecordBlockPatch`：在 `coLoadAssets` prefix 中恢复模板 `MusicID`，并将 `initializePreFade` 的恢复（模板 ID 与 4 个存档字段）移至 `[HarmonyFinalizer]`。
- `MusicScrollViewHooks` / 热点 Hook：为日文标题排序保留 `songTitleRubyDirect`；在 `JudgmentBarPatch` 中新增 `IsPlayScene()` 保护；将 `NoteSpeedChaosPatch` / `NoteSwayPatch` 切换为 `ReferenceEquals`。

### 2026-12-01（第 14~16 轮审计，v0.8.3–v0.8.5）

- `ResultSceneUpdaterPatch.InitializePreFadePrefix/Postfix`：在 `initializePreFade` 后恢复借用的模板 `MusicID`，使重试能加载有效的 Addressables 键。
- `GameFlowHooks.CoOpenPreMusicStartWindowPrefix/Postfix`：当开始前弹窗被取消而未启动音游时恢复 `mCurentMusicId`。
- `BgmGameEndMonitor` / `BgmFinishTimePolicy` / `BgmLoader` / `BgmBgaInjector`：将淡出采样点钳制到可达音频长度内侧（`SafetyMarginSamples = 12000`），先于 BGA 准备启动 BGM 注入，并避免在开场卡片期间过早调用 `requestPlayAudio()`。
- `AudioClipPatch` / `PreviewAudioManager`：切换到无 BGM 自制曲目时清理 `CustomBgmPlayer`，并在恢复时防护已被复用的池化 `AudioSource` 槽位。
- `GameCompatibility` / `SceneDetector` / `PauseInputHelper`：在 `.cctor` 之外延迟初始化契约数组、隔离 `LogStartupReport` 步骤、将 `PauseInputHelper` 从 `MelonMod` 入口点分离、在 Harmony/兼容性日志之前初始化 `CustomKeySettings`，并注册 `FairyNoteEditorLoader.MusicData` 淡出/偏移字段（共 51 个字段契约）。
- `SteamApiHijacker.GetCurrentGameLanguagePatch`：只要 `SteamInitResult != true` 即回退。
- `TextPatch`：按专辑/ID 缓存解析后的原标题并跳过短 HUD 数字更新。

### 2026-11-25 ~ 2026-11-30（第 3~13 轮审计，v0.7.2–v0.8.2）

- **v0.7.2（第 3 轮）：** BGA 同步卡顿修复（`BgaSyncPolicy`）、`[0-9]` 正则规则（`SourceRulesTests`）、结算界面一次性 `□` 诊断（`ResultScreenDiagnostics`）。
- **v0.7.3（第 4 轮）：** 启动场景名校验（`GameSceneNames`）、节流警告日志（`ModLog.WarningThrottled`）、BMS LRU 缓存上限（`MaxCachedBmsFiles = 8`）。
- **v0.7.4（第 5 轮）：** 离线韩文 Steam 语言 `"koreana"`（`SteamLanguage`）、`AlbumsVersion` 未变时复用 `MusicScrollViewHooks` 曲目列表、试听缓存 LRU、UTF-8 警告（`TextFileDecoder`）。
- **v0.7.5（第 6 轮）：** 插图 LRU（`RecentKeys`）、消除 BGA 等待循环分配、单遍 `ChooseBgmFile`。
- **v0.7.6–v0.7.8（第 7~9 轮）：** `TurnDirection`/`NoteSize`/`PlayerMusicPlayData`/`soRythmGameMusicDataMap.MusicData` 契约；`cRythmGameResultSceneUpdater` 生命周期检查；`BmsParser` 通道 02 可变小节长度支持与音符排序保证。
- **v0.7.9–v0.8.0（第 10~11 轮）：** BMS `#TITLE`/`#ARTIST` 文件头回退；`ModReferenceScanner` IL 校验与 `PatchTypesOneByOne` 隔离（R12/R13）；`StableSort` 回归修复（P34）；`RecordBlockPatch` 数组检查（R14）。
- **v0.8.1–v0.8.2（第 12~13 轮）：** 原生 `AudioClip`/`Sprite`/`Texture2D` 泄漏修复、`PreviewAudioManager` `_monitorVersion`、`ModReferenceScanner` `LocalType`/`CatchType` 与 `BrokenTypes`（R15）、完整 `NoteCreateData` 契约（R16，46 个字段 / 31 个常量）、`TextPatch` 模板查找与防双重替换、`CustomAssetManager.TryGetCustomArtwork` 副作用移除、O(N) `EndNoteTimeLookup` 以及 `TextPatch` 快路径条件顺序。

### 2026-11-24（第 2 轮审计，v0.7.1）

- 未增删或修改任何 Hook。
- 启动报告还将已加载的 MelonLoader 程序集版本与 `Application.unityVersion` 同 `GameCompatibility.TestedMelonLoaderVersion` / `TestedUnityVersion` 比较（已知问题 R4）；`tools/check_game_version.ps1` 也从 DLL 中执行相同比较。
- `PlaySceneArtworkInjector` 在基于名称的 `"ArtWork"` 图片查找一无所获时每个场景记录一次日志（R3）。
- 仅解析器侧：通过 `BpmTimeline` 计算变速时机（P8）以及序数字符串比较（P14，由 `SourceRulesTests` 强制）。

### 2026-11-23（全面审计：更新容错与瓶颈）

- 未增删任何 Hook 目标。仅将补丁主体改为降级而非抛异常：`AutoPlayPatch`（`createAllNote` prefix，无 try — 缺少 `mIsCurrentAutoPlay` 曾导致曲目加载失败）、`ArtworkUpdater.FindArtworkInstance`（现已能到达其 `FindObjectOfType` 回退）、`PreviewAudioManager.GetUpdaterSources`、`NoteArrayHooks`（转换前检查 `mFairyNoteCreateDataArray` 并显示 HUD 警告）、`ResultSceneUpdaterPatch.WaitAndApplyArtwork`。规则：在无 try 的补丁方法、每帧/每音符路径以及后接回退路径的地方，在索引器之前检查 `LazyFieldRef.IsAvailable`（已知问题 R2）。
- 现将 Hook 失败计入启动报告问题（`[호환성] 훅 적용 실패: …`，已知问题 R1）。
- `ModLog.Verbose($"...")` 绑定到插值字符串处理器（`VerboseLogHandler`，`LangVersion` 10.0）：当 `VerboseLog=0` 时根本不构造消息（P10）。`CustomAssetManager.IsSceneWhereInjectionDisallowed` / `RecordBlockPatch` 通过 `ActiveSceneName`（按场景句柄缓存，P11）读取活动场景名。
- `MelonLoader.HarmonyDontPatchAll`（同日，v0.7.0）：MelonLoader 不再自动应用模组的补丁，使每个 Hook 仅运行一次（P4）。

### 2026-11-20（运行时读取常量契约）

- 未增删或修改任何 Hook。
- `GameCompatibility.ConstantContracts` 现改为**在运行时按名称**读取每个游戏枚举成员 / `const`（`RuntimeEnumValue`、`RuntimeConstValue`）。此前检查将 `(int)MusicID.SAVEABLE_ID_END` 与字面量比较；由于 C# 编译器会内联两者，已发布的 DLL 永远无法察觉游戏值的变化。
- 契约列表现已覆盖音符转换器与判定补丁使用的所有游戏枚举成员（`NoteTypeId`、`NoteDirectionIndex`、`NoteSubLaneType`、`NoteLaneLeftRight`、`JudgeType`、`MusicID`；26 项）。若源码使用了未列入的成员，`ConstantContracts_CoverEveryGameEnumMemberInSource` 会失败。
- `CustomMusicIdRegistry.End` / `Start` 在运行时读取 `UNIQUE_TOP` / `SAVEABLE_ID_END`，使自制范围随游戏同步。
- 启动报告会在自制 MusicID 起始编号与 `TestedCustomMusicIdStart`（54）不同时发出警告，即官方新增了曲目且自制 ID（及其 `BlockSave=0` 记录）发生偏移时。
- `tools/check_game_version.ps1` 无需启动游戏即可将已安装的构建 ID / MVID 与 `GameCompatibility` 比较；`test_debug.bat` 会在测试前运行它（仅作警告）。

### 2026-11-18（内存分配 MusicID、存档进度链接、标题滚动）

- 移除了外部 MusicID 映射持久化（`UserData/GRC2/musicid_map.txt`、`savecustomkey/musicid_map.txt` 以及 `UserData/MelonPreferences.cfg` 中的 `[GRC2_MusicID]`）；残留文件或配置节会在启动时删除，ID 纯粹在内存中分配（`_sessionMap` 在单次运行内跨越实时 `hwa` 重扫保持 ID 稳定）。
- `MusicScrollViewHooks.ApplyPerSongProgress` 现将每个自制条目的 `highScoreArray` 与 `clearBadgeArray` 链接到 `playerMusicData[customId]`，而非用空数组覆盖。
- `CustomAssetManager` 在图片文件修改时间变化时使缓存插图失效；`AlbumManager.GetAlbumKey` 区分 `hwa` 根目录与名为 `hwa` 的子文件夹（I4）；`SceneDetector.OnInitializeMelon` 包装资产扫描阶段，使非致命错误下 `_isInitialized` 仍翻转为 true（H12）；`GameCompatibility.ConstantContracts` 检查 `SAVEABLE_ID_END`、`UNIQUE_TOP` 和 `defaultFrequency`。
- 新增选曲栏长曲目标题滚动（`SongTitleMarqueePatch`）。

### 2026-11-16（更新容错）

在 `GRC2/Core` 中新增 `GameCompatibility` / `SteamBuildInfo`：一个只读启动报告（`[호환성]` 日志行），将已安装的 Steam 构建 ID 与 `Assembly-CSharp` MVID 与已验证版本比较，并检查模组按名称读取的每一个字段（`FieldContracts`）。未增删或修改任何 Hook。`SceneDetector` 现也会记录打了补丁的游戏方法数量，并延迟解析 `mPauseMenuWork`，使被重命名的字段不再能够中止入口点类。`GameCompatibilityTests` 会对照所引用的游戏 DLL 离线重跑字段与补丁目标检查。参见 `업데이트_대응_가이드.md`。

### 2026-10-09（文档刷新）

仅文档更新，无源码改动。修正了不再与代码一致的表述：测试项目已纳入 `GRC2.sln`（2026-10-08），`GRC2.csproj` 没有 `<Compile Include>` 列表因此新 `.cs` 文件无需在 csproj 登记，`test_debug.bat` 会运行测试，`PatchAll` 失败时回退到逐类打补丁（H4），已知问题标题不再声称未作任何修改。

### 2026-10-08（制作人员文本）

新增 `CreditTextPatch`（见上文“制作人员文本”）与 6 个 `info.txt` 制作人员信息键（作词、作曲、编曲、谱师、CD、游戏）；`작곡가`/`composer` 现填入 `Composer` 而非 `Artist`。构建：0 警告；测试：103 项通过（`SongInfoParserTests` 新增 31 项）。已在 Unity 外部使用游戏的 HarmonyX 2.10.2 对照已安装的 `Assembly-CSharp` 验证：7 个获取器与 `requestSetMusicData(bool isInstant, MusicID musicID)` 均可解析，HarmonyX 成功给 7 个结构体方法打上补丁，获取器在面板作用域内与游玩上下文返回专辑值而其他情况直通原版，作用域在真实的 `requestSetMusicData` 内部开启并在正常返回及异常（仍会继续抛出）后关闭。尚未在游戏内实机查看。

### 2026-10-04（已验证修复）

仅修改了通过 `Decompiled/`、日志与测试确认的问题（构建：0 警告；测试：71 项通过，新增 16 项）。已在反射下对照已安装的游戏 DLL 验证：全部 36 个 `[HarmonyPatch]` 目标均可无歧义解析，全部 39 个 prefix/postfix/finalizer 方法均与目标参数名及类型匹配，全部 51 个静态初始化器（含所有 `FieldRefAccess`）均可运行，新的门控逻辑与 `void` finalizer 行为符合文档说明（`PatchAll` 本身无法在 Unity 外部运行：给包含内部调用的方法打补丁会抛出 `ECall methods must be packaged into a system module`）。

- H1：`NoteArrayHooks.TryInjectBmsNotes` 除非 `BgmBgaInjector.IsPlayScene()` 为真否则直接返回 — 选曲选项预览保留其自身的示例音符。
- H14：`getIsUsableMusicID` postfix 通过一对 prefix/finalizer（本模组首次使用 `[HarmonyFinalizer]`）门控到 `initializePreDataLoad`；图鉴的记录/统计界面不再将自制 ID 视为曲目。
- C1：BGA/BGM 注入循环严格遵循当前专辑的路径（包含 `null`），使没有 BGA/BGM 的专辑不再得到另一张专辑的文件。这使 `BgmBgaInjector.Initialize`（其值在首个循环刻度后从未被读取）成为死代码，遂连同 `SceneDetector` 中的调用一并移除，并将此前专为此提取的 `AlbumManager.PickBgmFile` 内联回去。
- G：`BgmLoader` 像试听播放器一样使用 `new Uri(...).AbsoluteUri` 构造 URL。`BgaInjector` 的 `VideoPlayer.url` 保持不变，因为尚未验证 `VideoPlayer` 是否接受百分号编码的 URL。
- E2：`BmsParser.TryParseBpm`（不变区域性，拒绝非数字、<= 0、无穷大）；错误的 BPM 行会记录警告并跳过，而非让整份谱面失败。
- 刻意未改：Space/Esc 暂停处理（H13，需游戏内验证）、`BlockSave`/`AllPerfect` 默认值与 Steam 回退（策略决定）、`PatchAll` 逐类隔离（H4，Harmony 失败行为未验证）。

### 2026-09-29（结构清理）

保持行为不变的重复与死代码清理（构建：0 警告；测试：55 项通过，其中 23 项为共享辅助类的特征测试）。未改变任何 Hook、Hook 目标或补丁行为。

- 去重：角色名别名 → `Helpers/CharacterNames.cs`（原 `AlbumManager.NormalizeArtistId` + `MusicScrollViewHooks.NormalizeCharacterName`）；难度键 → `SongInfo.DifficultyKeys`；长按/妖精匹配容差 → `NoteProcessorHelper.CalculateTimeTolerance`；判定条的 48000 → `NoteSampleTime.SampleRate`；路径规范化 → `Helpers/PathHelper.cs`；BGM 选择规则（ogg 优先）→ `AlbumManager.PickBgmFile`；`BgmBgaInjector.Initialize` 现复用 `AlbumManager` 的根专辑而非重扫文件夹（初始值与之前相同，因此 `알려진_문제.zh-CN.md` C1 中的过期路径问题未变）。（2026-10-04 已取代：修复 C1 后再次移除了 `Initialize` 与 `PickBgmFile` — 见上方条目。）
- 拆分包含不相关类的单文件：`ArtworkUpdater.cs`、`BgmSearcher.cs`、`ArtworkImageFinder.cs`、`NoteFieldInitializer.cs`、`SongInfo.cs`（命名空间不变）。`BgmFinishTimeManager` 刻意留在 `BgmGameEndMonitor.cs` 中（共享状态，见上文）。
- 移除死代码：`PlaySceneArtworkInjector.TryInjectArtworkImmediately`（恒返回 `false`；现为 void `ApplyArtworkImmediately`）、`BmsNoteConverter` 中从未启用的 `EnableDetailedHoldNoteLogging` 代码块及其两个辅助方法、`BmsParser.EnableBpmLogging`、`BgmInjector.LogShown`、`BgaInjector` 中的未使用局部变量、`BgmBgaInjector.StartInjection` 中的无意义赋值、`FairyNoteProcessor` 中的空 `catch`，以及 `GameHud.ReportJudgment` 未使用的 `judgeType` 参数。
- `GRC2.csproj` 列出了这 7 个新源文件（`EnableDefaultCompileItems` 仍为 `false`）。
- 暂未修改：`BmsNote → NoteCreateData` 反向映射重设计（需游戏内验证）、`RegisterArtistFirstSong` 的重复注册、`BgaBgmSyncManager` 日志标签，以及 `NoteSpeedChaosPatch` 中的元组键字典。参见 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) H10。

### 2026-09-29（文档梳理）

仅文档整理，无源码改动。

- 重读了全部 `GRC2/`、`GRC2.Tests/`、构建脚本与文档。向 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md) 添加了 H 节（新发现及修复方向）与旧条目的修复方向。
- 更正了上文关于 AutoPlay/AllPerfect 默认值的描述（生成的 `config.txt` 为 `AllPerfect=1`）。
- 记录了 `createAllNote` 在选曲选项预览中也会触发。
- 已验证并保持不变：补丁**并未**被应用两次（每次选中的 Hook 日志只出现一次）；`NoteSwayPatch` 不会累积 x 偏移，因为 `cNotecWorkBase.simulate` 每帧都会重新赋值 `localPosition`（`Decompiled/IntiCreates/cNotecWorkBase.cs:213`）。
- 将原位于 `GRC 리드미/README.md` 中的变更历史移至 [정리_이력.zh-CN.md](정리_이력.zh-CN.md)；为四篇归档文档补上了缺失的 `[보관]` 横幅。

### 2026-09-28

仅文档整理，无源码改动。

- 对照当前源码与 `Decompiled/` 重写了 `systems/`、`bms/`、`architecture/` 以及大部分 `maintenance/` 文档；它们此前描述的是已移除的反射层（`FieldAccessHelper`、`NoteConstructorHelper`、`GameTypeLoader`、`SceneHandler`、`CoOpenPrefix`、`PatchApplier`、…）。
- 将四篇历史文档移入 `archive/`：反射指南与三篇性能报告。
- 在此处补充了 `OnUpdate`/`OnGUI` 入口点、存档屏蔽范围、Steam/DLC 环境说明，以及将 `SteamManifestLocker` 加入已移除列表。
- 新增 [알려진_문제.zh-CN.md](알려진_문제.zh-CN.md)，记录审查中发现的问题。

### 2026-08-09

对照 `Decompiled/` 对整个 Hook 表面进行的审计，以及由此产生的结构清理。

已验证正确并保持不变：全部 21 个以字符串命名的补丁目标均存在且无重载歧义，全部 17 个 `AccessTools.FieldRefAccess` 字段名称*与*类型均匹配，模组提到的每个游戏枚举成员均存在。针对真实 `Assembly-CSharp.dll` 构建 0 警告，因此仅需人工核对基于字符串键的查找。

正确性修复：

- 新增 `BmsNoteConverter.CheckIncompleteConnectedNotes`，对实际传给游戏的数组做最终检查。`createNote` 对 `NoteTypeId.Fairy` 和 `NoteTypeId.Hold` 会不作 null 检查读取 `connectNodeDataArray[0]`，而既有的 `CheckMissingEndNotes` 运行在按 `Duration > 0` 过滤后的 *BMS* 音符上，导致没有 1A/1B 配对的妖精起点（11-18）保持 `Duration == 0`、绕过检查并以 null `connectNodeDataArray` 传入游戏 — 在 `createAllNote` 内必发 `NullReferenceException`。`HoldNoteProcessor`/`FairyNoteProcessor` 内的匹配失败也会产生同样状态。现会取消注入（播放原版谱面）并记录列出问题音符的日志。
- 在 `Helpers/NoteSampleTime.cs` 中统一采样/秒转换。`NoteCreateDataBuilder` 此前使用截断（`(int)`）而处理器使用四舍五入（`Math.Round(AwayFromZero)`），同一时刻可能相差 1 个采样点，此前一直靠处理器的 ±2 采样搜索吸收。
- `BgmLoader.TrySetClipName` 长期为空操作：`AudioClip` 没有 `m_Name` 字段（`UnityEngine.Object` 仅声明了 `m_CachedPtr`；`name` 是 extern 属性），反射查找恒返回 null，`nameField?.SetValue` 静默什么也不做。替换为 `CustomBgmPlayer` 已经在用的 `audioClip.name =`。
- 移除了 `sAddressableDirector.coCheckDLC` postfix。它只记录 `실행 완료됨`（“执行完成”），且由于目标返回 `IEnumerator`，postfix 会在协程体运行之前、枚举器*创建时*就触发 — 消息有误且没有其他代码依赖它。
- 移除了 `TextPatch` 中无效的 `if (currentScene != null)` 保护（`SceneManager.GetActiveScene()` 返回结构体）以及 `TextPatch`/`ArtWorkPatch` 中未使用的 `object __instance` 参数。这三处曾是 2026-07-26 条目中“每个补丁方法都以具体游戏类型接收 `__instance`”一说的例外（该表述当时并不准确）。

结构清理（无行为变更）：

- 从使用 `partial` 的全部 7 个类中去掉了 `partial`。它们均未跨多个文件 — 27 个类声明块合并为 7 个（`AlbumManager` 6→1、`SceneDetector` 5→1、`BmsNoteConverter`/`HoldNoteProcessor`/`BgaBgmSyncManager` 4→1、`NoteCreateDataBuilder`/`FairyNoteProcessor` 2→1），旧块带有小节注释处保留 `#region` 标记。这是 2026-07-21 文件合并时拼接了文件却未合并类头部的遗留。
- 将 9 个 `AlbumManager` MusicID API 的类型从 `object` 改为 `soRythmGameMusicDataMap.MusicID`（“无映射”为合法返回值处为可空）。消除了装箱以及调用处的 6 处防御性 `is soRythmGameMusicDataMap.MusicID x` 强转，并使底层字典使用无装箱枚举比较器。
- 展平了 8 个没有独立命名空间的单一文件文件夹：`Core/{Album,Assets,CustomKey,Hud,Scene}` -> `Core/` 与 `Injectors/{Bga,Bgm,GameEnd,Shared}` -> `Injectors/`。其中仅 `Core/Hud` 曾有自己的命名空间（`GRC2.Core.Hud`）；`GameHud` 现已与其相邻类同位于 `GRC2.Core`。
- 将 `Harmony/Handlers/` 与 `Harmony/Hooks/` 合并为 `Harmony/`（命名空间 `GRC2.Harmony`）。代码中没有任何规则区分两者 — 两边都放着 `[HarmonyPatch]` 类。同时将 `SteamApiHijacker.cs`（11 个补丁）从 `Helpers/` 移至此处。
- 去掉了仅为容纳单个方法而存在的两个单目标 `[HarmonyPatch]` 包装类：`BgmInjectorHooks`（现将 `[HarmonyPatch]` 直接放在 `BgmGameEndMonitor` 上）与 `BgaCrossfadePatch.RequestPlayPatch`。一个类给多个目标打补丁时仍使用嵌套包装类。

仅文档记录（未改动）：

- `BgmGameEndMonitor` 保留自身的 `coMonitorGameEnd` 补丁而不移入 `Harmony/`；它与同一文件中的 `BgmFinishTimeManager` 共享状态。
- `Builders/`、`Converters/` 和 `Processors/` 仍作为同一 BMS→`NoteCreateData` 管线的三个命名空间保留。至少它们的文件夹与命名空间一致，这是此前被展平的文件夹所欠缺的。

### 2026-05-12

- 移除了空操作的 `FairyModeNotesManagerPatcher` 注册与源文件。
- 将 `NoteArrayHooks` 精简为实际注入 BMS 数据的两个音符数组 Hook。
- 移除了 `createNote`、`addFairyNoteCreateDataArray` 与 `updateFromSample` 的空操作音符数组 Hook 注册。
- 移除了用空操作 prefix 广泛拦截 BGA 结束与暂停/停止方法的 `HarmonyHookManager`。
- 移除了未使用的诊断 `BgaVideoHooks`。
- 移除了仅用于开发的检查/转储辅助类：`AssemblySearcher`、`GameTypeInspector`、`GameFlowDebugger`、`MusicInjectionDebugger`、`NoteArrayJsonDumper` 与 `ProcessorDebugHarness`。
- 从 `NoteArrayHooks.Initialize` 移除未使用的 `hwaFolderPath` 与 `debugMode` 参数以简化签名。
- 移除了已禁用的排序/筛选/更新/获取单元格曲目滚动日志 Hook。
- 将 `CharactorLoadPatcher` 精简为仍被 `AudioClipPatcher` 使用的动态 prefix 工厂。

### 2026-07-21

- 将所有 partial class 文件集合合并为每个类一个文件，并删除了空的 `NoteArrayHooks.MusicDataAdjust.cs`。
- 展平了单类文件夹（`Hooks/GameFlow/`、`Hooks/MusicScrollView/`、`Hooks/NoteArray/`、`Handlers/PreviewAudio/` 以及 `Harmony/` 之外的类似文件夹）。
- 将 6 个 `Harmony/Registration/*Patcher.cs` 文件合并为 `Harmony/Registration/Patchers.cs`；类名与 Hook 行为不变。

### 2026-07-26

- 将所有超过 500 行的以 Hook 为主的源文件精简至该阈值以下。
- 将曲目列表注入移至默认列表 postfix，使游戏自身的筛选与排序仍能运行。
- 移除了未注册、仅打日志与空操作的选曲/BGM Hook。
- 将游戏结束 prefix 覆盖替换为保持原曲结束流程的 postfix 协程包装器。
- 移除了不可达的角色加载/标题/自制谱面辅助类以及过时的 BGM 诊断辅助类集合。
- 新增不复制 DLL 的直接 `Assembly-CSharp.dll` 项目引用。
- 用 `[HarmonyPatch]` 声明与启动时单次 `PatchAll()` 调用替换了延迟反射注册与全部手动 `Harmony.Patch(...)` 调用。
- 移除了 `Harmony/Registration/Patchers.cs` 与 `Injectors/PatchApplier.cs`。
- 移除了无效的 `cFairyModeNotesManager.loadFairyNoteDatasJsonToArray` 目标；该方法属于 `FairyNoteEditorLoader`，而音符注入由 `createAllNote` prefix 正确持有。
- 移除了 `SceneHandler.cs`；其 `cSoundManager` 目标在当前 `Assembly-CSharp.dll` 中不存在，且游玩场景试听清理已归属于 `SceneDetector`。
- 移除了轮询式的 `ResultSceneInjector.cs`；其异步插图准备现保留在直接的 `initializePreFade` 补丁内部。
- 移除了 `ReflectionHelper.cs` 与 `GameTypeSearcher.cs`；其余目标均已变为直接的编译期 `Assembly-CSharp` 引用。
- 将动态音符类型发现替换为向 `FairyNoteEditorLoader.NoteCreateData` 与实际游戏枚举的直接映射。
- 使 `StopInjection()` 重置 BGM/BGA 注入状态，以便离开结算场景后能继续注入下一首曲目。
- 从 Hook 表面移除了所有剩余的基于字符串的成员查找。私有游戏字段现通过按字段创建一次并缓存的 `AccessTools.FieldRefAccess` 委托访问，公开成员则直接调用：
  - `cMusicSelectScrollView.mCellHaviableMusicDataList`（曲目列表注入）
  - `cFairyModeNotesManager.mFairyNoteCreateDataArray`（音符数组替换，也用于最后一个音符时间）
  - `cMusicSelectSceneUIUpdater.mPreviewAudioSorce` / `mAmbientAudioSorce`（试听静音）与 `mArtWorkAndMusicDetail` -> `mArtWork`（插图）
  - `cRythmGameResultSceneUpdater.mSceneInitializeParam`、`mMusicLVUI`、`mMusicNameText`、`mArtWorkImage`（结算场景）
  - `cRythmGameManager.mPauseMenuWork` 与 `mRythmGameMusicData`；`mIsPausing` 与 `requestPause()` 为公开成员并直接调用
  - `cMusicSelectPreMusicStartWindowManager.mArtworkImage`
- 移除了 `NoteConstructorHelper.cs`、`Helpers/FieldAccessHelper.cs` 与 `Loaders/GameTypeLoader.cs`；移除了 `BgmLoader` 的 `_sorce` 回退路径（由于 `cBGMBeatManager.setClip` 始终存在而不可达）。
- 所有 Harmony 补丁方法现均以具体游戏类型而非 `object` 接收 `__instance`。

### 2026-05-15

- 将项目文档按主题移入 `docs/`。
- 新增根 `README.md` 与 `docs/README.md` 作为当时的文档入口。
- 更新本 Hook 映射表以反映清理后的曲目滚动 Hook 表面。
