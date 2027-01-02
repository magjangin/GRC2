using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Helpers;
using GRC2.Harmony;
using GRC2.Injectors;
using GRC2.Parsers;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace GRC2.Core
{
    public partial class SceneDetector : MelonMod
    {
        /// <summary>
        /// 이 씬만 설정 다시 읽기에서 제외합니다. BlockSave는 효과가 곡이 끝난 뒤(결과 씬의 기록
        /// 원복/세이브 차단)에 나타나므로, 여기서 값이 바뀌면 방금 끝난 판에 새 값이 적용됩니다.
        /// 제외해두면 BlockSave가 플레이 진입 시점 값으로 플레이~결과~저장 한 사이클 내내 고정됩니다.
        /// </summary>
        private const string ResultSceneName = GameSceneNames.Result;

        /// <summary>설정 파일 수정 감지 폴링 주기(초). 값 반영이 아니라 로그 알림용입니다.</summary>
        private const float SettingsPollIntervalSeconds = 1f;

        private bool _isInitialized = false;
        private bool _pauseInputDisabled = false;
        private bool _textPatchDisabled = false;
        private bool _judgmentBarDisabled = false;
        private bool _noteSpeedDisabled = false;
        private bool _audioClipResetDisabled = false;
        private float _nextSettingsPollTime;
        private string _hwaFolderPath;
        private string _gameFolder;
        private string _lastParsedBmsFile = null; // 마지막으로 파싱한 BMS 파일 경로
        public static List<Parsers.BmsNote> ParsedBmsNotes { get; private set; } = new List<Parsers.BmsNote>();
        // 파일 경로(전체 경로) 기준 캐시: 동일 파일명(hwa2.bms)이라도 폴더가 다르면 충돌하지 않음
        public static Dictionary<string, List<Parsers.BmsNote>> ParsedBmsNotesByFile { get; private set; }
            = new Dictionary<string, List<Parsers.BmsNote>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>BMS 파싱 캐시에 남겨 둘 최근 곡 수. 넘치면 가장 오래 안 쓴 곡의 노트를 버립니다(P17).</summary>
        internal const int MaxCachedBmsFiles = 8;
        private static readonly Helpers.RecentKeys _bmsRecent = new Helpers.RecentKeys(MaxCachedBmsFiles, StringComparer.OrdinalIgnoreCase);

        private static void CacheBms(string file, List<Parsers.BmsNote> notes, DateTime writeTimeUtc)
        {
            ParsedBmsNotesByFile[file] = notes;
            _bmsParsedWriteTimeUtc[file] = writeTimeUtc;
            string evicted = _bmsRecent.Touch(file);
            if (evicted != null)
            {
                ParsedBmsNotesByFile.Remove(evicted);
                _bmsParsedWriteTimeUtc.Remove(evicted);
                ModLog.Verbose($"[SceneDetector] BMS 캐시 상한 {MaxCachedBmsFiles}곡 - 오래된 차트 해제: {Path.GetFileName(evicted)}");
            }
        }

        /// <summary>마지막 앨범 스캔에서 다시 읽은(바뀌었거나 사라진) 폴더의 BMS 캐시만 버립니다(P42).</summary>
        private static void PruneBmsCacheToReusedFolders()
        {
            if (ParsedBmsNotesByFile.Count == 0)
                return;

            var drop = new List<string>();
            foreach (var file in ParsedBmsNotesByFile.Keys)
            {
                string folder = null;
                try { folder = Path.GetDirectoryName(file); }
                catch { }
                if (!AlbumManager.WasReusedInLastScan(folder))
                    drop.Add(file);
            }

            foreach (var file in drop)
            {
                ParsedBmsNotesByFile.Remove(file);
                _bmsParsedWriteTimeUtc.Remove(file);
                _bmsRecent.Remove(file);
            }
        }

        private static void ClearBmsCache()
        {
            ParsedBmsNotesByFile.Clear();
            _bmsParsedWriteTimeUtc.Clear();
            _bmsRecent.Clear();
        }
        public static Parsers.SongInfo SongInfo { get; private set; } = new Parsers.SongInfo();

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("[SceneDetector] 모드 초기화 시작");
            var total = System.Diagnostics.Stopwatch.StartNew();
            var phase = System.Diagnostics.Stopwatch.StartNew();
            var timings = new List<string>();
            void Mark(string name)
            {
                timings.Add($"{name} {phase.ElapsedMilliseconds}ms");
                phase.Restart();
            }

            try
            {
                // Application.dataPath는 "게임폴더/게임명_Data"이므로 한 단계 위가 게임 설치 폴더입니다.
                var gameFolder = Path.GetDirectoryName(Application.dataPath);
                _gameFolder = gameFolder;
                _hwaFolderPath = Path.Combine(gameFolder, "hwa");
                MelonLogger.Msg($"[SceneDetector] 게임 폴더: {gameFolder}");

                // 상세 로그 여부(VerboseLog)가 Harmony·호환성 스캔 로그에도 바로 적용되도록 설정을 가장 먼저 읽습니다.
                CustomKeySettings.Initialize(gameFolder);

                // 모드 어셈블리의 HarmonyPatch 특성을 등록합니다. 실패해도 시작 진단 로그는 남도록 격리합니다.
                try
                {
                    InitializeHarmony();
                }
                catch (Exception harmonyEx)
                {
                    ErrorLogger.LogException(harmonyEx, "[SceneDetector]", "Harmony 초기화 중 예외");
                }
                if (CustomKeySettings.SmokeTest)
                    SmokeTest.Begin(HarmonyInstance);
                Mark("Harmony");

                // 게임 업데이트 내성: 빌드 ID, 어셈블리 MVID, 이름으로 접근하는 필드를 점검해 로그 한 곳에 모읍니다(진단 전용).
                GameCompatibility.LogStartupReport(gameFolder);
                Mark("호환성");

                // 하위 단계 하나가 예외를 내도 _isInitialized가 켜지도록 감쌉니다(H12).
                // Harmony 패치는 이미 적용된 상태라, 여기서 _isInitialized가 false로 남으면 패치만 돌고 씬 라우팅이 멈춥니다.
                InitializeInitialAssets(gameFolder, Mark);

                _isInitialized = true;
                MelonLogger.Msg($"[SceneDetector] 모드 초기화 완료 {total.ElapsedMilliseconds}ms ({string.Join(", ", timings)})");
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[SceneDetector]", "초기화 실패");
            }
        }

        private void InitializeInitialAssets(string gameFolder, Action<string> mark)
        {
            try
            {
                if (!Directory.Exists(_hwaFolderPath))
                {
                    Directory.CreateDirectory(_hwaFolderPath);
                    MelonLogger.Msg($"[SceneDetector] hwa 폴더 생성: {_hwaFolderPath}");
                }

                CustomMusicIdRegistry.Initialize(gameFolder);

                // 지문을 먼저 구해 스캔에 넘깁니다. 스캔이 폴더별 결과를 지문과 함께 기억해 다음 재스캔에서 바뀌지 않은 폴더를 건너뜁니다(P42).
                // 스캔 도중 파일이 바뀌면 다음 진입 때 지문이 달라 그 폴더만 다시 읽습니다(예전 순서는 그 변경을 놓칠 수 있었음).
                var folderSignatures = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
                var folderFileNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                _albumSignature = AlbumManager.ComputeFolderSignature(_hwaFolderPath, folderSignatures, folderFileNames);
                AlbumManager.ScanAlbums(_hwaFolderPath, folderSignatures, folderFileNames);
                mark($"앨범 {AlbumManager.GetAllAlbums().Count}개");

                var currentSongInfo = AlbumManager.GetCurrentSongInfo();
                if (currentSongInfo != null)
                    SongInfo = currentSongInfo;

                LoadCustomArtwork();
                mark("아트워크");

                ScanAndParseBmsFiles();
                mark("BMS");

                NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
            }
            catch (Exception stepEx)
            {
                Helpers.ErrorLogger.LogException(stepEx, "[SceneDetector]", "초기 에셋 준비 오류 (모드는 계속 동작합니다)");
            }
        }
        public override void OnUpdate()
        {
            if (SmokeTest.Enabled) SmokeTest.Tick();
            if (!_isInitialized) return;

            if (!BgmBgaInjector.IsPlayScene())
                PollCustomKeySettingsFile();

            if (!_pauseInputDisabled && BgmBgaInjector.IsPlayScene())
            {
                try
                {
                    PauseInputHelper.HandlePauseKeyInput();
                }
                catch (Exception ex)
                {
                    // 일시정지 멤버 JIT 실패 등이 OnUpdate 전체를 깨지 않도록 1회 로그 후 비활성화합니다.
                    _pauseInputDisabled = true;
                    ErrorLogger.LogException(ex, "[SceneDetector]", "일시정지 키 입력 처리 비활성화");
                }
            }
        }

        /// <summary>
        /// 비플레이 씬에서 설정 파일을 고쳐도 바로 알 수 있도록 수정 여부만 주기적으로 확인해 로그를 남깁니다.
        /// 값 반영은 하지 않습니다(다음 씬 진입 시 Reload에서 처리). 일시정지/로딩과 무관하게
        /// 일정 간격으로 확인되도록 unscaledTime을 씁니다.
        /// </summary>
        private void PollCustomKeySettingsFile()
        {
            if (Time.unscaledTime < _nextSettingsPollTime)
                return;

            _nextSettingsPollTime = Time.unscaledTime + SettingsPollIntervalSeconds;
            CustomKeySettings.PollFileChange();
        }

        public override void OnGUI()
        {
            if (!_isInitialized) return;

            GameHud.Draw(BgmBgaInjector.IsPlayScene());
        }

        #region Harmony 패치 초기화

        private static HarmonyLib.Harmony _harmonyInstance = null;

        private static readonly Dictionary<Type, string> NoBlockedPatchTypes = new Dictionary<Type, string>();

        private static void InitializeHarmony()
        {
            if (_harmonyInstance != null) return;

            ModLog.Verbose("[SceneDetector] Harmony 초기화 중...");

            // 패치를 걸기 전에 모드 IL의 게임 참조를 해석해 봅니다(R12). 사라진 게임 멤버를 쓰는 패치는 적용하면
            // 원본 게임 메서드까지 예외를 받으므로(JIT 실패는 패치 안의 try로도 못 잡음) 그 패치 클래스만 건너뜁니다.
            var blocked = ScanModReferences();

            PatchTypesOneByOne(blocked);
        }

        /// <summary>
        /// 모드 참조 점검을 돌려 결과를 시작 점검(<see cref="GameCompatibility.LogStartupReport"/>)에 넘기고, 건너뛸 패치 클래스를 돌려줍니다.
        /// 점검이 비정상적으로 많은 실패를 내면(<see cref="ModReferenceScanner.Result.IsReliable"/>) 점검 쪽 문제로 보고 아무것도 끄지 않습니다.
        /// </summary>
        private static IReadOnlyDictionary<Type, string> ScanModReferences()
        {
            try
            {
                var scan = ModReferenceScanner.Scan(typeof(SceneDetector).Assembly, HasPatchAttributes);
                GameCompatibility.SetModReferenceScan(scan);
                if (scan.BlockedPatchTypes.Count == 0)
                    return NoBlockedPatchTypes;

                if (!scan.IsReliable)
                {
                    MelonLogger.Warning($"[SceneDetector] 모드 참조 점검 실패가 너무 많아(실패 {scan.Failures.Count}, 판단 불가 {scan.UnknownErrors}, 성공 {scan.ResolvedReferences}) " +
                        "점검 결과를 믿지 않고 훅을 끄지 않습니다.");
                    return NoBlockedPatchTypes;
                }

                foreach (var pair in scan.BlockedPatchTypes)
                {
                    GameCompatibility.RecordHookFailure(
                        $"패치 클래스 {pair.Key.FullName} 적용 안 함 - 모드 코드가 쓰는 게임 멤버가 없습니다({pair.Value}). 원본 게임 메서드를 지키려고 이 훅을 끕니다");
                }
                return scan.BlockedPatchTypes;
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[SceneDetector] 모드 참조 점검 오류(무시하고 모든 패치 적용): {ex.Message}", ex);
                return NoBlockedPatchTypes;
            }
        }

        /// <summary>
        /// 패치 클래스를 하나씩 적용합니다. 한 클래스가 실패해도 나머지는 적용되고, 실패한 클래스 이름을 남깁니다(H4).
        /// <paramref name="skip"/>에 든 클래스는 적용하지 않습니다(R12).
        ///
        /// v0.9.88까지는 <c>PatchAll</c>을 먼저 부르고, 실패하면 <c>UnpatchSelf</c>로 되돌린 뒤 하나씩 적용했습니다. 패치한 메서드가 컴파일되지 않아
        /// 실패한 경우에는 되돌리는 호출도 같은 메서드에서 다시 던져, 모드 시작 전체(시작 점검 보고서 포함)가 멈췄습니다(2026-12-12, 110차 감사, R46).
        /// </summary>
        private static void PatchTypesOneByOne(IReadOnlyDictionary<Type, string> skip)
        {
            _harmonyInstance = new HarmonyLib.Harmony("GRC2.MusicInjector");

            int applied = 0;
            int failed = 0;
            int skipped = 0;
            // GetTypes는 모드 타입 하나가 로드되지 않으면 통째로 던집니다. 로드되는 타입만 씁니다.
            foreach (var type in ModReferenceScanner.GetLoadableTypes(typeof(SceneDetector).Assembly))
            {
                try
                {
                    // [HarmonyPatch(typeof(게임타입))]의 타입이 사라지면 특성 읽기부터 던집니다. 예전에는 이 호출이 try 밖이라
                    // 예외가 OnInitializeMelon까지 올라가 모드 초기화 전체(시작 점검 포함)가 멈췄습니다(R13).
                    if (!HasPatchAttributes(type))
                        continue;

                    if (skip != null && skip.ContainsKey(type))
                    {
                        skipped++;
                        MelonLogger.Error($"[SceneDetector] 패치 클래스 적용 안 함: {type.FullName} - {skip[type]}");
                        continue;
                    }

                    GameMethodResolver.Apply(_harmonyInstance, type);
                    applied++;
                }
                catch (Exception ex)
                {
                    failed++;
                    GameCompatibility.RecordHookFailure($"패치 클래스 {type.FullName} ({ex.Message})");
                    ModLog.Error($"[SceneDetector] 패치 클래스 적용 실패: {type.FullName} - {ex.Message}", ex);
                }
            }

            MelonLogger.Msg($"[SceneDetector] 패치 클래스 적용 {applied}개, 실패 {failed}개, 건너뜀 {skipped}개");
            LogPatchedMethodCount();
        }

        /// <summary>실제로 패치된 게임 메서드 수를 남깁니다. 업데이트 뒤 이 수가 줄었다면 대상이 사라진 훅이 있다는 뜻입니다.</summary>
        private static void LogPatchedMethodCount()
        {
            try
            {
                if (_harmonyInstance == null)
                    return;

                // 개수만이 아니라 이름도 남겨, 시작 점검이 빠진 훅을 이름으로 알려 주게 합니다(52차 감사, R29).
                var methods = new List<System.Reflection.MethodBase>(_harmonyInstance.GetPatchedMethods());
                GameCompatibility.RecordPatchedMethods(methods);
                MelonLogger.Msg($"[SceneDetector] 패치된 게임 메서드 {methods.Count}개");
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[SceneDetector] 패치된 메서드 수 확인 실패: {ex.Message}", ex);
            }
        }

        private static bool HasPatchAttributes(Type type) => HarmonyPatchClasses.IsPatchClass(type);

        #endregion
    }

    /// <summary>
    /// 일시정지 키 입력 처리를 MelonMod 진입점 클래스(SceneDetector) 밖으로 분리해,
    /// 게임 업데이트로 게임 타입이 바뀌어도 모드 진입점 로드 자체가 막히지 않게 합니다.
    /// </summary>
    internal static class PauseInputHelper
    {
        private static readonly LazyFieldRef<IntiCreates.cRythmGameManager, IntiCreates.cRythmGamePauseMenuHud> PauseMenuWorkRef =
            new LazyFieldRef<IntiCreates.cRythmGameManager, IntiCreates.cRythmGamePauseMenuHud>("mPauseMenuWork");

        private static IntiCreates.cRythmGamePauseMenuHud GetPauseMenuWork(IntiCreates.cRythmGameManager manager)
        {
            return PauseMenuWorkRef.IsAvailable ? PauseMenuWorkRef[manager] : null;
        }

        public static void HandlePauseKeyInput()
        {
            if (!Input.GetKeyDown(KeyCode.Space) && !Input.GetKeyDown(KeyCode.Escape))
            {
                return;
            }

            try
            {
                var manager = UnityEngine.Object.FindObjectOfType<IntiCreates.cRythmGameManager>();
                if (manager == null)
                    return;

                bool isPausing = manager.mIsPausing;
                var pauseMenuWork = GetPauseMenuWork(manager);

                if (isPausing && pauseMenuWork != null)
                {
                    if (pauseMenuWork.getState() == IntiCreates.cRythmGamePauseMenuHud.State.Active)
                    {
                        pauseMenuWork.requestPushContinueButton();
                        MelonLogger.Msg("[SceneDetector] ⏯️ 키 입력 (Space/ESC) -> 일시정지 해제 (Continue)");
                        return;
                    }
                }

                if (!isPausing)
                {
                    manager.requestPause();
                    MelonLogger.Msg("[SceneDetector] ⏸️ 키 입력 (Space/ESC) -> 일시정지 요청 (원본이 잠금 상태면 무시됨)");
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "Pause 키 처리 오류");
            }
        }
    }
}
