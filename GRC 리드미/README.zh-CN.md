[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文档为韩语原版的翻译。

# GRC2 文档索引

本文件夹是项目文档的当前存放位置。文档按维护用途而非创建日期分组。
（以 2026-12-02 为准。变更记录位于 [정리_이력.zh-CN.md](maintenance/정리_이력.zh-CN.md) 和 HOOK_MAP 的 Cleanup Log 中。）

## 优先阅读文档

- [HOOK_MAP.zh-CN.md](maintenance/HOOK_MAP.zh-CN.md)：当前 Harmony/MelonLoader Hook 的所属文件、目的与移除风险。**Hook 归属关系的权威基准。**
- [업데이트_대응_가이드.zh-CN.md](maintenance/업데이트_대응_가이드.zh-CN.md)：游戏更新时的排查与修复流程、已验证基准构建（Build ID·MVID）以及兼容性测试说明。
- [알려진_문제.zh-CN.md](maintenance/알려진_문제.zh-CN.md)：尚未修复的问题与修复方向
  （重新安装游戏或迁移至另一台 PC 前，请先阅读 A 节）。
- [게임_코드_분석.zh-CN.md](architecture/게임_코드_분석.zh-CN.md)：所有当前文档的主题索引。
- [BMS 谱面编写规则](bms/BMS_파싱_및_변환_로직_가이드.zh-CN.md)：谱面、BGM、`info.txt` 需满足的格式。
- [Harmony 层 README](../GRC2/Harmony/README.zh-CN.md)：`GRC2/Harmony` 源码文件夹说明。
- [README_legacy.md](archive/README_legacy.md)：旧版综合文档。仅保留作参考。

模组将 `Assembly-CSharp` 作为编译期类型直接引用。私有字段通过 `LazyFieldRef<T, F>("字段名")` 访问，
按字符串查找的方法仅有 `CreditTextPatch.CreditGetterPatch.TargetMethods`（7 个 `MusicData.get*Text`）。
由于 `Decompiled/`（游戏原始反编译代码）因版权原因未纳入 git，文档中写有“通过 `Decompiled/` 确认”的内容仅可在本地复现。

## 文件夹

### `architecture`

游戏与模组结构：

- `게임_아키텍처_개요.md`
- `게임_코드_분석.md`
- `게임_클래스_구조.md`
- `게임_플로우_및_메서드.md`
- `씬_관리_및_라이프사이클.md`

### `systems`

运行时系统与用户可见的模组行为：

- `앨범_관리_시스템_분석.md`
- `커스텀_곡_주입_시스템_분석.md`
- `커스텀_에셋_로딩_시스템.md`
- `BGM_BGA_관리_시스템.md`
- `텍스트_패치_시스템_분석.md`
- `아티스트_ID_기반_시스템_분석.md`
- `터치_판정_영역_시스템_분석.md`

### `bms`

BMS 解析、音符转换与音符处理：

- `BMS_파서_내부_구조_분석.md`
- `BMS_파싱_및_변환_로직_가이드.md`
- `노트_생성_및_변환_파이프라인.md`
- `홀드_노트_처리_가이드.md`

### `harmony`

Harmony 补丁与游戏枚举：

- `Harmony_패칭_시스템_상세_가이드.md`
- `Enum_및_타입_시스템_관리.md`

### `maintenance`

维护基准文档、已知问题、整理历史与时机控制：

- `HOOK_MAP.md`
- `업데이트_대응_가이드.md`：游戏更新后的确认·修复流程与基准构建
- `알려진_문제.md`
- `정리_이력.md`：源码文件数量与重构阶段的时间顺序记录
- `게임_종료_로직.md`
- `게임_종료_시간_조정_가이드.md`
- `코루틴_및_비동기_처리_패턴.md`

### `archive`

整理前或用于追溯历史背景的文档。其中可能提及已删除的代码（`HarmonyHookManager`、`BgaVideoHooks`、`GameTypeInspector`、
`ReflectionHelper`、`FieldAccessHelper`、`NoteArrayJsonDumper` 等），**与当前代码不符。**
请先查看各文档顶部的 `[보관]`/`[폐기됨]` 标识。

- 因仅说明反射层而于 2026-09-28 移入的文档：`리플렉션_및_필드_접근_시스템.md`、`성능_분석_및_최적화_권장사항.md`、
  `성능_최적화_기법_종합_가이드.md`、`최적화_완료_보고서.md`
- 旧版综合·类比文档：`README_legacy.md`、`비유와_수학공식_가이드.md`、`코드_리뷰_및_비유.md`、
  `에러_처리_및_디버깅_시스템_legacy.md`

仅在调查过往决策时查阅归档文档。
