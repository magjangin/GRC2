[한국어](../../GRC%20리드미/harmony/Harmony_패칭_시스템_상세_가이드.md) · [English](../../GRC%20리드미-en/harmony/Harmony_패칭_시스템_상세_가이드.md) · [日本語](Harmony_패칭_시스템_상세_가이드.md) · [简体中文](../../GRC%20리드미-zh-CN/harmony/Harmony_패칭_시스템_상세_가이드.md)

> このドキュメントは韓国語版の翻訳です。

# Harmony パッチシステム詳細ガイド

## 概要

GRC2 はゲームの `Assembly-CSharp.dll` をコンパイル時に直接参照し、
Harmony 属性でパッチ対象を宣言します。MOD 起動時に
`SceneDetector.InitializeHarmony()` がパッチクラスを 1 つずつ適用し、その後別途
Patcher 初期化や遅延登録コルーチンは使用しません。

**MelonLoader の自動パッチは無効化しています**（`AssemblyInfo.cs` の `[assembly: MelonLoader.HarmonyDontPatchAll]`）。この属性がないと
MelonLoader が MOD アセンブリの `[HarmonyPatch]` を先に自動適用し、MOD が別の Harmony ID でもう一度適用するため **すべてのフックが 2 回**
回ります（2026-11-23 まで実際に起きていた：ノーツ変換 2 回、判定バーティック 2 回、ノーツ速度カオス倍率 2 乗、タイトル二重置換 — 既知の問題 P4）。
この属性を消さないでください。

**ゲームフィールドは `LazyFieldRef` でアクセスします**（`Helpers/LazyFieldRef.cs`、2026-11-23）。パッチクラスの `static readonly` フィールド初期化で
`AccessTools.FieldRefAccess` を呼ぶと、アップデートでフィールドが 1 つ消えたときに静的初期化が例外を投げ、同じクラスの他機能まで止まります。
`LazyFieldRef` は初回使用時に検索し、見つからなければ `[호환성]` 警告を 1 回残したあと、そのフィールドを使う経路だけが例外を受けます。
ノーツやカーソルのように頻繁に呼ばれる経路は `IsAvailable` で先に確認し、例外・警告が繰り返されないようにします。`LazyFieldRefTests` が
静的初期化での `AccessTools.FieldRefAccess`（`readonly` 有無を問わず）再導入を防ぎ、`GameCompatibilityTests` が名前を `FieldContracts` と照合します。また `GameFlowHooks.PreMusicStartWindowOpenedPatch.ArtworkImageRef` のようにパッチごとの `LazyFieldRef` は外側クラスの `.cctor` ではなく該当ネストパッチクラス内に置き、他のパッチが連鎖停止しないようにします。

## プロジェクト参照

`GRC2/GRC2.csproj` の `GameManaged` パスを基準に次のアセンブリを参照します。

- `Assembly-CSharp.dll`：`IntiCreates.*` ゲーム型
- `com.rlabrecque.steamworks.net.dll`：Steamworks パッチ型
- `UnityEngine.*.dll`、`Unity.*.dll`：Unity と TextMeshPro 型
- `0Harmony.dll`：Harmony 属性とランタイムパッチャー

2 つのゲーム DLL には `<Private>false</Private>` を指定します。これらの DLL は
ゲームインストール側が所有するため、MOD 配布物にコピーする対象ではありません。

## 初期化フロー

```text
SceneDetector.OnInitializeMelon()
  -> SceneDetector.InitializeHarmony()
     -> new Harmony("GRC2.MusicInjector")
     -> ScanModReferences()                 (壊れたゲーム参照を使うパッチクラスを検出、R12)
     -> PatchTypesOneByOne(スキップするクラス)  (クラスごとに個別適用、H4・R46)
  -> hwa フォルダ準備、CustomKeySettings.Initialize (savecustomkey/config.txt)
  -> アルバムと BMS データを読み込み
  -> NoteArrayHooks.UpdateBmsNotes(...)
```

`Assembly-CSharp.dll` は MelonLoader が MOD を初期化する前にゲームプロセスへロード済みです。
したがって以前の 1 秒待機コルーチンや `Assembly.LoadFrom()` パス探索は不要です。

## パッチ宣言方式

対象が 1 つだけでも最上位クラスには属性を付けず、ゲームメソッドごとにネストした
`private static class <原本メソッド名>Patch` を置きます（2026-12-02 統一、ルールは
[`GRC2/Harmony/README.ja.md`](../../GRC2/Harmony/README.ja.md) の「パッチ作成ルール」）。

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
        // パッチ本体
    }
}
```

1 つの機能クラスが複数のゲームメソッドを扱う場合も同様に、対象ごとのネストパッチクラスを置き、処理メソッドへ委譲します。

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

この構造は対象 1 つと Prefix/Postfix 1 つの関係を明示し、
MOD 起動コードが属性だけを見て自動的に見つけて適用できるようにします。

## 現在のパッチグループ

| グループ | 所有ファイル | 主な対象 |
|----------|--------------|----------|
| 楽曲リスト | `MusicScrollViewHooks.cs` | `cMusicSelectScrollView.initializeMusicDataByDefault` |
| 選曲/開始ウィンドウ | `AudioClipPatch.cs`, `GameFlowHooks.cs` | `cMusicSelectSceneUIUpdater`, `cMusicSelectPreMusicStartWindowManager`, `soRythmGameMusicDataMap.getIsUsableMusicID` |
| 選曲長いタイトルスクロール | `SongTitleMarqueePatch.cs` | `cMusicSelectSceneSelectingMusicUI.setDispMusicData` |
| クレジットテキスト | `CreditTextPatch.cs` | `soRythmGameMusicDataMap.MusicData.get*Text`, `cMusicSelectArtWorkManager.requestSetMusicData` |
| ノーツ配列 | `NoteArrayHooks.cs` | `cFairyModeNotesManager.createAllNote` |
| カバー/テキスト | `ArtWorkPatch.cs`, `TextPatch.cs` | `cMusicSelectArtWork`, Unity UI/TMP text setter |
| リザルト画面 | `ResultSceneUpdaterPatch.cs` | `cRythmGameResultSceneUpdater.initializePreFade` |
| ゲーム終了 | `Injectors/BgmGameEndMonitor.cs` | `cRythmGameManager.coMonitorGameEnd`, `cFairyModeNotesManager.countAllJudgeNum`（ノーツ総数計算中のフェード終端補正、B2） |
| BGA クロスフェード | `BgaCrossfadePatch.cs` | `cPlayMovieSceneManager.requestPlay` |
| オートプレイ/判定/記録ブロック | `AutoPlayPatch.cs`, `JudgePerfectPatch.cs`, `RecordBlockPatch.cs` | `cFairyModeNotesManager`, `cNotecWorkBase.onJudgeMent`, `cRythmGameResultSceneUpdater`, `sSaveDataDirector.requestGameDataSaveToFile` |
| 判定バー/演出 | `JudgmentBarPatch.cs`, `NoteSwayPatch.cs`, `NoteSpeedChaosPatch.cs` | `cNotecWorkBase.onJudgeMent`/`simulate`/`getNoteSpeed`, `createAllNote` |
| Steam/DLC | `SteamApiHijacker.cs` | Steamworks API とゲーム DLC チェック |

同じメソッドを複数のクラスがパッチします（`createAllNote` 3 箇所、`onJudgeMent`・`initializePreFade` 各 2 箇所）。
パッチクラス間に `HarmonyPriority`/`HarmonyBefore` を置いていないため、互いの実行順序に依存しないように記述する必要があります。

全体の対象リストは
[`maintenance/HOOK_MAP.md`](../maintenance/HOOK_MAP.md) で管理しています。

## ノーツ配列パッチの注意点

ノーツ注入の対象は
`IntiCreates.cFairyModeNotesManager.createAllNote` の 1 つのみです。
`loadFairyNoteDatasJsonToArray` は `cFairyModeNotesManager` のメソッドではなく
`FairyNoteEditorLoader` の静的メソッドであるため、その名前を manager 型から探してパッチしてはいけません。
変換された配列は `createAllNote` Prefix で `mFairyNoteCreateDataArray` に代入します。

## 新しいパッチの追加手順

1. `Assembly-CSharp.dll` または Steamworks DLL で対象の型とメソッドシグネチャを確認します。
2. 対象ごとの `[HarmonyPatch(typeof(...), "methodName")]` クラスを作ります。
3. パッチメソッドに `[HarmonyPrefix]` または `[HarmonyPostfix]` を付けます。
4. `SceneDetector.InitializeHarmony()` に別途登録呼び出しを追加しません。
5. `HOOK_MAP.md` に所有ファイル、目的、削除リスクを記録します。
6. Debug ビルドとテストを実行します。

```powershell
dotnet build GRC2.sln --no-restore --configuration Debug
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --configuration Debug
```

`GRC2.sln` には `GRC2.Tests` プロジェクトも含まれているため、`dotnet test GRC2.sln` でもテストが実行されます（2026-10-08 追加）。
新しい `.cs` ファイルは `GRC2.csproj` に別途登録する必要はありません。csproj は `EnableDefaultCompileItems` を設定せず `<Compile Include>` リストもないため、SDK の基本ルールにより `GRC2/` 配下のすべての `.cs` を含みます（2026-10-08、[알려진_문제.md](../maintenance/알려진_문제.md) H11）。

ゲームアップデートで型やメソッドが変わると、コンパイルエラーまたは起動時の
`패치 클래스 적용 실패`（または `적용 안 함`）ログとして現れます。

注意：Harmony の `PatchAll()` は使いません。最初の失敗で止まって後続のフックが抜け落ち（H4）、失敗後に巻き戻す `UnpatchSelf()` が同じメソッドで
再び例外を投げて MOD 起動が止まることがあります（v0.9.88 まで、[알려진_문제.md](../maintenance/알려진_문제.md) R46）。クラスごとに個別適用し、失敗したクラス名を
`Error` ログと互換性レポートに残します。失敗ケースは仮想アップデートテスト（`VirtualUpdateOverloadsTests`、`VirtualUpdateFieldsTests`）がゲームの Mono 上で確認します。
