[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> このドキュメントは韓国語版の翻訳です。

# Harmony（MOD フック層）

## テスト/確認環境

- ゲーム名：GUNVOLT RECORDS Cychronicle
- ゲーム開発元：INTI CREATES
- Unity バージョン：2021.3.31f1
- ゲームバージョン：1.1.0

このフォルダ内のすべてのファイルは単一の名前空間 `GRC2.Harmony` を使います。
`GRC2.csproj` はゲームの `Assembly-CSharp.dll` を直接参照します。
MOD 初期化時に `Core/SceneDetector.cs` の `InitializeHarmony()` が MOD アセンブリに宣言された
すべての Harmony 属性を検出し、`PatchTypesOneByOne(skip)` でクラスごとに個別適用します（1 クラスが失敗しても残りは適用、H4・R46）。

その前に `Helpers/ModReferenceScanner` が MOD IL のゲーム参照をすべて解決してみます（2026-11-29、R12）。
ゲームアップデートで消えたメンバーに触れるパッチクラスは適用しません（適用すると JIT 失敗が原本ゲームメソッドへ漏れ出ます）。
そのため新しくパッチを作るときは：

- ゲームメンバーを使うロジックは **パッチクラス自身または同じ最上位クラス内**（例：`GameFlowHooks` の外側の静的メソッド）に置きます。
  他の最上位クラスのヘルパーが壊れた場合は報告のみ行い、フックは無効化しません。
- パッチクラスを細かく分けるほどアップデート時に無効化される範囲が小さくなります（同クラスの Prefix/Postfix は一緒に無効化）。
- 属性判定は `Helpers/HarmonyPatchClasses.IsPatchClass` の 1 箇所のみを使います（クラス別適用と参照チェックが同じ基準）。

## パッチ作成ルール（2026-12-02 統一）

すべてのパッチが 1 つの形式に従います。`GRC2.Tests/PatchConventionTests` がこのルールを検査します。

- **最上位 `public static class 機能名`** には状態、ヘルパー、他所から呼ばれる API のみを置きます。最上位クラスには `[HarmonyPatch]` を付けません。
- **ゲームメソッド 1 つにつきネストした `private static class <原本メソッド名>Patch`** を 1 つ置き、ここに `[HarmonyPatch(typeof(対象), "メソッド")]` を付けます。
- パッチメソッド名は `Prefix` / `Postfix` / `Finalizer`（動的対象なら `TargetMethods`）のみを使い、`private static` にします。
- 本体が短ければネストクラス内にそのまま書き、長いかテスト・他コードから呼ばれるロジックは外側メソッド（例：`InitializePreFadePrefix`）に置いて委譲します。
- 同じゲームメソッドを複数機能がパッチするとき（`createAllNote` ×3、`onJudgeMent` ×2、`initializePreFade` ×2）は順序に依存しないように書きます。順序が必要なら `JudgmentBarPatch` のように `[HarmonyPriority]` で明示します。
- ファイル・クラス名（`*Patch`、`*Hooks`、`SteamApiHijacker`）はログタグ、ドキュメント、テストがその名前を使うため変更していません。新規ファイルは `機能名Patch.cs` と命名します。

## ファイル構成

`Harmony/` 配下にはゲームメソッドに付く `[HarmonyPatch]` クラスと、そのパッチが
使う補助クラス（`CustomBgmPlayer`、`PreviewAudioManager`、`ArtworkUpdater`）が同居しています。

2026-08-09 以前はこのフォルダが `Hooks/` と `Handlers/` の 2 つに分かれていましたが、
2 つのフォルダを分けるルールがコード上存在せず（両方に `[HarmonyPatch]`
クラスが入っていた）、名前空間が 1 段階深くなるだけだったため 1 つに
統合しました。同じ整理で Steam/DLC パッチ 11 個を含む
`SteamApiHijacker.cs` も `Helpers/` からここへ移動しました。

2026-07-26 から別途の `Registration/` 層、遅延登録コルーチン、手動の
`Harmony.Patch(...)` 呼び出しは使っていません。

## このフォルダの外にあるパッチ

`Injectors/BgmGameEndMonitor.cs` の `BgmGameEndMonitor` のみ例外として
`cRythmGameManager.coMonitorGameEnd`・`cFairyModeNotesManager.countAllJudgeNum`（v0.9.9、B2）パッチを直接持っています。これらのパッチは
BGM 注入が計算した終了時刻（`BgmFinishTimePolicy`）を使うモニター状態と同じファイル内で
やり取りするため、切り離すとむしろ 1 つの機能が 2 ファイルに分割されてしまいます。

| `GRC2/` サブフォルダ | 一言 |
|----------------------|------|
| **`Core/`** | MOD 起動（`SceneDetector`）、アルバム/アセット/設定/HUD 状態 |
| **`Harmony/`** | ゲームメソッドのフック対象と Prefix/Postfix 実装 |
| **`Injectors/`** | BGM/BGA などランタイムリソース注入 |
| **`Parsers/` `Builders/` `Converters/` `Processors/`** | BMS パース → ゲーム `NoteCreateData` 変換パイプライン |
| **`Helpers/`** | enum マッピング、例外ログ、サンプル/秒変換、キャラクター名・パス正規化 |

現在のフック一覧と整理履歴は
[`GRC 리드미-ja/maintenance/HOOK_MAP.md`](../../GRC%20리드미-ja/maintenance/HOOK_MAP.md) を
基準として参照します。
