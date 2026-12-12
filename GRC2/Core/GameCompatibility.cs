using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace GRC2.Core
{
    /// <summary>
    /// 게임 업데이트 내성 점검. 이 모드는 게임 내부 필드·메서드를 이름으로 건드립니다. 게임이 업데이트되어 이름이 바뀌면
    /// 지금까지는 어디가 왜 깨졌는지 알 수 없었습니다. 이 클래스는 시작할 때 (1) 설치된 게임 빌드가 검증된 빌드와 같은지,
    /// (2) 이름으로 접근하는 필드가 아직 있고 타입이 같은지를 확인해 로그 한 곳에 모아 남깁니다.
    /// 점검은 읽기 전용이며, 결과가 나빠도 모드 동작은 막지 않습니다(진단 전용).
    /// </summary>
    public static class GameCompatibility
    {
        /// <summary>마지막으로 인게임 검증한 Steam Build ID (AGENTS.md 1절과 맞출 것).</summary>
        public const string TestedBuildId = "13530823";

        /// <summary>마지막으로 검증한 Assembly-CSharp.dll의 MVID. Steam이 아닌 사본에서도 업데이트 여부를 알 수 있습니다.</summary>
        public const string TestedAssemblyMvid = "90b8351d-201c-4b67-8d98-87031a628c8e";

        /// <summary>검증 빌드에서의 커스텀 MusicID 시작 번호(원본 곡 마지막 ID 53 + 1). 다르면 게임에 원본 곡이 추가된 것입니다.</summary>
        public const int TestedCustomMusicIdStart = 54;

        /// <summary>
        /// 마지막으로 검증한 MelonLoader 버전(주.부.수). 게임이 그대로여도 MelonLoader를 올리면 Harmony 동작
        /// (예: <c>HarmonyDontPatchAll</c>, 자동 패치 규칙)과 Unity 바인딩이 바뀔 수 있어 따로 봅니다(2026-11-24).
        /// </summary>
        public const string TestedMelonLoaderVersion = "0.7.3";

        /// <summary>마지막으로 검증한 Unity 엔진 버전(<c>Application.unityVersion</c>). 바뀌면 TMP·VideoPlayer·오디오 동작이 달라질 수 있습니다.</summary>
        public const string TestedUnityVersion = "2021.3.31f1";

        /// <summary>어셈블리 버전을 "주.부.수"로 줄입니다(0.7.3.0 → 0.7.3). null이면 null.</summary>
        public static string ToThreePartVersion(Version version)
        {
            if (version == null)
                return null;
            int build = version.Build < 0 ? 0 : version.Build;
            return $"{version.Major}.{version.Minor}.{build}";
        }

        /// <summary>지금 로드된 MelonLoader 어셈블리의 버전(주.부.수). const인 BuildInfo.Version은 빌드 때 박히므로 쓰지 않습니다.</summary>
        public static string RuntimeMelonLoaderVersion()
        {
            try { return ToThreePartVersion(typeof(MelonLogger).Assembly.GetName().Version); }
            catch { return null; }
        }

        /// <summary>
        /// 모드가 직접 기대하는 게임 enum 상수·const 값 계약. 게임 업데이트로 값이 바뀌면 시작 로그와 테스트가 잡습니다.
        ///
        /// 주의: C#은 enum 멤버와 <c>const</c> 필드를 <b>모드 DLL을 빌드할 때 숫자로 박아 넣습니다</b>(인라인).
        /// 그래서 <c>(int)MusicID.UNIQUE_TOP</c>처럼 코드로 읽으면 게임이 값을 바꿔도 예전 빌드의 숫자가 나와
        /// 점검이 영원히 통과합니다(2026-11-20까지의 버그). 실제 값은 반드시 이름으로 런타임에 읽습니다
        /// (<see cref="RuntimeEnumValue"/>, <see cref="RuntimeConstValue"/>).
        /// </summary>
        public struct ConstantContract
        {
            /// <summary>소유 타입 이름(enum 이름 또는 클래스 이름). 소스 커버리지 테스트가 씁니다.</summary>
            public readonly string OwnerName;
            /// <summary>enum 멤버 또는 const 필드 이름.</summary>
            public readonly string MemberName;
            public readonly int Expected;
            /// <summary>네임스페이스를 붙인 소유 타입 이름. <c>State</c>처럼 같은 이름이 여럿인 enum을 가립니다(가상 업데이트 시험이 씀).</summary>
            internal readonly string OwnerFullName;
            private readonly Func<int?> _readActual;

            public ConstantContract(string ownerName, string memberName, int expected, Func<int?> readActual, string ownerFullName = null)
            {
                OwnerFullName = ownerFullName ?? ownerName;
                OwnerName = ownerName;
                MemberName = memberName;
                Expected = expected;
                _readActual = readActual;
            }

            public string Description => $"{OwnerName}.{MemberName}";

            /// <summary>지금 로드된 게임 어셈블리의 값. 이름이 없으면 null.</summary>
            public int? Actual => _readActual?.Invoke();

            public bool IsBroken => Actual != Expected;

            public override string ToString()
            {
                var actual = Actual;
                return actual.HasValue
                    ? $"{Description}: 기대 {Expected}, 현재 {actual.Value}"
                    : $"{Description}: 기대 {Expected}, 현재 없음(이름이 바뀌었거나 삭제됨)";
            }
        }

        private static Assembly FindLoadedOrLoadAssembly(string assemblyName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name;
                try { name = asm.GetName().Name; }
                catch { continue; }
                if (string.Equals(name, assemblyName, StringComparison.OrdinalIgnoreCase))
                    return asm;
            }

            try { return Assembly.Load(assemblyName); }
            catch { return null; }
        }

        private static Assembly FindGameAssembly() => FindLoadedOrLoadAssembly("Assembly-CSharp");

        private static Type ResolveType(Assembly asm, string fullName)
        {
            if (asm == null || string.IsNullOrEmpty(fullName))
                return null;
            try { return asm.GetType(fullName, throwOnError: false); }
            catch { return null; }
        }

        private static string ShortTypeName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
                return string.Empty;
            int plus = fullName.LastIndexOf('+');
            int dot = fullName.LastIndexOf('.');
            int idx = Math.Max(plus, dot);
            return idx >= 0 ? fullName.Substring(idx + 1) : fullName;
        }

        private static ConstantContract EnumContract(Assembly gameAsm, string ownerFullName, string memberName, int expected)
            => new ConstantContract(ShortTypeName(ownerFullName), memberName, expected, () => RuntimeEnumValue(ResolveType(gameAsm, ownerFullName), memberName), ownerFullName);

        private static ConstantContract ConstContract(Assembly gameAsm, string ownerFullName, string fieldName, int expected)
            => new ConstantContract(ShortTypeName(ownerFullName), fieldName, expected, () => RuntimeConstValue(ResolveType(gameAsm, ownerFullName), fieldName), ownerFullName);

        private static readonly Lazy<ConstantContract[]> _constantContracts =
            new Lazy<ConstantContract[]>(BuildConstantContracts, System.Threading.LazyThreadSafetyMode.PublicationOnly);

        /// <summary>
        /// 모드 코드가 이름으로 쓰는 게임 enum 멤버·const 전부. 소스에서 새 게임 enum 멤버를 쓰면
        /// <c>ConstantContracts_CoverEveryGameEnumMemberInSource</c> 테스트가 여기 한 줄 넣으라고 실패합니다.
        /// 정적 생성자(.cctor)나 단일 빌드 메서드에 <c>typeof(게임타입)</c> 토큰을 직접 박으면 타입 하나가 사라졌을 때
        /// 전체 계약 배열과 진단 기능이 한꺼번에 TypeLoadException으로 마비되므로 이름으로 지연 해석합니다.
        /// </summary>
        public static ConstantContract[] ConstantContracts => _constantContracts.Value;

        private static ConstantContract[] BuildConstantContracts()
        {
            var gameAsm = FindGameAssembly();
            return new[]
            {
                // MusicID 범위(CustomMusicIdRegistry): 512 = 세이브 경계, 8000 이상 = 튜토리얼·미리보기 전용.
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+MusicID", "SAVEABLE_ID_END", 512),
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+MusicID", "UNIQUE_TOP", 8000),
                // BGM 48kHz 전제(알려진_문제 B1).
                ConstContract(gameAsm, "IntiCreates.cBGMBeatManager", "defaultFrequency", 48000),
                // 노트 변환(EnumValueHelper·BmsNoteConverter): 값이 바뀌면 노트 종류·방향·레인이 엉뚱하게 주입됩니다.
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Touch", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Flick", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Fairy", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Hold", 3),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Hold_Middle", 5),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_BOTTOM", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_BOTTOM", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_BOTTOM", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_MIDDLE", 3),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_MIDDLE", 4),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_MIDDLE", 5),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_TOP", 6),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_TOP", 7),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_TOP", 8),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "NUM", 9), // slideEndFlickDirection "없음" 표시(NoteCreateDataBuilder)
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_1", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_2", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_3", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteLaneLeftRight", "Left", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteLaneLeftRight", "Right", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.TurnDirection", "Right", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.TurnDirection", "Left", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteSize", "Scale1", 0),
                // 판정(JudgePerfectPatch·AutoPlayPatch 등).
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "PERFECT", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "MISS", 4),
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "INVALID", 5),
                // 일시정지 상태 및 곡 출처 분류(SceneDetector·MusicScrollViewHooks, R16).
                EnumContract(gameAsm, "IntiCreates.cRythmGamePauseMenuHud+State", "Active", 2),
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+SorceTitleID", "OTHER", 7),
                // 곡 선택 시리즈 필터(CustomSeriesFilterPatch). 커스텀 값은 FilterMethod_Series 최댓값 + 1(현재 4)이라
                // 게임이 시리즈 값을 늘리면 세이브에 남은 커스텀 값의 뜻이 바뀔 수 있어 확인합니다.
                EnumContract(gameAsm, "IntiCreates.cMusicSelectScrollView+FilterMethodKind", "Sorce_Series", 1),
                EnumContract(gameAsm, "IntiCreates.cMusicSelectScrollView+FilterMethod_Series", "VARAETY", 3),
                // 커스텀 필터 버튼의 키보드/패드 이동 연결(CustomSeriesFilterPatch).
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Left", 0),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Right", 1),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Up", 2),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Bottom", 3),
            };
        }

        /// <summary>enum 멤버의 값을 지금 로드된 게임 어셈블리에서 이름으로 읽습니다. 이름이 없으면 null.</summary>
        public static int? RuntimeEnumValue(Type enumType, string memberName)
        {
            try
            {
                if (enumType == null || !enumType.IsEnum || string.IsNullOrEmpty(memberName))
                    return null;
                if (!Enum.IsDefined(enumType, memberName))
                    return null;
                return Convert.ToInt32(Enum.Parse(enumType, memberName));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>정수 const/static 필드 값을 지금 로드된 게임 어셈블리에서 이름으로 읽습니다. 없으면 null.</summary>
        public static int? RuntimeConstValue(Type owner, string fieldName)
        {
            try
            {
                var field = owner?.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null)
                    return null;
                return Convert.ToInt32(field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 범위 계산처럼 값 자체가 필요한 곳에서 씁니다. 런타임 값을 우선하고, 이름이 없어졌으면 빌드 당시 값으로 대체합니다.
        /// </summary>
        public static int RuntimeEnumValueOr(Type enumType, string memberName, int fallback)
            => RuntimeEnumValue(enumType, memberName) ?? fallback;

        /// <summary>상수 계약 중 깨진 것을 설명 문자열로 돌려줍니다.</summary>
        public static List<string> FindBrokenConstantContracts()
        {
            var broken = new List<string>();
            foreach (var contract in ConstantContracts)
            {
                int? actual = contract.Actual;
                if (actual != contract.Expected)
                {
                    broken.Add(actual.HasValue
                        ? $"{contract.Description}: 기대 {contract.Expected}, 현재 {actual.Value}"
                        : $"{contract.Description}: 기대 {contract.Expected}, 현재 없음(이름이 바뀌었거나 삭제됨)");
                }
            }

            return broken;
        }
        public struct FieldContract
        {
            public readonly Type Owner;
            public readonly string Name;
            public readonly Type FieldType;
            private readonly string _ownerNameFallback;
            private readonly string _fieldTypeNameFallback;

            public FieldContract(Type owner, string name, Type fieldType)
                : this(owner, name, fieldType, owner?.Name, fieldType?.Name)
            {
            }

            internal FieldContract(Type owner, string name, Type fieldType, string ownerNameFallback, string fieldTypeNameFallback)
            {
                Owner = owner;
                Name = name;
                FieldType = fieldType;
                _ownerNameFallback = ownerNameFallback;
                _fieldTypeNameFallback = fieldTypeNameFallback;
            }

            public override string ToString()
            {
                string ownerName = Owner?.Name ?? _ownerNameFallback ?? "(없음)";
                string fieldTypeName = FieldType?.Name ?? _fieldTypeNameFallback ?? "(없음)";
                return $"{ownerName}.{Name} ({fieldTypeName})";
            }
        }

        private static readonly Lazy<FieldContract[]> _fieldContracts =
            new Lazy<FieldContract[]>(BuildFieldContracts, System.Threading.LazyThreadSafetyMode.PublicationOnly);

        public static FieldContract[] FieldContracts => _fieldContracts.Value;

        private static FieldContract ResolveFieldContract(Type owner, string name, Type fieldType, string ownerFallback, string fieldTypeFallback)
            => new FieldContract(owner, name, fieldType, ownerFallback, fieldTypeFallback);

        private static FieldContract[] BuildFieldContracts()
        {
            var gameAsm = FindGameAssembly();
            var audioAsm = FindLoadedOrLoadAssembly("UnityEngine.AudioModule");
            var coreAsm = FindLoadedOrLoadAssembly("UnityEngine.CoreModule");
            var uiAsm = FindLoadedOrLoadAssembly("UnityEngine.UI");
            var tmpAsm = FindLoadedOrLoadAssembly("Unity.TextMeshPro");

            Type Game(string fullName) => ResolveType(gameAsm, fullName);

            var tPauseHud = Game("IntiCreates.cRythmGamePauseMenuHud");
            var tFairyMusicData = Game("IntiCreates.FairyNoteEditorLoader+MusicData");
            var tArtWorkManager = Game("IntiCreates.cMusicSelectArtWorkManager");
            var tAudioSource = ResolveType(audioAsm, "UnityEngine.AudioSource");
            var tArtWork = Game("IntiCreates.cMusicSelectArtWork");
            var tImage = ResolveType(uiAsm, "UnityEngine.UI.Image");
            var tScrollItemList = typeof(List<>);
            var tScrollItemData = Game("IntiCreates.MusicSelectScrollItemData");
            var tScrollItemListType = tScrollItemData != null ? tScrollItemList.MakeGenericType(tScrollItemData) : null;
            var tNoteCreateData = Game("IntiCreates.FairyNoteEditorLoader+NoteCreateData");
            var tNoteCreateDataArr = tNoteCreateData != null ? tNoteCreateData.MakeArrayType() : null;
            var tCoroutine = ResolveType(coreAsm, "UnityEngine.Coroutine");
            var tResultInitParam = Game("IntiCreates.cRythmGameResultSceneManageObject+InitializeParam");
            var tMusicLvUI = Game("IntiCreates.cUIMusicLVLoopImage");
            var tTmpText = ResolveType(tmpAsm, "TMPro.TextMeshProUGUI");
            var tClearBadgeArr = ResolveType(gameAsm, "IntiCreates.RythmGame.ResultClearBadge")?.MakeArrayType();
            var tMusicId = Game("IntiCreates.soRythmGameMusicDataMap+MusicID");
            var tMainCharactor = Game("IntiCreates.PCD+MainCharactor");
            var tNoteLane = Game("IntiCreates.RythmGame.FairyMode.NoteLaneLeftRight");
            var tNoteSubLane = Game("IntiCreates.RythmGame.FairyMode.NoteSubLaneType");
            var tNoteTypeId = Game("IntiCreates.RythmGame.FairyMode.NoteTypeId");
            var tNoteSize = Game("IntiCreates.RythmGame.NoteSize");
            var tNoteDir = Game("IntiCreates.RythmGame.NoteDirectionIndex");
            var tTurnDir = Game("IntiCreates.RythmGame.TurnDirection");

            var tRythmGameManager = Game("IntiCreates.cRythmGameManager");
            var tSelectUiUpdater = Game("IntiCreates.cMusicSelectSceneUIUpdater");
            var tPreMusicStart = Game("IntiCreates.cMusicSelectPreMusicStartWindowManager");
            var tScrollView = Game("IntiCreates.cMusicSelectScrollView");
            var tNotesManager = Game("IntiCreates.cFairyModeNotesManager");
            var tHoldWork = Game("IntiCreates.cFairyHoldNoteWork");
            var tSlideWork = Game("IntiCreates.cFairySlideNoteWork");
            var tMovieManager = Game("IntiCreates.cPlayMovieSceneManager");
            var tResultUpdater = Game("IntiCreates.cRythmGameResultSceneUpdater");
            var tSelectingUi = Game("IntiCreates.cMusicSelectSceneSelectingMusicUI");
            var tPlayerMusicPlayData = Game("IntiCreates.sSaveDataDirector+PlayerMusicPlayData");
            var tMapMusicData = Game("IntiCreates.soRythmGameMusicDataMap+MusicData");

            return new[]
            {
                ResolveFieldContract(tRythmGameManager, "mPauseMenuWork", tPauseHud, "cRythmGameManager", "cRythmGamePauseMenuHud"),
                ResolveFieldContract(tRythmGameManager, "mRythmGameMusicData", tFairyMusicData, "cRythmGameManager", "MusicData"),
                ResolveFieldContract(tSelectUiUpdater, "mArtWorkAndMusicDetail", tArtWorkManager, "cMusicSelectSceneUIUpdater", "cMusicSelectArtWorkManager"),
                ResolveFieldContract(tSelectUiUpdater, "mPreviewAudioSorce", tAudioSource, "cMusicSelectSceneUIUpdater", "AudioSource"),
                ResolveFieldContract(tSelectUiUpdater, "mAmbientAudioSorce", tAudioSource, "cMusicSelectSceneUIUpdater", "AudioSource"),
                ResolveFieldContract(tArtWorkManager, "mArtWork", tArtWork, "cMusicSelectArtWorkManager", "cMusicSelectArtWork"),
                ResolveFieldContract(tPreMusicStart, "mArtworkImage", tImage, "cMusicSelectPreMusicStartWindowManager", "Image"),
                ResolveFieldContract(tScrollView, "mCellHaviableMusicDataList", tScrollItemListType, "cMusicSelectScrollView", "List`1"),
                ResolveFieldContract(tNotesManager, "mIsCurrentAutoPlay", typeof(bool), "cFairyModeNotesManager", "Boolean"),
                ResolveFieldContract(tNotesManager, "mFairyNoteCreateDataArray", tNoteCreateDataArr, "cFairyModeNotesManager", "NoteCreateData[]"),
                ResolveFieldContract(tNotesManager, "tap_perfectJudgeRange", typeof(float), "cFairyModeNotesManager", "Single"),
                ResolveFieldContract(tNotesManager, "tap_greatJudgeRange", typeof(int), "cFairyModeNotesManager", "Int32"),
                ResolveFieldContract(tNotesManager, "tap_goodJudgeRange", typeof(int), "cFairyModeNotesManager", "Int32"),
                ResolveFieldContract(tNotesManager, "tap_badJudgeRange", typeof(int), "cFairyModeNotesManager", "Int32"),
                ResolveFieldContract(tHoldWork, "mIsJudgedFirst", typeof(bool), "cFairyHoldNoteWork", "Boolean"),
                ResolveFieldContract(tSlideWork, "mIsJudgedFirstNote", typeof(bool), "cFairySlideNoteWork", "Boolean"),
                ResolveFieldContract(tMovieManager, "mUpdateSwapCoroutine", tCoroutine, "cPlayMovieSceneManager", "Coroutine"),
                ResolveFieldContract(tResultUpdater, "mOldPlayHighScore", typeof(int), "cRythmGameResultSceneUpdater", "Int32"),
                ResolveFieldContract(tResultUpdater, "mSceneInitializeParam", tResultInitParam, "cRythmGameResultSceneUpdater", "InitializeParam"),
                ResolveFieldContract(tResultUpdater, "mMusicLVUI", tMusicLvUI, "cRythmGameResultSceneUpdater", "cUIMusicLVLoopImage"),
                ResolveFieldContract(tResultUpdater, "mMusicNameText", tTmpText, "cRythmGameResultSceneUpdater", "TextMeshProUGUI"),
                ResolveFieldContract(tResultUpdater, "mArtWorkImage", tImage, "cRythmGameResultSceneUpdater", "Image"),
                ResolveFieldContract(tSelectingUi, "mMusicNameText", tTmpText, "cMusicSelectSceneSelectingMusicUI", "TextMeshProUGUI"),
                // 세이브 슬롯 확장(CustomMusicIdRegistry.EnsureSaveSlots): 커스텀 MusicID 저장 필드 보호 (R9)
                ResolveFieldContract(tPlayerMusicPlayData, "highScoreArray", typeof(int[]), "PlayerMusicPlayData", "Int32[]"),
                ResolveFieldContract(tPlayerMusicPlayData, "maxComboArray", typeof(int[]), "PlayerMusicPlayData", "Int32[]"),
                ResolveFieldContract(tPlayerMusicPlayData, "playCountArray", typeof(int[]), "PlayerMusicPlayData", "Int32[]"),
                ResolveFieldContract(tPlayerMusicPlayData, "playFlagArray", tClearBadgeArr, "PlayerMusicPlayData", "ResultClearBadge[]"),
                ResolveFieldContract(tPlayerMusicPlayData, "isNew", typeof(bool), "PlayerMusicPlayData", "Boolean"),
                // 게임 원본 곡 데이터(soRythmGameMusicDataMap.MusicData): 핵심 식별자 및 캐릭터/영상 필드 보호 (R10)
                ResolveFieldContract(tMapMusicData, "id", tMusicId, "MusicData", "MusicID"),
                ResolveFieldContract(tMapMusicData, "charactorID", tMainCharactor, "MusicData", "MainCharactor"),
                ResolveFieldContract(tMapMusicData, "movieClipFileName", typeof(string), "MusicData", "String"),
                // 곡 종료·페이드 샘플 데이터(FairyNoteEditorLoader.MusicData): BgmGameEndMonitor가 직접 쓰는 필드 보호 (14차 감사)
                ResolveFieldContract(tFairyMusicData, "musicFadeOutStartSample", typeof(int), "MusicData", "Int32"),
                ResolveFieldContract(tFairyMusicData, "musicFadeOutEndSample", typeof(int), "MusicData", "Int32"),
                ResolveFieldContract(tFairyMusicData, "screenFadeOutStartSample", typeof(int), "MusicData", "Int32"),
                ResolveFieldContract(tFairyMusicData, "screenFadeOutEndSample", typeof(int), "MusicData", "Int32"),
                ResolveFieldContract(tFairyMusicData, "offset", typeof(int), "MusicData", "Int32"),
                // 게임 노트 데이터(FairyNoteEditorLoader.NoteCreateData): 노트 생성·주입 핵심 필드 보호 (R11·R16)
                ResolveFieldContract(tNoteCreateData, "perfectSample", typeof(int), "NoteCreateData", "Int32"),
                ResolveFieldContract(tNoteCreateData, "laneLeftRightID", tNoteLane, "NoteCreateData", "NoteLaneLeftRight"),
                ResolveFieldContract(tNoteCreateData, "subLaneID", tNoteSubLane, "NoteCreateData", "NoteSubLaneType"),
                ResolveFieldContract(tNoteCreateData, "noteTypeID", tNoteTypeId, "NoteCreateData", "NoteTypeId"),
                ResolveFieldContract(tNoteCreateData, "noteSize", tNoteSize, "NoteCreateData", "NoteSize"),
                ResolveFieldContract(tNoteCreateData, "directionIndex", tNoteDir, "NoteCreateData", "NoteDirectionIndex"),
                ResolveFieldContract(tNoteCreateData, "slideEndFlickDirection", tNoteDir, "NoteCreateData", "NoteDirectionIndex"),
                ResolveFieldContract(tNoteCreateData, "turnDireciton", tTurnDir, "NoteCreateData", "TurnDirection"),
                ResolveFieldContract(tNoteCreateData, "connectNodeDataArray", tNoteCreateDataArr, "NoteCreateData", "NoteCreateData[]"),
                ResolveFieldContract(tNoteCreateData, "simultaneouslyNote", tNoteCreateData, "NoteCreateData", "NoteCreateData"),
                ResolveFieldContract(tNoteCreateData, "isSimultaneouslyNoteConnectNote", typeof(bool), "NoteCreateData", "Boolean"),
                ResolveFieldContract(tNoteCreateData, "isSameTimingWithFlick", typeof(bool), "NoteCreateData", "Boolean"),
                ResolveFieldContract(tNoteCreateData, "isNearByFrontFlick4TapOrHold", typeof(bool), "NoteCreateData", "Boolean"),
                ResolveFieldContract(tNoteCreateData, "isNearByFrontSlideEnd4Flick", typeof(bool), "NoteCreateData", "Boolean"),
                ResolveFieldContract(tNoteCreateData, "isLast", typeof(bool), "NoteCreateData", "Boolean"),
            };
        }

        /// <summary>필드 계약 중 지금 게임 어셈블리에서 깨진 것(없거나 타입이 다름)을 설명 문자열로 돌려줍니다. 부작용이 없어 테스트에서도 씁니다.</summary>
        public static List<string> FindBrokenFieldContracts()
            => FindBrokenFieldContracts(FieldContracts);

        internal static List<string> FindBrokenFieldContracts(IEnumerable<FieldContract> contracts)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;

            var broken = new List<string>();
            if (contracts == null)
                return broken;

            foreach (var contract in contracts)
            {
                if (contract.Owner == null)
                {
                    broken.Add($"{contract} - 소유 타입 없음(이름이 바뀌었거나 삭제됨)");
                    continue;
                }

                if (contract.FieldType == null)
                {
                    broken.Add($"{contract} - 기대 필드 타입 없음(이름이 바뀌었거나 삭제됨)");
                    continue;
                }

                FieldInfo field = null;
                for (var type = contract.Owner; type != null && field == null; type = type.BaseType)
                    field = type.GetField(contract.Name, flags | BindingFlags.DeclaredOnly);

                if (field == null)
                    broken.Add($"{contract} - 필드 없음(이름이 바뀌었거나 삭제됨)");
                else if (field.IsStatic)
                    broken.Add($"{contract} - 정적 필드로 변경됨(인스턴스 필드 기대)");
                else if (field.FieldType != contract.FieldType)
                    broken.Add($"{contract} - 타입 변경: 현재 {field.FieldType.Name}");
            }

            return broken;
        }

        /// <summary>시작 로그에 하나씩 적는 모드 참조 실패 수 상한. 나머지는 개수만 남깁니다.</summary>
        private const int MaxLoggedReferenceFailures = 20;

        /// <summary>Harmony 적용 전에 SceneDetector가 돌린 모드 IL 참조 점검 결과(R12). 돌리지 못했으면 null.</summary>
        public static Helpers.ModReferenceScanner.Result ModReferenceScan { get; private set; }

        public static void SetModReferenceScan(Helpers.ModReferenceScanner.Result scan) => ModReferenceScan = scan;

        internal static int CountModReferenceScanProblems(Helpers.ModReferenceScanner.Result scan, out bool warnUnreliable)
        {
            if (scan == null)
            {
                warnUnreliable = false;
                return 0;
            }

            warnUnreliable = !scan.IsReliable;
            return scan.Failures.Count + (warnUnreliable ? 1 : 0);
        }

        /// <summary>
        /// 모드 참조 점검 결과를 로그와 보고서에 남깁니다. 확정 실패 하나하나가 "그 메서드가 처음 불릴 때 JIT에서 실패"를 뜻합니다.
        /// 패치 클래스에 닿는 실패는 SceneDetector가 그 클래스를 적용하지 않고 훅 실패(<see cref="HookFailures"/>)로도 기록합니다.
        /// </summary>
        private static void LogModReferenceScan(CompatReport report)
        {
            var scan = ModReferenceScan;
            if (scan == null)
            {
                MelonLogger.Msg("[호환성] 모드 참조 점검을 돌리지 못했습니다(Harmony 초기화 전 오류).");
                report.AddNote("모드 참조 점검을 돌리지 못함(Harmony 초기화 전 오류)");
                return;
            }

            report.GameReferences = scan.GameReferences;
            CountModReferenceScanProblems(scan, out bool warnUnreliable);
            for (int i = 0; i < scan.Failures.Count && i < MaxLoggedReferenceFailures; i++)
            {
                string message = $"[호환성] 모드 코드가 찾지 못한 참조: {scan.Failures[i]} (이 메서드는 처음 불릴 때 실패합니다)";
                MelonLogger.Error(message);
                report.AddProblem(message);
            }
            if (scan.Failures.Count > MaxLoggedReferenceFailures)
            {
                int elided = scan.Failures.Count - MaxLoggedReferenceFailures;
                string message = $"[호환성] 모드 코드가 찾지 못한 참조 {elided}건 더 있음(생략).";
                MelonLogger.Error(message);
                report.AddProblem(message, elided);
            }

            if (warnUnreliable)
            {
                string message = "[호환성] 참조 점검 신뢰도가 낮아(실패·미판정 과다 또는 해석 0건) 훅을 끄지 않았습니다. 점검 자체를 의심하세요(런타임·MelonLoader 변경).";
                MelonLogger.Warning(message);
                report.AddProblem(message);
            }

            if (scan.UnknownErrors > 0)
            {
                MelonLogger.Msg($"[호환성] 모드 참조 점검이 판단하지 못한 항목 {scan.UnknownErrors}개(문제로 세지 않음).");
                report.AddNote($"모드 참조 점검이 판단하지 못한 항목 {scan.UnknownErrors}개");
            }

            Helpers.ModLog.Verbose($"[호환성] 모드 참조 점검: 메서드 {scan.ScannedMethods}개, 외부 참조 {scan.ResolvedReferences}개(게임·엔진 {scan.GameReferences}개), {scan.ElapsedMs}ms");
        }

        /// <summary>
        /// 검증 빌드에서 Harmony가 패치하는 게임 메서드 수(42차 감사, R27). <c>AuditRound42Tests</c>가 모드의 실제 패치 대상 수와,
        /// <c>AuditRound31Tests</c>가 인수인계 문서의 "패치된 게임 메서드 n개"와 맞춥니다. 훅을 넣거나 빼면 이 값도 고칩니다.
        /// 시작할 때 실제 수가 이보다 적으면 <c>TargetMethods</c>가 대상을 조용히 놓쳤거나 훅이 빠진 것이라 문제로 셉니다.
        /// </summary>
        public const int ExpectedPatchedMethodCount = 47;

        /// <summary>
        /// 검증 빌드에서 Harmony가 패치하는 게임 메서드의 <c>형식.메서드</c> 이름(서수 정렬, 52차 감사, R29). 길이는 <see cref="ExpectedPatchedMethodCount"/>와 같고
        /// <c>AuditRound52Tests</c>가 모드의 실제 패치 대상과 맞춥니다. 예전 시작 점검은 "47개보다 n개 적다"만 알려, 게임 업데이트 뒤 어느 훅이 빠졌는지
        /// 로그 수천 줄에서 찾아야 했습니다. 이제 빠진 이름을 보고서 문제 줄에 바로 적습니다. 훅을 넣거나 빼면 이 목록과 개수를 같이 고칩니다.
        /// </summary>
        internal static readonly string[] ExpectedPatchedMethods =
        {
            "Application.isDLCEnable",
            "MusicData.getArrangerText",
            "MusicData.getArtistText",
            "MusicData.getCDTitleText",
            "MusicData.getComposerText",
            "MusicData.getGameTitleText",
            "MusicData.getLylicistText",
            "MusicData.getNoteCreaterText",
            "SteamAPI.Init",
            "SteamAPI.RestartAppIfNecessary",
            "SteamAPI.RunCallbacks",
            "SteamAPI.Shutdown",
            "SteamApps.BIsDlcInstalled",
            "SteamApps.GetCurrentGameLanguage",
            "TMP_Text.set_text",
            "Text.set_text",
            "cDlcDirector.Initialize",
            "cDlcDirector.IsNotYetPurchased",
            "cFairyModeNotesManager.countAllJudgeNum",
            "cFairyModeNotesManager.createAllNote",
            "cFairyModeNotesManager.setIsAutoPlay",
            "cMusicSelectArtWork.requestSetArtworkSprite",
            "cMusicSelectArtWorkManager.requestSetMusicData",
            "cMusicSelectPreMusicStartWindowManager.updateDispParam",
            "cMusicSelectSceneSelectingMusicUI.setDispMusicData",
            "cMusicSelectSceneUIUpdater.backToPreScreen",
            "cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow",
            "cMusicSelectSceneUIUpdater.initalizeForFirstScreen",
            "cMusicSelectSceneUIUpdater.initializePreDataLoad",
            "cMusicSelectSceneUIUpdater.noticeChangedMusic",
            "cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData",
            "cMusicSelectSceneUIUpdater.startRythmGame",
            "cMusicSelectScrollView.doFilterMusicList",
            "cMusicSelectScrollView.initializeMusicDataByDefault",
            "cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow",
            "cNotecWorkBase.getNoteSpeed",
            "cNotecWorkBase.onJudgeMent",
            "cNotecWorkBase.simulate",
            "cPlayMovieSceneManager.requestPlay",
            "cRythmGameManager.coMonitorGameEnd",
            "cRythmGameResultSceneUpdater.coLoadAssets",
            "cRythmGameResultSceneUpdater.coUpdateResultAnim",
            "cRythmGameResultSceneUpdater.initializePreFade",
            "sAddressableDirector.isNotYetPurchased",
            "sAddressableDirector.isUsableDlc",
            "sSaveDataDirector.requestGameDataSaveToFile",
            "soRythmGameMusicDataMap.getIsUsableMusicID",
        };

        /// <summary>SceneDetector가 Harmony 적용 뒤 기록한 실제 패치 메서드 수. 세지 못했으면 null.</summary>
        public static int? PatchedMethodCount { get; private set; }

        private static readonly List<string> _patchedMethodNames = new List<string>();
        private static readonly List<System.Reflection.MethodBase> _patchedMethods = new List<System.Reflection.MethodBase>();

        /// <summary>실제로 패치된 게임 메서드의 <c>형식.메서드</c> 이름(서수 정렬). <see cref="RecordPatchedMethods"/> 전에는 비어 있습니다.</summary>
        public static IReadOnlyList<string> PatchedMethodNames => _patchedMethodNames;

        public static void RecordPatchedMethodCount(int count) => PatchedMethodCount = count;

        /// <summary>Harmony가 실제로 패치한 메서드 목록을 이름과 수로 기록합니다(R29). null이면 아무것도 바꾸지 않습니다.</summary>
        public static void RecordPatchedMethods(IEnumerable<System.Reflection.MethodBase> methods)
        {
            if (methods == null)
                return;
            _patchedMethodNames.Clear();
            _patchedMethods.Clear();
            foreach (var method in methods)
            {
                _patchedMethods.Add(method);
                _patchedMethodNames.Add(FormatPatchedMethod(method));
            }
            _patchedMethodNames.Sort(StringComparer.Ordinal);
            PatchedMethodCount = _patchedMethodNames.Count;
        }

        /// <summary>HOOK_MAP과 같은 <c>형식.메서드</c> 표기(중첩·네임스페이스 없이 선언 형식의 짧은 이름).</summary>
        internal static string FormatPatchedMethod(System.Reflection.MethodBase method)
        {
            if (method == null)
                return "?";
            return (method.DeclaringType?.Name ?? "?") + "." + method.Name;
        }

        /// <summary>
        /// <paramref name="expected"/>에 있지만 <paramref name="actual"/>에 없는 이름(서수 정렬). 같은 이름이 여러 번이면 개수까지 비교합니다
        /// (오버로드 둘을 모두 패치하는 경우 하나만 빠져도 잡음).
        /// </summary>
        internal static List<string> FindMissingPatchedMethods(IEnumerable<string> expected, IEnumerable<string> actual)
        {
            var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
            if (actual != null)
            {
                foreach (var name in actual)
                {
                    if (name == null)
                        continue;
                    remaining.TryGetValue(name, out int n);
                    remaining[name] = n + 1;
                }
            }

            var missing = new List<string>();
            if (expected == null)
                return missing;
            foreach (var name in expected)
            {
                if (name == null)
                    continue;
                if (remaining.TryGetValue(name, out int n) && n > 0)
                    remaining[name] = n - 1;
                else
                    missing.Add(name);
            }
            missing.Sort(StringComparer.Ordinal);
            return missing;
        }

        /// <summary>빠진 훅 이름으로 만든 문제 문구. 빠진 것이 없으면 null.</summary>
        internal static string DescribeMissingPatchedMethods(IReadOnlyList<string> missing)
        {
            if (missing == null || missing.Count == 0)
                return null;
            return $"[호환성] 패치되지 않은 훅 대상 {missing.Count}개: {string.Join(", ", missing)} - " +
                "대상 메서드가 사라졌거나 이름·시그니처가 바뀌었습니다(HOOK_MAP.md에서 이 이름을 찾으세요).";
        }

        /// <summary>패치 수 판정: 기대보다 적으면 문제 문구, 같거나 많으면 null(많은 것은 참고만).</summary>
        internal static string DescribePatchedMethodShortfall(int? actual, int expected)
        {
            if (!actual.HasValue || actual.Value >= expected)
                return null;
            return $"[호환성] 패치된 게임 메서드 {actual.Value}개 - 검증 빌드의 {expected}개보다 {expected - actual.Value}개 적습니다. " +
                "훅 대상이 사라졌거나 이름이 바뀌었습니다(HOOK_MAP.md에서 해당 기능을 찾으세요).";
        }

        private static readonly List<string> _hookFailures = new List<string>();

        /// <summary>Harmony 적용 중 빠진 훅(실패한 패치 클래스, 찾지 못한 대상 메서드). 시작 점검이 문제로 셉니다.</summary>
        public static IReadOnlyList<string> HookFailures => _hookFailures;

        /// <summary>
        /// 적용하지 못한 훅을 기록합니다. Harmony 적용은 시작 점검보다 먼저 돌므로(SceneDetector.OnInitializeMelon)
        /// 여기 쌓인 것이 <see cref="LogStartupReport"/>에 나옵니다. 예전에는 필드·상수만 맞으면 훅 대상 메서드가
        /// 사라졌어도 "[호환성] 점검 통과"가 찍혔습니다.
        /// </summary>
        public static void RecordHookFailure(string description)
        {
            // Harmony가 TargetMethods를 여러 번 부를 수 있으므로 같은 항목은 한 번만 남깁니다.
            if (!string.IsNullOrEmpty(description) && !_hookFailures.Contains(description))
                _hookFailures.Add(description);
        }

        private static readonly List<string> _hookNotes = new List<string>();

        /// <summary>훅은 걸렸지만 검증 빌드와 다른 점(예: 오버로드가 생겨 인자로 골라 건 훅, R45). 시작 점검이 참고로 남깁니다.</summary>
        public static IReadOnlyList<string> HookNotes => _hookNotes;

        public static void RecordHookNote(string description)
        {
            if (!string.IsNullOrEmpty(description) && !_hookNotes.Contains(description))
                _hookNotes.Add(description);
        }

        /// <summary>빌드 설정(Build Settings)에 들어 있는 씬 이름 목록. 읽지 못하면 빈 목록.</summary>
        private static List<string> ReadBuildSceneNames()
        {
            var names = new List<string>();
            try
            {
                int count = UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings;
                for (int i = 0; i < count; i++)
                {
                    string path = UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(i);
                    if (!string.IsNullOrEmpty(path))
                        names.Add(System.IO.Path.GetFileNameWithoutExtension(path));
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[호환성] 씬 목록 읽기 실패: {ex.Message}");
            }
            return names;
        }

        /// <summary>시작 점검 결과를 로그와 보고서 파일(<see cref="CompatReport"/>)로 남깁니다. 어떤 예외도 밖으로 내보내지 않습니다.</summary>
        public static void LogStartupReport(string gameFolder)
        {
            var report = new CompatReport();
            try { report.ModVersion = ToThreePartVersion(typeof(GameCompatibility).Assembly.GetName().Version); }
            catch { /* 버전 없이 계속 */ }

            void Problem(bool error, string message)
            {
                if (error)
                    MelonLogger.Error(message);
                else
                    MelonLogger.Warning(message);
                report.AddProblem(message);
            }

            void RunStep(string label, Action step)
            {
                try { step(); }
                catch (Exception ex)
                {
                    Problem(false, $"[호환성] {label} 점검 중 예외(무시하고 계속): {ex.Message}");
                }
            }

            RunStep("훅 실패 목록", () =>
            {
                foreach (var failure in _hookFailures)
                    Problem(true, $"[호환성] 훅 적용 실패: {failure} - 이 기능이 꺼졌습니다(대상 메서드 이름·시그니처 변경 의심, HOOK_MAP.md).");
                foreach (var note in _hookNotes)
                {
                    MelonLogger.Warning($"[호환성] {note}.");
                    report.AddNote(note);
                }
            });

            RunStep("패치된 메서드 수", () =>
            {
                report.PatchedMethods = PatchedMethodCount;
                report.SetPatchedMethodNames(_patchedMethodNames);
                // 이름 목록이 있으면 빠진 훅을 이름으로 적습니다(R29). 목록을 못 얻은 경우에만 예전 개수 문구를 씁니다.
                string missingNames = _patchedMethodNames.Count > 0
                    ? DescribeMissingPatchedMethods(FindMissingPatchedMethods(ExpectedPatchedMethods, _patchedMethodNames))
                    : null;
                string shortfall = DescribePatchedMethodShortfall(PatchedMethodCount, ExpectedPatchedMethodCount);
                if (missingNames != null)
                    Problem(true, missingNames);
                else if (shortfall != null)
                    Problem(true, shortfall);
                else if (PatchedMethodCount.HasValue && PatchedMethodCount.Value > ExpectedPatchedMethodCount)
                    report.AddNote($"패치된 게임 메서드 {PatchedMethodCount.Value}개(검증 {ExpectedPatchedMethodCount}개보다 많음 - 훅을 새로 넣고 기대값을 고치지 않았을 수 있음)");
            });

            RunStep("Steam Build ID", () =>
            {
                var buildId = SteamBuildInfo.ReadInstalledBuildId(gameFolder);
                report.BuildId = buildId;
                if (buildId == null)
                {
                    MelonLogger.Msg("[호환성] Steam Build ID를 읽지 못했습니다(비 Steam 설치이거나 .acf 없음). 어셈블리 MVID로만 점검합니다.");
                    report.AddNote("Steam Build ID를 읽지 못함(비 Steam 설치이거나 .acf 없음) - MVID로만 점검");
                }
                else if (buildId != TestedBuildId)
                {
                    Problem(false, $"[호환성] 게임이 업데이트되었을 수 있습니다: 설치 Build ID {buildId} (검증 {TestedBuildId}).");
                }
                else
                {
                    MelonLogger.Msg($"[호환성] Steam Build ID {buildId} - 검증된 빌드와 같습니다.");
                }
            });

            RunStep("MelonLoader/Unity 버전", () =>
            {
                // 게임 파일이 그대로여도 MelonLoader·Unity가 바뀌면 훅·TMP·영상 동작이 달라질 수 있습니다(2026-11-24).
                string melonVersion = RuntimeMelonLoaderVersion();
                report.MelonLoaderVersion = melonVersion;
                if (melonVersion != null && melonVersion != TestedMelonLoaderVersion)
                    Problem(false, $"[호환성] MelonLoader {melonVersion}가 검증 버전 {TestedMelonLoaderVersion}과 다릅니다. 훅이 두 번 걸리거나 빠지는지 로그로 확인하세요.");

                string unityVersion = UnityEngine.Application.unityVersion;
                report.UnityVersion = unityVersion;
                if (!string.IsNullOrEmpty(unityVersion) && unityVersion != TestedUnityVersion)
                    Problem(false, $"[호환성] Unity {unityVersion}가 검증 버전 {TestedUnityVersion}과 다릅니다(게임 엔진 업데이트).");
            });

            RunStep("어셈블리 MVID", () =>
            {
                var gameAsm = FindGameAssembly();
                if (gameAsm == null)
                {
                    Problem(false, "[호환성] Assembly-CSharp 어셈블리를 찾지 못해 MVID를 확인할 수 없습니다.");
                    return;
                }

                var mvid = gameAsm.ManifestModule.ModuleVersionId.ToString();
                report.Mvid = mvid;
                if (string.Equals(mvid, TestedAssemblyMvid, StringComparison.OrdinalIgnoreCase))
                    return;
                Problem(false, $"[호환성] Assembly-CSharp가 검증본과 다릅니다: MVID {mvid} (검증 {TestedAssemblyMvid}).");

                // 훅은 걸렸는데 게임 쪽 내용이 바뀐 메서드(R47). 검증 빌드에서는 비교하지 않으므로 평소 시작 시간에는 영향이 없습니다.
                var changed = Helpers.MethodFingerprint.FindChanged(_patchedMethods, Helpers.HookedMethodBodies.Tested);
                if (changed.Count > 0)
                {
                    Problem(false, $"[호환성] 훅은 걸렸지만 게임 쪽 내용이 바뀐 메서드 {changed.Count}개: {string.Join(", ", changed)}. 이 훅의 기능부터 확인하세요(HOOK_MAP.md).");
                }
                else if (_patchedMethods.Count > 0)
                {
                    string same = $"훅을 건 게임 메서드 {_patchedMethods.Count}개의 내용은 검증 빌드와 같습니다";
                    MelonLogger.Msg($"[호환성] {same}.");
                    report.AddNote(same);
                }
            });

            RunStep("필드 계약", () =>
            {
                report.FieldCount = FieldContracts.Length;
                foreach (var message in FindBrokenFieldContracts())
                    Problem(true, $"[호환성] 게임 필드 불일치: {message}");
            });

            RunStep("상수 계약", () =>
            {
                report.ConstantCount = ConstantContracts.Length;
                foreach (var message in FindBrokenConstantContracts())
                    Problem(true, $"[호환성] 게임 상수 불일치: {message}");
            });

            RunStep("커스텀 MusicID 시작 번호", () =>
            {
                // 커스텀 ID 시작 번호는 원본 곡 수에 따라 런타임에 정해집니다. 게임에 곡이 추가되면 모든 커스텀 곡 ID가 밀리고,
                // 예전 커스텀 곡 기록(BlockSave=0)이 남은 세이브 칸을 새 원본 곡이 물려받습니다(알려진_문제 C4 남은 한계).
                int customStart = CustomMusicIdRegistry.Start;
                if (customStart != TestedCustomMusicIdStart)
                {
                    Problem(false, $"[호환성] 커스텀 MusicID 시작 번호가 {TestedCustomMusicIdStart} → {customStart}로 바뀌었습니다(원본 곡 추가). " +
                        $"세이브 칸 {TestedCustomMusicIdStart}~{customStart - 1}에 예전 커스텀 곡 기록이 남아 있으면 새 원본 곡 기록처럼 보일 수 있습니다.");
                }
            });

            RunStep("씬 이름", () =>
            {
                // 씬 이름은 분기 조건이라 바뀌면 BGM/BGA 주입·기록 차단·제목 치환이 조용히 꺼집니다(2026-11-25, R6).
                report.SceneCount = GameSceneNames.ExactNames.Length + 1;
                var buildScenes = ReadBuildSceneNames();
                if (buildScenes.Count == 0)
                {
                    MelonLogger.Msg("[호환성] 빌드 설정의 씬 목록을 읽지 못해 씬 이름 점검을 건너뜁니다.");
                    report.AddNote("빌드 설정의 씬 목록을 읽지 못해 씬 이름 점검을 건너뜀");
                }
                else
                {
                    foreach (var missing in GameSceneNames.FindMissing(buildScenes))
                        Problem(true, $"[호환성] 게임 씬 '{missing}'이(가) 없습니다(이름 변경 의심). 이 씬에 걸린 분기가 꺼집니다. 현재 씬: {string.Join(", ", buildScenes)}");
                }
            });

            RunStep("모드 참조", () =>
            {
                // 코드로 직접 쓴 게임 멤버(필드 계약 밖)가 아직 있는지(2026-11-29, R12).
                LogModReferenceScan(report);
            });

            try
            {
                if (report.ProblemCount == 0)
                {
                    string references = report.GameReferences.HasValue ? $", 게임 참조 {report.GameReferences.Value}개" : "";
                    MelonLogger.Msg($"[호환성] 점검 통과 (필드 {report.FieldCount}개, 상수 {report.ConstantCount}개, 씬 {report.SceneCount}개{references}, 훅 클래스 전부 적용).");
                }
                else
                {
                    MelonLogger.Warning($"[호환성] 문제 {report.ProblemCount}건. 곡 선택·결과 화면 등 일부 기능이 동작하지 않을 수 있습니다. " +
                        "HOOK_MAP.md와 GRC 리드미/maintenance/업데이트_대응_가이드.md의 절차를 따라 훅 시그니처부터 다시 확인하세요.");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[호환성] 요약 로그 작성 중 예외(무시하고 계속): {ex.Message}");
            }

            AdoptReport(report, r => WriteReportFile(r, gameFolder));
        }

        /// <summary>
        /// 시작 점검 보고서를 이번 실행의 보고서로 정하고 파일로 씁니다. 시작 점검보다 먼저 들어온 실행 중 경고
        /// (Harmony 적용 중 <c>LazyFieldRef</c> 등)를 먼저 옮겨 담아 첫 파일에 함께 들어가게 합니다.
        /// </summary>
        internal static void AdoptReport(CompatReport report, Func<CompatReport, string> writeFile)
        {
            if (report == null)
                return;

            lock (RuntimeLock)
            {
                foreach (var pending in _pendingRuntimeIssues)
                    report.AddRuntimeIssue(pending);
                _pendingRuntimeIssues.Clear();
                _report = report;
                _reportPath = writeFile?.Invoke(report);
            }
        }

        private static readonly object RuntimeLock = new object();
        private static readonly HashSet<string> _runtimeIssueKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> _pendingRuntimeIssues = new List<string>();
        private static CompatReport _report;
        private static string _reportPath;

        /// <summary>이번 실행에서 기록한 실행 중 경고 키 수(테스트·진단용).</summary>
        internal static int RuntimeIssueKeyCount
        {
            get { lock (RuntimeLock) return _runtimeIssueKeys.Count; }
        }

        /// <summary>
        /// 시작 점검 뒤(플레이 중)에 드러난 호환성 저하를 보고서 파일의 <c>[실행 중]</c> 절에 더합니다(2026-12-07, 44차 감사, R28).
        /// 예: 필드를 처음 쓸 때 못 찾음(<c>LazyFieldRef</c>), BGM 매니저 대신 이름으로 오디오를 고름(R25), TMP fallback 필드 없음.
        /// 같은 <paramref name="key"/>는 한 실행에 한 번만 기록합니다. 로그는 부르는 쪽이 이미 남기므로 여기서는 파일만 다시 씁니다.
        /// 시작 점검 전이면 모아 두었다가 보고서를 만들 때 넣습니다. 어떤 예외도 내보내지 않습니다.
        /// </summary>
        public static void RecordRuntimeIssue(string key, string message)
        {
            try
            {
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(message))
                    return;
                lock (RuntimeLock)
                {
                    if (!_runtimeIssueKeys.Add(key))
                        return;
                    if (_report == null)
                    {
                        _pendingRuntimeIssues.Add(message);
                        return;
                    }
                    _report.AddRuntimeIssue(message);
                    if (_reportPath != null && !CompatReport.TryRewrite(_reportPath, _report.Format(), out string error))
                        Helpers.ModLog.Verbose($"[호환성] 보고서에 실행 중 경고를 더하지 못했습니다({error}).");
                }
            }
            catch
            {
                // 진단 기록이 게임 흐름을 깨지 않게 삼킵니다.
            }
        }

        /// <summary>
        /// 예외 사슬(내부 예외·형식 초기화·리플렉션 호출 포장)에서 게임 업데이트의 신호인 예외를 찾습니다(53차 감사, R30).
        /// <see cref="MissingMemberException"/>(필드·메서드 없음)과 <see cref="TypeLoadException"/>(형식 없음)은 모드가 쓰는 게임 멤버가
        /// 사라졌다는 뜻이라, 그냥 "오류"로 로그에만 두면 업데이트 당일 보고서(<c>compat_report.txt</c>)가 통과로 보입니다. 없으면 null.
        /// </summary>
        internal static Exception FindUpdateSignal(Exception ex)
        {
            for (int depth = 0; ex != null && depth < 8; depth++)
            {
                if (ex is MissingMemberException || ex is TypeLoadException)
                    return ex;
                ex = ex.InnerException;
            }
            return null;
        }

        /// <summary>
        /// <paramref name="ex"/>가 게임 업데이트의 신호(<see cref="FindUpdateSignal"/>)면 보고서 <c>[실행 중]</c> 절에 한 번 남깁니다.
        /// <c>ErrorLogger</c>가 모든 예외 로그에서 부릅니다. 어떤 예외도 내보내지 않습니다.
        /// </summary>
        public static void RecordExceptionIfUpdateSignal(string context, Exception ex)
        {
            try
            {
                var signal = FindUpdateSignal(ex);
                if (signal == null)
                    return;
                string where = string.IsNullOrEmpty(context) ? "(위치 모름)" : context.Trim();
                string kind = signal.GetType().Name;
                RecordRuntimeIssue("exception:" + kind + ":" + where + ":" + signal.Message,
                    $"[호환성] {where}에서 {kind}: {signal.Message} - 모드가 쓰는 게임 멤버가 사라졌거나 바뀌었습니다(게임 업데이트 의심, HOOK_MAP.md).");
            }
            catch
            {
                // 진단 기록이 게임 흐름을 깨지 않게 삼킵니다.
            }
        }

        /// <summary>테스트용: 실행 중 경고 상태를 비웁니다.</summary>
        internal static void ResetRuntimeIssuesForTest()
        {
            lock (RuntimeLock)
            {
                _runtimeIssueKeys.Clear();
                _pendingRuntimeIssues.Clear();
                _report = null;
                _reportPath = null;
            }
        }


        /// <summary>보고서를 <c>UserData/GRC2/compat_report.txt</c>에 쓰고 경로를 돌려줍니다(R27). 실패는 경고 한 줄만 남기고 null.</summary>
        private static string WriteReportFile(CompatReport report, string gameFolder)
        {
            try
            {
                string folder = Helpers.PathHelper.ResolveModDataFolder(gameFolder);
                if (CompatReport.TryWrite(folder, report.Format(), out string path, out string error))
                {
                    Helpers.ModLog.Verbose($"[호환성] 점검 보고서: {path}");
                    return path;
                }
                MelonLogger.Warning($"[호환성] 점검 보고서를 쓰지 못했습니다({error}). 결과는 위 로그에만 있습니다.");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[호환성] 점검 보고서 작성 중 예외(무시하고 계속): {ex.Message}");
            }
            return null;
        }
    }
}
