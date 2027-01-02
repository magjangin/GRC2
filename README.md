[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# GRC2

GRC2는 GUNVOLT RECORDS Cychronicle에 커스텀 차트, BGM, BGA, 아트워크, 메타데이터를 주입하기 위한 MelonLoader/Harmony 모드 프로젝트입니다.

## 문서

아래 문서부터 확인하세요.

- [문서 인덱스](GRC%20리드미/README.md)
- [현재 훅 맵](GRC%20리드미/maintenance/HOOK_MAP.md)
- [게임 업데이트 대응 가이드](GRC%20리드미/maintenance/업데이트_대응_가이드.md): 스팀 업데이트 뒤 무엇이 깨졌는지 찾는 절차
- [알려진 문제](GRC%20리드미/maintenance/알려진_문제.md): 아직 고치지 않은 문제. 게임을 새로 설치하거나 PC를 옮기기 전에 A절을 먼저 확인하세요.
- [차트 작성 규칙](GRC%20리드미/bms/BMS_파싱_및_변환_로직_가이드.md): BMS 채널·노트 값, BGM은 48kHz, `info.txt`는 UTF-8 권장
- [Harmony 레이어 README](GRC2/Harmony/README.md)

정리 전 문서나 이전에 생성된 메모는 [GRC 리드미/archive](GRC%20리드미/archive)에 보관되어 있습니다. 이 문서들은 현재 기준 문서가 아니라 과거 맥락을 확인하는 용도로 참고하세요.

## 사용자용 요약

게임 폴더(`GUNVOLT RECORDS Cychronicle\`) 기준입니다.

| 위치 | 용도 |
| --- | --- |
| `Mods\GRC2.dll` | 모드 본체 |
| `hwa\<곡 폴더>\` | 곡 하나: `*.bms`, `info.txt`(UTF-8 권장, 메모장 ANSI·Shift-JIS도 읽음), BGM(`.ogg/.mp3/.wav`, 48kHz), 아트워크(`.png/.jpg`), BGA(`.mp4`). 파일은 곡 폴더 바로 안에 둡니다 — zip을 풀어 `곡\곡\…`처럼 한 겹 더 생기면 그 곡을 읽지 않고 로그·`check_songs.ps1`이 알립니다(v0.9.107, G6). `.bmson`·`.flac`·`.webm`·`.bmp` 같은 다른 형식은 읽지 않으며, 그것만 있으면 템플릿 곡의 것이 나온다고 알립니다(v0.9.108, G7). |
| `hwa\fonts\` | (선택) 게임 폰트에 없는 글자를 그릴 폰트(`.ttf/.otf/.ttc`). 이 폴더 → 모드 내장 해바라기체 Light → 윈도우 폰트(YaHei·JhengHei·Yu Gothic·맑은 고딕) 순으로 씁니다. 곡 폴더로 스캔하지 않습니다. |
| `savecustomkey\config.txt` | AutoPlay·판정바·BlockSave 등 설정. 고치면 다음 플레이부터 적용. `VerboseLog=1`이면 곡·노트별 상세 로그를 남깁니다(기본 0). `SmokeTest=1`로 두고 게임을 켜면 소리 없이 커스텀 곡 하나를 스스로 플레이하고 로그에 `[SmokeTest] PASS`/`FAIL`을 남깁니다(기본 0, 기록은 저장되지 않음). |

- **설정 파일 쓰는 법:** 한 줄에 `키=값`이고 `#`·`//`로 시작하는 줄은 주석입니다. 값 뒤에 공백을 두고 줄 끝 주석을 달 수 있습니다(`AutoPlay=1 # 연습용`, v0.9.15, H3b).
  같은 키가 여러 번 있으면 마지막 값을 쓰고 경고합니다. 이전 버전이 만든 파일이라 새 키가 빠져 있으면 게임을 켤 때 그 키를 설명·기본값과 함께 파일 끝에 덧붙입니다(v0.9.97, H16. 다른 줄은 건드리지 않음).
  UTF-8이 아닌 파일(메모장의 ANSI 등)은 고치지 않고 로그로만 알립니다. 모든 키와 설명이 든 새 파일이 필요하면 `config.txt`를 지우고 게임을 켜세요.
  소수는 `0.8`처럼 마침표로 적습니다. 쉼표 소수점(`0,8`)과 전각 숫자(`０．８`)도 읽지만 로그에 "0.8로 읽었습니다"라고 알립니다(v0.9.105, H17).
- **곡 점검:** 곡을 넣은 뒤 `powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1`을 돌리면 게임을 켜지 않고 곡마다 쓰일 파일과
  BGM 샘플레이트를 보여 주고, 48kHz가 아닌 BGM(노트가 점점 밀림)이나 글자가 깨진 `info.txt`를 알려 줍니다(v0.9.24).
  차트도 설치된 모드로 읽어 노트 수와 마지막 노트 시각, 끝 노트가 빠져 게임에 넣지 못하는 차트, 겹친 노트 같은 경고를 보여 줍니다(v0.9.91). `info.txt`에서 쓰지 못한 줄(키 오타, 숫자가 아닌 난이도)과 모르는 캐릭터 이름도 알려 줍니다(v0.9.92).
  BGM이 마지막 노트보다 먼저 끝나는 곡과, H.264가 아니어서 배경 영상이 안 나올 수 있는 `.mp4`도 알려 줍니다(v0.9.93). 플레이 중에도 48kHz가 아니면 화면 위쪽에 경고가 뜹니다.
- **곡 수:** 약 7,900곡까지(MusicID 54~7999, 게임 예약 값 제외, 외부 맵 파일 없이 메모리에서 자동 배정). 예전 상한은 458곡이었습니다.
- **곡 추가·수정:** 게임을 켠 채 `hwa`에 곡을 넣거나 `info.txt`·BMS·아트워크를 고치면, 곡 선택 화면에 다시 들어올 때 반영됩니다.
- **긴 곡 제목:** 곡 선택 화면에서 선택한 곡의 제목이 칸보다 길면 옆으로 흘러가며 끝까지 보여 줍니다.
- **글자 깨짐(□):** 게임 폰트에 없는 글자(간체 한자 등)는 위 fallback 폰트로 그립니다. 게임 한국어 글꼴에 없는 한글(텀·탬·블 등)은 모양이 비슷한 내장 글꼴로 그려 튀지 않습니다.
- **곡 선택 필터:** 정렬·필터 창의 "시리즈" 줄에 "커스텀 곡"이 추가됩니다. 고르면 커스텀 곡만 보입니다.
- **글꼴 라이선스:** 내장 글꼴 [Sunflower](https://fonts.google.com/specimen/Sunflower)(Copyright 2008 The Sunflower Project Authors)는 SIL Open Font License 1.1입니다. 처음 실행할 때 `UserData\GRC2\fonts\`에 글꼴과 라이선스 파일(`Sunflower-OFL.txt`)을 꺼냅니다.

## 소스 구성

- 메인 모드 소스: `GRC2/`
- 테스트: `GRC2.Tests/`
- `bin/obj`를 제외한 현재 관리 C# 소스: `GRC2` 102개, `GRC2.Tests` 159개
- SDK 스타일 프로젝트 규칙에 따라 `GRC2/` 및 `GRC2.Tests/` 하위의 `.cs` 소스는 자동으로 컴파일에 포함됩니다.
- 현재 훅 소유 구조는 [GRC 리드미/maintenance/HOOK_MAP.md](GRC%20리드미/maintenance/HOOK_MAP.md)에 정리되어 있습니다.

## 검증

솔루션 전체 또는 테스트 프로젝트를 지정하여 테스트를 실행할 수 있습니다.

```powershell
dotnet test GRC2.sln --logger "console;verbosity=normal"
```

또는 `test_debug.bat`을 실행하거나 아래처럼 테스트 프로젝트를 직접 지정하세요(2027-01-02 v0.16.2 기준, 실제 차트·곡 폴더 골든 테스트 포함). 설치된 게임이 검증 빌드와 같은지는 `tools\check_game_version.ps1`로 게임을 켜지 않고 확인합니다.

```powershell
dotnet test GRC2.Tests\GRC2.Tests.csproj --no-restore --logger "console;verbosity=normal"
```
