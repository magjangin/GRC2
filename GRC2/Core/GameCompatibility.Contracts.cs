using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace GRC2.Core
{
    public static partial class GameCompatibility
    {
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

                if (string.IsNullOrEmpty(contract.Name))
                {
                    broken.Add($"{contract} - 필드 이름 없음(계약 정의 오류)");
                    continue;
                }

                try
                {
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
                catch (Exception ex)
                {
                    broken.Add($"{contract} - 필드 검사 실패({ex.GetType().Name}: {ex.Message})");
                }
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
        /// 검증 빌드에서 Harmony가 패치하는 게임 메서드 수(42차 감사, R27). <c>CompatibilityReportFileTests</c>가 모드의 실제 패치 대상 수와,
        /// <c>DocsHookMapTests</c>가 인수인계 문서의 "패치된 게임 메서드 n개"와 맞춥니다. 훅을 넣거나 빼면 이 값도 고칩니다.
        /// 시작할 때 실제 수가 이보다 적으면 <c>TargetMethods</c>가 대상을 조용히 놓쳤거나 훅이 빠진 것이라 문제로 셉니다.
        /// </summary>
        public const int ExpectedPatchedMethodCount = 47;

        /// <summary>
        /// 검증 빌드에서 Harmony가 패치하는 게임 메서드의 <c>형식.메서드</c> 이름(서수 정렬, 52차 감사, R29). 길이는 <see cref="ExpectedPatchedMethodCount"/>와 같고
        /// <c>HookMissingByNameTests</c>가 모드의 실제 패치 대상과 맞춥니다. 예전 시작 점검은 "47개보다 n개 적다"만 알려, 게임 업데이트 뒤 어느 훅이 빠졌는지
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
        private static readonly List<MethodBase> _patchedMethods = new List<MethodBase>();

        /// <summary>실제로 패치된 게임 메서드의 <c>형식.메서드</c> 이름(서수 정렬). <see cref="RecordPatchedMethods"/> 전에는 비어 있습니다.</summary>
        public static IReadOnlyList<string> PatchedMethodNames => _patchedMethodNames;

        /// <summary>Harmony가 실제로 패치한 메서드 목록을 이름과 수로 기록합니다(R29). null이면 아무것도 바꾸지 않습니다.</summary>
        public static void RecordPatchedMethods(IEnumerable<MethodBase> methods)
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
        internal static string FormatPatchedMethod(MethodBase method)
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
    }
}
