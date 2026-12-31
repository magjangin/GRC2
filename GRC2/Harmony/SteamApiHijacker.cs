using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HarmonyLib;
using IntiCreates;
using MelonLoader;
using GRC2.Helpers;
using Steamworks;

namespace GRC2.Harmony
{
    /// <summary>
    /// Steamworks API 및 게임 내부 DLC 검증 메서드를 하이재킹하는 클래스
    /// </summary>
    public static class SteamApiHijacker
    {
        /// <summary>
        /// SteamAPI.Init의 결과. null이면 아직 호출되지 않은 것입니다. Init 실패를 true로 바꾸지 않습니다(A3).
        /// </summary>
        public static bool? SteamInitResult { get; private set; }

        #region Harmony Patches

        public static bool RestartAppIfNecessaryPrefix(ref bool __result)
        {
            try
            {
                __result = false; // 스팀 강제 재시작 방지
                return false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-restart-check", $"[SteamApiHijacker] RestartAppIfNecessary 우회 오류: {ex.Message}", ex);
                __result = false;
                return false;
            }
        }

        public static void InitPostfix(ref bool __result)
        {
            // 원본 게임은 Init 실패를 로그만 남기고 계속 진행합니다. 여기서 true로 바꾸면 SteamManager.Initialized가 켜져
            // cDlcDirector 등이 초기화되지 않은 Steamworks를 호출해 예외가 납니다(알려진 문제 A3). 그래서 결과를 그대로 둡니다.
            try
            {
                SteamInitResult = __result;
                if (!__result)
                {
                    MelonLogger.Msg("[SteamApiHijacker] SteamAPI.Init returned false. 결과는 그대로 두고, 콜백/Shutdown 호출만 건너뜁니다.");
                }
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-init-postfix", $"[SteamApiHijacker] Init 후처리 오류: {ex.Message}", ex);
            }
        }

        /// <summary>Init이 성공했을 때만 원본 콜백을 실행합니다. 초기화되지 않은 Steamworks 콜백은 예외를 냅니다.</summary>
        public static bool RunCallbacksPrefix()
        {
            try
            {
                return SteamInitResult == true;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-run-callbacks", $"[SteamApiHijacker] RunCallbacks 우회 오류: {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>Init이 성공했을 때만 원본 Shutdown을 실행합니다.</summary>
        public static bool ShutdownPrefix()
        {
            try
            {
                return SteamInitResult == true;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-shutdown", $"[SteamApiHijacker] Shutdown 우회 오류: {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// Init이 성공하지 않은 환경(스팀 미실행, Goldberg 없음, Init 실패 또는 미호출)에서는 Steamworks가 언어를
        /// 읽을 수 없어 예외가 납니다. 그때 OS 언어로 대신 답합니다.
        /// </summary>
        public static string FallbackGameLanguage()
        {
            // 한국어는 Steam API 이름이 "koreana"입니다("korean"이면 게임이 영어를 고름, 알려진_문제 A4b). 매핑은 Helpers/SteamLanguage.
            return SteamLanguage.FromCulture(System.Globalization.CultureInfo.CurrentUICulture);
        }

        public static bool BIsDlcInstalledPrefix(ref bool __result)
        {
            try
            {
                __result = true; // 스팀웍스 레벨 DLC 항상 설치됨으로 설정
                return false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-dlc-installed", $"[SteamApiHijacker] BIsDlcInstalled 우회 오류: {ex.Message}", ex);
                __result = true;
                return false;
            }
        }

        public static bool IsDlcEnablePrefix(ref bool __result)
        {
            try
            {
                __result = true; // 게임 로직 레벨 DLC 항상 활성화
                return false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-dlc-enable", $"[SteamApiHijacker] isDLCEnable 우회 오류: {ex.Message}", ex);
                __result = true;
                return false;
            }
        }

        public static bool IsUsableDlcPrefix(ref bool __result)
        {
            try
            {
                __result = true; // DLC 에셋 사용 가능하도록 우회
                return false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-usable-dlc", $"[SteamApiHijacker] isUsableDlc 우회 오류: {ex.Message}", ex);
                __result = true;
                return false;
            }
        }

        public static bool IsNotYetPurchasedPrefix(ref bool __result)
        {
            try
            {
                __result = false; // 미구매 상태가 아니도록(구매완료됨) 우회
                return false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("steam-not-purchased", $"[SteamApiHijacker] IsNotYetPurchased 우회 오류: {ex.Message}", ex);
                __result = false;
                return false;
            }
        }

        public static void InitializePostfix(cDlcDirector __instance)
        {
            try
            {
                if (__instance == null)
                {
                    return;
                }

                var dlcList = __instance.DlcList;
                if (dlcList == null)
                {
                    MelonLogger.Warning("[SteamApiHijacker] cDlcDirector.DlcList가 null이라 DLC를 등록하지 못했습니다.");
                    return;
                }

                string dataAddonPath = ResolveDataAddonPath();
                if (dataAddonPath == null)
                    return;

                MelonLogger.Msg($"[SteamApiHijacker] cDlcDirector.Initialize Postfix - Scanning {dataAddonPath}...");
                if (!Directory.Exists(dataAddonPath))
                {
                    MelonLogger.Warning($"[SteamApiHijacker] DataAddon folder not found at: {dataAddonPath}");
                    // 게임 업데이트로 DLC 폴더 이름·위치가 바뀌어도 이렇게 보입니다. 로그에만 두면 보고서가 통과로 보입니다(56차 감사, R32).
                    Core.GameCompatibility.RecordRuntimeIssue("dlc-dataaddon-missing",
                        $"[호환성] DLC 폴더(DataAddon)가 없어 DLC를 하나도 등록하지 못했습니다: {dataAddonPath} - DLC 곡이 보이지 않거나 불러오다 실패할 수 있습니다.");
                    return;
                }

                RegisterDlcFolders(dlcList, dataAddonPath);
            }
            catch (Exception ex)
            {
                ModLog.Error($"[SteamApiHijacker] cDlcDirector.Initialize Postfix error: {ex.Message}", ex);
            }
        }

        private static string ResolveDataAddonPath()
        {
            // 작업 폴더 기준(Path.GetFullPath)으로 찾으면 런처나 바로가기로 실행할 때 DataAddon을 못 찾습니다.
            // 게임 폴더(dataPath의 상위)를 기준으로 찾습니다(A6).
            string dataPath = UnityEngine.Application.dataPath;
            string gameFolder = string.IsNullOrEmpty(dataPath) ? null : Path.GetDirectoryName(dataPath);
            if (string.IsNullOrEmpty(gameFolder))
            {
                MelonLogger.Warning("[SteamApiHijacker] 게임 폴더를 확인할 수 없어 DLC를 등록하지 못했습니다.");
                return null;
            }
            return Path.Combine(gameFolder, "DataAddon");
        }

        private static void RegisterDlcFolders(Dictionary<int, cDlcDirector.cDlcInfo> dlcList, string dataAddonPath)
        {
            var folders = SelectDlcFolders(Directory.GetDirectories(dataAddonPath));
            var registered = new List<int>(folders.Count);
            foreach (var folder in folders)
            {
                // 폴더 하나가 실패해도 나머지 DLC 등록은 계속합니다(H6).
                try
                {
                    string fullPath = Path.GetFullPath(folder.Value);
                    dlcList[folder.Key] = new cDlcDirector.cDlcInfo { mMountPath = fullPath };
                    registered.Add(folder.Key);
                    ModLog.Verbose($"[SteamApiHijacker]   -> Detected & Populated DLC {folder.Key}: {fullPath}");
                }
                catch (Exception ex)
                {
                    ModLog.Error($"[SteamApiHijacker] DLC 폴더 등록 실패 ({folder.Value}): {ex.Message}", ex);
                }
            }

            if (registered.Count == 0)
            {
                MelonLogger.Warning($"[SteamApiHijacker] DataAddon에 번호 폴더(1, 2, …)가 없어 DLC를 하나도 등록하지 못했습니다: {dataAddonPath}");
                Core.GameCompatibility.RecordRuntimeIssue("dlc-none-registered",
                    $"[호환성] DLC 폴더(DataAddon)에 번호 폴더가 없어 DLC를 하나도 등록하지 못했습니다: {dataAddonPath}");
                return;
            }

            MelonLogger.Msg($"[SteamApiHijacker] DLC {registered.Count}개 등록: {string.Join(", ", registered)}");
        }

        /// <summary>
        /// DataAddon 아래 폴더에서 DLC 번호 폴더를 골라 번호 순으로 돌려줍니다(2026-12-09, 56차 감사, R32).
        /// 숫자가 아닌 이름(부호·공백·소수점 포함)은 건너뜁니다. 번호가 같은 폴더가 여럿이면(<c>7</c>과 <c>007</c>) 게임이 쓰는 이름(<c>DataAddon/{번호}</c>)을,
        /// 그래도 여럿이면 서수 순으로 앞선 이름을 고릅니다. 예전에는 <c>Directory.GetDirectories</c> 순서대로 덮어써, 어느 폴더가 남을지 정해져 있지 않았습니다.
        /// </summary>
        internal static List<KeyValuePair<int, string>> SelectDlcFolders(IEnumerable<string> directories)
        {
            var chosen = new SortedDictionary<int, string>();
            if (directories == null)
                return new List<KeyValuePair<int, string>>();

            foreach (string dir in directories)
            {
                string name = DlcFolderName(dir);
                if (name.Length == 0 || !int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                {
                    if (name.Length > 0)
                        ModLog.Verbose($"[SteamApiHijacker]   -> 숫자가 아닌 폴더는 건너뜁니다: {name}");
                    continue;
                }

                if (!chosen.TryGetValue(index, out string existing) || IsPreferredDlcFolder(name, DlcFolderName(existing), index))
                    chosen[index] = dir;
            }

            return new List<KeyValuePair<int, string>>(chosen);
        }

        private static string DlcFolderName(string dir)
        {
            if (string.IsNullOrEmpty(dir))
                return string.Empty;
            return Path.GetFileName(PathHelper.TrimTrailingSeparators(dir)) ?? string.Empty;
        }

        private static bool IsPreferredDlcFolder(string candidate, string existing, int index)
        {
            string canonical = index.ToString(CultureInfo.InvariantCulture);
            bool candidateCanonical = string.Equals(candidate, canonical, StringComparison.Ordinal);
            bool existingCanonical = string.Equals(existing, canonical, StringComparison.Ordinal);
            if (candidateCanonical != existingCanonical)
                return candidateCanonical;
            return string.CompareOrdinal(candidate, existing) < 0;
        }

        [HarmonyPatch(typeof(SteamAPI), "RestartAppIfNecessary")]
        private static class RestartAppIfNecessaryPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return RestartAppIfNecessaryPrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(SteamAPI), "Init")]
        private static class SteamApiInitPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ref bool __result)
            {
                InitPostfix(ref __result);
            }
        }

        [HarmonyPatch(typeof(SteamAPI), "RunCallbacks")]
        private static class RunCallbacksPatch
        {
            [HarmonyPrefix]
            private static bool Prefix()
            {
                return RunCallbacksPrefix();
            }
        }

        [HarmonyPatch(typeof(SteamAPI), "Shutdown")]
        private static class ShutdownPatch
        {
            [HarmonyPrefix]
            private static bool Prefix()
            {
                return ShutdownPrefix();
            }
        }

        [HarmonyPatch(typeof(SteamApps), "BIsDlcInstalled")]
        private static class IsDlcInstalledPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return BIsDlcInstalledPrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(IntiCreates.Application), "isDLCEnable")]
        private static class IsDlcEnablePatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return IsDlcEnablePrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(sAddressableDirector), "isUsableDlc")]
        private static class IsUsableDlcPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return IsUsableDlcPrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(sAddressableDirector), "isNotYetPurchased")]
        private static class AddressableIsNotYetPurchasedPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return IsNotYetPurchasedPrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(cDlcDirector), "IsNotYetPurchased")]
        private static class DlcDirectorIsNotYetPurchasedPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref bool __result)
            {
                return IsNotYetPurchasedPrefix(ref __result);
            }
        }

        [HarmonyPatch(typeof(cDlcDirector), "Initialize")]
        private static class DlcDirectorInitializePatch
        {
            [HarmonyPostfix]
            private static void Postfix(cDlcDirector __instance)
            {
                InitializePostfix(__instance);
            }
        }

        [HarmonyPatch(typeof(SteamApps), "GetCurrentGameLanguage")]
        private static class GetCurrentGameLanguagePatch
        {
            [HarmonyPrefix]
            private static bool Prefix(ref string __result)
            {
                // Init이 성공한 경우에만 원본 Steamworks 호출을 유지합니다.
                // SteamAPI.Init이 실패했거나(false) DllNotFoundException 등으로 완료되지 못했을 때(null)는
                // 미초기화 Steamworks 호출 예외를 막기 위해 OS 언어로 폴백합니다.
                try
                {
                    if (SteamInitResult == true)
                        return true;

                    __result = FallbackGameLanguage();
                    return false;
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("steam-language-fallback", $"[SteamApiHijacker] 언어 폴백 오류: {ex.Message}", ex);
                    __result = "english";
                    return false;
                }
            }
        }

        #endregion
    }
}
