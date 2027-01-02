[한국어](../../GRC%20리드미/harmony/Harmony_패칭_시스템_상세_가이드.md) · [English](../../GRC%20리드미-en/harmony/Harmony_패칭_시스템_상세_가이드.md) · [日本語](../../GRC%20리드미-ja/harmony/Harmony_패칭_시스템_상세_가이드.md) · [简体中文](Harmony_패칭_시스템_상세_가이드.md)

> 本文档为韩语原版的翻译。

# Harmony 补丁系统详细指南

## 概述

GRC2 在编译期直接引用游戏的 `Assembly-CSharp.dll`，
并通过 Harmony 特性声明补丁目标。模组启动时，
`SceneDetector.InitializeHarmony()` 会逐一应用补丁类，之后不再使用额外的
Patcher 初始化或延迟注册协程。

**禁用 MelonLoader 自动打补丁**（`AssemblyInfo.cs` 中的 `[assembly: MelonLoader.HarmonyDontPatchAll]`）。若无此特性，
MelonLoader 会先自动应用模组程序集中的 `[HarmonyPatch]`，随后模组又会以另一个 Harmony ID 再应用一次，导致**所有 Hook 执行两次**
（直到 2026-11-23 之前确实如此：音符转换 2 次、判定条刻度 2 次、音符速度混沌倍率平方、标题双重替换 — 已知问题 P4）。
请勿删除此特性。

**游戏字段通过 `LazyFieldRef` 访问**（`Helpers/LazyFieldRef.cs`，2026-11-23）。若在补丁类的 `static readonly` 字段初始化中
调用 `AccessTools.FieldRefAccess`，当游戏更新删掉某一个字段时，静态初始化就会抛出异常并导致同一类中的其他功能也一并停摆。
`LazyFieldRef` 在首次使用时才查找，若未找到则记录一次 `[호환성]` 警告，且只有使用该字段的路径会收到异常。
像音符与光标这样频繁调用的路径会先用 `IsAvailable` 检查，以免异常和警告重复刷屏。`LazyFieldRefTests`
防止在静态初始化中重新引入 `AccessTools.FieldRefAccess`（无论是否 `readonly`），`GameCompatibilityTests` 则会对照 `FieldContracts` 核对名称。此外，诸如 `GameFlowHooks.PreMusicStartWindowOpenedPatch.ArtworkImageRef` 等按补丁划分的 `LazyFieldRef` 放在对应的嵌套补丁类内部而非外层类的 `.cctor` 中，避免其他补丁受到连锁中断。

## 项目引用

基于 `GRC2/GRC2.csproj` 的 `GameManaged` 路径引用以下程序集：

- `Assembly-CSharp.dll`：`IntiCreates.*` 游戏类型
- `com.rlabrecque.steamworks.net.dll`：Steamworks 补丁类型
- `UnityEngine.*.dll`、`Unity.*.dll`：Unity 与 TextMeshPro 类型
- `0Harmony.dll`：Harmony 特性与运行时补丁器

两个游戏 DLL 均指定 `<Private>false</Private>`。这些 DLL
归游戏本体所有，因此不应复制到模组发布包中。

## 初始化流程

```text
SceneDetector.OnInitializeMelon()
  -> SceneDetector.InitializeHarmony()
     -> new Harmony("GRC2.MusicInjector")
     -> ScanModReferences()                 (查找引用已损坏游戏成员的补丁类，R12)
     -> PatchTypesOneByOne(跳过的类)         (逐类独立应用，H4·R46)
  -> 准备 hwa 文件夹，CustomKeySettings.Initialize (savecustomkey/config.txt)
  -> 加载专辑与 BMS 数据
  -> NoteArrayHooks.UpdateBmsNotes(...)
```

`Assembly-CSharp.dll` 在 MelonLoader 初始化模组之前就已加载到游戏进程中。
因此不再需要以往的 1 秒等待协程与 `Assembly.LoadFrom()` 路径探测。

## 补丁声明方式

即使目标只有一个，也不在顶层类上加特性，而是为每个游戏方法定义一个嵌套的
`private static class <原方法名>Patch`（2026-12-02 统一，规则见
[`GRC2/Harmony/README.zh-CN.md`](../../GRC2/Harmony/README.zh-CN.md) 的“补丁编写规则”）。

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
        // 补丁主体
    }
}
```

当一个功能类需要处理多个游戏方法时，也同样按目标分别定义嵌套补丁类并委托给处理方法。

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

这种结构明确了“一个目标对应一个 Prefix/Postfix”的关系，
使模组启动代码仅凭特性即可自动发现并应用它们。

## 当前补丁分组

| 分组 | 所属文件 | 主要目标 |
|------|----------|----------|
| 曲目列表 | `MusicScrollViewHooks.cs` | `cMusicSelectScrollView.initializeMusicDataByDefault` |
| 选曲/开始弹窗 | `AudioClipPatch.cs`, `GameFlowHooks.cs` | `cMusicSelectSceneUIUpdater`, `cMusicSelectPreMusicStartWindowManager`, `soRythmGameMusicDataMap.getIsUsableMusicID` |
| 选曲长标题滚动 | `SongTitleMarqueePatch.cs` | `cMusicSelectSceneSelectingMusicUI.setDispMusicData` |
| 制作人员文本 | `CreditTextPatch.cs` | `soRythmGameMusicDataMap.MusicData.get*Text`, `cMusicSelectArtWorkManager.requestSetMusicData` |
| 音符数组 | `NoteArrayHooks.cs` | `cFairyModeNotesManager.createAllNote` |
| 封面/文本 | `ArtWorkPatch.cs`, `TextPatch.cs` | `cMusicSelectArtWork`, Unity UI/TMP text setter |
| 结算界面 | `ResultSceneUpdaterPatch.cs` | `cRythmGameResultSceneUpdater.initializePreFade` |
| 游戏结束 | `Injectors/BgmGameEndMonitor.cs` | `cRythmGameManager.coMonitorGameEnd`, `cFairyModeNotesManager.countAllJudgeNum`（音符总数计算期间的淡出结束修正，B2） |
| BGA 交叉淡入淡出 | `BgaCrossfadePatch.cs` | `cPlayMovieSceneManager.requestPlay` |
| 自动游玩/判定/记录屏蔽 | `AutoPlayPatch.cs`, `JudgePerfectPatch.cs`, `RecordBlockPatch.cs` | `cFairyModeNotesManager`, `cNotecWorkBase.onJudgeMent`, `cRythmGameResultSceneUpdater`, `sSaveDataDirector.requestGameDataSaveToFile` |
| 判定条/演出 | `JudgmentBarPatch.cs`, `NoteSwayPatch.cs`, `NoteSpeedChaosPatch.cs` | `cNotecWorkBase.onJudgeMent`/`simulate`/`getNoteSpeed`, `createAllNote` |
| Steam/DLC | `SteamApiHijacker.cs` | Steamworks API 与游戏 DLC 检测 |

多个类会对同一个方法打补丁（`createAllNote` 3 处，`onJudgeMent`·`initializePreFade` 各 2 处）。
补丁类之间没有设置 `HarmonyPriority`/`HarmonyBefore`，因此编写时不得依赖彼此的执行顺序。

完整目标列表由
[`maintenance/HOOK_MAP.md`](../maintenance/HOOK_MAP.md) 统一维护。

## 音符数组补丁注意事项

音符注入的目标仅有
`IntiCreates.cFairyModeNotesManager.createAllNote` 这一个。
`loadFairyNoteDatasJsonToArray` 不是 `cFairyModeNotesManager` 的方法，而是
`FairyNoteEditorLoader` 的静态方法，因此绝不能在 manager 类型上查找该名称并打补丁。
转换后的数组在 `createAllNote` Prefix 中赋值给 `mFairyNoteCreateDataArray`。

## 新增补丁流程

1. 在 `Assembly-CSharp.dll` 或 Steamworks DLL 中确认目标类型与方法签名。
2. 按目标创建 `[HarmonyPatch(typeof(...), "methodName")]` 类。
3. 为补丁方法添加 `[HarmonyPrefix]` 或 `[HarmonyPostfix]`。
4. 不要在 `SceneDetector.InitializeHarmony()` 中添加单独的注册调用。
5. 在 `HOOK_MAP.md` 中记录所属文件、目的与移除风险。
6. 运行 Debug 构建与测试。

```powershell
dotnet build GRC2.sln --no-restore --configuration Debug
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --configuration Debug
```

`GRC2.sln` 也包含 `GRC2.Tests` 项目，因此通过 `dotnet test GRC2.sln` 也能运行测试（2026-10-08 添加）。
新增 `.cs` 文件无需在 `GRC2.csproj` 中单独登记。由于 csproj 未设置 `EnableDefaultCompileItems` 且没有 `<Compile Include>` 列表，SDK 默认规则会自动包含 `GRC2/` 下的所有 `.cs`（2026-10-08，[알려진_문제.md](../maintenance/알려진_문제.md) H11）。

当游戏更新导致类型或方法变动时，会表现为编译错误或启动时的
`패치 클래스 적용 실패`（或 `적용 안 함`）日志。

注意：不要使用 Harmony 的 `PatchAll()`。它会在首次失败时停下导致后续 Hook 漏掉（H4），且失败后用于回滚的 `UnpatchSelf()` 可能在同一方法上再次抛出异常而使模组启动卡死（截至 v0.9.88，[알려진_문제.md](../maintenance/알려진_문제.md) R46）。应逐类应用，并将失败的类名记入 `Error` 日志与兼容性报告。失败情形由模拟更新测试（`VirtualUpdateOverloadsTests`、`VirtualUpdateFieldsTests`）在游戏 Mono 上验证。
