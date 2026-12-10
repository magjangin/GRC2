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
using System.Linq;

namespace GRC2.Core
{
    public class SceneDetector : MelonMod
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
                Mark("Harmony");

                // 게임 업데이트 내성: 빌드 ID, 어셈블리 MVID, 이름으로 접근하는 필드를 점검해 로그 한 곳에 모읍니다(진단 전용).
                GameCompatibility.LogStartupReport(gameFolder);
                Mark("호환성");

                // 하위 단계 하나가 예외를 내도 _isInitialized가 켜지도록 감쌉니다(H12).
                // Harmony 패치는 이미 적용된 상태라, 여기서 _isInitialized가 false로 남으면 패치만 돌고 씬 라우팅이 멈춥니다.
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
                    Mark($"앨범 {AlbumManager.GetAllAlbums().Count}개");

                    var currentSongInfo = AlbumManager.GetCurrentSongInfo();
                    if (currentSongInfo != null)
                        SongInfo = currentSongInfo;

                    LoadCustomArtwork();
                    Mark("아트워크");

                    ScanAndParseBmsFiles();
                    Mark("BMS");

                    NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
                }
                catch (Exception stepEx)
                {
                    Helpers.ErrorLogger.LogException(stepEx, "[SceneDetector]", "초기 에셋 준비 오류 (모드는 계속 동작합니다)");
                }

                _isInitialized = true;
                MelonLogger.Msg($"[SceneDetector] 모드 초기화 완료 {total.ElapsedMilliseconds}ms ({string.Join(", ", timings)})");
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[SceneDetector]", "초기화 실패");
            }
        }
        public override void OnUpdate()
        {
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

            try
            {
                _harmonyInstance = new HarmonyLib.Harmony("GRC2.MusicInjector");
                if (blocked.Count > 0)
                {
                    PatchTypesOneByOne(blocked);
                    return;
                }

                _harmonyInstance.PatchAll(typeof(SceneDetector).Assembly);
                ModLog.Verbose("[SceneDetector] Harmony 자동 패치 적용 완료");
                LogPatchedMethodCount();
            }
            catch (Exception ex)
            {
                // PatchAll은 첫 실패에서 멈춰 뒤의 패치 클래스가 빠집니다(H4). 적용된 것을 되돌리고 클래스마다 다시 적용합니다.
                ModLog.Error($"[SceneDetector] Harmony PatchAll 실패 ({ex.Message}). 패치 클래스를 하나씩 다시 적용합니다.", ex);
                MelonLogger.Msg($"[SceneDetector] 스택 트레이스: {ex.StackTrace}");
                PatchTypesOneByOne(blocked);
            }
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
        /// </summary>
        private static void PatchTypesOneByOne(IReadOnlyDictionary<Type, string> skip)
        {
            if (_harmonyInstance == null)
                _harmonyInstance = new HarmonyLib.Harmony("GRC2.MusicInjector");

            _harmonyInstance.UnpatchSelf();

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

                    _harmonyInstance.CreateClassProcessor(type).Patch();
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

        #region 곡 정보 / 아트워크 / BMS 스캔

        /// <summary>
        /// 시작할 때는 현재 선택 앨범의 BMS만 파싱합니다. 다른 곡은 플레이 씬에 들어갈 때
        /// <see cref="ReloadCurrentAlbumAssets"/>가 처음 한 번 파싱해 캐시합니다.
        /// 예전에는 모든 앨범의 BMS를 시작할 때 파싱하고 곡마다 요약을 찍어, 곡 수에 비례해 시작이 느려지고
        /// 쓰지 않는 노트까지 메모리에 들고 있었습니다(곡 상한을 늘리면서 병목이 됨).
        /// </summary>
        private void ScanAndParseBmsFiles()
        {
            try
            {
                var albums = AlbumManager.GetAllAlbums();
                if (albums == null || albums.Count == 0)
                {
                    MelonLogger.Msg("[SceneDetector] 앨범 정보가 없습니다. (BMS 스캔 스킵)");
                    return;
                }

                int albumsWithBms = 0;
                int totalBmsFiles = 0;
                foreach (var album in albums.Values)
                {
                    int bmsCount = album?.BmsFiles?.Count ?? 0;
                    if (bmsCount > 0)
                    {
                        albumsWithBms++;
                        totalBmsFiles += bmsCount;
                    }
                }
                MelonLogger.Msg($"[SceneDetector] BMS 파일 {totalBmsFiles}개(앨범 {albumsWithBms}개) 발견 - 현재 곡만 지금 파싱하고 나머지는 플레이할 때 파싱합니다.");

                ClearBmsCache();

                var currentBmsFile = AlbumManager.GetCurrentBmsFile();
                if (string.IsNullOrEmpty(currentBmsFile))
                {
                    ParsedBmsNotes = new List<BmsNote>();
                    _lastParsedBmsFile = null;
                    MelonLogger.Msg("[SceneDetector] 현재 선택된 앨범에 BMS 파일이 없습니다.");
                    return;
                }

                var currentNotes = BmsParser.ParseBmsFile(currentBmsFile, printSummary: false) ?? new List<BmsNote>();
                CacheBms(currentBmsFile, currentNotes, GetWriteTimeUtcOrMin(currentBmsFile));
                ParsedBmsNotes = currentNotes;
                _lastParsedBmsFile = currentBmsFile;
                ModLog.Verbose($"[SceneDetector] 현재 선택 BMS 노트 로드 완료: {Path.GetFileName(currentBmsFile)} / {ParsedBmsNotes.Count}개");
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "BMS 파일 스캔/파싱 오류");
            }
        }

        private void ReloadCurrentAlbumAssets()
        {
            try
            {
                var currentSongInfo = AlbumManager.GetCurrentSongInfo();
                if (currentSongInfo != null)
                {
                    SongInfo = currentSongInfo;
                }

                var currentBmsFile = AlbumManager.GetCurrentBmsFile();
                if (string.IsNullOrEmpty(currentBmsFile))
                {
                    // 현재 앨범에 BMS가 없으면 이전 앨범의 차트가 남지 않도록 빈 목록을 넘깁니다(C2).
                    // 빈 목록이면 주입이 건너뛰어져 원본 차트가 나옵니다.
                    ParsedBmsNotes = new List<BmsNote>();
                    _lastParsedBmsFile = null;
                    NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
                    MelonLogger.Msg("[SceneDetector] 현재 앨범에 BMS가 없어 노트 주입 목록을 비웠습니다.");
                }
                else if (!string.Equals(_lastParsedBmsFile, currentBmsFile, StringComparison.OrdinalIgnoreCase) ||
                         ParsedBmsNotes == null || ParsedBmsNotes.Count == 0 ||
                         IsBmsCacheStale(currentBmsFile))
                {
                    ModLog.Verbose($"[SceneDetector] BMS 노트 준비: {Path.GetFileName(currentBmsFile)}");
                    var notes = GetOrParseBms(currentBmsFile);

                    ParsedBmsNotes = notes;
                    _lastParsedBmsFile = currentBmsFile;

                    // 노트가 0개여도 넘깁니다. 예전에는 0개면 넘기지 않아 이전 앨범의 차트가 남았습니다(C2).
                    NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
                    ModLog.Verbose($"[SceneDetector] BMS 노트 업데이트 완료: {ParsedBmsNotes.Count}개 노트");
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "앨범 에셋 다시 로드 오류");
            }
        }

        /// <summary>BMS 파일 → 파싱했을 때의 수정 시각. 차트를 고친 뒤 재시작 없이 다음 플레이에 반영하려고 둡니다(H12).</summary>
        private static readonly Dictionary<string, DateTime> _bmsParsedWriteTimeUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static DateTime GetWriteTimeUtcOrMin(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        private static bool IsBmsCacheStale(string file)
        {
            return !_bmsParsedWriteTimeUtc.TryGetValue(file, out var parsedAt) || parsedAt != GetWriteTimeUtcOrMin(file);
        }

        /// <summary>캐시가 있고 파일이 그대로면 캐시를, 아니면 새로 파싱합니다.</summary>
        private static List<BmsNote> GetOrParseBms(string file)
        {
            if (ParsedBmsNotesByFile.TryGetValue(file, out var cached) && !IsBmsCacheStale(file))
            {
                _bmsRecent.Touch(file);
                return cached;
            }

            var writeTime = GetWriteTimeUtcOrMin(file);
            var notes = BmsParser.ParseBmsFile(file) ?? new List<BmsNote>();
            CacheBms(file, notes, writeTime);
            return notes;
        }

        /// <summary>마지막 앨범 스캔 때의 hwa 지문. 곡 선택 씬에 들어올 때 비교합니다.</summary>
        private ulong _albumSignature;

        /// <summary>
        /// hwa 폴더가 바뀌었으면 앨범을 다시 스캔합니다. 곡 목록 주입(initializeMusicDataByDefault)은 씬 로드 뒤에
        /// 돌므로 여기서 다시 읽으면 바로 그 목록에 반영됩니다. MusicID는 폴더별로 고정돼 있어 기존 곡의 기록이 옮겨 가지 않습니다(C4).
        /// </summary>
        private void RescanAlbumsIfChanged()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var folderSignatures = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var folderFileNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            ulong signature = AlbumManager.ComputeFolderSignature(_hwaFolderPath, folderSignatures, folderFileNames);
            if (signature == 0)
            {
                // 폴더가 실행 중 삭제된 경우에만 빈 상태로 재스캔해 잔존 앨범을 비웁니다.
                if (Directory.Exists(_hwaFolderPath) || AlbumManager.GetAllAlbums().Count == 0)
                {
                    ModLog.Verbose($"[SceneDetector] hwa 변경 없음 (확인 {sw.ElapsedMilliseconds}ms)");
                    return;
                }
            }
            else if (signature == _albumSignature)
            {
                ModLog.Verbose($"[SceneDetector] hwa 변경 없음 (확인 {sw.ElapsedMilliseconds}ms)");
                return;
            }

            AlbumManager.ScanAlbums(_hwaFolderPath, folderSignatures, folderFileNames);
            _albumSignature = signature;
            // 바뀌지 않은 폴더의 BMS 파싱 결과는 남깁니다(P42). 예전에는 곡 하나만 추가해도 모든 캐시를 비워 지금 곡을 다시 파싱했습니다.
            PruneBmsCacheToReusedFolders();
            ParsedBmsNotes = new List<BmsNote>();
            _lastParsedBmsFile = null;
            NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
            SongInfo = AlbumManager.GetCurrentSongInfo() ?? new SongInfo();
            if (AlbumManager.GetAllAlbums().Count == 0)
            {
                CustomAssetManager.SetCustomChartSelected(false);
                TextPatch.EnableTextReplacement(false);
            }
            MelonLogger.Msg($"[SceneDetector] hwa 폴더 변경 감지 - 앨범 다시 스캔: {AlbumManager.GetAllAlbums().Count}개 ({sw.ElapsedMilliseconds}ms)");
        }
        private void LoadCustomArtwork()
        {
            try
            {
                ModLog.Verbose("[SceneDetector] 커스텀 아트워크 파일 스캔 시작");

                var imageFile = AlbumManager.GetCurrentImageFile();
                if (!string.IsNullOrEmpty(imageFile))
                {
                    ModLog.Verbose($"[SceneDetector] 커스텀 아트워크 파일 발견: {Path.GetFileName(imageFile)}");
                    CustomAssetManager.LoadCustomArtwork(imageFile);
                }
                else
                {
                    ModLog.Verbose("[SceneDetector] 현재 선택된 앨범에 커스텀 아트워크 이미지 파일이 없습니다.");
                }

            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "커스텀 아트워크 로드 오류");
            }
        }

        #endregion

        #region 씬 라우팅

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            MelonLogger.Msg($"[SceneDetector] 씬 로드: {sceneName} (BuildIndex: {buildIndex})");
            SafeNotifyTextPatchSceneLoaded(sceneName);

            if (!_isInitialized)
            {
                MelonLogger.Warning("[SceneDetector] 아직 초기화되지 않았습니다.");
                return;
            }

            // 게임 폰트에 없는 글자(간체 한자 등)를 시스템 폰트로 그리게 TMP 전역 fallback을 붙입니다.
            // 처음 한 번만 폰트를 만들고, 이후에는 목록에 붙어 있는지만 확인합니다.
            FontFallback.EnsureInstalled(_gameFolder);

            // 설정 파일을 여기서 다시 읽어 이번 플레이부터 반영합니다. 씬 로드는 곡이 진행 중이
            // 아닌 게 확실한 경계이고 createAllNote보다 확실히 먼저이므로, AutoPlay/판정조작처럼
            // 곡 시작 시점에 확정되는 값도 한 판 늦지 않고 제때 적용됩니다. 리트라이도 실제
            // 씬 전환(gui_requestRetry -> changeNextScene)이라 여기로 들어옵니다.
            if (sceneName != ResultSceneName)
            {
                CustomKeySettings.Reload();
            }

            if (sceneName != GameSceneNames.FairyMode &&
                sceneName != GameSceneNames.PlayMovie &&
                sceneName != GameSceneNames.RenderCutin)
            {
                SafeClearJudgmentBarReferences();
                SafeClearNoteSpeedCache();
            }

            try
            {
                RouteSceneLoaded(sceneName);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "씬 처리 중 오류");
            }
        }

        private void RouteSceneLoaded(string sceneName)
        {
            if (sceneName == GameSceneNames.FairyMode)
            {
                GameHud.Reset();
                HandlePlayScene(sceneName);
                BgmBgaInjector.StartInjection(isPlayScene: true);
                BgmGameEndMonitor.AdjustMusicDataOnSceneLoad();
                return;
            }

            if (sceneName == GameSceneNames.PlayMovie)
            {
                // PlayMovieScene은 플레이 중 BGA(부가 로드)와 MoviePlayer_MovieSelect의 단독 MV 재생 양쪽에서 씁니다.
                // 플레이 씬 상태가 이미 켜져 있을 때만(FairyMode 동반 로드) 커스텀 주입을 유지합니다.
                if (BgmBgaInjector.IsPlayScene())
                {
                    HandlePlayScene(sceneName);
                    BgmBgaInjector.StartInjection(isPlayScene: true);
                    BgmGameEndMonitor.AdjustMusicDataOnSceneLoad();
                }
                else
                {
                    ModLog.Verbose("[SceneDetector] 단독 PlayMovieScene 감지 (무비 플레이어) - 커스텀 주입 건너뜀");
                }
                return;
            }

            if (sceneName == GameSceneNames.RenderCutin)
            {
                ModLog.Verbose("[SceneDetector] RenderCutinScene 로드 처리 시작 (플레이 씬 로딩)");
                CustomBgmPlayer.Cleanup();
                ModLog.Verbose("[SceneDetector] ✅ 로딩 씬 진입 - 커스텀 프리뷰 BGM 중지");
                BgmBgaInjector.StartInjection(isPlayScene: true);
                InjectCurrentAlbumIfCustomSelected();
                return;
            }

            if (sceneName == ResultSceneName)
            {
                MelonLogger.Msg($"[SceneDetector] 결과 씬 감지: {sceneName} - BGM 주입 중지");
                PlaySceneArtworkInjector.StopInjection();
                BgmBgaInjector.StopInjection();
                BgmBgaInjector.ResetPlaySceneState();
                return;
            }

            if (GameSceneNames.IsMusicSelect(sceneName))
            {
                // 실제 씬 파일명은 "MusicSelectScene_Hasegawa"처럼 접미사가 붙어있어
                // 정확히 일치하는 이름("MusicSelectScene")만 확인하면 이 분기가 절대
                // 실행되지 않습니다. 그 결과 플레이 씬에서 일시정지 메뉴로 곡 선택
                // 화면으로 돌아와도 _isPlayScene이 꺼지지 않아, 방금 플레이하던 곡의
                // 제목/아트워크 강제 치환이 곡 선택 화면에서도 계속 적용됩니다.
                MelonLogger.Msg($"[SceneDetector] 곡 선택 씬 감지: {sceneName} - 플레이 씬 상태 해제");
                PlaySceneArtworkInjector.StopInjection();
                BgmBgaInjector.StopInjection();
                BgmBgaInjector.ResetPlaySceneState();
                SafeResetAudioClipSelection();
                RescanAlbumsIfChanged();
                FontFallback.LogCoverageDiagnostics();
                return;
            }

            if (GameSceneNames.IsInjectionDisallowed(sceneName))
            {
                MelonLogger.Msg($"[SceneDetector] 씬 감지: {sceneName} - 커스텀 주입 비활성화 (플레이 씬 아님)");
                PlaySceneArtworkInjector.StopInjection();
                BgmBgaInjector.StopInjection();
                BgmBgaInjector.ResetPlaySceneState();
                SafeResetAudioClipSelection();
                SafeDisableTextReplacement();
                CustomAssetManager.SetCustomChartSelected(false);
                return;
            }

            ModLog.Verbose($"[SceneDetector] 씬 확인: {sceneName} (일반 씬)");
            if (BgmBgaInjector.IsPlayScene())
            {
                ModLog.Verbose($"[SceneDetector] 플레이 씬 상태 감지: {sceneName}");
                if (CustomAssetManager.ShouldInjectCustomContent())
                    InjectCurrentAlbumIfCustomSelected();
            }
        }

        private void InjectCurrentAlbumIfCustomSelected()
        {
            if (CustomAssetManager.IsCustomChartSelected())
            {
                ReloadCurrentAlbumAssets();
                PlaySceneArtworkInjector.StartArtworkInjection();
            }
        }

        private void HandlePlayScene(string sceneName)
        {
            ModLog.Verbose($"[SceneDetector] {sceneName} 로드 처리 시작");

            try
            {
                CustomBgmPlayer.Cleanup();
                ModLog.Verbose("[SceneDetector] ✅ 플레이 씬 진입 - 커스텀 프리뷰 BGM 중지");
                InjectCurrentAlbumIfCustomSelected();
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", $"{sceneName} 처리 실패");
            }
        }

        private void SafeNotifyTextPatchSceneLoaded(string sceneName)
        {
            if (_textPatchDisabled) return;
            try
            {
                InvokeTextPatchOnSceneLoaded(sceneName);
            }
            catch (Exception ex)
            {
                _textPatchDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "TextPatch 씬 전환 알림 실패(이후 비활성화)");
            }
        }

        private void SafeDisableTextReplacement()
        {
            if (_textPatchDisabled) return;
            try
            {
                InvokeTextPatchDisable();
            }
            catch (Exception ex)
            {
                _textPatchDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "TextPatch 비활성화 실패(이후 비활성화)");
            }
        }

        private void SafeClearJudgmentBarReferences()
        {
            if (_judgmentBarDisabled) return;
            try
            {
                InvokeJudgmentBarClear();
            }
            catch (Exception ex)
            {
                _judgmentBarDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "JudgmentBarPatch 참조 정리 실패(이후 비활성화)");
            }
        }

        private void SafeClearNoteSpeedCache()
        {
            if (_noteSpeedDisabled) return;
            try
            {
                InvokeNoteSpeedClear();
            }
            catch (Exception ex)
            {
                _noteSpeedDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "NoteSpeedChaosPatch 캐시 정리 실패(이후 비활성화)");
            }
        }

        private void SafeResetAudioClipSelection()
        {
            if (_audioClipResetDisabled) return;
            try
            {
                InvokeAudioClipReset();
            }
            catch (Exception ex)
            {
                _audioClipResetDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "AudioClipPatch 선택 상태 초기화 실패(이후 비활성화)");
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeTextPatchOnSceneLoaded(string sceneName) => TextPatch.OnSceneLoaded(sceneName);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeTextPatchDisable() => TextPatch.EnableTextReplacement(false);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeJudgmentBarClear() => JudgmentBarPatch.ClearSceneReferences();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeNoteSpeedClear() => NoteSpeedChaosPatch.ClearSceneCache();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeAudioClipReset() => AudioClipPatch.ResetHandledSelection();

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
