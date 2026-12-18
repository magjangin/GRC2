[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文档为韩语原版的翻译。

# Harmony（模组 Hook 层）

## 测试/验证环境

- 游戏名称：GUNVOLT RECORDS Cychronicle
- 游戏开发商：INTI CREATES
- Unity 版本：2021.3.31f1
- 游戏版本：1.1.0

本文件夹中的所有文件均使用同一个命名空间 `GRC2.Harmony`。
`GRC2.csproj` 直接引用游戏的 `Assembly-CSharp.dll`。
模组初始化时，`Core/SceneDetector.cs` 的 `InitializeHarmony()` 会查找模组程序集中声明的
所有 Harmony 特性，并通过 `PatchTypesOneByOne(skip)` 逐类独立应用（即使某一类失败，其余类仍会应用，H4·R46）。

在此之前，`Helpers/ModReferenceScanner` 会尝试解析模组 IL 中的全部游戏引用（2026-11-29，R12）。
触及游戏更新后已移除成员的补丁类不会应用（若应用会导致 JIT 失败泄漏到原版游戏方法中）。
因此编写新补丁时：

- 使用游戏成员的逻辑应放在**补丁类自身或同一顶层类内部**（例如 `GameFlowHooks` 的外层静态方法）。
  若其他顶层类的辅助方法失效，仅报告而不禁用 Hook。
- 补丁类拆得越细，更新时被禁用的范围越小（同一类中的 Prefix/Postfix 会一起被禁用）。
- 特性判定仅使用 `Helpers/HarmonyPatchClasses.IsPatchClass` 一处（逐类应用与引用检查共用同一套标准）。

## 补丁编写规则（2026-12-02 统一）

所有补丁均遵循同一形态。`GRC2.Tests/PatchConventionTests` 会检查此规则。

- **顶层 `public static class 功能名`** 中仅放置状态、辅助方法以及供外部调用的 API。不在顶层类上标注 `[HarmonyPatch]`。
- **每个游戏方法对应一个嵌套 `private static class <原方法名>Patch`**，并在其上标注 `[HarmonyPatch(typeof(目标), "方法")]`。
- 补丁方法名仅使用 `Prefix` / `Postfix` / `Finalizer`（动态目标为 `TargetMethods`），且设为 `private static`。
- 若主体较短则直接写在嵌套类内；若较长或供测试·其他代码调用，则放在外层方法（例如 `InitializePreFadePrefix`）并委托过去。
- 当多个功能对同一游戏方法打补丁时（`createAllNote` ×3、`onJudgeMent` ×2、`initializePreFade` ×2），编写时应不依赖彼此顺序。若需要顺序，应像 `JudgmentBarPatch` 那样用 `[HarmonyPriority]` 标明。
- 文件·类名（`*Patch`、`*Hooks`、`SteamApiHijacker`）因日志标签、文档与测试均使用这些名称而保持未改。新文件命名为 `功能名Patch.cs`。

## 文件构成

`Harmony/` 下同时存放挂载到游戏方法的 `[HarmonyPatch]` 类及其使用的
辅助类（`CustomBgmPlayer`、`PreviewAudioManager`、`ArtworkUpdater`）。

2026-08-09 之前该文件夹曾拆分为 `Hooks/` 和 `Handlers/` 两个目录，
但代码上并不存在区分两个目录的规则（两边都放着 `[HarmonyPatch]` 类），
反而只让命名空间多了一层，因此合并为一个。在同一次整理中，
包含 11 个 Steam/DLC 补丁的 `SteamApiHijacker.cs` 也从 `Helpers/` 移到了这里。

自 2026-07-26 起不再使用单独的 `Registration/` 层、延迟注册协程或手动
`Harmony.Patch(...)` 调用。

## 位于本文件夹之外的补丁

仅 `Injectors/BgmGameEndMonitor.cs` 中的 `BgmGameEndMonitor` 为例外，
它直接持有 `cRythmGameManager.coMonitorGameEnd`·`cFairyModeNotesManager.countAllJudgeNum`（v0.9.9，B2）补丁。这些补丁
在同一文件中与使用 BGM 注入所计算结束时间（`BgmFinishTimePolicy`）的监控状态交互，
若拆出反而会让一个功能被割裂到两个文件中。

| `GRC2/` 子文件夹 | 简述 |
|------------------|------|
| **`Core/`** | 模组启动（`SceneDetector`）、专辑/资源/配置/HUD 状态 |
| **`Harmony/`** | 游戏方法 Hook 目标与 Prefix/Postfix 实现 |
| **`Injectors/`** | BGM/BGA 等运行时资源注入 |
| **`Parsers/` `Builders/` `Converters/` `Processors/`** | BMS 解析 → 游戏 `NoteCreateData` 转换管线 |
| **`Helpers/`** | 枚举映射、异常日志、采样/秒转换、角色名与路径规范化 |

当前 Hook 列表与整理历史以
[`GRC 리드미/maintenance/HOOK_MAP.zh-CN.md`](../../GRC%20리드미/maintenance/HOOK_MAP.zh-CN.md)
为基准。
