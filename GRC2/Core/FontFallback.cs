using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GRC2.Helpers;
using HarmonyLib;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace GRC2.Core
{
    /// <summary>
    /// 커스텀 곡 제목의 □ 깨짐을 고칩니다.
    ///
    /// 게임은 언어마다 정적(Static) TMP 폰트 아틀라스를 씁니다(cLocalizedTMPFontEvent, PCDMainFontAssetTable).
    /// 아틀라스에는 게임에 나오는 글자만 구워져 있어서 커스텀 곡의 간체 한자(麦, 盖 등)는 □로 그려집니다.
    /// 여기서는 윈도우(또는 hwa/fonts) 폰트 파일로 Dynamic TMP 폰트를 만들어 TMP 전역 fallback
    /// (TMP_Settings.fallbackFontAssets)에 붙입니다. TMP는 글자를 "현재 폰트 → 그 폰트의 fallback →
    /// 전역 fallback" 순으로 찾으므로(TextMeshProUGUI.SetArraySizes), 게임 폰트에 있는 글자는 그대로이고
    /// 없는 글자만 이 폰트로 그 자리에서 그려 넣습니다. 언어를 바꿔 게임 폰트가 교체돼도 전역 목록은 그대로라
    /// 따로 훅이 필요 없습니다.
    ///
    /// 한계: 게임 폰트가 "있다"고 답하는 글자는 fallback으로 넘어가지 않습니다. 그런 글자는
    /// <see cref="LogCoverageDiagnostics"/> 로그로 어느 폰트가 가져가는지 확인합니다.
    /// </summary>
    public static class FontFallback
    {
        private const string LogPrefix = "[폰트]";

        // TMP 기본값(90/9)보다 작은 샘플 크기로 아틀라스 하나에 더 많은 글자를 담습니다. 곡 목록 글자는
        // 화면에서 30px 안팎이라 72면 충분하고, 패딩은 게임 머티리얼의 외곽선이 잘리지 않게 TMP 기본값을 둡니다.
        private const int SamplingPointSize = 72;
        private const int AtlasPadding = 9;
        private const int AtlasSize = 2048;

        private static readonly List<TMP_FontAsset> _fallbackFonts = new List<TMP_FontAsset>();
        private static bool _created;
        private static bool _diagnosticsLogged;

        /// <summary>
        /// 폰트를 (처음 한 번) 만들고 전역 fallback에 붙어 있는지 확인합니다. 씬이 로드될 때마다 불러도 됩니다.
        /// </summary>
        public static void EnsureInstalled(string gameFolder)
        {
            try
            {
                if (!_created)
                {
                    _created = true;
                    CreateFallbackFonts(gameFolder);
                }

                if (_fallbackFonts.Count == 0)
                    return;

                if (!TryAttachToGlobalFallback())
                    AttachToLoadedFontAssets();
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, LogPrefix, "fallback 폰트 설치 실패");
            }
        }

        private static void CreateFallbackFonts(string gameFolder)
        {
            string userFolder = string.IsNullOrEmpty(gameFolder)
                ? null
                : Path.Combine(Path.Combine(gameFolder, "hwa"), FallbackFontCandidates.UserFontFolderName);
            string systemFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            var paths = FallbackFontCandidates.Resolve(
                userFolder,
                BundledFonts.Extract(gameFolder),
                systemFolder,
                dir => Directory.Exists(dir) ? Directory.GetFiles(dir) : Array.Empty<string>(),
                File.Exists);

            if (paths.Count == 0)
            {
                MelonLogger.Warning($"{LogPrefix} fallback으로 쓸 폰트 파일을 찾지 못했습니다(시스템 폰트 폴더: {systemFolder}). 게임 폰트에 없는 글자는 □로 보입니다.");
                RecordFallbackOutcome(0, 0);
                return;
            }

            foreach (var path in paths)
            {
                var asset = CreateDynamicFontAsset(path);
                if (asset != null)
                    _fallbackFonts.Add(asset);
            }

            MelonLogger.Msg($"{LogPrefix} fallback 폰트 {_fallbackFonts.Count}/{paths.Count}개 준비: {FormatFontNames(_fallbackFonts)}");
            RecordFallbackOutcome(paths.Count, _fallbackFonts.Count);
        }

        /// <summary>
        /// fallback 폰트를 하나도 만들지 못한 이유를 보고서 문구로 돌려줍니다. 하나라도 만들었으면 null(2026-12-09, 59차 감사, R35).
        /// 후보 파일은 있는데 전부 실패하면 TextMeshPro·FontEngine이 바뀐 신호일 가능성이 큽니다(모드 내장 글꼴은 늘 후보에 있음).
        /// </summary>
        internal static string DescribeFallbackOutcome(int candidates, int created)
        {
            if (created > 0)
                return null;
            if (candidates <= 0)
                return "[호환성] fallback 폰트 파일을 하나도 찾지 못했습니다(모드 내장 글꼴도 꺼내지 못함) - 커스텀 곡 정보에서 게임 폰트에 없는 글자가 □로 보입니다.";
            return $"[호환성] fallback 폰트 후보 {candidates}개를 모두 TMP 폰트로 만들지 못했습니다 - TextMeshPro 버전이 바뀌었을 수 있습니다. 게임 폰트에 없는 글자가 □로 보입니다(HOOK_MAP.md).";
        }

        private static void RecordFallbackOutcome(int candidates, int created)
        {
            string message = DescribeFallbackOutcome(candidates, created);
            if (message != null)
                GameCompatibility.RecordRuntimeIssue("font-fallback-none", message);
        }

        private static TMP_FontAsset CreateDynamicFontAsset(string path)
        {
            Font font = null;
            TMP_FontAsset asset = null;
            try
            {
                // Font(string)는 경로에 폴더가 있으면 파일에서 폰트 데이터를 읽습니다(Internal_CreateFontFromPath).
                // CreateDynamicFontFromOSFont로 만든 폰트는 TMP의 FontEngine.LoadFontFace가 못 읽을 수 있어 쓰지 않습니다.
                font = new Font(path);
                font.name = Path.GetFileNameWithoutExtension(path);
                font.hideFlags = HideFlags.DontUnloadUnusedAsset;

                asset = TMP_FontAsset.CreateFontAsset(
                    font, SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA,
                    AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: true);

                if (asset == null)
                {
                    UnityEngine.Object.Destroy(font);
                    MelonLogger.Warning($"{LogPrefix} 폰트를 읽지 못했습니다: {path}");
                    return null;
                }

                asset.name = "GRC2 Fallback - " + font.name;
                // 씬 전환의 Resources.UnloadUnusedAssets에 아틀라스·머티리얼이 내려가지 않게 붙잡아 둡니다.
                MarkAssetDontUnload(asset);
                return asset;
            }
            catch (Exception ex)
            {
                if (asset != null)
                    UnityEngine.Object.Destroy(asset);
                if (font != null)
                    UnityEngine.Object.Destroy(font);
                ModLog.Warning($"{LogPrefix} 폰트 생성 실패({path}): {ex.Message}", ex);
                return null;
            }
        }

        /// <summary>TMP 전역 fallback 목록 끝에 붙입니다. 게임이 원래 넣어 둔 fallback이 먼저 검색되게 끝에 둡니다.</summary>
        private static bool TryAttachToGlobalFallback()
        {
            var settings = TMP_Settings.instance;
            if (settings == null)
            {
                // 씬을 불러올 때마다 여기 오므로 경고는 한 번만 남깁니다(59차 감사, R35).
                ModLog.WarningThrottled("font-tmp-settings-null", $"{LogPrefix} TMP Settings가 없어 게임 폰트마다 fallback을 붙입니다.");
                return false;
            }

            var list = TMP_Settings.fallbackFontAssets;
            if (list == null)
            {
                list = new List<TMP_FontAsset>();
                var field = AccessTools.Field(typeof(TMP_Settings), "m_fallbackFontAssets");
                if (field == null)
                {
                    // TextMeshPro 버전이 바뀌어 필드 이름이 달라지면 조용히 폰트마다 붙이는 길로 갔습니다. 원인을 알 수 있게 남깁니다(39차 R25).
                    string message = $"{LogPrefix} TMP_Settings.m_fallbackFontAssets 필드를 찾지 못했습니다(TextMeshPro 버전 변경 의심). 게임 폰트마다 fallback을 붙입니다.";
                    MelonLogger.Warning(message);
                    GameCompatibility.RecordRuntimeIssue("tmp-fallback-field", message);
                    return false;
                }
                field.SetValue(settings, list);
                if (TMP_Settings.fallbackFontAssets == null)
                    return false;
            }

            int added = AddMissingFallbackFonts(list);
            if (added > 0)
                MelonLogger.Msg($"{LogPrefix} TMP 전역 fallback에 {added}개 추가(전체 {list.Count}개)");
            return true;
        }

        /// <summary>전역 목록을 못 쓸 때의 대안: 지금 메모리에 있는 게임 폰트마다 fallback을 붙입니다.</summary>
        private static void AttachToLoadedFontAssets()
        {
            int touched = 0;
            foreach (var gameFont in GetLoadedGameFonts())
            {
                if (gameFont.fallbackFontAssetTable == null)
                    gameFont.fallbackFontAssetTable = new List<TMP_FontAsset>();

                if (AddMissingFallbackFonts(gameFont.fallbackFontAssetTable) > 0)
                    touched++;
            }

            if (touched > 0)
                MelonLogger.Msg($"{LogPrefix} 게임 폰트 {touched}개에 fallback 추가");
        }

        private static void MarkAssetDontUnload(TMP_FontAsset asset)
        {
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (asset.material != null)
                asset.material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (asset.atlasTextures == null)
                return;
            foreach (var tex in asset.atlasTextures)
            {
                if (tex != null)
                    tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
        }

        private static int AddMissingFallbackFonts(List<TMP_FontAsset> target)
        {
            int added = 0;
            foreach (var font in _fallbackFonts)
            {
                if (font != null && !target.Contains(font))
                {
                    target.Add(font);
                    added++;
                }
            }
            return added;
        }

        private static List<TMP_FontAsset> GetLoadedGameFonts()
        {
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            var result = new List<TMP_FontAsset>();
            if (all == null)
                return result;

            for (int i = 0; i < all.Length; i++)
            {
                var f = all[i];
                if (f != null && !_fallbackFonts.Contains(f))
                    result.Add(f);
            }
            return result;
        }

        private static string FormatFontNames(List<TMP_FontAsset> fonts)
        {
            if (fonts == null || fonts.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < fonts.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                var f = fonts[i];
                sb.Append(f != null ? f.name : "<destroyed>");
            }
            return sb.ToString();
        }

        private static string FormatLoadedGameFonts(List<TMP_FontAsset> fonts)
        {
            if (fonts == null || fonts.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < fonts.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                var f = fonts[i];
                if (f == null)
                {
                    sb.Append("<destroyed>");
                    continue;
                }
                sb.Append(f.name)
                  .Append('(')
                  .Append(f.atlasPopulationMode)
                  .Append(", ")
                  .Append(f.characterLookupTable?.Count ?? 0)
                  .Append("자)");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 곡 선택 씬에 처음 들어갈 때 한 번, 커스텀 곡 문자열의 비ASCII 글자가 어느 폰트에서 그려지는지 기록합니다.
        /// 게임 폰트가 엉뚱한 글리프로 "가지고 있는" 글자(예: 吉이 다른 모양으로 보임)를 찾는 용도입니다.
        ///
        /// 기본(<c>VerboseLog=0</c>)에서는 게임 폰트 보유 여부만 세어 한 줄로 남깁니다. 글자별 목록은 fallback 폰트에
        /// <c>tryAddCharacter</c>로 물어봐야 해서, 곡이 많으면 곡 선택 첫 진입 때 모든 곡의 한자·가나를 동적 아틀라스에
        /// 한꺼번에 굽고(글자마다 SDF 렌더링) 아틀라스 텍스처가 여러 장 늘어났습니다(알려진_문제 P12). 화면에 나오는 글자는
        /// TMP가 그릴 때 알아서 추가하므로 미리 구울 필요가 없습니다. 글자별 목록은 <c>VerboseLog=1</c>일 때만 만듭니다.
        /// </summary>
        public static void LogCoverageDiagnostics()
        {
            if (_diagnosticsLogged) return;
            _diagnosticsLogged = true;

            try
            {
                var allAlbums = AlbumManager.GetAllAlbums();
                if (allAlbums == null || allAlbums.Count == 0)
                    return;

                var texts = CollectSongTexts(allAlbums);
                var codePoints = FallbackFontCandidates.CollectNonAsciiCodePoints(texts);
                if (codePoints.Count == 0) return;

                var gameFonts = GetLoadedGameFonts();
                bool verbose = ModLog.IsVerbose;
                if (verbose)
                    MelonLogger.Msg($"{LogPrefix} 로드된 게임 폰트 {gameFonts.Count}개: {FormatLoadedGameFonts(gameFonts)}");

                int byGameFont = 0;
                var byFont = verbose ? new Dictionary<string, List<string>>() : null;
                foreach (var cp in codePoints)
                {
                    string owner = FindGameFontOwner(gameFonts, (uint)cp);
                    if (owner != null)
                        byGameFont++;

                    if (!verbose)
                        continue;

                    if (owner == null)
                        owner = FindFallbackOwner(cp);

                    if (!byFont.TryGetValue(owner, out var list))
                        byFont[owner] = list = new List<string>();
                    list.Add(char.ConvertFromUtf32(cp));
                }

                MelonLogger.Msg($"{LogPrefix} 곡 정보의 비ASCII 글자 {codePoints.Count}종: 게임 폰트 {byGameFont}종, 나머지 {codePoints.Count - byGameFont}종은 " +
                    $"fallback 폰트 {_fallbackFonts.Count}개가 화면에 나올 때 그립니다" + (verbose ? "." : " (글자별 목록은 VerboseLog=1)."));

                if (verbose)
                    LogCoverageByFont(byFont);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"{LogPrefix} 글자 진단 실패: {ex.Message}", ex);
            }
        }

        private static List<string> CollectSongTexts(IReadOnlyDictionary<string, AlbumInfo> allAlbums)
        {
            var texts = new List<string>(allAlbums.Count * 8);
            foreach (var album in allAlbums.Values)
            {
                var s = album?.SongInfo;
                if (s == null)
                    continue;
                texts.Add(s.Title);
                texts.Add(s.Artist);
                texts.Add(s.Lyricist);
                texts.Add(s.Composer);
                texts.Add(s.Arranger);
                texts.Add(s.Charter);
                texts.Add(s.CdTitle);
                texts.Add(s.GameTitle);
            }
            return texts;
        }

        private static string FindGameFontOwner(List<TMP_FontAsset> gameFonts, uint unicode)
        {
            foreach (var f in gameFonts)
            {
                if (f != null && f.characterLookupTable != null && f.characterLookupTable.ContainsKey(unicode))
                    return f.name;
            }
            return null;
        }

        private static readonly Comparison<KeyValuePair<string, List<string>>> CompareFontCoverageEntry =
            (a, b) => StringComparer.Ordinal.Compare(a.Key, b.Key);

        private static void LogCoverageByFont(Dictionary<string, List<string>> byFont)
        {
            var sortedPairs = new List<KeyValuePair<string, List<string>>>(byFont);
            sortedPairs.Sort(CompareFontCoverageEntry);
            for (int i = 0; i < sortedPairs.Count; i++)
                MelonLogger.Msg($"{LogPrefix} {sortedPairs[i].Key}: {string.Join("", sortedPairs[i].Value)}");
        }

        /// <summary>
        /// 게임 폰트에 없는 글자를 어느 fallback 폰트가 그리는지 찾습니다(Dynamic이라 이때 아틀라스에 추가됨, VerboseLog 전용).
        /// TMP의 HasCharacter(char)는 BMP 글자만 받습니다. 예전에는 BMP 밖 글자(이모지 등)를 U+FFFF로 잘라 엉뚱한 글자를 확인했습니다.
        /// </summary>
        private static string FindFallbackOwner(int codePoint)
        {
            if (codePoint > 0xFFFF)
                return "확인 안 함(BMP 밖)";

            char ch = (char)codePoint;
            foreach (var f in _fallbackFonts)
            {
                if (f != null && f.HasCharacter(ch, searchFallbacks: false, tryAddCharacter: true))
                    return f.name;
            }
            return "없음(□)";
        }
    }
}
