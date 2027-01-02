[한국어](../../GRC%20리드미/maintenance/HOOK_MAP.md) · [English](../../GRC%20리드미-en/maintenance/HOOK_MAP.md) · [日本語](HOOK_MAP.md) · [简体中文](../../GRC%20리드미-zh-CN/maintenance/HOOK_MAP.md)

> このドキュメントは韓国語版の翻訳です。

# GRC2 フックマップ

このドキュメントは、Harmony および MelonLoader のエントリポイントに対する保守マップです。
すべてのフックには明確な所有者、目的、および削除条件が必要です。

パッチされたすべてのゲームメソッドは、このファイル内に `<Type>.<Method>` として記載される必要があります（先頭に名前空間や外側クラス名があっても可、`*` は名前の一部にマッチします。例：`MusicData.get*Text`）。
`DocsHookMapTests`（R23、2026-12-06）はこのファイルと MOD のパッチクラス（`TargetMethod(s)` 含む）を比較するため、ここに記載のないフックを追加するとテストが失敗します。また、その数は `docs/handover/session-notes.md` の `` `패치된 게임 메서드 n개` `` と一致している必要があります。

## エントリポイント

### `SceneDetector.OnInitializeMelon`

ファイル：`GRC2/Core/SceneDetector.cs`

メインの起動経路です。処理内容：

- **パッチ適用前**に `ModReferenceScanner.Scan`（2026-11-29、既知の問題 R12）を実行します：MOD 内のすべての外部 IL トークン（ゲーム・エンジン・ライブラリの型、フィールド、メソッド）を、メソッド自身のジェネリックコンテキストでロード済みアセンブリに対して（JIT とまったく同じように）解決します。`MissingMemberException`/`TypeLoadException`/`FileNotFoundException` が発生する場合、そのメソッドは初回呼び出し時に JIT で失敗することを意味します。そのような失敗がパッチクラスから到達可能（自身のメソッドおよびネストされた型、加えて同じ最上位クラス内に留まる呼び出し/静的フィールド読み取り — 例：`GameFlowHooks.<Nested>Patch` → `GameFlowHooks.CoOpenPreMusicStartWindowPrefix`）である場合、そのパッチクラスは **適用されず**、フック失敗として記録されます：適用すると原本ゲームメソッドへ例外を投げてしまうためです（JIT 失敗はパッチ自身の `try` より前に発生します）。失敗 + 判定不能が解決済み参照の 10 % を超えた場合、スキャンは信頼できないとみなされ、何もスキップされません。結果は起動レポート用に `GameCompatibility.ModReferenceScan` に保持されます。スキャナは各メソッドの宣言型自体も記録します：ゲームの Mono では、そのメソッドのシグネチャ内のゲーム型が消えていると `MethodBase.DeclaringType` の読み取り時に例外が発生します（2026-12-12、v0.9.83、既知の問題 R45 — それまではそこでスキャンが止まり、何もブロックされませんでした）。
- フックした名前がオーバーロードされた場合、`GameMethodResolver` はテスト済みビルドの引数（`GameMethodResolver.TestedParameters`）に一致するオーバーロードを選択します。その名前のメソッドが 1 つだけの場合は引数を無視します（R45）。
- `SceneDetector.InitializeHarmony()` を通じて MOD アセンブリ内のすべての `[HarmonyPatch]` を適用します（MelonLoader 自身の自動パッチは `[assembly: HarmonyDontPatchAll]` で無効化しています。これがないと 2026-11-23 までのようにすべてのフックが 2 回実行されます — 既知の問題 P4 参照）。`PatchTypesOneByOne(skip)` は常にクラスごとにパッチを適用します。失敗時の `PatchAll` + `UnpatchSelf` は、取り消し処理が再び例外を投げて MOD 起動全体を中断させる恐れがあるため v0.9.89 で廃止されました（R46）。`[HarmonyPatch(typeof(GameType))]` 自体の読み取りも `GameType` が消えていると例外を投げます。その呼び出しは 2026-11-29 以降クラスごとの `try` の中にあります（以前は外へ漏れて `OnInitializeMelon` 全体を中断させていました、R13）。
- ゲームの `hwa` フォルダを特定します。
- 起動時の互換性情報をログ出力します（`GameCompatibility.LogStartupReport`：Build ID、`Assembly-CSharp` MVID、`FieldContracts`、`ConstantContracts`、および適用に失敗したすべてのフック — `GameCompatibility.RecordHookFailure`。クラスごとのリトライと `CreditTextPatch.CreditGetterPatch.TargetMethods` によって記録されます。2026-11-23 以降、フック対象が欠落している場合は `점검 통과` を出力しなくなりました）。
- 先に `savecustomkey/config.txt` を読み込み（これにより `VerboseLog` が決まります）、次に `CustomMusicIdRegistry.Initialize` を実行します（メモリ上のセッションマップをリセットし、残存している `musicid_map.txt` や `MelonPreferences.cfg` の `[GRC2_MusicID]` セクションを削除します）。
- アルバムと楽曲メタデータをスキャンし、`hwa` フォルダの指紋を記録し、現在のアルバムのアートワークを読み込み、**現在のアルバムの BMS のみ** をパースします（他の曲は初回プレイ時に `GetOrParseBms` でパースし、ファイルの更新時刻が変わったときに再パースします。2026-11-18）。
- すでに登録済みのノーツ配列フックにパース済み BMS データを渡します。
- フェーズごとの所要時間を含む 1 行のログを出力します（`모드 초기화 완료 146ms (Harmony 71ms, …)`）。
- （BGM/BGA 注入ループは初期化が不要です：毎ティック現在のアルバムのパスを読み込みます。`BgmBgaInjector` の古い `Initialize` エントリポイントは 2026-10-04 に削除されました。）

### `SceneDetector.OnSceneWasLoaded`

ファイル：`GRC2/Core/SceneDetector.cs`（シーンルーティング部）

シーンルーティング経路です。ロードされたシーンに応じてカスタム BGM/BGA/アートワーク注入を開始または停止します。

また、すべてのシーンロード時に（初期化チェックの前に）`FontFallback.EnsureInstalled` を呼び、最初の選曲画面ロード時に `FontFallback.LogCoverageDiagnostics` を呼びます。下の `FontFallback` を参照してください。

選曲画面がロードされるたびに `RescanAlbumsIfChanged()` を呼びます：`AlbumManager.ComputeFolderSignature(hwa)`（フォルダ/ファイル名、サイズ、更新時刻の FNV ハッシュ。`hwa/fonts` 除外）が前回のスキャンと異なれば `AlbumManager.ScanAlbums` を再実行します。これはリスト注入 postfix より前（ログ上約 200 ms 前）に実行されるため、新しい曲や編集した曲が再起動なしで反映されます。現在 MusicID がフォルダごとに固定されているため安全に動作します（C4）。v0.9.16（P42）からは指紋計算時にアルバムキー別のフォルダ指紋（hwa ルートは `:root`）も同時に埋め、`ScanAlbums(hwa, perFolder)` が指紋の変化していないフォルダの以前の `AlbumInfo` を再利用するため、変更されたフォルダだけが読み直され、それらの BMS パースキャッシュエントリだけが破棄されます。

### `FontFallback`（Harmony フックではない）

ファイル：`GRC2/Core/FontFallback.cs`、候補リストは `GRC2/Helpers/FallbackFontCandidates.cs`

目的：ゲームの Static TMP アトラスにないグリフを含むカスタム曲テキスト（例：韓国語ロケールでの簡体字 `麦`、`盖`）が `□` として描画されていました。ゲームはロケールごとの Static フォントアセット（`cLocalizedTMPFontEvent`、`PCDMainFontAssetTable`）を切り替えますが、これらにはゲーム自身の文字しか含まれていません。

方法：最初のシーンロード時にフォントファイル（`hwa/fonts/*.ttf|otf|ttc` を優先し、次に同梱 `Sunflower-Light.ttf`、その後 Windows フォントフォルダの `msyh`、`msjh`、`YuGothM`、`meiryo`、`malgun`、`seguisym`）から `new Font(path)` + `TMP_FontAsset.CreateFontAsset(..., AtlasPopulationMode.Dynamic)` で Dynamic `TMP_FontAsset` を生成し、`TMP_Settings.fallbackFontAssets` に追加します。TMP は現在のフォント → そのフォールバック → このグローバルリストの順に検索するため、ゲーム本来のグリフには触れず、欠落文字だけがこれらのフォントから補われます。グローバルリストはロケールフォント切り替えをまたいで維持されるため、フックは不要です。`TMP_Settings.instance` がない場合は、ロード済みのすべての `TMP_FontAsset.fallbackFontAssetTable` に追加する処理へフォールバックします。

- `Font.CreateDynamicFontFromOSFont` ではなく `new Font(path)`（ディレクトリ付きパス → `Internal_CreateFontFromPath`）を使います。TMP の `FontEngine.LoadFontFace(Font)` がフォントデータ本体を必要とするためです。2026-11-17 ゲーム内で確認済み：5/5 フォント読み込み完了（`.ttc` 含む）。
- このビルドではグローバルフォールバックリストは空でした（5 個追加後に `전체 5개`）。
- ゲームフォントが *持っている* グリフは決して置換されません。スクリーンショットで `吉` がハングル音節のように見えましたが、誤マッピングではなくゲーム自身の丸みのある `PCDMainfont` グリフ（ログ：`PCDMainfont: 吉…`）です。
- `LogCoverageDiagnostics`（最初の選曲画面ロード時）は、カスタム曲メタデータの非 ASCII グリフのうちゲームフォントがすでに持っている個数のみを数えます（`[폰트] 곡 정보의 비ASCII 글자 …` 1 行）。各フォールバックに `HasCharacter(..., tryAddCharacter: true)` で問い合わせて動的アトラスへ全グリフをラスタライズする文字別所有者一覧は、現在 `VerboseLog=1` のときのみ実行されます（2026-11-23、既知の問題 P12）。
- 同梱フォント（2026-12-02、`GRC2/Core/BundledFonts.cs`）：韓国語ゲームフォント `FOTK-YDBackjaeM SDF` は細身の脱四角枠（`탈네모꼴`）で 942 グリフの静的アトラスであるため、`텀`、`탬`、`블` などの音節が Malgun Gothic で描画されて浮いて見えていました。試したフリーフォントの中で字形と線の太さが最も近い `GRC2/Fonts/Sunflower-Light.ttf`（Google Fonts「Sunflower」、SIL OFL 1.1）を DLL に埋め込み、`Sunflower-OFL.txt` とともに `UserData/GRC2/fonts/` へ展開します（サイズが異なる場合のみ再書き込み）。漢字や仮名グリフは持たないため、中国語・日本語テキストは引き続き YaHei/JhengHei/Yu Gothic に渡されます。ゲーム内で確認済み：`fallback 폰트 6/6개 준비`、フィルターラベル `커스텀 곡` の `텀` がスタイルの違和感なく描画されます。
- 削除：安全に削除できます。テキストが再び `□` に戻るだけです。

選曲シーンの実際の Unity シーンファイル名は `MusicSelectScene` ではなく `MusicSelectScene_Hasegawa` です（`Latest.log` で確認）。そのため、ここのシーン名チェックは完全一致ではなく `StartsWith("MusicSelectScene")` を使っています。以前は完全一致だったためこの分岐が一度も実行されず、プレイ中に一時停止メニューから選曲へ戻ったとき（`cRythmGameManager.backToMusicSelectScene` は `RythmGameResultScene` を通らず直接 `SceneId.MusicSelect` をロードする）に `BgmBgaInjector.ResetPlaySceneState()` が呼ばれませんでした。`_isPlayScene` が `true` のまま残るため、`TextPatch.IsPlayOrLoadingScene()`（`BgmBgaInjector.IsPlayScene()` を信頼する）とシーンルーティングのフォールバック側 `PlaySceneArtworkInjector.StartArtworkInjection()` の両方が選曲画面をプレイシーンとして扱い続け、実際にどの曲が選ばれているかに関わらず、直前にプレイしたカスタム譜面のタイトル/アートワークを画面表示へ強制適用し続けていました。

削除リスク：完全一致 `"MusicSelectScene"` に戻すと、リザルトシーン以外の任意の経路で選曲へ戻ったときに上記の `_isPlayScene` 固着状態およびタイトル/アートワークの漏れ出しが再発します。

### `SceneDetector.OnUpdate`

ファイル：`GRC2/Core/SceneDetector.cs`

初期化後、毎フレーム実行されます。処理内容：

- 1 秒ごとに `CustomKeySettings.PollFileChange()` を呼びます（ログ出力のみ、下の設定リロード節参照）。
- プレイシーン（`BgmBgaInjector.IsPlayScene()`）で **Space/Esc** を一時停止トグルとして処理します：一時停止メニューが開いて有効なら `cRythmGamePauseMenuHud.requestPushContinueButton()` を呼び、そうでなければ public な `requestPause()` を呼びます（これは自身で `isAblePause()` を確認します。以前の強制 `setPauseButtonPusable(true)` は 2026-10-08 に削除されました、H13）。`mPauseMenuWork` は `LazyFieldRef` で遅延読み取りされ、`HandlePauseKeyInput()` 呼び出し箇所は失敗時無効化フラグ付きの `try/catch` で囲まれているため、一時停止メンバー上の JIT エラーで `OnUpdate` が壊れることはありません。

削除リスク：プレイシーンでのキーボードによる一時停止/再開が動作しなくなります。

### `SceneDetector.OnGUI`

ファイル：`GRC2/Core/SceneDetector.cs` → `GRC2/Core/GameHud.cs`

プレイシーンでのみ IMGUI により判定バーを描画します（下の GameHud 節参照）。

## 必須フックグループ

### 選曲リスト注入

所有ファイル：

- `GRC2/Core/SceneDetector.cs`（`InitializeHarmony`）
- `GRC2/Harmony/MusicScrollViewHooks.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cMusicSelectScrollView.initializeMusicDataByDefault`（postfix）

目的：

- カスタムアルバムを選曲リストに表示する；
- ゲームがデフォルトリストを再構築した後、かつ通常のフィルター/ソートパイプラインが走る前にカスタム項目を注入する；
- カスタムアーティスト処理で使う原本アーティストの最初の曲マッピングを登録する；
- プレイ前ウィンドウ用の安定した原本曲テンプレートを提供する。

MusicID 割り当て（2026-11-18）：`CustomMusicIdRegistry.Allocate` が各アルバムのフォルダキーに対して純粋にメモリ上で ID を割り当て（範囲 54..7999、`SAVEABLE_ID_END = 512` のような名前付き `MusicID` enum 値はすべてスキップ。外部マップファイルや設定項目は書き込まず、残存している `musicid_map.txt` や `[GRC2_MusicID]` セクションは起動時に削除）、その後 `CustomMusicIdRegistry.EnsureSaveSlots` が `SavableGameData.playerMusicData` をデフォルトの 512 枠以上に拡張してリザルトシーンが任意のカスタム ID を参照できるようにし、`ApplyPerSongProgress` が各項目の `highScoreArray`/`clearBadgeArray` を `playerMusicData[customId]` にリンクします。セーブは JsonUtility JSON なので長くなった配列もそのまま往復でき、ゲームのループは 512 で止まるか `getIsUsableMusicID` でフィルタリングします。8000 以上（`UNIQUE_TOP`、チュートリアル・プレビュー ID）は使用しないでください。この postfix は選曲画面進入 1 回あたり約 4 回走るため、`ModLog.InfoOnChange` で変更時のみ 1 回ログ出力します。

削除リスク：

- カスタム曲が選曲 UI から消える可能性があります；
- 512 以上の ID が割り当てられた状態で `EnsureSaveSlots` を外すと、リザルトシーンが `playerMusicData[id]` で `IndexOutOfRangeException` を投げます。

### 選択およびプレイ前状態の追跡

所有ファイル：

- `GRC2/Harmony/GameFlowHooks.cs`
- `GRC2/Harmony/AudioClipPatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cMusicSelectSceneUIUpdater.noticeChangedMusic`
- `IntiCreates.cMusicSelectSceneUIUpdater.initalizeForFirstScreen`（postfix）
- `IntiCreates.cMusicSelectSceneUIUpdater.startRythmGame`
- `IntiCreates.cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow`
- `IntiCreates.cMusicSelectSceneUIUpdater.backToPreScreen`（prefix + postfix）
- `IntiCreates.cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData`
- `IntiCreates.cMusicSelectSceneUIUpdater.initializePreDataLoad`（prefix + finalizer；下のフラグを上げ下げするのみ）
- `IntiCreates.cMusicSelectPreMusicStartWindowManager.updateDispParam`（postfix）
- `IntiCreates.soRythmGameMusicDataMap.getIsUsableMusicID`

目的：

- 現在選択中のカスタム譜面を検出する；
- アクティブな `cMusicSelectSceneUIUpdater` が所有する `mPreviewAudioSorce` と `mAmbientAudioSorce` フィールドを消音する；
- ゲームプレイ前にプレビュー音声を停止する；
- ゲームがプレイ前ウィンドウを開く間だけ、カスタム ID を有効な原本曲へマッピングする；
- 実際のプレイ前ウィンドウが開いた後にアートワークを差し替える；
- 原本の書き込み後に `lastPlayedMusicID`/`isNew` を補正し、`getIsUsableMusicID` が登録済みカスタム ID を受け入れるようにする（下記参照）。

`coOpenPreMusicStartWindow` は `MusicData` を引くために実在する `MusicID` を必要とするため、その prefix は残りのプレイ前フローに向けて `mCurentMusicId` を選択アーティストの実在する最初の曲（「テンプレート曲」）へ一時的に向け、原本ゲーム側の処理ではこの差し替えを戻しません。そのため `startRythmGame` や `backToPreScreen` が `setCurrentSelectDataToGameData(...)` を呼ぶと、カスタム譜面ではなくテンプレート曲に対して `lastPlayedMusicID` と `playerMusicData[(int)mCurentMusicId].isNew` が書き込まれます。その 1 回の呼び出しだけ `mCurentMusicId` を本当のカスタム ID に戻す prefix/postfix の試みは、ゲーム前のカットインシーンでゲームがハングする（`_isPlayScene` が `true` に反転せず `BgmBgaInjector` が永遠にポーリングし続ける）原因となったため差し戻されました。

代わりに `mCurentMusicId` はそのままにして周囲をパッチする修正を行いました：

- `setCurrentSelectDataToGameData` の **postfix** が `AlbumManager.GetCurrentMusicID()` を読み直し、書き込まれたばかりの `lastPlayedMusicID`（および `isRhythmGameStart` 時の `playerMusicData[id].isNew`）を本当のカスタム ID で上書きするため、誤った書き込みがディスクに届くことはありません；
- しかしカスタム ID は `mMusicDataList` にエントリがないため、`getIsUsableMusicID` は常に `false` を返し、上記のセーブ修正後も次回の選曲進入時に `initializePreDataLoad` の `getMusicIDUsable(lastPlayedMusicID)` 呼び出しが `MusicID.FIRST_VER_DATA_TOP` へフォールバックしてしまいます — `getIsUsableMusicID` の **postfix** が `AlbumManager.IsCustomChartMusicID` の認識する ID に対して `true` を返すようにすることで、シーン自身の `getNeedsScrollCountUntilID` ベースの選択ロジックが注入された実セルをそのまま見つけてスクロールします。

`getIsUsableMusicID` postfix は **`initializePreDataLoad` の間に限定してゲート** されています：そのメソッドの prefix が `_inMusicSelectPreDataLoad` を立て、`[HarmonyFinalizer]`（原本が例外を投げたときも実行される。`void` ファイナライザは元の例外をそのまま伝播する — 同梱 Harmony 2.10.2 で確認済み）がそれをクリアします。2026-10-04 以前は `SoundPlayerScene` / `MoviePlayer_MovieSelect` でのみスキップされていたため、ギャラリーの記録/統計画面（`cGallerySceneRecodeMusicUIWindowManager.initMusicDataMap` と `cGallerySceneRecodeStatisticalUIWindowManager.updateRacodeData` が 0～511 の全 ID をループして呼ぶ）やセーブデータ初期値にも走ってしまい、未登録曲スロットが実在曲のように見えていました。選曲画面での唯一の利用箇所は `initializePreDataLoad` の `getMusicIDUsable(lastPlayedMusicID)` です。[알려진_문제.md](알려진_문제.md) H14 を参照してください。

この 2 つの新しい postfix の削除リスク：選曲画面に戻ったときカーソル/ハイスコアの帰属がカスタム譜面ではなく借りてきたテンプレート曲に落ちる状態へ戻り、リザルトシーンのハイスコア/クリアバッジが再びテンプレート曲のセーブスロットに書き込まれる可能性があります。`initializePreDataLoad` の prefix/finalizer ペア（またはフラグチェック）を外すと、カーソル復元が無効になるかギャラリー漏れが再発します。

`PreviewAudioManager` はソースを停止し、音量を 0 にし、`clip` をクリアすることで消音します（決して `.mute = true` にしない）。`sSoundManager2D` は BGM・環境音・判定 SE を横断してすべての `AudioSource` をプールしており、`clip` が `null` になるとそのスロットを回収します。`clip` を残すとスロットが孤立し、`.mute = true` を残すと原本アセンブリ内に `.mute` を `false` に戻す処理が一切ないため、あとでプールがそのスロットを渡した無関係な音まで無音になってしまいます。保存された音量/clip ペアは `RestoreMutedAudioSources()` で復元されます。

削除リスク：

- MOD がどのカスタム譜面が選択されているかを認識できなくなる可能性があります；
- 消音経路を `.mute = true` に戻すと、あとでプールがそのスロットを再利用するたびに無関係な音（判定 SE 含む）が鳴らなくなる問題が再発します。

### ノーツ配列差し替え

所有ファイル：

- `GRC2/Harmony/NoteArrayHooks.cs`
- `GRC2/Converters/BmsNoteConverter.cs`
- `GRC2/Builders/*`
- `GRC2/Processors/*`

パッチ対象ゲームメソッド：

- `IntiCreates.cFairyModeNotesManager.createAllNote`

目的：

- パース済み BMS ノーツをゲームの `NoteCreateData` オブジェクトに変換する；
- ゲームがノーツを生成する前に `mFairyNoteCreateDataArray` を差し替える。

`createNote` は `NoteTypeId.Fairy` と `NoteTypeId.Hold` の両方について `createData.connectNodeDataArray[0]` を null チェックなしで参照するため、終端ノーツが接続されないまま配列に入ったノーツがあると `createAllNote` がクラッシュします。`BmsNoteConverter` はこれを 2 箇所で防御しており、両方が必要です：

- `CheckMissingEndNotes` はパース済み BMS ノーツ上で動作し、19 / 1A / 1B エントリ自体が欠けている譜面を捕捉します；
- `CheckIncompleteConnectedNotes` は最終の `NoteCreateData` リスト上で動作し、最初のチェックが構造的に見られないケース — パートナーと一度もマッチしなかったため `Duration` が `0` のまま残ったフェアリー開始（BMS レベルのチェックは `Duration > 0` でフィルタリングするため）や、BMS チェックを通過したが `HoldNoteProcessor`/`FairyNoteProcessor` のマッチング中に終端を失ったノーツを捕捉します。

どちらも注入全体をキャンセルして `null` を返します。すると `NoteArrayHooks` は `mFairyNoteCreateDataArray` をそのまま残すため、ゲームはクラッシュせずカスタム BGM/BGA の上で原本譜面が再生されます。これが起きてもゲーム内では何も表示されず、唯一の通知はログにあります（[알려진_문제.md](알려진_문제.md) H2）。

`createAllNote` はプレイシーン **専用** の呼び出しではありません。選曲シーンのオプションプレビューウィンドウ（`cMusicSelectPreviewWindowManager.coUpdateNote`）が、ウィンドウを開くときとループ地点ごとに `loadNoteData4OptionPreview` に続いて `requestSetCreatableCreateData(false)`（内部で `createAllNote` を呼ぶ）を呼び出します。2026-10-04 までこのフックは `ShouldInjectCustomContent()`（カスタム譜面選択済み、`SoundPlayerScene`/`MoviePlayer_MovieSelect` 外）しか見ていなかったため、そこでもプレビューのノーツ配列を BMS 譜面に差し替えていました — しかもその時点ではまだ `ReloadCurrentAlbumAssets` が走っていないため、選択された曲ではなく直前に読み込まれていたアルバムの譜面になっていました。ログの証拠（2026-08-03 ビルド、`MelonLoader/Logs/26-8-3_9-50-11.log` 318～341 行）：選択中のアルバムは 362 ノーツだったのに選曲画面で 361 ノーツの起動時譜面が 2 回変換されていました。

現在 `NoteArrayHooks.TryInjectBmsNotes` は `BgmBgaInjector.IsPlayScene()` が true でない限り先頭でリターンします。`SceneDetector` は `FairyModeScene`/`PlayMovieScene`/`RenderCutinScene` がロードされたときにそのフラグを立て（Unity は新しいシーンの `Start` コルーチン — プレイシーンの `createAllNote` はここから来る — より前に `sceneLoaded` を発火します。2026-08-03 ログでは最初のプレイ変換 32.959 より前の 32.696 にシーンロード行がある）、選曲またはリザルトシーンがロードされたときにクリアします。[알려진_문제.md](알려진_문제.md) H1 を参照してください。

削除リスク：

- カスタム譜面でカスタム音楽だけ読み込まれ、原本ノーツデータが残る可能性があります；
- どちらか一方のチェックを外すと `connectNodeDataArray` が空の `Fairy`/`Hold` ノーツが `createAllNote` に到達し、楽曲ロード中に即座に `NullReferenceException` が発生します。

### カバー、タイトル、テキスト差し替え

所有ファイル：

- `GRC2/Harmony/ArtWorkPatch.cs`
- `GRC2/Harmony/TextPatch.cs`
- `GRC2/Harmony/ArtworkUpdater.cs`（`ArtworkUpdater`、パッチではない：`mArtWorkAndMusicDetail.mArtWork` を通じて非同期読み込み済みスプライトを適用）
- `GRC2/Core/PlaySceneArtworkInjector.cs`（パッチではない：`SceneDetector` から開始されるプレイシーンでの名前ベース `ArtWork` 画像検索）

パッチ対象ゲームメソッド：

- `IntiCreates.cMusicSelectArtWork.requestSetArtworkSprite`（prefix）
- `UnityEngine.UI.Text.set_text`（prefix）
- `TMPro.TMP_Text.set_text`（prefix）

目的：

- 原本曲アセットの代わりにカスタムタイトルとアートワークを表示する。`TextPatch` はスイッチがオンの間のプレイ/ローディング/リザルトシーンでのみテキストを書き換え、完全一致時は文字列全体を、部分一致時（D3）は借りてきたテンプレートタイトルの部分文字列（`MusicScrollViewHooks.TryGetTemplateSong` で解決）のみを置換し、同一文字列チェックやカスタムタイトルにテンプレートタイトルが含まれる場合の二重置換ガードを備えています。

削除リスク：

- ゲームプレイ自体は動作するかもしれませんが、UI に原本曲データが表示されます。

### 長い楽曲タイトルのスクロール（選曲）

所有ファイル：

- `GRC2/Harmony/SongTitleMarqueePatch.cs`
- `GRC2/Core/TextMarquee.cs`（タイトル TMP に追加される MonoBehaviour、パッチではない）
- `GRC2/Helpers/MarqueeTimeline.cs`（純粋なタイミング計算、`MarqueeTimelineTests` でテスト済み）

パッチ対象ゲームメソッド：

- `IntiCreates.cMusicSelectSceneSelectingMusicUI.setDispMusicData`（postfix）：`mMusicNameText`（フィールド契約）に `TextMarquee` を 1 回アタッチします。

目的：

- 選択中の楽曲バーのタイトル（`SongTitle`、TMP overflow `Overflow`、左揃え、auto size オン、幅 813）は親マスク `曲名` でクリップされるため、長いタイトルが途切れていました。テキストが表示領域より広い場合、`TextMarquee` は 1.5 秒待ってから末尾が見えるまで 80 units/s で左へスクロールし、1.5 秒停止して最初からやり直します。RectTransform ではなく負の左 `margin` でテキストを動かすため、バーの開閉アニメーションには影響しません。タイトル TMP 自身がクリッピングしている場合（`Overflow` 以外のモード）は縦方向に余白を持たせた `RectMask2D` を追加します。
- ゲーム自身の `cUICommonScrollText` はこのビルドでは `Update` が空であるため再利用できません。

削除リスク：

- 長いタイトルが再び途切れます。他に依存するものはありません。

### カスタム曲フィルター（選曲フィルターウィンドウ）

所有ファイル：

- `GRC2/Harmony/CustomSeriesFilterPatch.cs`
- `GRC2/Core/GameCompatibility.cs`（enum 契約 `FilterMethodKind.Sorce_Series`、`FilterMethod_Series.VARAETY`、`cUICommonSelectableUIManager.SelectMoveDirection`）

パッチ対象ゲームメソッド：

- `IntiCreates.cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow`（prefix）：`firstFilterMap` が null でないとき（ギャラリーではなく選曲画面）、最後のシリーズボタン（`フィルター/作品/GVA`）を 1 回だけ `GRC2_CustomSeriesFilter` として複製し、シリーズ層のインデックス `CustomValue` としてトグル登録し、キーボードナビゲーション（Left/Right/Up/Bottom）を接続し、複製側の `gui_changeFilterEnable_*` 永続コールを `gui_changeFilterEnable_Sorce(CustomValue)` に置き換えます。すると保存値が `CustomValue` のときゲーム自身の `requestSetOnDirect` が複製ボタンを点灯させます。
- `IntiCreates.cMusicSelectScrollView.doFilterMusicList`（postfix）：呼び出しがリストを変更し（`__result`）、かつシリーズスロットが `CustomValue` のとき、`musicID` が `CustomMusicIdRegistry` の範囲外であるすべてのセルを取り除きます。

目的：

- フィルタータブのシリーズ行に「`커스텀 곡` / カスタム / 自定义 / 自定義 / Custom」項目を追加し、カスタム譜面のみを一覧表示できるようにする。
- `CustomValue` = 最大の `FilterMethod_Series` 値 + 1（Build `13530823` では 4）。ゲームのシリーズラムダは未知の値に対して `false`（すべて残す）を返すため、フィルタリングはすべて postfix が行い、値はフィルターマップとともに保存されます。

削除リスク：

- series = 4 を保持したままのセーブでは、どのシリーズトグルも点灯せず全リストが表示されます（ゲームが未知の値を無視するため）。何も壊れません。
- ゲームがシリーズ値を追加した場合、`CustomValue` は自動的に繰り上がります。保存された 4 はその新しいゲームシリーズを意味することになります。

### クレジットテキスト（アーティスト、作詞、作曲、編曲、譜面、CD、ゲーム）

所有ファイル：

- `GRC2/Harmony/CreditTextPatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.soRythmGameMusicDataMap.MusicData.getArtistText`、`MusicData.getLylicistText`、`MusicData.getComposerText`、`MusicData.getArrangerText`、`MusicData.getNoteCreaterText`、`MusicData.getCDTitleText`、`MusicData.getGameTitleText`（`TargetMethods` 経由の単一 prefix。`MusicData` は構造体であり prefix は `__instance` を使用しない）
- `IntiCreates.cMusicSelectArtWorkManager.requestSetMusicData`（prefix + `[HarmonyFinalizer]`、スコープ管理のみ）

目的：

- ゲームはクレジットをちょうど 2 箇所で描画しており、どちらもこれらゲッター経由で取得します：選曲詳細パネル（`requestSetMusicData` → `getMusicDataFromId(musicID)` 上の全 7 個）とプレイシーンの開始前画面（`cPreRythmnGameStartScreen.coInitialize` → 作詞/作曲/編曲）；
- 選曲：`getMusicDataFromId` はカスタム ID に対して `new MusicData { id = Invalid }` を返すため、すべてのクレジット enum が 0 になり、どのカスタム曲でも詳細パネルに各クレジット表の最初のエントリ（実在人物名）が表示されていました。その構造体自身からはどのカスタム曲か判別できないため、`requestSetMusicData` の prefix が引数 `musicID` に対応するアルバムを引いて（`AlbumManager.GetAlbumByMusicID`）スコープを開き、finalizer が原本の例外時も含めて確実にスコープを閉じます。スコープ内ではその ID のみで判定するため、カスタム選択フラグの状態に関わらず原本曲は自身のクレジットを保ちます；
- 開始前画面：その `musicData` は `GameFlowHooks`（`coOpenPreMusicStartWindow`）が借りてきたテンプレート曲であるため、テンプレート曲のクレジットが表示されていました。パネルスコープ外では、`BgmBgaInjector.IsPlayScene()` かつ `CustomAssetManager.ShouldInjectCustomContent()` のときにゲッターが現在のアルバムの値を返します（プレイシーンには他に呼び出し元がありません）；
- 値は `info.txt`（`SongInfo.Artist`/`Lyricist`/`Composer`/`Arranger`/`Charter`/`CdTitle`/`GameTitle`）から取得します。欠損値や `info.txt` のないアルバムではゲーム自身のプレースホルダー `soRythmGameMusicDataMap.INVALID_MUSIC_INFO_DISP`（`"-"`）を表示します。変わるのはゲッターだけなので、ラベル、レイアウト、ロケールごとの区切り文字はゲームのものがそのまま使われます。

削除リスク：

- カスタム曲で、選曲詳細パネルには無関係な実在クレジットが、開始前画面にはテンプレート曲のクレジットが表示されます。

### BGM およびゲーム終了タイミング

所有ファイル：

- `GRC2/Injectors/BgmInjector.cs`
- `GRC2/Injectors/BgmGameEndMonitor.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cRythmGameManager.coMonitorGameEnd`
- `IntiCreates.cFairyModeNotesManager.countAllJudgeNum`（prefix + finalizer、2026-12-06 v0.9.9、B2：総判定数を計算する間だけ `musicFadeOutEndSample` を最後のカスタムノーツまで引き上げ、その後元に戻す）

目的：

- プレイ中の BGM を差し替える；
- カスタムトラックのタイミングが早すぎる時点で終わらないようにする；
- 原本のゲーム終了コルーチンをラップし、ゲームのスコア、クリアアニメーション、フェード、シーン遷移をそのまま維持する。

削除リスク：

- カスタム音声が正しく再生されないか、原本のタイミングで曲が終了します。

### リザルトシーン差し替え

所有ファイル：

- `GRC2/Harmony/ResultSceneUpdaterPatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade`（prefix + postfix + finalizer）
- `IntiCreates.cRythmGameResultSceneUpdater.coLoadAssets`（prefix）

目的：

- アップデータの実際の初期化地点でリザルトのタイトル、難易度レベル、アートワークを差し替える；
- **prefix**：`initializePreFade` は以下の postfix が走る前に `sceneInitParam.musicData.id`（まだ上記 `coOpenPreMusicStartWindow` が借りた「テンプレート曲」ID のまま）を読んで `playerMusicData[]` をインデックス参照し、`highScoreArray`/`playFlagArray` を比較・更新して `mSaveDirector.setDirty()` を呼びます。prefix が `sceneInitParam.musicData.id` を本当のカスタム ID に書き換えることで、スコア/クリアバッジの読み取り・比較・書き込みが無関係な実在曲の保存済みスコアを上書きする代わりに、カスタム譜面自身のセーブスロットを対象にするようになります。
- **coLoadAssets prefix + finalizer**：`coLoadAssets` は `MusicData` の構造体コピーを受け取ります。その prefix がテンプレート ID を復元することで Addressables が `"ArtWork_<customId>"` を照会しないようにし（またカバーなし曲はテンプレートのアートワークを維持）、`initializePreFade` の finalizer は例外時でも `sceneInitParam.musicData.id` をテンプレート ID に必ず戻すことでリトライが絶対にクラッシュしないようにします。

削除リスク：

- リザルト画面に原本曲のメタデータとアートワークが表示される可能性があります；
- prefix を外すと、カスタム譜面のリザルトがテンプレートとして借りた実在曲のハイスコア/クリアバッジを静かに上書きしてしまいます。

### オートプレイ / 判定操作 / 記録ブロック

所有ファイル：

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Harmony/AutoPlayPatch.cs`
- `GRC2/Harmony/JudgePerfectPatch.cs`
- `GRC2/Harmony/RecordBlockPatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cFairyModeNotesManager.createAllNote`（上のノーツ配列差し替えも所有。`mIsCurrentAutoPlay` は `coInitialize` で `InitializeParam.isAutoPlay` から直接代入され `setIsAutoPlay` を一切通らないため、AutoPlay 有効時にここで強制する）
- `IntiCreates.cFairyModeNotesManager.setIsAutoPlay`
- `IntiCreates.cNotecWorkBase.onJudgeMent`（すべてのノーツワークサブクラスのオーバーライドは最初に `base.onJudgeMent(judgeParam)` を呼ぶため、基底メソッドをパッチするだけで全ノーツ種別のスコア/コンボ報告、サウンド、視覚エフェクトを網羅できる）
- `IntiCreates.cRythmGameResultSceneUpdater.initializePreFade`
- `IntiCreates.cRythmGameResultSceneUpdater.coUpdateResultAnim`
- `IntiCreates.sSaveDataDirector.requestGameDataSaveToFile`

目的：

- 独立していた `GRC auto` と `GRC judge` MelonLoader MOD を移植し、コンパイル時逆コンパイル型に対して再実装したもの（元の MOD は `Assembly-CSharp.dll` 直接参照より前の実装だったため、実行時リフレクション/文字列ベースのメンバー検索を使っていた）；
- `AutoPlayPatch`/`JudgePerfectPatch` は `AutoPlay`/`AllPerfect` キーが欠けている場合はオフになります（コード上のフォールバックは `false`）が、初回起動時に生成される設定ファイル（`CustomKeySettings.DefaultLines`）には `AutoPlay=0` と `AllPerfect=0` が書かれます（生成ファイルとコードフォールバックが一致するよう 2026-10-08 に `1` から変更。既存の設定ファイルは書き直されない）。初回起動時に `hwa` フォルダの隣に作成される `savecustomkey/config.txt` のキーがこれらを変更する唯一の手段であり、ゲーム内の切り替えキーはありません。[알려진_문제.md](알려진_문제.md) H3 を参照してください。両パッチともコピーをキャッシュせず毎回の呼び出しで `CustomKeySettings` を読み取り、`CustomKeySettings.Reload()` がシーンロードごとにファイルを読み直すため、設定編集はゲーム再起動なしで次のプレイ（リトライ含む）から有効になります — 下の節を参照；
- `RecordBlockPatch` は `initializePreFade` 実行前にプレイした難易度の `playerMusicData[id].{highScoreArray, maxComboArray, playCountArray, playFlagArray}` をスナップショット保存して実行後に復元し、表示される前回のハイスコアをゼロにし、`requestGameDataSaveToFile` を無動作にします。これは `AutoPlayPatch`/`JudgePerfectPatch` ではなく自身の `BlockSave` 設定キー（`CustomKeySettings.BlockSave`、**デフォルト `true`**）で制御されるため、両方のチートがオフでも記録ブロックはオンのまま維持され、`BlockSave=0` を同時に設定せずにチートをオンにしてもセーブファイルには一切届きません；
- `RecordBlockPatch` は `sceneInitParam.musicData.id` を直接読む代わりに、プレイされた `MusicID` を自身で解決します（`CustomAssetManager.IsCustomChartSelected()` + `AlbumManager.GetCurrentMusicID()`）。これにより、スナップショット/復元処理が（上記の借り物テンプレート曲修正のために同じフィールドを書き換える）`ResultSceneUpdaterPatch.InitializePreFadePrefix` との Harmony prefix 実行順に依存しなくなります。

セーブブロックの範囲（2026-10-08 更新、A1/A2）：
`requestGameDataSaveToFile` はゲームの唯一のセーブエントリポイントであり、`SavableGameData` は `optionData` も保持しています。`RecordBlockPatch.RequestSavePatch` がブロックを `RythmGameResultScene`（`IsResultScene()`）に限定しているため、オプションメニュー、ギャラリー、サウンドプレイヤー、およびブートシーンの初回セーブループ（`cBootSceneManageObject.coSaveInitializeGameData`）は通常通り保存され、リザルトシーンでのディスク書き込みだけがスキップされ、メモリ上の score/combo/playCount/badge フィールドは `InitializePreFadePatch` によって復元されます。[알려진_문제.md](알려진_문제.md) A1/A2 を参照してください。

削除リスク：

- `AutoPlayPatch`/`JudgePerfectPatch` の削除はチート機能だけを外します；他の 2 つを残したまま `RecordBlockPatch` を外す（または `BlockSave=0` にする）と、AutoPlay/判定強制されたリザルトが本物の自己ベストスコア/クリアバッジをセーブファイルに書き込んでしまいます。

### config.txt リロード（ゲーム再起動不要）

所有ファイル：

- `GRC2/Core/CustomKeySettings.cs`
- `GRC2/Core/SceneDetector.cs`

パッチするゲーム対象はありません — MOD 側の配管のみです。

目的：

- `savecustomkey/config.txt` は `OnInitializeMelon` で読み込まれ、その後 `SceneDetector.OnSceneWasLoaded` の先頭で `CustomKeySettings.Reload()` により読み直されるため、ファイルを編集するとゲーム再起動なしで **次のプレイから** 反映されます；
- **なぜタイマーや `createAllNote` ではなくシーンロードなのか**：すべての利用側がすでに `CustomKeySettings` プロパティをライブで（毎フレームまたは呼び出しごとに）読み取っているため、「いつ変更が反映されるか」を決めるのはプロパティがいつ再代入されるかだけです。シーンロードは定義上プレイ中ではなく、かつ `createAllNote` より十分前に走るため、曲開始時にラッチされる値（AutoPlay の `mIsCurrentAutoPlay` 強制、NoteSpeedChaos の倍率キャッシュリセット）も 1 プレイ遅れることがありません。代わりに `createAllNote` にパッチを当てると、すでにそのメソッドに載っている `AutoPlayPatch`/`NoteSpeedChaosPatch` の prefix とリロード prefix の実行順序が未定義になり（別々のパッチクラス間に `HarmonyPriority`/`HarmonyBefore` がないため）、まさにここで回避している「1 プレイ遅れ」バグを引き起こします；
- **`RythmGameResultScene` は除外されます**（`SceneDetector.ResultSceneName`）。`BlockSave` は `initializePreFade`/`requestGameDataSaveToFile` 上の `RecordBlockPatch` フックを通じて曲の *後* に効く唯一のキーです。リザルトシーンでリロードすると、プレイ中の編集がすでに終わったプレイに適用されてしまいます。スキップすることで、プレイ → リザルト → セーブのサイクル全体を通して `BlockSave` がプレイ進入時の値に固定されます；
- リトライもカバーされています：`cRythmGameManager.gui_requestRetry` は実際のシーン切り替えである `changeNextScene(SceneId.RythmGame_Fairy, …)` を通ります；
- `Reload()` はファイルの `LastWriteTimeUtc` が変わっていない場合は何もしませんし、`Load()` で見つかった `key=value` エントリが 0 個のときは以前の値を保持します — さもないとエディタの書き込み途中に空ファイルとして読まれ、静かにすべてがデフォルトへリセットされてしまいます（例：`AllPerfect` が `false` に反転）。また読み取り失敗でシーンルーティングが壊れないよう try/catch で囲まれています；
- `CustomKeySettings.PollFileChange()` は `OnUpdate` から 1 秒に 1 回実行されます（`SettingsPollIntervalSeconds`、一時停止中も刻むよう `Time.unscaledTime` 基準）。これは異なる書き込み時刻ごとに `설정 파일 변경 감지 - 다음 플레이부터 적용됩니다.` を **ログ出力するだけ** であり、値には一切触れません。

削除リスク：

- `Reload()` 呼び出しを外すと MOD は再起動時のみ設定が反映される挙動へ戻ります；`ResultSceneName` 除外を外すとプレイ中に行われた `BlockSave` 編集がその曲自身のリザルト/セーブに適用されてしまいます。

### カスタム BGA クロスフェード抑制

所有ファイル：

- `GRC2/Harmony/BgaCrossfadePatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cPlayMovieSceneManager.requestPlay`（postfix）

目的：

- `requestPlay` は `mBackGroundSceneInitParam.mvType == BackGroundMVType.GamePlay && mLoadMoviePathList.Count > 1` のとき常に `coUpdateMovieInARow()` を開始します。このコルーチンは現在のクリップが終了まで `mPreCrossFadeFrame`（40 フレーム、約 0.67 秒）以内になると *次の原本* クリップへ切り替え、しかも `BgaInjector` がカスタムクリップを `VideoPlayer` に入れた後も動き続けるため、カスタム BGA 曲が曲の最後で原本映像に戻ってしまっていました；
- postfix はそのコルーチンを止めて `mUpdateSwapCoroutine` をクリアしますが、`BgaInjector.IsInjected` が true のときだけ動作するため、原本 BGA を再生する曲には触れません。注入が `requestPlay` より *後* に完了した場合に備え、`BgaInjector` から直接 `BgaCrossfadePatch.TryStopSwapCoroutine` も呼ばれます。

削除リスク：

- カスタム BGA 曲が再生末尾の約 0.67 秒で原本クリップへ戻ります。

### 判定バー / ノーツ揺れ / ノーツ速度カオス（GameHud オーバーレイ）

所有ファイル：

- `GRC2/Core/GameHud.cs`
- `GRC2/Harmony/JudgmentBarPatch.cs`
- `GRC2/Harmony/NoteSwayPatch.cs`
- `GRC2/Harmony/NoteSpeedChaosPatch.cs`

パッチ対象ゲームメソッド：

- `IntiCreates.cNotecWorkBase.onJudgeMent`（判定バーのデータ元；`Priority.First` の Prefix が `JudgePerfectPatch` の Prefix によって `PERFECT` へ強制される前の実際の `judgeType` を記録し、Postfix が `subSample` とともにそれを転送します。MISS（原本は `subSample = 0` を渡す）はラベルのみ更新；Hold_Middle ノーツ、ホールド継続/終端判定（`cFairyHoldNoteWork.mIsJudgedFirst` がすでに立っている）、スライド開始（`cFairySlideNoteWork.mIsJudgedFirstNote` がまだ立っていない、`subSample = 0` の位置判定）はスキップ；スライド終端は 300～450ms の窓幅がバーよりはるかに大きいためラベルのみ更新します。タップ範囲はライブの `cFairyModeNotesManager.tap_*JudgeRange` フィールドから読み取ります）
- `IntiCreates.cNotecWorkBase.simulate`（NoteSway；基底実装のみ — スライド/フェアリーカーソルノーツおよびホールドノーツのタッチ後フェーズは独自の位置コードを持つため対象外です）
- `IntiCreates.cNotecWorkBase.getNoteSpeed`（NoteSpeedChaos；非 virtual の単一定義であるため 1 つのパッチで Touch/Flick/Hold/Hold_Middle/Slide/SlideGuide を網羅します）
- `IntiCreates.cFairyModeNotesManager.createAllNote`（上のノーツ配列差し替えと AutoPlay も所有；NoteSpeedChaosPatch は各曲で再ランダム化されるようここでノーツ別/レーン別の倍率キャッシュをクリアします）

目的：

- `GameHud` は `Canvas`/`Image` オブジェクトツリーを組むのではなく `MelonMod.OnGUI()`（IMGUI）で直接描画するため、数個のキャッシュ済み `Texture2D` 以外にシーンロードをまたいで生成/破棄するものがありません；
- 3 つの効果（判定バーマーカー、ノーツ揺れオフセット、ノーツ速度倍率）はすべて描画 — `mCurrentPos`/`getNoteSpeed()` 出力または IMGUI 描画呼び出し — にしか触れず、`perfectSample`/レーンフィールドには一切触れないため、判定結果を変えることは絶対にありません；
- `config.txt` キー：`EnableJudgmentBar`/`JudgmentBarVertical`/`JudgmentBarCapsule`/`JudgmentBarLeft`、`NoteSway`/`NoteSwayAmplitude`/`NoteSwaySpeed`/`NoteSwayDamping`/`NoteSwayDampingTime`、`NoteSpeedChaos`/`NoteSpeedChaosMin`/`NoteSpeedChaosMax`/`NoteSpeedChaosPerLane`。

削除リスク：

- 純粋に見た目のみであり、3 つのうちいずれを外してもその視覚効果だけが失われます。

計画中（未実装）：

- 判定バー風の **リアルタイム判定内訳カウンター**（PERFECT/GREAT/GOOD/BAD/MISS の累計カウント。`JudgmentBarPatch` がすでに `onJudgeMent` の Postfix から `judgeType` を取得しているのと同じ仕組みで更新）；
- 片側 3 個の矩形タッチ判定ゾーン（`cFairyJudgeCircleTouchAreas.mTouchRect`、`NoteSubLaneType.Lane_1/2/3`）の **ボックス別カスタマイズ** — [터치_판정_영역_시스템_분석.md](../systems/터치_판정_영역_시스템_분석.md) 参照。`cEditorVisualRect.Rect` は読み取りのたびに `RectTransform` から再計算されるため、将来のパッチは `mRect` ではなく `RectTransform` を移動/リサイズする必要があります。

### Steam および DLC バイパス

所有ファイル：

- `GRC2/Harmony/SteamApiHijacker.cs`

パッチ対象ゲームメソッド：

- `Steamworks.SteamAPI` 初期化/ライフサイクルメソッド：`SteamAPI.RestartAppIfNecessary`、`SteamAPI.Init`、`SteamAPI.RunCallbacks`、`SteamAPI.Shutdown`；
- `Steamworks.SteamApps.BIsDlcInstalled`、`Steamworks.SteamApps.GetCurrentGameLanguage`；
- `IntiCreates.Application.isDLCEnable`；
- `IntiCreates.sAddressableDirector` DLC チェック：`sAddressableDirector.isUsableDlc`、`sAddressableDirector.isNotYetPurchased`；
- `IntiCreates.cDlcDirector` 購入チェックおよび初期化：`cDlcDirector.IsNotYetPurchased`、`cDlcDirector.Initialize`。

目的：

- 既存の Steam フォールバックおよびローカル `DataAddon` マウント動作を維持する。
- `cDlcDirector.Initialize` postfix は `DataAddon/`（ゲームフォルダ `Application.dataPath/..` 相対、A6）配下のすべての数字フォルダをフルパス事前設定済みで `cDlcDirector.DlcList` に登録するため、ゲームの `coMount` がすでにマウント済みとして扱い、`coCheckDLC` がその `catalog.json` をロードします。

現在の動作（2026-10-08 / 2026-12-01 更新、A3/A4b）：`InitPostfix` は `false` を返す `SteamAPI.Init` をそのまま触らずに `SteamInitResult` のみを記録し、`SteamInitResult != true` のときは `RunCallbacks`/`Shutdown` をスキップし、`SteamInitResult != true`（`null` または `false`）のときは常に `GetCurrentGameLanguage` から OS カルチャ言語（`SteamLanguage.FromCulture`、例：`"koreana"`）を返します。[알려진_문제.md](알려진_문제.md) A3–A6 を参照してください。

削除リスク：

- Steam なしでの起動やローカル DLC アセットのマウントが動かなくなる可能性があります。

### BGA および BGM 同期

所有ファイル：

- `GRC2/Injectors/BgmBgaInjector.cs`
- `GRC2/Injectors/*`

実行時エントリ：

- `BgmBgaInjector.StartInjection()`
- `BgmBgaInjector.StopInjection()`

目的：

- カスタム動画および音声アセットを読み込む；
- プレイシーンでのみ注入を開始する；
- 現在の BGM 時刻と BGA 再生を同期する。

削除リスク：

- カスタム動画が再生されないか、音声と映像がずれる可能性があります。

## レビュー候補

過去の 2026-09-28 高リスクレビュー候補（A1、A3、H4、H13）および 2026-10-04 項目（C1、H1、H14）はすべて解決され、[알려진_문제.md](알려진_문제.md) で追跡されています：

- 2026-10-08 修正：`RecordBlockPatch.RequestSavePatch` を `RythmGameResultScene` に限定（A1/A2）；`SteamApiHijacker.InitPostfix` が起動を止めずに `false` 結果を保持（A3）；`SceneDetector.InitializeHarmony` が `PatchAll` 失敗時にクラス別パッチへフォールバック（H4）；Space/Esc 一時停止ハンドラがゲームロックを迂回せず `manager.requestPause()` に委譲（H13）。
- 2026-10-04 修正：`BgmBgaInjector` が直前アルバムの BGA/BGM パスを保持しないように（C1）；`NoteArrayHooks` が選曲オプションプレビューへ注入しないように（H1）；`getIsUsableMusicID` postfix がギャラリーへ漏れないように（H14）。
- 残っている有効項目：リザルトシーン CJK `□` 診断（`ResultScreenDiagnostics`、今後の整理で `VerboseLog` 制御予定；[알려진_문제.md](알려진_문제.md) L2 参照）。

## Removed Diagnostic Code（削除された診断コード）

以下の名前はアーカイブドキュメントにまだ登場する可能性がありますが、現在のソース基準線には含まれていません：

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
- `SteamApiHijacker.CoCheckDLCPostfix` およびその `sAddressableDirector.coCheckDLC` パッチ（2026-08-09 削除；ログ出力のみで、コルーチン本体実行前に発火していた）
- `BgmInjectorHooks`（2026-08-09 削除；`BgmGameEndMonitor` に統合）
- `BgmLoader.TrySetClipName`（2026-08-09 削除；`AudioClip` に `m_Name` フィールドがないためリフレクション検索が常に null だった）
- `Helpers/SteamManifestLocker`（2026-06-06 `a1bff38` で削除；Steam アップデートを止めるため起動時に `appmanifest_2585040.acf` を読み取り専用にしていた。代替はないためマニフェストは現在書き込み可能）

## クリーンアップログ

### 2026-12-02（カスタム曲フィルター、v0.8.10 以降）

- `CustomSeriesFilterPatch` を追加（フック 2 個、パッチ済みメソッド 44 → 46）。`hwa` コピーでのインゲーム確認：シリーズ行の右端にボタンが表示され、押すとカスタムトグルのみ点灯し、閉じるとカスタム曲のみ表示され（フィルターラベル `유`）、再度開くと点灯が維持され、`미지정`（未指定）を選ぶと全リストに戻ります。キーボードナビゲーションは配線しましたがゲーム内では押していません。

### 2026-12-02（パッチ形式統一、v0.8.10 以降）

- すべての Harmony パッチが `Prefix`/`Postfix`/`Finalizer` メソッドを持つネストされた `private static class <TargetMethod>Patch` になりました；最上位クラスはもはや `[HarmonyPatch]` を持ちません。変換済み：`ArtWorkPatch`、`AudioClipPatch`（`noticeChangedMusic`）、`BgaCrossfadePatch`、`JudgePerfectPatch`、`JudgmentBarPatch`、`MusicScrollViewHooks`、`NoteArrayHooks`、`NoteSwayPatch`、`ResultSceneUpdaterPatch`（`initializePreFade`）、`SongTitleMarqueePatch`、`BgmGameEndMonitor`。フック対象、優先度、動作は不変です；`GRC2.Tests/PatchConventionTests` がこのルールを強制します。
- Build `13530823` の新しい ilspycmd 11.2 ダンプに対して検証済み：29 個の `Assembly-CSharp` 対象すべてが単一オーバーロードで存在し、注入パラメータ名も一致します。`JudgePerfectPatch` コメントを訂正（`cFairyHoldMiddleNoteWork` は初回判定時のみ base を呼び、`cOptionLanePreviewNoteWork` は空のプレビューオーバーライド）。

### 2026-12-02（18～21 次監査、v0.8.7–v0.8.10）

- **v0.8.7（18 次）：** `BgmBgaInjector.StartInjection` が常に前回の注入を停止しアートワークキャッシュをリセット；`BgaInjector` に `MaxEmptySearchCount = 10` 枯渇を追加；`BgaBgmSyncManager` が遅延 `AudioSource` を許容し、準備済み `VideoPlayer` インスタンスを保持し、プレイヤー破棄時に自己クリーンアップ；`BgmLoader` が長さ・サンプル 0 のクリップを拒否；`BgmFinishTimePolicy` がクランプ済み `endSample` を維持；`BgmGameEndMonitor` が `BgmInjector.IsExhausted` 時に待機ループを抜け `lastNoteTime` を再計算；`CustomAssetManager` / `ArtworkUpdater` / `PlaySceneArtworkInjector` が世代・シーンごとに古いリクエストをキャンセル；`TextMarquee` が既存の `RectMask2D` を保持；`AlbumManager` がルートキー `":root"` を分離し末尾セパレータをトリム；`GameHud.Reset()` がリトライをまたいでバー状態をクリア。
- **v0.8.8（19 次）：** `BmsParser` が `WavKeyRegex` を 16 進数（`[0-9A-Fa-f]{2,3}`）に制限、アトミックグループで `#BPM :` / 空ヘッダのバックトラックを防止、`240f / bpm` オーバーフローと `\r` 32KB ヘッダ境界をガード、`tick <= 0f -> 0f` を正規化；`SongInfoParser` にアトミックグループと静的セパレータを追加；`BmsNoteConverter` / `BmsSummaryPrinter` が連結された `EndNote` 参照を尊重し重複する 2 周目訪問をスキップ；`HoldNoteProcessor` / `FairyNoteProcessor` がクロージャ・LINQ アロケーションを除去し `NaN`/`Infinity` をガード。
- **v0.8.9（20 次）：** `GameCompatibility` が契約/MVID 型を名前で遅延解決（単一型 SPOF を除去）、static/null の `FieldContracts` を拒否、`!IsReliable` スキャンをカウント；`ModReferenceScanner` が `CountedTokens` を統合し `BrokenTypes` 呼び出し元を伝播；`GameFlowHooks` が `.cctor` を隔離するため `PreMusicArtworkImageRef` を `PreMusicStartWindowOpenedPatch` へ移動；`SceneDetector` が初期初期化を `try/catch` で囲み `[MethodImpl(NoInlining)]` で `TextPatch`/`JudgmentBarPatch`/`NoteSpeedChaosPatch`/`AudioClipPatch` ブリッジを隔離；`ModLog.VerboseOverride` を `[ThreadStatic]` 化；`GameCompatibilityTests`（動的 enum 走査、`TargetMethod(s)` 引数、`__instance`/`___field`、`CharacterNames`）と `SourceRulesTests` ルールを拡充。
- **v0.8.10（21 次）：** `check_game_version.ps1`、`release.ps1`、`build_*.bat`、`test_debug.bat`、`CsSymbolTool`、`cs_outline.py`、`method_length_scan.py`、および `DocsLinksAndNullGuardsTests` のマークダウンリンク抽出を堅牢化；アーカイブ以外のすべてのドキュメントを同期。

### 2026-12-02（17 次監査、v0.8.6）

- `AudioClipPatch` / `PreviewAudioManager`：カスタム曲で選曲画面に入り直したときにプレビュー/アートワーク/選択状態が同期されるよう `initalizeForFirstScreen` postfix を追加；`coChangePreviewBGM` 前に null `clip` の `AudioSource` をクリア；`<0.12s` の高速切り替えで止まったプレビューを再開するため `WasPlaying` を追跡；`MuteSource` 内のプール済み `AudioSource` 再利用をガード。
- `GameFlowHooks` / `TextPatch` / `SceneDetector`：`lastPlayedMusicID` 保存後にカスタム状態をクリアする `backToPreScreen` postfix を追加；`TextPatch.SetTextPrefix` を `IsCustomChartSelected()` でガード；単独の `PlayMovieScene`（`MoviePlayer_MovieSelect`）をゲームプレイ注入から隔離；`PreMusicStartWindowOpenedPatch` の対象を `updateDispParam` へ変更。
- `ResultSceneUpdaterPatch` / `RecordBlockPatch`：`coLoadAssets` prefix でテンプレート `MusicID` を復元し、`initializePreFade` の復元（テンプレート ID と 4 つのセーブフィールド）を `[HarmonyFinalizer]` へ移動。
- `MusicScrollViewHooks` / ホットフック：日本語タイトルソートのため `songTitleRubyDirect` を保持；`JudgmentBarPatch` に `IsPlayScene()` ガードを追加；`NoteSpeedChaosPatch` / `NoteSwayPatch` を `ReferenceEquals` へ切り替え。

### 2026-12-01（14～16 次監査、v0.8.3–v0.8.5）

- `ResultSceneUpdaterPatch.InitializePreFadePrefix/Postfix`：リトライ時に有効な Addressables キーを読み込めるよう `initializePreFade` 後に借りたテンプレート `MusicID` を復元。
- `GameFlowHooks.CoOpenPreMusicStartWindowPrefix/Postfix`：リズムゲームを起動せず開始前ポップアップがキャンセルされたときに `mCurentMusicId` を復元。
- `BgmGameEndMonitor` / `BgmFinishTimePolicy` / `BgmLoader` / `BgmBgaInjector`：到達可能なオーディオ長の内側（`SafetyMarginSamples = 12000`）へフェードサンプルをクランプし、BGA 準備より先に BGM 注入を開始し、プレゲームカード中の早期 `requestPlayAudio()` を回避。
- `AudioClipPatch` / `PreviewAudioManager`：BGM なしカスタム曲へ切り替えたときに `CustomBgmPlayer` を整理し、復元時に再利用されたプール済み `AudioSource` スロットをガード。
- `GameCompatibility` / `SceneDetector` / `PauseInputHelper`：`.cctor` 外で契約配列を遅延初期化し、`LogStartupReport` ステップを隔離し、`PauseInputHelper` を `MelonMod` エントリポイントから分離し、Harmony/互換性ログの前に `CustomKeySettings` を初期化し、`FairyNoteEditorLoader.MusicData` フェード/オフセットフィールドを登録（フィールド契約合計 51 個）。
- `SteamApiHijacker.GetCurrentGameLanguagePatch`：`SteamInitResult != true` のときは常にフォールバック。
- `TextPatch`：アルバム/ID ごとに解決済み原本タイトルをキャッシュし、短い HUD 数値更新をスキップ。

### 2026-11-25 ～ 2026-11-30（3～13 次監査、v0.7.2–v0.8.2）

- **v0.7.2（3 次）：** BGA 同期カクつき修正（`BgaSyncPolicy`）、`[0-9]` 正規表現ルール（`SourceRulesTests`）、リザルト画面 1 回限り `□` 診断（`ResultScreenDiagnostics`）。
- **v0.7.3（4 次）：** 起動時シーン名検証（`GameSceneNames`）、スロットリングされた警告ログ（`ModLog.WarningThrottled`）、BMS LRU キャッシュ上限（`MaxCachedBmsFiles = 8`）。
- **v0.7.4（5 次）：** オフライン韓国語 Steam 言語 `"koreana"`（`SteamLanguage`）、変わらない `AlbumsVersion` をまたぐ `MusicScrollViewHooks` 楽曲リスト再利用、プレビューキャッシュ LRU、UTF-8 警告（`TextFileDecoder`）。
- **v0.7.5（6 次）：** アートワーク LRU（`RecentKeys`）、BGA 待機ループのアロケーション除去、シングルパス `ChooseBgmFile`。
- **v0.7.6–v0.7.8（7～9 次）：** `TurnDirection`/`NoteSize`/`PlayerMusicPlayData`/`soRythmGameMusicDataMap.MusicData` 契約；`cRythmGameResultSceneUpdater` 生存期間チェック；`BmsParser` チャンネル 02 可変小節長サポートとノーツソート保証。
- **v0.7.9–v0.8.0（10～11 次）：** BMS `#TITLE`/`#ARTIST` ヘッダフォールバック；`ModReferenceScanner` IL 検証＆`PatchTypesOneByOne` 隔離（R12/R13）；`StableSort` リグレッション修正（P34）；`RecordBlockPatch` 配列チェック（R14）。
- **v0.8.1–v0.8.2（12～13 次）：** ネイティブ `AudioClip`/`Sprite`/`Texture2D` リーク修正、`PreviewAudioManager` `_monitorVersion`、`ModReferenceScanner` `LocalType`/`CatchType`＆`BrokenTypes`（R15）、全 `NoteCreateData` 契約（R16、46 フィールド / 31 定数）、`TextPatch` テンプレート検索＆二重置換ガード、`CustomAssetManager.TryGetCustomArtwork` 副作用除去、O(N) `EndNoteTimeLookup`、および `TextPatch` 高速パス条件順序付け。

### 2026-11-24（第 2 次監査、v0.7.1）

- フックの追加・削除・変更なし。
- 起動レポートがロードされた MelonLoader アセンブリバージョンと `Application.unityVersion` も `GameCompatibility.TestedMelonLoaderVersion` / `TestedUnityVersion` と比較（既知の問題 R4）；`tools/check_game_version.ps1` も DLL から同様に比較。
- `PlaySceneArtworkInjector` は名前ベース `"ArtWork"` 画像検索で何も見つからないときにシーンごとに 1 回ログ出力（R3）。
- パーサー側のみ：`BpmTimeline` による BPM 変更タイミング（P8）と ordinal 文字列比較（P14、`SourceRulesTests` で強制）。

### 2026-11-23（全面監査：アップデート耐性とボトルネック）

- フック対象の追加・削除なし。パッチ本体のみ例外を投げる代わりに縮退するよう変更：`AutoPlayPatch`（`createAllNote` prefix、try なし — `mIsCurrentAutoPlay` 欠落で楽曲ロードが壊れていた）、`ArtworkUpdater.FindArtworkInstance`（現在は `FindObjectOfType` フォールバックに到達）、`PreviewAudioManager.GetUpdaterSources`、`NoteArrayHooks`（変換前に `mFairyNoteCreateDataArray` をチェックし HUD 警告を表示）、`ResultSceneUpdaterPatch.WaitAndApplyArtwork`。ルール：try なしパッチメソッド、毎フレーム/毎ノーツ経路、およびフォールバック経路が続く箇所ではインデクサの前に `LazyFieldRef.IsAvailable` を確認する（既知の問題 R2）。
- 起動レポートでフック失敗を問題としてカウント（`[호환성] 훅 적용 실패: …`、既知の問題 R1）。
- `ModLog.Verbose($"...")` が補間文字列ハンドラ（`VerboseLogHandler`、`LangVersion` 10.0）にバインド：`VerboseLog=0` のときはメッセージが一切構築されない（P10）。`CustomAssetManager.IsSceneWhereInjectionDisallowed` / `RecordBlockPatch` は `ActiveSceneName`（シーンハンドルごとにキャッシュ、P11）を通じてアクティブシーン名を読む。
- `MelonLoader.HarmonyDontPatchAll`（同日、v0.7.0）：MelonLoader が MOD のパッチを自動適用しなくなり、各フックが 1 回だけ実行される（P4）。

### 2026-11-20（実行時に定数契約を読み取る）

- フックの追加・削除・変更なし。
- `GameCompatibility.ConstantContracts` が各ゲーム enum メンバー / `const` を **実行時に名前で** 読み取るように（`RuntimeEnumValue`、`RuntimeConstValue`）。これ以前はチェックが `(int)MusicID.SAVEABLE_ID_END` をリテラルと比較しており、C# コンパイラが両方をインライン化するため配布済み DLL ではゲーム値の変化を絶対に検知できなかった。
- 契約リストがノーツ変換器と判定パッチが使うすべてのゲーム enum メンバーを網羅（`NoteTypeId`、`NoteDirectionIndex`、`NoteSubLaneType`、`NoteLaneLeftRight`、`JudgeType`、`MusicID`；26 エントリ）。ソースに未記載のメンバーを使うと `ConstantContracts_CoverEveryGameEnumMemberInSource` が失敗する。
- `CustomMusicIdRegistry.End` / `Start` は実行時に `UNIQUE_TOP` / `SAVEABLE_ID_END` を読むため、カスタム範囲はゲームに追従する。
- 起動レポートはカスタム MusicID 開始番号が `TestedCustomMusicIdStart`（54）と異なるとき、すなわち公式曲が追加されてカスタム ID（とその `BlockSave=0` 記録）がずれたときに警告する。
- `tools/check_game_version.ps1` はゲームを起動せずにインストール済みビルド ID / MVID を `GameCompatibility` と比較し、`test_debug.bat` はテスト前にそれを実行する（警告のみ）。

### 2026-11-18（メモリ上 MusicID 割り当て、セーブ進行状況リンク、タイトルスクロール）

- 外部 MusicID マップの永続化（`UserData/GRC2/musicid_map.txt`、`savecustomkey/musicid_map.txt`、および `UserData/MelonPreferences.cfg` 内の `[GRC2_MusicID]`）を削除；残存ファイルや設定セクションは起動時に削除され、ID は純粋にメモリ上で割り当てられる（`_sessionMap` が 1 回の起動内のライブ `hwa` 再スキャンをまたいで ID を安定維持）。
- `MusicScrollViewHooks.ApplyPerSongProgress` が空配列で上書きする代わりに各カスタム項目の `highScoreArray` と `clearBadgeArray` を `playerMusicData[customId]` にリンクするように。
- `CustomAssetManager` が画像ファイルの更新時刻変化時にキャッシュ済みアートワークを無効化；`AlbumManager.GetAlbumKey` が `hwa` ルートと `hwa` という名前のサブフォルダを区別（I4）；`SceneDetector.OnInitializeMelon` がアセットスキャンフェーズをラップし非致命的エラーでも `_isInitialized` が true に反転するように（H12）；`GameCompatibility.ConstantContracts` が `SAVEABLE_ID_END`、`UNIQUE_TOP`、`defaultFrequency` をチェック。
- 選曲バー上の長い曲タイトルのスクロールを追加（`SongTitleMarqueePatch`）。

### 2026-11-16（アップデート耐性）

`GameCompatibility` / `SteamBuildInfo`（`GRC2/Core`）を追加：インストール済み Steam ビルド ID と `Assembly-CSharp` MVID を検証済みのものと比較し、MOD が名前で読むすべてのフィールド（`FieldContracts`）をチェックする読み取り専用起動レポート（`[호환성]` ログ行）。フックの追加・削除・変更なし。`SceneDetector` はパッチされたゲームメソッド数もログ出力するようになり、`mPauseMenuWork` を遅延解決してリネームされたフィールドがエントリポイントクラスを中断できないようにした。`GameCompatibilityTests` は参照ゲーム DLL に対してフィールドとパッチ対象チェックをオフラインで再実行する。`업데이트_대응_가이드.md` を参照。

### 2026-10-09（ドキュメント更新）

ドキュメントのみのパス；ソース変更なし。コードと一致しなくなっていた記述を訂正：テストプロジェクトは `GRC2.sln` に入り（2026-10-08）、`GRC2.csproj` に `<Compile Include>` リストがないため新規 `.cs` ファイルは csproj 登録不要、`test_debug.bat` がテストを実行、`PatchAll` 失敗はクラス別パッチへフォールバック（H4）、既知の問題ヘッダは何も変更されていないとは言わなくなった。

### 2026-10-08（クレジットテキスト）

`CreditTextPatch`（上の「クレジットテキスト」参照）と 6 つの `info.txt` クレジットキー（作詞、作曲、編曲、譜面、CD、ゲーム）を追加；`작곡가`/`composer` は `Artist` ではなく `Composer` を埋めるように。ビルド：警告 0；テスト：103 合格（`SongInfoParserTests` に新規 31）。ゲームの HarmonyX 2.10.2 でインストール済み `Assembly-CSharp` に対して Unity 外で検証済み：7 つのゲッターと `requestSetMusicData(bool isInstant, MusicID musicID)` が解決し、HarmonyX が 7 つの構造体メソッドにパッチを当て、ゲッターはパネルスコープ内とプレイコンテキストでアルバム値を返しそれ以外は原本へフォールスルーし、スコープは実際の `requestSetMusicData` 内部で開き正常リターンおよび例外（そのまま伝播）の両方の後に閉じる。インゲーム確認はまだ。

### 2026-10-04（検証済み修正）

`Decompiled/`、ログ、テストで確認された問題のみ変更（ビルド：警告 0；テスト：71 合格、新規 16）。リフレクションでインストール済みゲーム DLL に対して確認：36 個の `[HarmonyPatch]` 対象すべてがあいまいさなく解決、39 個の prefix/postfix/finalizer メソッドすべてが対象の引数名と型に一致、51 個の静的初期化子（すべての `FieldRefAccess` 含む）すべてが実行、新しいゲートロジックと `void` finalizer がドキュメント通り動作（`PatchAll` 自体は Unity 外では実行不可：内部呼び出しを含むメソッドへのパッチは `ECall methods must be packaged into a system module` を投げる）。

- H1：`NoteArrayHooks.TryInjectBmsNotes` は `BgmBgaInjector.IsPlayScene()` でない限りリターン — 選曲オプションプレビューは自身のサンプルノーツを維持。
- H14：`getIsUsableMusicID` postfix が prefix/finalizer ペア（この MOD 初の `[HarmonyFinalizer]`）を通じて `initializePreDataLoad` にゲートされ、ギャラリーの記録/統計画面がカスタム ID を曲として見なくなる。
- C1：BGA/BGM 注入ループが `null` を含む現在のアルバムのパスに従うため、BGA/BGM のないアルバムに他アルバムのファイルが入らなくなる。これにより `BgmBgaInjector.Initialize`（その値は最初のループティック後二度と読まれなかった）がデッドコードになったため、`SceneDetector` からの呼び出しごと削除し、前回の整理でそれ専用に追加された `AlbumManager.PickBgmFile` もインラインに戻した。
- G：`BgmLoader` がプレビュープレイヤーと同様に `new Uri(...).AbsoluteUri` で URL を構築。`BgaInjector` の `VideoPlayer.url` は、`VideoPlayer` がパーセントエンコード URL を受け付けるか未検証のため不変。
- E2：`BmsParser.TryParseBpm`（インバリアントカルチャ、非数値・<= 0・無限大を拒否）；不正な BPM 行は譜面を失敗させる代わりに警告を出してスキップ。
- 意図的に変更せず：Space/Esc 一時停止ハンドラ（H13、インゲーム検証要）、`BlockSave`/`AllPerfect` デフォルト値と Steam フォールバック（方針決定）、`PatchAll` クラス別隔離（H4、Harmony 失敗動作未検証）。

### 2026-09-29（構造整理）

重複コードおよびデッドコードの動作保持クリーンアップ（ビルド：警告 0；テスト：55 合格、うち 23 個は共有ヘルパーの新規特性テスト）。フック、フック対象、パッチ動作の変更なし。

- 重複除去：キャラクター名エイリアス → `Helpers/CharacterNames.cs`（旧 `AlbumManager.NormalizeArtistId` + `MusicScrollViewHooks.NormalizeCharacterName`）；難易度キー → `SongInfo.DifficultyKeys`；ホールド/フェアリーマッチング許容誤差 → `NoteProcessorHelper.CalculateTimeTolerance`；判定バーの 48000 → `NoteSampleTime.SampleRate`；パス正規化 → `Helpers/PathHelper.cs`；BGM 選択ルール（ogg 優先）→ `AlbumManager.PickBgmFile`；`BgmBgaInjector.Initialize` はフォルダを再スキャンする代わりに `AlbumManager` のルートアルバムを再利用（初期値は以前と同じため、`알려진_문제.ja.md` C1 の古いパス問題は不変）。（2026-10-04 に置換：C1 修正に伴い `Initialize` と `PickBgmFile` は再び削除 — 上のエントリ参照。）
- 無関係なクラスを保持していた単一ファイルを分割：`ArtworkUpdater.cs`、`BgmSearcher.cs`、`ArtworkImageFinder.cs`、`NoteFieldInitializer.cs`、`SongInfo.cs`（名前空間は同じ）。`BgmFinishTimeManager` は意図的に `BgmGameEndMonitor.cs` に留まる（状態共有、上記参照）。
- デッドコード削除：`PlaySceneArtworkInjector.TryInjectArtworkImmediately`（常に `false` を返していた；現 void `ApplyArtworkImmediately`）、`BmsNoteConverter` の一度も有効化されない `EnableDetailedHoldNoteLogging` ブロックとその 2 つのヘルパー、`BmsParser.EnableBpmLogging`、`BgmInjector.LogShown`、`BgaInjector` の未使用ローカル変数、`BgmBgaInjector.StartInjection` の無意味な代入、`FairyNoteProcessor` の空 `catch`、`GameHud.ReportJudgment` の未使用 `judgeType` 引数。
- `GRC2.csproj` に 7 つの新規ソースファイルを記載（`EnableDefaultCompileItems` は引き続き `false`）。
- 変更せず放置：`BmsNote → NoteCreateData` 逆マッピング再設計（インゲーム検証要）、`RegisterArtistFirstSong` の二重登録、`BgaBgmSyncManager` ログタグ、`NoteSpeedChaosPatch` のタプルキー辞書。[알려진_문제.md](알려진_문제.md) H10 参照。

### 2026-09-29（ドキュメント整理パス）

ドキュメントのみのパス；ソース変更なし。

- `GRC2/`、`GRC2.Tests/`、ビルドスクリプト、ドキュメントを全面再読。[알려진_문제.md](알려진_문제.md) に H 節（新規発見事項と修正方針）および古い項目への修正方針を追加。
- 上記の AutoPlay/AllPerfect デフォルト説明を訂正（生成された `config.txt` は `AllPerfect=1`）。
- `createAllNote` が選曲オプションプレビューでも発火することをドキュメント化。
- 検証してそのまま維持：パッチは 2 回適用 **されていない**（選択ごとのフックログは 1 回出る）；`NoteSwayPatch` は `cNotecWorkBase.simulate` が毎フレーム `localPosition` を再代入するため（`Decompiled/IntiCreates/cNotecWorkBase.cs:213`）x オフセットが累積しない。
- `GRC 리드미/README.md` にあった変更履歴を [정리_이력.md](정리_이력.md) へ移動；4 つのアーカイブドキュメントに欠けていた `[보관]` バナーを追加。

### 2026-09-28

ドキュメントのみのパス；ソース変更なし。

- 現行ソースと `Decompiled/` に照らして `systems/`、`bms/`、`architecture/`、および大半の `maintenance/` ドキュメントを書き直し；以前は削除されたリフレクション層（`FieldAccessHelper`、`NoteConstructorHelper`、`GameTypeLoader`、`SceneHandler`、`CoOpenPrefix`、`PatchApplier`、…）を説明していた。
- 歴史的ドキュメント 4 つを `archive/` へ移動：リフレクションガイドと 3 つの性能レポート。
- ここに `OnUpdate`/`OnGUI` エントリポイント、セーブブロック範囲、Steam/DLC 環境メモ、および削除済みリストへの `SteamManifestLocker` を追加。
- レビューで見つかった問題をまとめた [알려진_문제.md](알려진_문제.md) を追加。

### 2026-08-09

`Decompiled/` に対するフック表面全体の監査、およびそこから生じた構造整理。

正しく検証して維持：文字列指定の 21 個のパッチ対象すべてがオーバーロードのあいまいさなく存在し、17 個の `AccessTools.FieldRefAccess` フィールド名 *および* 型が一致し、MOD が名前を挙げているすべてのゲーム enum メンバーが存在する。ビルドは実際の `Assembly-CSharp.dll` に対して警告 0 で解決するため、手作業確認が必要だったのは文字列キーの検索だけだった。

正確性の修正：

- 実際にゲームへ渡る配列に対する最終チェック `BmsNoteConverter.CheckIncompleteConnectedNotes` を追加。`createNote` は `NoteTypeId.Fairy` と `NoteTypeId.Hold` について `connectNodeDataArray[0]` を null チェックなしで読んでおり、既存の `CheckMissingEndNotes` は `Duration > 0` でフィルタリングした *BMS* ノーツ上で動くため、1A/1B パートナーのないフェアリー開始（11-18）は `Duration == 0` のままチェックを素通りし、null の `connectNodeDataArray` を持ったままゲームへ到達していた — `createAllNote` 内で確実に `NullReferenceException` になる。`HoldNoteProcessor`/`FairyNoteProcessor` 内のマッチング失敗でも同じ状態になり得た。現在は問題ノーツを列挙したログとともに注入がキャンセルされる（原本譜面が再生される）。
- `Helpers/NoteSampleTime.cs` にサンプル/秒変換を統一。`NoteCreateDataBuilder` は切り捨て（`(int)`）だった一方プロセッサは丸め（`Math.Round(AwayFromZero)`）だったため同じ瞬間が 1 サンプルずれ得た。プロセッサの ±2 サンプル検索がそれを吸収していた。
- `BgmLoader.TrySetClipName` は恒久的な無動作だった：`AudioClip` には `m_Name` フィールドがない（`UnityEngine.Object` は `m_CachedPtr` のみ宣言し、`name` は extern プロパティ）ためリフレクション検索が常に null を返し、`nameField?.SetValue` が黙って何もしなかった。`CustomBgmPlayer` がすでに使っていた `audioClip.name =` に置き換え。
- `sAddressableDirector.coCheckDLC` postfix を削除。「`실행 완료됨`」とログに出すだけであり、対象が `IEnumerator` を返すため postfix はコルーチン本体が走る前、列挙子が *生成されたとき* に発火していた — メッセージが誤りであり、他に依存するものもなかった。
- `TextPatch` のデッドな `if (currentScene != null)` ガード（`SceneManager.GetActiveScene()` は構造体を返す）および `TextPatch`/`ArtWorkPatch` の未使用 `object __instance` 引数を削除。これら 3 つが、2026-07-26 エントリの「すべてのパッチメソッドは `__instance` を具象ゲーム型として受け取る」という記述（書かれた通りには真でなかった）の例外だった。

構造整理（動作変更なし）：

- `partial` を使っていた 7 つのクラスすべてから `partial` を除去。どれも複数ファイルにまたがっていなかった — 27 個のクラス宣言ブロックが 7 個に統合（`AlbumManager` 6→1、`SceneDetector` 5→1、`BmsNoteConverter`/`HoldNoteProcessor`/`BgaBgmSyncManager` 4→1、`NoteCreateDataBuilder`/`FairyNoteProcessor` 2→1）。古いブロックがセクションコメントを持っていた箇所には `#region` マーカーを残した。これはクラスヘッダを統合せずファイルを連結した 2026-07-21 ファイル統合の名残だった。
- 9 個の `AlbumManager` MusicID API の型を `object` ではなく `soRythmGameMusicDataMap.MusicID`（「マッピングなし」が実在する応答である箇所は nullable）へ変更。これによりボクシングと呼び出し側の 6 つの防御的 `is soRythmGameMusicDataMap.MusicID x` キャストが消え、裏の辞書が非ボクシング enum 比較器を使うようになった。
- 独自の名前空間を持たない 8 つの単一ファイルフォルダを平坦化：`Core/{Album,Assets,CustomKey,Hud,Scene}` -> `Core/`、および `Injectors/{Bga,Bgm,GameEnd,Shared}` -> `Injectors/`。`Core/Hud` は 5 つのうち独自の名前空間（`GRC2.Core.Hud`）を持つ唯一のものだったが、`GameHud` は今や仲間とともに `GRC2.Core` に置かれている。
- `Harmony/Handlers/` と `Harmony/Hooks/` を `Harmony/`（名前空間 `GRC2.Harmony`）へ統合。コード上 2 つを分けるものはなく — 両方とも `[HarmonyPatch]` クラスを保持していた。`SteamApiHijacker.cs`（11 パッチ）も `Helpers/` からここへ移動。
- 1 つのメソッドを保持するためだけに存在していた単一対象 `[HarmonyPatch]` ラッパークラス 2 つを廃止：`BgmInjectorHooks`（現在は `BgmGameEndMonitor` 自体に `[HarmonyPatch]`）と `BgaCrossfadePatch.RequestPlayPatch`。1 つのクラスが複数対象にパッチを当てる箇所では引き続きネストラッパーを使用。

ドキュメント化のみ（変更せず）：

- `BgmGameEndMonitor` は `Harmony/` へ移さず自身の `coMonitorGameEnd` パッチを保持。同じファイル内の `BgmFinishTimeManager` と状態を共有しているため。
- `Builders/`、`Converters/`、`Processors/` は 1 つの BMS→`NoteCreateData` パイプラインに対する 3 つの名前空間のまま残す。少なくともフォルダと名前空間が一致しており、それは平坦化したフォルダに欠けていた性質だった。

### 2026-05-12

- 無動作の `FairyModeNotesManagerPatcher` 登録とソースファイルを削除。
- `NoteArrayHooks` を実際に BMS データを注入する 2 つのノーツ配列フックに縮小。
- `createNote`、`addFairyNoteCreateDataArray`、`updateFromSample` に対する無動作のノーツ配列フック登録を削除。
- BGA 終了と一時停止/停止メソッドに無動作 prefix で広範にパッチを当てていた `HarmonyHookManager` を削除。
- 未使用の診断用 `BgaVideoHooks` を削除。
- 開発専用の検査/ダンプヘルパーを削除：`AssemblySearcher`、`GameTypeInspector`、`GameFlowDebugger`、`MusicInjectionDebugger`、`NoteArrayJsonDumper`、`ProcessorDebugHarness`。
- `NoteArrayHooks.Initialize` から未使用の `hwaFolderPath` と `debugMode` 引数を削除して簡素化。
- 無効化されていた楽曲スクロールのソート/フィルター/更新/セル取得ログフックを削除。
- `CharactorLoadPatcher` を `AudioClipPatcher` がまだ使っていた動的 prefix ファクトリのみに縮小。

### 2026-07-21

- すべての partial class ファイル群をクラスごとに 1 ファイルへ統合し、空の `NoteArrayHooks.MusicDataAdjust.cs` を削除。
- 単一クラスフォルダを平坦化（`Hooks/GameFlow/`、`Hooks/MusicScrollView/`、`Hooks/NoteArray/`、`Handlers/PreviewAudio/`、および `Harmony/` 外の同様フォルダ）。
- 6 つの `Harmony/Registration/*Patcher.cs` ファイルを `Harmony/Registration/Patchers.cs` に統合；クラス名とフック動作は不変。

### 2026-07-26

- 500 行を超えるフック中心ソースファイルをすべてその閾値以下に削減。
- ゲームの通常のフィルタリングとソートが引き続き動くよう、楽曲リスト注入をデフォルトリスト postfix へ移動。
- 未登録、ログ出力のみ、無動作の選択/BGM フックを削除。
- ゲーム終了 prefix 上書きを、元の曲終了フローを維持する postfix コルーチンラッパーに置き換え。
- 到達不能なキャラクター読み込み/タイトル/カスタム譜面ヘルパーおよび古い BGM 診断ヘルパー群を削除。
- コピーなしの直接 `Assembly-CSharp.dll` プロジェクト参照を追加。
- 遅延リフレクション登録とすべての手動 `Harmony.Patch(...)` 呼び出しを、`[HarmonyPatch]` 宣言と起動時の `PatchAll()` 1 回に置き換え。
- `Harmony/Registration/Patchers.cs` と `Injectors/PatchApplier.cs` を削除。
- 無効な `cFairyModeNotesManager.loadFairyNoteDatasJsonToArray` 対象を削除；そのメソッドは `FairyNoteEditorLoader` に属し、ノーツ注入は `createAllNote` prefix が正しく所有する。
- `SceneHandler.cs` を削除；その `cSoundManager` 対象は現在の `Assembly-CSharp.dll` に存在せず、プレイシーンプレビュー整理はすでに `SceneDetector` に属している。
- ポーリングする `ResultSceneInjector.cs` を削除；その非同期アートワーク準備は直接の `initializePreFade` パッチ内に保持されるように。
- `ReflectionHelper.cs` と `GameTypeSearcher.cs` を削除；その残りの対象は直接のコンパイル時 `Assembly-CSharp` 参照になった。
- 動的ノーツ型探索を `FairyNoteEditorLoader.NoteCreateData` と実際のゲーム enum への直接マッピングに置き換え。
- リザルトシーンを離れた後に次の曲を注入できるよう、`StopInjection()` が BGM/BGA 注入状態をリセットするように。
- フック表面から残っていたすべての文字列ベースメンバー検索を削除。private ゲームフィールドはフィールドごとに 1 回作られるキャッシュ済み `AccessTools.FieldRefAccess` デリゲート経由で到達し、public メンバーは直接呼び出す：
  - `cMusicSelectScrollView.mCellHaviableMusicDataList`（楽曲リスト注入）
  - `cFairyModeNotesManager.mFairyNoteCreateDataArray`（ノーツ配列差し替え、最後のノーツ時刻にも使用）
  - `cMusicSelectSceneUIUpdater.mPreviewAudioSorce` / `mAmbientAudioSorce`（プレビュー消音）および `mArtWorkAndMusicDetail` -> `mArtWork`（アートワーク）
  - `cRythmGameResultSceneUpdater.mSceneInitializeParam`、`mMusicLVUI`、`mMusicNameText`、`mArtWorkImage`（リザルトシーン）
  - `cRythmGameManager.mPauseMenuWork` および `mRythmGameMusicData`；`mIsPausing` と `requestPause()` は public で直接使用
  - `cMusicSelectPreMusicStartWindowManager.mArtworkImage`
- `NoteConstructorHelper.cs`、`Helpers/FieldAccessHelper.cs`、`Loaders/GameTypeLoader.cs` を削除；`BgmLoader` の `_sorce` フォールバック経路を削除（`cBGMBeatManager.setClip` が常に存在するため到達不能）。
- すべての Harmony パッチメソッドが `object` ではなく具象ゲーム型として `__instance` を受け取るように。

### 2026-05-15

- プロジェクトドキュメントをトピック別に `docs/` へ移動。
- 現在のドキュメントエントリポイントとしてルート `README.md` と `docs/README.md` を追加。
- クリーンアップ後の楽曲スクロールフック表面を反映してこのフックマップを更新。
