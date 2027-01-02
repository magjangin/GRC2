[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# GRC2

GRC2 是一个 MelonLoader/Harmony 模组项目，用于向 GUNVOLT RECORDS Cychronicle 注入自制谱面、BGM、BGA、插图和元数据。

## 文档

请先查看以下文档。

- [文档索引](GRC%20리드미-zh-CN/README.md)
- [当前 Hook 映射](GRC%20리드미-zh-CN/maintenance/HOOK_MAP.md)
- [游戏更新应对指南](GRC%20리드미-zh-CN/maintenance/업데이트_대응_가이드.md)：Steam 更新后查找哪些功能失效的流程
- [已知问题](GRC%20리드미-zh-CN/maintenance/알려진_문제.md)：尚未修复的问题。重新安装游戏或更换电脑之前，请先查看 A 节。
- [谱面编写规则](GRC%20리드미-zh-CN/bms/BMS_파싱_및_변환_로직_가이드.md)：BMS 通道与音符值，BGM 为 48kHz，`info.txt` 推荐使用 UTF-8
- [Harmony 层 README](GRC2/Harmony/README.zh-CN.md)

整理前的文档和以前生成的笔记保存在 [`GRC 리드미/archive`](GRC%20리드미/archive)（文档文件夹的归档）中。这些不是当前的基准文档，仅供查阅过去的背景时参考。

## 用户摘要

以游戏文件夹（`GUNVOLT RECORDS Cychronicle\`）为基准。

| 位置 | 用途 |
| --- | --- |
| `Mods\GRC2.dll` | 模组本体 |
| `hwa\<曲目文件夹>\` | 一首曲目：`*.bms`、`info.txt`（推荐 UTF-8，也能读取记事本的 ANSI·Shift-JIS）、BGM（`.ogg/.mp3/.wav`，48kHz）、插图（`.png/.jpg`）、BGA（`.mp4`）。文件直接放在曲目文件夹内 — 如果解压 zip 后多出一层，变成 `曲目\曲目\…` 这样，该曲目不会被读取，日志和 `check_songs.ps1` 会给出提示（v0.9.107，G6）。`.bmson`·`.flac`·`.webm`·`.bmp` 等其他格式不会被读取，如果只有这些文件，会提示将使用模板曲目的对应文件（v0.9.108，G7）。 |
| `hwa\fonts\` | （可选）用于绘制游戏字体中缺少的字符的字体（`.ttf/.otf/.ttc`）。按照“此文件夹 → 模组内置的 Sunflower Light → Windows 字体（YaHei·JhengHei·Yu Gothic·Malgun Gothic）”的顺序使用。不会作为曲目文件夹扫描。 |
| `savecustomkey\config.txt` | AutoPlay·判定条·BlockSave 等设置。修改后从下一次游玩起生效。设为 `VerboseLog=1` 时会记录每首曲目·每个音符的详细日志（默认 0）。设为 `SmokeTest=1` 后启动游戏，会静音自动游玩一首自定义曲，并在日志中写入 `[SmokeTest] PASS`/`FAIL`（默认 0，不保存记录）。 |

- **设置文件的写法：** 每行一个 `键=值`，以 `#`·`//` 开头的行为注释。可以在值后面空一格添加行尾注释（`AutoPlay=1 # 练习用`，v0.9.15，H3b）。
  同一个键出现多次时使用最后一个值，并给出警告。如果是旧版本生成的文件而缺少新键，游戏启动时会把这些键连同说明和默认值追加到文件末尾（v0.9.97，H16。其他行不会改动）。
  非 UTF-8 的文件（如记事本的 ANSI）不会被修改，只会在日志中提示。如果需要包含所有键和说明的新文件，请删除 `config.txt` 后启动游戏。
  小数请用句点书写，如 `0.8`。逗号小数点（`0,8`）和全角数字（`０．８`）也能读取，但日志中会提示“已读取为 0.8”（v0.9.105，H17）。
- **曲目检查：** 放入曲目后运行 `powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1`，无需启动游戏即可显示每首曲目将使用的文件以及
  BGM 采样率，并提示非 48kHz 的 BGM（音符会逐渐错位）或文字乱码的 `info.txt`（v0.9.24）。
  它还会用已安装的模组读取谱面，显示音符数和最后一个音符的时间，以及缺少结束音符而无法放入游戏的谱面、重叠音符等警告（v0.9.91）。也会提示 `info.txt` 中无法使用的行（键名拼写错误、非数字的难度）以及未知的角色名（v0.9.92）。
  还会提示 BGM 比最后一个音符先结束的曲目，以及因不是 H.264 而可能无法显示背景视频的 `.mp4`（v0.9.93）。游玩过程中如果不是 48kHz，屏幕上方也会出现警告。
- **曲目数量：** 最多约 7,900 首（MusicID 54~7999，排除游戏保留值，无需外部映射文件，在内存中自动分配）。以前的上限为 458 首。
- **添加·修改曲目：** 在游戏运行时向 `hwa` 放入曲目，或修改 `info.txt`·BMS·插图，重新进入选曲界面时即会生效。
- **较长的曲名：** 在选曲界面中，如果所选曲目的标题比栏位长，会横向滚动显示完整标题。
- **文字乱码（□）：** 游戏字体中缺少的字符（如简体汉字）会用上述后备字体绘制。游戏韩文字体中缺少的韩文字（如 `텀`·`탬`·`블`）会用形状相近的内置字体绘制，不会显得突兀。
- **选曲筛选：** 排序·筛选窗口的“系列”一行中会新增“自制曲目”。选择后只显示自制曲目。
- **字体许可：** 内置字体 [Sunflower](https://fonts.google.com/specimen/Sunflower)（Copyright 2008 The Sunflower Project Authors）采用 SIL Open Font License 1.1。首次运行时会将字体和许可文件（`Sunflower-OFL.txt`）解压到 `UserData\GRC2\fonts\`。

## 源码结构

- 主模组源码：`GRC2/`
- 测试：`GRC2.Tests/`
- 不含 `bin/obj` 的当前维护中 C# 源码：`GRC2` 102 个，`GRC2.Tests` 159 个
- 根据 SDK 风格项目的规则，`GRC2/` 和 `GRC2.Tests/` 下的 `.cs` 源码会自动纳入编译。
- 当前的 Hook 归属结构整理在 [`GRC 리드미/maintenance/HOOK_MAP.zh-CN.md`](GRC%20리드미-zh-CN/maintenance/HOOK_MAP.md) 中。

## 验证

可以对整个解决方案或指定的测试项目运行测试。

```powershell
dotnet test GRC2.sln --logger "console;verbosity=normal"
```

或者运行 `test_debug.bat`，或如下直接指定测试项目（以 2027-01-02 v0.16.1 为准，包含基于真实谱面·曲目文件夹的黄金测试）。安装的游戏是否与验证构建一致，可通过 `tools\check_game_version.ps1` 在不启动游戏的情况下确认。

```powershell
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --logger "console;verbosity=normal"
```
