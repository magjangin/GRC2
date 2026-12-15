# GRC2 — 커스텀 캐릭터(모델 교체) 인수인계

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)
> 2026-12-15 작성. 게임 코드(`Decompiled/IntiCreates/`, 로컬 전용)와 캐릭터 번들 데이터를 직접 읽어 정리했다.
> **아직 모드 코드는 없고 게임 안에서 커스텀 모델을 띄워 본 적도 없다.** 1~6절은 코드와 데이터로 확인한 사실, 7절은 그 사실로 짠 계획이다. 해 보면서 고친 내용과 실패한 시도는 이 문서에 바로 적는다.

기준 환경은 다른 인수인계와 같다. Unity `2021.3.31f1`, URP, Mono, MelonLoader `0.7.3`.

---

## 0. 추출본과 도구

### 0.1 로컬 추출본 (레포 밖, 커밋하지 않음)

캐릭터 모델 추출본은 `H:\유튜브 곡 모음\음악원본 저작권 O\건볼트 레코드 사이크로니클\캐릭터 모델\`에 있다.

- `<캐릭터>\메뉴\`, `<캐릭터>\컷인\`
  - `*.fbx`: AssetStudio 추출본
  - `*.blend`: 텍스처와 재질을 연결한 Blender 파일
  - `materials.json`: 게임 재질 정보
  - `*_nrm_rgb.png`: RGB로 바꾼 노멀맵
- `커스텀 캐릭터 자료\`: 아래 도구로 뽑은 JSON이다.
  - `<캐릭터> 메뉴 구조.json`, `<캐릭터> 컷인 구조.json`, `<캐릭터> 모션.json`, `표정 컨트롤러.json`
  - 게임 원본 구조라 `Decompiled/`처럼 커밋하지 않는다. 지워지면 0.3절 명령으로 다시 만든다.

### 0.2 도구 (`tools/character/`)

| 스크립트 | 하는 일 |
|---|---|
| `rig_dump.py` | 프리팹 번들 하나의 오브젝트 계층, 태그, 컴포넌트, 스킨드 메시(본 수·셰이프 순서·재질), 스크립트 설정값(SpringBone 포함), Animator 설정을 JSON으로 저장 |
| `anim_dump.py` | 컨트롤러 번들의 클립마다 움직이는 본과 셰이프를 `rig_dump.py` 결과와 대조해 이름으로 풀고, 상태 이름을 저장 |
| `attach_controller.py` | 루트 Animator의 컨트롤러가 비어 있는 모델 번들 사본에 컨트롤러를 연결 (0.4절의 Roro 문제) |
| `material_map.py` | 6개 모델 번들의 재질을 읽어 각 폴더에 `materials.json`을 쓰고, FBX 추출에서 빠진 텍스처 PNG를 채움 |
| `nrm_to_rgb.py` | DXT5nm 노멀맵 PNG를 RGB 노멀맵(`*_rgb.png`)으로 변환 |
| `blender_wire.py` | FBX를 Blender로 가져와 `materials.json`대로 재질을 연결하고, 앞뒤 미리보기를 렌더한 뒤 `.blend`를 FBX 옆에 저장 |

모두 UnityPy 1.25(시스템 Python)와 numpy, PIL로 돌린다. 입력 번들은 읽기만 하고, **게임 폴더에는 아무것도 쓰지 않는다.**

### 0.3 다시 뽑는 순서

```powershell
$aa  = 'H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle\GUNVOLT_RECORDS_Cychronicle_Data\StreamingAssets\aa\StandaloneWindows64'
$ggm = 'H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle\GUNVOLT_RECORDS_Cychronicle_Data\globalgamemanagers'
$cli = 'H:\AssetStudioMod.v0.19.0\cli\AssetStudioModCLI_net9_win64\AssetStudioModCLI.exe'
$out = 'H:\유튜브 곡 모음\음악원본 저작권 O\건볼트 레코드 사이크로니클\캐릭터 모델'

# 1) FBX: 메뉴·컷인 모델 6개 (배율 100이 없으면 1/100 크기로 들어옴)
& $cli $aa -m animator --filter-by-container '3D/Generic/|Effects/Prefab/Cutin_' --filter-with-regex -g containerFull --fbx-scale-factor 100 -o <임시 폴더>
# 1-1) Roro 메뉴는 컨트롤러를 붙인 사본으로 다시 (0.4절)
python -I tools\character\attach_controller.py "$aa\b33f75a291dda6c708bfcbf09dc26e91.bundle" "$aa\64a3974991b9d34131e1986cc1f05943.bundle" roro_Menu <임시 폴더2>
& $cli <임시 폴더2> -m animator -g containerFull --fbx-scale-factor 100 -o <임시 폴더3>
# (결과 FBX를 $out\<캐릭터>\메뉴|컷인\ 으로 옮김)

# 2) 재질 정보, 빠진 텍스처, 노멀맵 변환
python -I tools\character\material_map.py $aa $out
python -I tools\character\nrm_to_rgb.py $out

# 3) Blender 파일 (Blender 5.3.1, 캐릭터·용도마다)
& 'H:\steam\steamapps\common\Blender\blender.exe' --factory-startup -b --python tools\character\blender_wire.py -- "$out\Luxia\메뉴\luxia_Menu.fbx" <미리보기 경로 앞부분> <통계.json>

# 4) 구조 자료 (예: Luxia 메뉴)
python -I tools\character\rig_dump.py "$aa\836832a2da31ec7ee9dfe8809889dc6d.bundle" $ggm "<자료 폴더>\Luxia 메뉴 구조.json"
python -I tools\character\anim_dump.py "$aa\940784ed14a3ad6d8d9e320e7401bb26.bundle" "<자료 폴더>\Luxia 메뉴 구조.json" "" "<자료 폴더>\Luxia 모션.json"
python -I tools\character\anim_dump.py "$aa\554a485b87cb2b46d21613aacc9aea04.bundle" "<자료 폴더>\Luxia 메뉴 구조.json" "mesh/face" <표정.json>
```

### 0.4 추출하면서 막혔던 것 (다시 시도하지 말 것)

- **크기:** AssetStudio FBX는 `UnitScaleFactor` 1(cm)인데 값은 미터다. `--fbx-scale-factor 100` 없이 뽑으면 Blender에서 1/100 크기로 들어온다.
- **Roro 메뉴 모션 0개:** 프리팹의 루트 Animator에 컨트롤러가 비어 있다(게임이 실행 중에 붙임, 2.2절).
  - 안 된 것: `--fbx-animation all`(클립을 본에 못 묶음), `--load-all`(animator 모드에서 거부됨).
  - 된 것: 번들 사본의 `m_Controller`를 UnityPy로 컨트롤러 번들에 연결해 압축 없이 저장하고 다시 뽑기. 26개 모션이 모두 들어왔다(`attach_controller.py`).
- **AssetStudio의 텍스처 연결:** 게임이 `_Tex1`, `_Normal_Map` 같은 자체 속성 이름을 써서 엉뚱하게 연결된다. Blender에서 `materials.json`대로 다시 연결해야 한다.
- **몸이 검게 나옴:** 원인이 두 가지였다.
  - 노멀맵이 DXT5nm이었다 → `nrm_to_rgb.py`로 변환.
  - 윤곽선 껍데기 메시가 몸을 덮었다 → `blender_wire.py`가 숨김 컬렉션으로 옮김.
- **색이 칙칙함:** Principled BSDF에 장면 조명을 쓰면 회색으로 죽는다. 고정 방향 툰(Emission) 재질이 게임 색에 가깝다. 비교 기준은 게임 안 렌더 스프라이트(예: `Sprite\LuxsiaA.png`)다.
- **눈이 검거나 흼:** 원인이 두 가지였다.
  - 눈 메시의 뒷면(UV가 한 점에 몰림)이 보였다. 게임처럼 `_Cull` 2 재질의 뒷면을 가려야 한다.
  - 눈 반짝임 층을 덮어씌웠다. 이 층은 가산(`_SrcBlend` 5, `_DstBlend` 1) × `_em_boost`이고, Luxia는 세기 0이라 게임에서도 안 보인다.
- **남은 차이:** Luxia 날개의 그라데이션처럼 셰이더가 직접 그리는 효과는 Blender에서 똑같이 나오지 않는다.

---

## 1. 한눈에 보기

- 캐릭터는 스파인이 아니라 Addressables 번들 속 3D 모델이다. 렌더러는 SkinnedMeshRenderer, 리그는 아바타가 없는 제너릭이다.
- 한 캐릭터를 바꾸려면 세 곳을 손봐야 한다.
  1. 메인 메뉴 모델
  2. 부활 컷인 모델(모델이 한 벌 더 들어 있음)
  3. 로딩 화면(2D 그림)
- **추천 경로는 "원본 뼈대에 새 메시 입히기"(7절 방법 A)다.**
  - 게임이 원본 캐릭터를 평소처럼 만들게 두고, 모드가 원본 메시만 끈 뒤 새 메시를 원본 뼈대에 이름으로 연결한다.
  - 모션, 표정, 립싱크, 흔들림, 효과음은 원본 컴포넌트가 계속 처리한다.
- 가장 큰 제약은 두 가지다.
  - 모션이 본 위치까지 원본 값으로 덮어쓰므로 뼈대 비율을 바꿀 수 없다(4.2절).
  - 표정은 블렌드셰이프 이름 `mor.*`로 찾는다(5절).

---

## 2. 게임이 캐릭터를 불러오는 방식

### 2.1 에셋 위치

| 용도 | 코드에서 부르는 키 | 번들 속 실제 경로 | 번들 파일 | 쓰는 코드 |
|---|---|---|---|---|
| 메뉴 모델 | `Model_Luxia_Menu.prefab` | `Assets/Application/CGAssets/3D/Generic/Luxia/luxia_Menu.prefab` | `836832a2da31ec7ee9dfe8809889dc6d` | `cMainMenuLoadModel` |
| 메뉴 모션 | `MotionData/Luxia_Animator.controller` | `Assets/PerformanceTestData/Test_Sato/TestMotionData/Luxia/Luxia_Animator.controller` | `940784ed14a3ad6d8d9e320e7401bb26` | `cMainMenuLoadModel` |
| 표정(세 캐릭터 공용) | `FacialData/FaceAnimController.controller` | `Assets/PerformanceTestData/Test_Sato/TestFacialEyesData/FaceAnimController.controller` | `554a485b87cb2b46d21613aacc9aea04` | `cMainMenuLoadModel` |
| 부활 컷인 | `Cutin_lux.prefab` | `Assets/Application/CGAssets/Effects/Prefab/Cutin_lux.prefab` | `61f24cb6e2e73c65a1ae50158291cf28` | `cRhythmGameCutInSceneManager` |
| 로딩 화면(2D) | 씬에 직렬화돼 코드로는 안 보임 | `Assets/Application/RuntimeDatas/RuntimePrefabs/LoadingScene/Luxair.prefab` | `0562f970ecd0c06976421fe65b7507da` | `cLoadingImageManager` |

| | Morpho | Roro |
|---|---|---|
| 메뉴 모델 | `Model_Morpho_Menu.prefab` · `85934863cd68bd5698843f871e077bcd` | `Model_Roro_Menu.prefab` · `b33f75a291dda6c708bfcbf09dc26e91` |
| 메뉴 모션 | `MotionData/Morpho_Animator.controller` · `3aa5b3302a680f0a652325c95b97cb48` | `MotionData/Roro_Animator.controller` · `64a3974991b9d34131e1986cc1f05943` |
| 부활 컷인 | `Cutin_mor.prefab` · `98b82ff2c8871f54e7abc00d5055395f` | `Cutin_roro.prefab` · `6745374317e6520caeda51d4842ab4e5` |
| 로딩 화면 | `…/LoadingScene/Morpho.prefab` · `b2723174789591da3f6b9042cb0cc296` | `…/LoadingScene/Roro.prefab` · `7c82f08e13632082dc8b33891ec14aaa` |

- 번들 파일 이름은 해시다. 어느 번들에 무엇이 있는지는 번들 안 `AssetBundle` 오브젝트의 `m_Container`로 확인했다.
- 위 에셋은 모두 `sAddressableDirector.loadAssetAsyncAndGetHundle<T>(string path, SceneId sceneId, bool isRemoveOnSceneChange = true)`로 불러온다. 이 함수는 안에서 `Addressables.LoadAssetAsync<T>(path)`를 부른다.
- 캐릭터 ID는 `PCD.MainCharactor`이고 값은 `Luxair`, `Morpho`, `Roro`다. 코드 안에서는 Luxia를 `Luxair`라고 부른다.

### 2.2 메인 메뉴

`cMainMenuLoadModel.generateModelAndAddComponents`(인자 `PCD.MainCharactor`)가 하는 일이다.

1. 프리팹을 위치 `(-0.6, 0, -2.5)`, 회전 `(5°, 13°, 0°)`로 만든다. Roro만 y를 0.07 올린다.
2. 루트에서 `cMotionControllerLuxia`(또는 Morpho나 Roro용)를 가져온다.
3. 루트 Animator의 `runtimeAnimatorController`에 메뉴 모션 컨트롤러를 넣는다. 프리팹에는 컨트롤러가 비어 있을 수 있다(Roro).
4. `GameObject.FindGameObjectsWithTag("Face")`로 표정용 오브젝트를 찾는다.
   - **여러 개가 나오면 마지막 것을 쓴다.**
   - 찾은 오브젝트의 Animator에 공용 표정 컨트롤러를 넣고, `cFacialEyesController`를 가져온다.

대사는 `cVoiceTimelineManager`가 Timeline으로 재생한다.
- **립싱크:** `uLipSync Track`을 모델 루트의 `uLipSyncTimelineEvent`에 연결한다.
- **모션·표정 트랙:** 모션 트랙은 `cMotionControllerLuxia.setMotionState`(Morpho·Roro도 같은 이름)를 부른다. 표정 트랙은 `cFacialEyesController.setFacialState`를 부른다.
- **대사가 끝나면:** 루트의 `cMainMenuModelMotionControllerBase.onEndTimeline`을 불러 기본 자세와 기본 표정으로 돌아간다.

### 2.3 부활 컷인

효과음 이름이 `PCD_SE_GAMEOVER_CUTIN_*`이다. 게임오버 직전에 캐릭터가 나오는 컷인이다.

- **불러오기:** `cRhythmGameCutInSceneManager.coInitialize`가 `Cutin_lux.prefab`을 불러와 꺼진 상태로 만든다. 만든 인스턴스는 private 필드 `mCharactorObjectInstance`에 둔다.
- **재생:** `cRhythmGameCutInSceneManager.requestAnimation`이 불리면 켜고, 자식 Animator들의 기본 상태를 처음부터 재생한다.
- **끄기:** 2.93초에 캐릭터별 대기 시간(Luxia 0.5초, 나머지 2초)을 더한 뒤 끈다.
- **프리팹 안의 모델(`Cutin_lux/luxia_CutIn`):**
  - 메뉴 모델과 같은 메시와 뼈대다.
  - 자기 모션 컨트롤러가 번들 안에 같이 들어 있다.
  - 얼굴 Animator에는 컨트롤러가 없다.
  - 립싱크와 깜박임 스크립트가 없다.

---

## 3. 메뉴 모델 프리팹 구조 (Luxia 기준)

```
luxia_Menu        SpringManager, Animator, cMotionControllerLuxia,
                  cMainMenuModelSoundPlayer_Luxia, uLipSyncTimelineEvent, uLipSyncBakedDataPlayer
├ bs_target       (빈 오브젝트)
├ mesh
│ ├ body_base                     SkinnedMeshRenderer
│ ├ face   [태그 Face]            Animator, cFacialEyesController
│ │ ├ face                        SkinnedMeshRenderer, uLipSyncBlendShape, cFacialOutlineSynchronizer
│ │ ├ face_outline                SkinnedMeshRenderer (얼굴 윤곽선, face와 같은 메시)
│ │ ├ fronthair_1/center, center_red
│ │ └ hair_back, hair_base, hair_side
│ ├ parts: belt, headset, skirt, skirt_front, veil
│ └ wing: wing_1 ~ wing_8
├ mesh_outline    윤곽선 껍데기 (body_base, 머리카락, parts의 복사본)
├ Root            뼈대. SpringBone과 충돌체가 여기 붙음
└ AudioSorce      AudioSource (모션 효과음)
```

| 컴포넌트 | 위치 | 하는 일 | 새 모델에서 주의할 점 |
|---|---|---|---|
| `Animator` | 루트 | 메뉴 모션. 아바타 없음, 루트 모션 끔, 컬링 모드 0(항상 계산) | 본 경로가 같아야 모션이 붙는다 |
| `cMotionController<이름>` | 루트 | `<모션>_Start` 상태로 크로스페이드 | 그대로 둔다 |
| `cMainMenuModelSoundPlayer_<이름>` | 루트 | 모션 효과음(Luxia 9개, Morpho 10개, Roro 8개) | 그대로 둔다 |
| `SpringManager` (UTJ SpringBone, `com.unity.animations.springbone.dll`) | 루트 | `Awake`에서 자식의 `SpringBone`을 모두 찾아 등록(`FindSpringBones(true)` + 본마다 `Initialize`)하고, `LateUpdate`마다 흔든다 | **`Awake`가 지난 뒤 붙인 SpringBone은 등록되지 않는다.** 두 호출을 다시 해야 한다(디컴파일로 확인) |
| `uLipSyncTimelineEvent` | 루트 | 대사 타임라인의 립싱크 값을 `face`의 `uLipSyncBlendShape`로 넘김 | 그대로 둔다 |
| `uLipSyncBakedDataPlayer` | 루트 | `bakedData`가 비어 있음(립싱크는 타임라인이 함) | — |
| `Animator` + `cFacialEyesController` | `mesh/face` | 공용 표정 컨트롤러. 4~6초마다 깜박임(`<눈>_<배경>_Mepachi`) | 태그 `Face`는 하나만 |
| `uLipSyncBlendShape` | `mesh/face/face` | 음소(A·I·U·E·O)를 셰이프 **번호**에 대응 | **얼굴 메시를 바꾸면 번호를 고칠 것** |
| `cFacialOutlineSynchronizer` | `mesh/face/face` | `LateUpdate`마다 `face`의 셰이프 값을 **번호 순서대로** `face_outline`에 복사 | 두 렌더러가 같은 메시를 쓰면 순서가 저절로 같다 |

| | Luxia | Morpho | Roro |
|---|---|---|---|
| 스킨드 메시 | 31 | 25 | 25 |
| 스킨에 쓰는 본 | 247 | 268 | 203 |
| 메뉴 모션 클립 | 30 | 33 | 26 |
| 모션이 움직이는 본 | 74 | 69 | 102 |
| SpringBone | 77 | 108 | 55 |
| 흔들림 충돌체 | 6 | 7 | 0 |
| 얼굴 정점 | 3178 | 2626 | 2573 |
| 얼굴 블렌드셰이프 | 32 | 33 (`mor.sil` 추가) | 32 |
| 재질 | 20 | 20 | 19 |

**모션 종류:** 각 모션은 `_Start`, `_LP`(반복), `_End` 세 클립으로 되어 있다.

| 캐릭터 | 모션 |
|---|---|
| Luxia | StayA, StayB, TeHiroge, HidariTeUe, Yubisashi, Kangae, HidariTeMune, HidariTeAgo, Dance, Nobi |
| Morpho | StayA, StayB, TeHiroge, HidariTeMae, Kangae, Komari, Maenomeri, RyouteGu, Udegumi, Uttori, Yubisashi |
| Roro | StayA, StayB, TeHiroge, Ikuzo, Kangae, MigiTeMae, MigiteMune, RyouteGu, Yubisashi |

**SpringManager 설정(세 캐릭터 공통):**
- 60fps 고정, 중력 `(0, -10, 0)`, `dynamicRatio` 0.5
- 각도 제한, 충돌, 길이 제한, 바닥 충돌 모두 켬
- 직렬화된 `springBones` 목록은 Luxia와 Roro가 비어 있다. Awake에서 다시 찾으므로 문제없다.

**SpringBone 하나의 예**(Luxia `Earring_L`):
- `stiffnessForce` 100, `dragForce` 0.4, `springForce (0,-10,0)`, `radius` 0.05
- y·z 각도 제한 ±50°
- 피벗은 옆의 `Earring_L_Pivot`

---

## 4. 뼈대

### 4.1 세 캐릭터 공통 본 81개

이름과 계층이 세 캐릭터 모두 같다. 경로는 모델 루트 기준 `Root/Hip/Lumbar/Spine/Chest/...`이다.

```
Root
└ Hip
  ├ Lumbar
  │ └ Spine
  │   └ Chest
  │     ├ Neck
  │     │ └ Head
  │     │   └ Head_root
  │     │     └ Face_root
  │     │       ├ eye_L ─ eye_L1, eye_L2
  │     │       └ eye_R ─ eye_R1, eye_R2
  │     ├ Shoulder_L
  │     │ └ UpperArm_L
  │     │   ├ Forearm_L_1
  │     │   │ ├ Elbow_sub_L
  │     │   │ └ Forearm_L_2
  │     │   │   └ Hand_L
  │     │   │     ├ Thumb_L_1 → Thumb_L_2 → Thumb_L_3
  │     │   │     ├ Index_L_1 → _2 → _3 → _4
  │     │   │     ├ Middle_L_1 → _2 → _3 → _4
  │     │   │     ├ Ring_L_1 → _2 → _3 → _4
  │     │   │     └ Little_L_1 → _2 → _3 → _4
  │     │   └ Shoulder_sub_L
  │     └ Shoulder_R   (왼쪽과 같은 구조, _L → _R)
  ├ Thigh_L
  │ ├ Hip_Sub_L
  │ └ Shin_L
  │   ├ Ankle_L
  │   │ └ Toe_L
  │   │   └ Toe_L_end
  │   └ Knee_sub_L
  └ Thigh_R   (왼쪽과 같은 구조)
```

캐릭터 전용 본도 있다.
- **Luxia:** `Chain_1`·`Chain_2`, `Neckless`, 머리카락, 귀걸이, 벨트, 꼬리, 날개
- **Morpho:** 소매 `Sode_*`, 더듬이 `Tactile_*`, 포니테일 `ptail_*`, 눈썹 `Mayu_*`, 팔의 나비 `ButterflyOnArm_*`
- **Roro:** 어깨 천 `Shoulder_cloth_*`, 링 `Ring_1`·`Ring_2`, 유닛 `Unit_*`, 입술 `lip_L`·`lip_R`

전체 경로는 로컬 자료 `<캐릭터> 메뉴 구조.json`의 `nodes`에 있다.

### 4.2 모션이 본에 하는 일 (중요)

- 메뉴 모션 클립은 본마다 위치, 회전, 크기 곡선을 모두 갖고 있다.
  - 위치 곡선이 있는 본은 Luxia 72개, Morpho 58개, Roro 66개다.
  - 그래서 **재생 중에는 본 위치(부모 기준 오프셋)까지 매 프레임 원본 값으로 덮어쓴다.**
- 본은 **모델 루트 기준 경로**로 찾는다(제너릭 리그). 이름이나 경로가 다르면 그 본은 그냥 안 움직이고, 오류는 나지 않는다.
- 따라서 방법 A에서는 다음을 지킨다.
  - 본 이름과 계층을 원본과 똑같이 둔다.
  - **본 위치(길이)도 원본과 같게 둔다.** 다르면 모션이 원본 길이로 되돌려 메시가 일그러진다. 체형이 크게 다르면 방법 B를 쓴다.
- **모션이 건드리는 본(Luxia):**
  - Hip, Lumbar, Spine, Chest, Neck, Head, eye_L, eye_R
  - 어깨, 위팔, `Forearm_*_1`, 손, 손가락 1~3마디
  - 허벅지, 정강이, 발목, 발가락
  - Luxia 전용 `Belt_*`, `Tail_1`, `Wing_root`
- **모션 곡선이 없는 본:** `Root`, 보조 본(`Elbow_sub_*`, `Shoulder_sub_*`, `Knee_sub_*`, `Hip_Sub_*`), `Forearm_*_2`, 손가락 4마디, `Toe_*_end`. 원래 자세 그대로 부모를 따라간다.
- 머리카락이나 치마 같은 흔들 본은 대부분 모션이 건드리지 않고 SpringBone이 움직인다.

---

## 5. 표정 (블렌드셰이프)

### 5.1 이름 목록

모든 이름에 `mor.` 접두어가 붙는다. 세 캐릭터가 같은 32개를 쓰고, Morpho만 `mor.sil`이 하나 더 있다. **메시 안 순서는 캐릭터마다 다르다.**

| 무리 | 이름 |
|---|---|
| 눈꺼풀 | `mor.el_open`, `mor.el_half`, `mor.el_close_1`, `mor.el_close_2`, `mor.el_wink1_L`, `mor.el_wink1_R`, `mor.el_wink2_L`, `mor.el_wink2_R` |
| 눈썹 | `mor.eb_up`, `mor.eb_down`, `mor.eb_smile`, `mor.eb_angry`, `mor.eb_sad`, `mor.eb_surprise`, `mor.eb_conf_1`, `mor.eb_conf_2` |
| 미간 주름 | `mor.siwa_in`, `mor.siwa_up`, `mor.siwa_down`, `mor.siwa_on` |
| 입 모양(모음) | `mor.a`, `mor.i`, `mor.u`, `mor.e`, `mor.o`, `mor.a2`, `mor.i2`, `mor.u2`, `mor.e2`, `mor.o2` |
| 입 | `mor.mo_smile`, `mor.mo_close` |

### 5.2 누가 어떤 셰이프를 어떻게 찾나

| 쓰는 곳 | 셰이프 | 찾는 방법 |
|---|---|---|
| 공용 표정 컨트롤러(클립 64개) | 눈꺼풀 8, 눈썹 8, 주름 4, `mor.sil`, 이름을 못 맞춘 1개 | **이름**(이름의 CRC32가 바인딩 속성값). 순서는 상관없다 |
| uLipSync | 캐릭터마다 다름(아래 표) | **번호** |
| 윤곽선 동기화 | 전부 | **번호** |
| 메뉴 모션 클립 | `mesh/face/face`의 셰이프 곡선 32개 | 현재 얼굴 메시의 이름과 하나도 맞지 않는다(CRC32 대조). 실제로 움직이는지는 확인 못 했다 |

uLipSync 대응이다(음소 → 셰이프 이름, 번호, 최대 가중치). `N`과 `-`는 세 캐릭터 모두 번호가 -1이다.

| 캐릭터 | A | I | U | E | O |
|---|---|---|---|---|---|
| Luxia | `mor.a` 31, 0.68 | `mor.i` 30, 0.51 | `mor.u` 29, 0.63 | `mor.e` 28, 1.0 | `mor.o` 27, 1.0 |
| Morpho | `mor.a2` 32, 0.76 | `mor.i` 3, 1.0 | `mor.u` 2, 1.0 | `mor.e` 1, 1.0 | `mor.o` 4, 1.0 |
| Roro | `mor.a` 0, 0.78 | `mor.i` 31, 1.0 | `mor.u` 30, 1.0 | `mor.a` 0, 0.89 | `mor.o` 28, 1.0 |

### 5.3 표정 상태 이름

`cFacialEyesController`는 `<눈 상태>_<배경 표정>` 이름의 상태로 크로스페이드한다.
- **눈 상태:** Normal, Hanme, Jito, Open, Smile, CloseNormal, CloseSmile, WinkNormalL, WinkNormalR, WinkSmileL, WinkSmileR
- **배경 표정:** Normal, Angly, Sad, Smile
- **깜박임:** 눈 상태 Normal, Hanme, Jito, Open, Smile에는 깜박임용 `_Mepachi` 변형이 있다(5×4×2 + 6×4 = 64클립).

---

## 6. 재질과 셰이더

- **셰이더:** 모두 URP Shader Graph이고, 모델 번들 안에 같이 들어 있다.

  | 셰이더 | 용도 |
  |---|---|
  | `SG_chara_base` | 기본 툰 |
  | `SG_chara_alpha` | 반투명 |
  | `SG_chara_wing` | 날개 |
  | `SG_chara_eyelight` | 눈 반짝임(가산) |
  | `SG_chara_outline`, `SG_chara_00` | 윤곽선 껍데기 |

- **텍스처 슬롯:**
  - `_Tex1`: 색
  - `_Normal_Map`: 노멀맵
  - `_tex_ctrl`, `_tex_ctrl2`: 제어 맵. 그림자나 하이라이트 마스크로 보이지만 채널별 뜻은 확인 못 했다.
  - `_Matcap`: 매트캡
- **자주 보는 값:**
  - `_Cull`: 2면 뒷면 안 그림, 1이면 앞면 안 그림(윤곽선)
  - `_SrcBlend`·`_DstBlend`: 블렌드 방식
  - `_em_boost`, `_EmissiveColor`: 발광 세기와 색
  - `_Shodow_color_custom`, `_custom_shading_dir`: 그림자 색과 방향
  - `_outline_width`: 윤곽선 두께
  - `_Z_offset`: 깊이 보정
- **추천:** 새 셰이더를 만들지 말고 **게임 재질을 복제해 텍스처만 바꾼다.** `new Material(원본)` 뒤 `SetTexture("_Tex1", …)`처럼 하면 된다. 게임 톤이 그대로 나오고, Unity 프로젝트에서 셰이더를 다시 만들 필요가 없다.
- **노멀맵 형식:** 게임 노멀맵은 DXT5nm이다(빨강 255, X는 알파, Y는 초록).
  - Unity에서 Normal map으로 가져와 번들로 만들면 빌드할 때 이 형식으로 바뀐다.
  - PNG를 런타임에 직접 불러올 때는 이 배치로 바꿔 넣어야 한다.
- **윤곽선 껍데기:**
  - `mesh_outline/*`와 `face_outline`은 본체와 **같은 자리의 복사본**이다. Luxia `body_base`와 머리카락의 정점 거리를 재 보니 0mm였다.
  - 부풀리기는 셰이더가 한다.
  - 껍데기 쪽 정점이 더 적다(body_base 10125개 대 9300개). UV 이음새를 합쳐 법선이 끊기지 않게 한 것으로 보인다.
  - 새 모델도 본체 메시 복사본에 윤곽선 재질을 씌우면 된다.

---

## 7. 만드는 방법 (계획)

### 방법 A: 원본 뼈대에 새 메시 입히기 (추천)

**1단계: Blender**
- 로컬 추출본 `Luxia\메뉴\luxia_Menu.blend`를 열어 원본 아마추어를 기준으로 쓴다(미터 단위로 맞춰져 있다).
- 새 메시를 원본 아마추어에 Armature 모디파이어로 붙이고 가중치를 칠한다. 정점 그룹 이름이 곧 본 이름이다.
- **원본 본의 이름, 계층, 위치는 바꾸지 않는다**(4.2절). 흔들 본은 새로 추가해도 된다.
- 얼굴은 원본 `face` 메시를 고쳐 쓰는 게 가장 쉽다(셰이프 키 32개가 이미 있다). 새 얼굴이면 같은 이름(`mor.el_open` 등)으로 셰이프 키를 만든다.
- 윤곽선용 복사본 메시도 같이 만든다.

**2단계: Unity 2021.3.31f1 에셋번들**
- 게임과 같은 버전으로 URP 프로젝트를 만든다.
- FBX 가져오기 설정:
  - Rig는 Generic, 아바타는 만들지 않는다.
  - Optimize Game Objects는 끄고, Blend Shapes는 켠다.
- **확인할 것:**
  - 원본 FBX와 나란히 놓고 크기가 같은지 본다.
  - 블렌드셰이프 이름이 정확히 `mor.el_open` 형태인지 본다. Blender에서 내보내면 이름이 달라질 수 있다.
  - 이름이 다르면 런타임에 `Mesh.AddBlendShapeFrame`으로 이름을 바꾼 메시를 새로 만든다.
- 번들에는 메시(SkinnedMeshRenderer가 붙은 프리팹)와 텍스처만 넣는다.
  - **게임 스크립트(SpringBone 등)는 넣지 않는다.** 스크립트 참조 문제를 피하기 위해서다.
  - 그런 컴포넌트는 모드가 런타임에 붙인다.
- `BuildPipeline.BuildAssetBundles`에 `BuildTarget.StandaloneWindows64`를 넘겨 일반 AssetBundle로 빌드한다. Addressables가 아니어도 된다.

**3단계: GRC2 훅**
- **메뉴:** `cMainMenuLoadModel.generateModelAndAddComponents`의 Postfix에서 처리한다.
  - 이 시점에 원본 모델이 만들어지고 컨트롤러가 연결돼 있다.
  - `cMainMenuLoadModel.getCurrentModel`로 원본 루트를 얻는다.
- **처리 순서:**
  1. `AssetBundle.LoadFromFile`로 번들을 한 번만 불러 캐시한다.
  2. 원본 `mesh/`와 `mesh_outline/` 아래 SkinnedMeshRenderer를 끈다. 얼굴은 4번에서 따로 처리한다.
  3. 새 메시마다 원본 루트 아래에 SkinnedMeshRenderer를 만든다.
     - `bones`와 `rootBone`은 원본 `Root/...`의 같은 이름 Transform으로 다시 연결한다.
     - `sharedMesh`를 넣고, 재질은 원본 복제본에 텍스처를 바꿔 넣는다.
  4. **얼굴:**
     - 원본 `mesh/face/face`와 `face_outline`의 `sharedMesh`를 새 얼굴 메시로 바꾸고 `bones`를 다시 연결한다.
     - 표정 Animator(`mesh/face`)를 `Rebind()`한다.
     - `uLipSyncBlendShape`의 `blendShapes[i].index`를 새 메시의 `GetBlendShapeIndex("mor.a")` 같은 값으로 고친다.
  5. 새 흔들 본이 있으면 `SpringBone`을 붙인 뒤 `FindSpringBones(true)`와 본마다 `Initialize(manager)`를 다시 부른다.
- **컷인:** `cRhythmGameCutInSceneManager.requestAnimation`의 Prefix에서 처리한다.
  - 이 시점에 `mCharactorObjectInstance`가 만들어져 있다.
  - 이 필드는 상시 규칙 2대로 `LazyFieldRef<T, F>`로 읽는다.
  - uLipSync 처리는 필요 없다.
- **로딩 화면:** 2D 스프라이트라 아트워크 PNG 교체 방식을 쓴다.
- **훅을 더하면 같이 고칠 것:**
  - 상시 규칙 1(클래스별 패치, `try-catch` 격리)을 지킨다.
  - `GameCompatibility.ExpectedPatchedMethods`, `GameMethodResolver.TestedParameters`, `HookedMethodBodies.Tested`, [HOOK_MAP](../../GRC%20리드미/maintenance/HOOK_MAP.md)을 같이 고친다(빠뜨리면 테스트가 알려 준다).

**권장 시험 순서**
1. 원본 Luxia 메시를 그대로 번들로 다시 빌드해 갈아 끼운다. 똑같이 보이면 파이프라인이 맞는 것이다.
2. 텍스처만 바꾼 버전을 넣는다.
3. 모양을 고친 메시를 넣는다.
4. 완전히 새 메시를 넣는다.

### 방법 B: 다른 뼈대의 모델을 따라 움직이게 하기

체형이나 뼈대가 완전히 다른 모델에 쓴다.

- 원본 렌더러를 모두 끄고, 새 모델을 자기 뼈대와 가중치 그대로 원본 옆에 만든다.
  - 원본 Animator는 컬링 모드 0(항상 계산)이라 렌더러를 꺼도 본과 셰이프 값은 계속 계산된다.
- 매 `LateUpdate`마다 대응표에 따라 원본 본의 **회전**을 새 모델 본에 옮긴다.
  - 원래 자세 차이는 월드 회전 기준으로 보정한다. 원본 본이 원래 자세에서 돈 만큼을 새 본의 원래 자세에 곱한다.
  - 위치는 Hip만 키 비율로 옮긴다.
- **표정:** 원본 `face`의 셰이프 값을 이름 대응표로 새 얼굴에 복사한다.
- **흔들림:** 새 모델 쪽에 SpringBone을 붙이거나 자체 물리를 쓴다.
- 대응표는 4.1절의 공통 본 81개에서 시작한다.

---

## 8. 체크리스트

- [ ] 본 이름과 경로가 원본과 같은가 (`Root/Hip/Lumbar/...`)
- [ ] 본 위치와 길이가 원본과 같은가 (모션이 위치를 덮어씀)
- [ ] 블렌드셰이프 이름이 `mor.*`로 같은가 (Unity로 가져온 뒤 확인)
- [ ] `face`와 `face_outline`이 같은 메시를 쓰는가
- [ ] uLipSync 번호를 새 메시에 맞게 고쳤는가
- [ ] `Face` 태그가 하나뿐인가 (코드가 마지막 것을 씀)
- [ ] `Awake` 뒤에 붙인 SpringBone을 다시 등록했는가
- [ ] 면 방향이 맞는가 (`_Cull` 2라 뒤집힌 면은 안 보임)
- [ ] 노멀맵이 DXT5nm 배치인가 (런타임 PNG일 때)
- [ ] 메뉴와 컷인 두 곳 모두 바꿨는가
- [ ] Unity `2021.3.31f1`, `StandaloneWindows64`로 빌드했는가

---

## 9. 관련 게임 코드 (로컬 `Decompiled/IntiCreates/`)

| 파일 | 내용 |
|---|---|
| `cMainMenuLoadModel.cs` | 메뉴 모델 로딩과 컨트롤러 연결 |
| `cRhythmGameCutInSceneManager.cs` | 부활 컷인 |
| `cFacialEyesController.cs` | 표정 상태와 깜박임 |
| `cFacialOutlineSynchronizer.cs` | 얼굴 윤곽선 셰이프 복사 |
| `cMotionControllerLuxia.cs`, `cMotionControllerMorpho.cs`, `cMotionControllerRoro.cs` | 모션 상태 |
| `cVoiceTimelineManager.cs` | 대사 타임라인 연결 |
| `sAddressableDirector.cs` | 에셋 로딩 |

SpringBone 동작은 게임 `Managed\com.unity.animations.springbone.dll`을 `ilspycmd`로 디컴파일해 확인했다(`SpringManager`의 `Awake`, `FindSpringBones`).
