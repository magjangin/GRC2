[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> このドキュメントは韓国語版の翻訳です。

# GRC2 ドキュメント索引

このフォルダがプロジェクトドキュメントの現在の配置場所です。ドキュメントは作成日ではなく保守用途ごとにまとめています。
（2026-12-02 時点。変更履歴は [정리_이력.ja.md](maintenance/정리_이력.ja.md) と HOOK_MAP の Cleanup Log にあります。）

## まず見るドキュメント

- [HOOK_MAP.ja.md](maintenance/HOOK_MAP.ja.md)：現在の Harmony/MelonLoader フックの所有ファイル・目的・削除リスク。**フック所有関係の正本**です。
- [업데이트_대응_가이드.ja.md](maintenance/업데이트_대응_가이드.ja.md)：ゲームがアップデートされた際の確認・修正手順、検証済み基準ビルド（Build ID・MVID）、互換性テストの説明。
- [알려진_문제.ja.md](maintenance/알려진_문제.ja.md)：まだ修正していない問題と修正の方向性
  （ゲームを新規インストールしたり PC を移行したりする前に A 節を先に読んでください）。
- [게임_코드_분석.ja.md](architecture/게임_코드_분석.ja.md)：すべての現行ドキュメントのトピック別索引。
- [BMS 譜面作成ルール](bms/BMS_파싱_및_변환_로직_가이드.ja.md)：譜面、BGM、`info.txt` が満たすべき形式。
- [Harmony レイヤー README](../GRC2/Harmony/README.ja.md)：`GRC2/Harmony` ソースフォルダの案内。
- [README_legacy.md](archive/README_legacy.md)：以前の総合ドキュメント。参考用としてのみ残しています。

MOD は `Assembly-CSharp` をコンパイル時型として直接参照します。非公開フィールドは `LazyFieldRef<T, F>("フィールド名")` でアクセスし、
文字列で検索するメソッドは `CreditTextPatch.CreditGetterPatch.TargetMethods`（`MusicData.get*Text` 7 個）のみです。
`Decompiled/`（ゲーム原本の逆コンパイル）は著作権上 git に含まれていないため、ドキュメントに「`Decompiled/` で確認」と書かれた内容はローカルでのみ再現できます。

## フォルダ

### `architecture`

ゲームと MOD の構造：

- `게임_아키텍처_개요.md`
- `게임_코드_분석.md`
- `게임_클래스_구조.md`
- `게임_플로우_및_메서드.md`
- `씬_관리_및_라이프사이클.md`

### `systems`

ランタイムシステムとユーザーに見える MOD の動作：

- `앨범_관리_시스템_분석.md`
- `커스텀_곡_주입_시스템_분석.md`
- `커스텀_에셋_로딩_시스템.md`
- `BGM_BGA_관리_시스템.md`
- `텍스트_패치_시스템_분석.md`
- `아티스트_ID_기반_시스템_분석.md`
- `터치_판정_영역_시스템_분석.md`

### `bms`

BMS パース、ノーツ変換、ノーツ処理：

- `BMS_파서_내부_구조_분석.md`
- `BMS_파싱_및_변환_로직_가이드.md`
- `노트_생성_및_변환_파이프라인.md`
- `홀드_노트_처리_가이드.md`

### `harmony`

Harmony パッチとゲーム enum：

- `Harmony_패칭_시스템_상세_가이드.md`
- `Enum_및_타입_시스템_관리.md`

### `maintenance`

保守基準ドキュメント、既知の問題、整理履歴、タイミング：

- `HOOK_MAP.md`
- `업데이트_대응_가이드.md`：ゲームアップデート後の確認・修正手順と基準ビルド
- `알려진_문제.md`
- `정리_이력.md`：ソースファイル数とリファクタリング段階の時系列記録
- `게임_종료_로직.md`
- `게임_종료_시간_조정_가이드.md`
- `코루틴_및_비동기_처리_패턴.md`

### `archive`

整理前または過去の経緯確認用のドキュメントです。削除されたコード（`HarmonyHookManager`、`BgaVideoHooks`、`GameTypeInspector`、
`ReflectionHelper`、`FieldAccessHelper`、`NoteArrayJsonDumper` など）に言及している場合があり、**現在のコードとは一致しません。**
各ドキュメント先頭の `[보관]`/`[폐기됨]` ヘッダを先に確認してください。

- リフレクション層のみを説明していたため 2026-09-28 に移動したドキュメント：`리플렉션_및_필드_접근_시스템.md`、`성능_분석_및_최적화_권장사항.md`、
  `성능_최적화_기법_종합_가이드.md`、`최적화_완료_보고서.md`
- 以前の総合・比喩ドキュメント：`README_legacy.md`、`비유와_수학공식_가이드.md`、`코드_리뷰_및_비유.md`、
  `에러_처리_및_디버깅_시스템_legacy.md`

過去の決定を調査するときだけアーカイブを参照してください。
