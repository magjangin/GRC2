using System;
using System.Collections.Generic;
using MelonLoader;

namespace GRC2.Core
{
    public static partial class GameCompatibility
    {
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

            var checks = new StartupChecks(report, gameFolder);
            checks.Run("훅 실패 목록", checks.CheckHooks);
            checks.Run("패치된 메서드 수", checks.CheckPatchedMethods);
            checks.Run("Steam Build ID", checks.CheckBuildId);
            checks.Run("MelonLoader/Unity 버전", checks.CheckRuntimeVersions);
            checks.Run("어셈블리 MVID", checks.CheckAssembly);
            checks.Run("필드 계약", checks.CheckFields);
            checks.Run("상수 계약", checks.CheckConstants);
            checks.Run("커스텀 MusicID 시작 번호", checks.CheckCustomMusicIdStart);
            checks.Run("씬 이름", checks.CheckScenes);
            // 코드로 직접 쓴 게임 멤버(필드 계약 밖)가 아직 있는지(2026-11-29, R12).
            checks.Run("모드 참조", () => LogModReferenceScan(report));
            LogSummary(report);
            AdoptReport(report, r => WriteReportFile(r, gameFolder));
        }

        private static void LogSummary(CompatReport report)
        {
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
        }

        /// <summary>시작 점검 항목들. 한 항목이 예외로 실패해도 나머지는 계속합니다.</summary>
        private sealed class StartupChecks
        {
            private readonly CompatReport _startup;
            private readonly string _gameFolder;

            public StartupChecks(CompatReport report, string gameFolder)
            {
                _startup = report;
                _gameFolder = gameFolder;
            }

            public void Run(string label, Action check)
            {
                try { check(); }
                catch (Exception ex)
                {
                    Problem(false, $"[호환성] {label} 점검 중 예외(무시하고 계속): {ex.Message}");
                }
            }

            private void Problem(bool error, string message)
            {
                if (error)
                    MelonLogger.Error(message);
                else
                    MelonLogger.Warning(message);
                _startup.AddProblem(message);
            }

            public void CheckHooks()
            {
                foreach (var failure in _hookFailures)
                    Problem(true, $"[호환성] 훅 적용 실패: {failure} - 이 기능이 꺼졌습니다(대상 메서드 이름·시그니처 변경 의심, HOOK_MAP.md).");
                foreach (var note in _hookNotes)
                {
                    MelonLogger.Warning($"[호환성] {note}.");
                    _startup.AddNote(note);
                }
            }

            public void CheckPatchedMethods()
            {
                _startup.PatchedMethods = PatchedMethodCount;
                _startup.SetPatchedMethodNames(_patchedMethodNames);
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
                    _startup.AddNote($"패치된 게임 메서드 {PatchedMethodCount.Value}개(검증 {ExpectedPatchedMethodCount}개보다 많음 - 훅을 새로 넣고 기대값을 고치지 않았을 수 있음)");
            }

            public void CheckBuildId()
            {
                var buildId = SteamBuildInfo.ReadInstalledBuildId(_gameFolder);
                _startup.BuildId = buildId;
                if (buildId == null)
                {
                    MelonLogger.Msg("[호환성] Steam Build ID를 읽지 못했습니다(비 Steam 설치이거나 .acf 없음). 어셈블리 MVID로만 점검합니다.");
                    _startup.AddNote("Steam Build ID를 읽지 못함(비 Steam 설치이거나 .acf 없음) - MVID로만 점검");
                }
                else if (buildId != TestedBuildId)
                {
                    Problem(false, $"[호환성] 게임이 업데이트되었을 수 있습니다: 설치 Build ID {buildId} (검증 {TestedBuildId}).");
                }
                else
                {
                    MelonLogger.Msg($"[호환성] Steam Build ID {buildId} - 검증된 빌드와 같습니다.");
                }
            }

            public void CheckRuntimeVersions()
            {
                // 게임 파일이 그대로여도 MelonLoader·Unity가 바뀌면 훅·TMP·영상 동작이 달라질 수 있습니다(2026-11-24).
                string melonVersion = RuntimeMelonLoaderVersion();
                _startup.MelonLoaderVersion = melonVersion;
                if (melonVersion != null && melonVersion != TestedMelonLoaderVersion)
                    Problem(false, $"[호환성] MelonLoader {melonVersion}가 검증 버전 {TestedMelonLoaderVersion}과 다릅니다. 훅이 두 번 걸리거나 빠지는지 로그로 확인하세요.");

                string unityVersion = UnityEngine.Application.unityVersion;
                _startup.UnityVersion = unityVersion;
                if (!string.IsNullOrEmpty(unityVersion) && unityVersion != TestedUnityVersion)
                    Problem(false, $"[호환성] Unity {unityVersion}가 검증 버전 {TestedUnityVersion}과 다릅니다(게임 엔진 업데이트).");
            }

            public void CheckAssembly()
            {
                var gameAsm = FindGameAssembly();
                if (gameAsm == null)
                {
                    Problem(false, "[호환성] Assembly-CSharp 어셈블리를 찾지 못해 MVID를 확인할 수 없습니다.");
                    return;
                }

                var mvid = gameAsm.ManifestModule.ModuleVersionId.ToString();
                _startup.Mvid = mvid;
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
                    _startup.AddNote(same);
                }
            }

            public void CheckFields()
            {
                _startup.FieldCount = FieldContracts.Length;
                foreach (var message in FindBrokenFieldContracts())
                    Problem(true, $"[호환성] 게임 필드 불일치: {message}");
            }

            public void CheckConstants()
            {
                _startup.ConstantCount = ConstantContracts.Length;
                foreach (var message in FindBrokenConstantContracts())
                    Problem(true, $"[호환성] 게임 상수 불일치: {message}");
            }

            public void CheckCustomMusicIdStart()
            {
                // 커스텀 ID 시작 번호는 원본 곡 수에 따라 런타임에 정해집니다. 게임에 곡이 추가되면 모든 커스텀 곡 ID가 밀리고,
                // 예전 커스텀 곡 기록(BlockSave=0)이 남은 세이브 칸을 새 원본 곡이 물려받습니다(알려진_문제 C4 남은 한계).
                int customStart = CustomMusicIdRegistry.Start;
                if (customStart != TestedCustomMusicIdStart)
                {
                    Problem(false, $"[호환성] 커스텀 MusicID 시작 번호가 {TestedCustomMusicIdStart} → {customStart}로 바뀌었습니다(원본 곡 추가). " +
                        $"세이브 칸 {TestedCustomMusicIdStart}~{customStart - 1}에 예전 커스텀 곡 기록이 남아 있으면 새 원본 곡 기록처럼 보일 수 있습니다.");
                }
            }

            public void CheckScenes()
            {
                // 씬 이름은 분기 조건이라 바뀌면 BGM/BGA 주입·기록 차단·제목 치환이 조용히 꺼집니다(2026-11-25, R6).
                _startup.SceneCount = GameSceneNames.ExactNames.Length + 1;
                var buildScenes = ReadBuildSceneNames();
                if (buildScenes.Count == 0)
                {
                    MelonLogger.Msg("[호환성] 빌드 설정의 씬 목록을 읽지 못해 씬 이름 점검을 건너뜁니다.");
                    _startup.AddNote("빌드 설정의 씬 목록을 읽지 못해 씬 이름 점검을 건너뜀");
                }
                else
                {
                    foreach (var missing in GameSceneNames.FindMissing(buildScenes))
                        Problem(true, $"[호환성] 게임 씬 '{missing}'이(가) 없습니다(이름 변경 의심). 이 씬에 걸린 분기가 꺼집니다. 현재 씬: {string.Join(", ", buildScenes)}");
                }
            }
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
