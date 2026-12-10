using System;
using GRC2.Core;
using GRC2.Injectors;
using HarmonyLib;

namespace GRC2.Harmony
{
    /// <summary>
    /// Text와 TextMeshPro의 text 속성 setter 후킹 - 커스텀 차트의 원본 제목을 파싱된 곡 제목으로 교체
    /// 플레이 씬, 로딩 씬, 결과 씬에서 작동
    /// </summary>
    public static class TextPatch
    {
        /// <summary>
        /// 텍스트 교체 활성화 여부 (AudioClipPatch에서 커스텀 차트 선택 동기화 시 활성화)
        /// </summary>
        private static bool _isTextReplacementEnabled = false;

        private static bool _hasCachedOriginalTitle;
        private static string _cachedAlbumKey;
        private static IntiCreates.soRythmGameMusicDataMap.MusicID? _cachedMusicId;
        private static string _cachedOriginalTitle;

        internal static void InvalidateOriginalTitleCache()
        {
            _hasCachedOriginalTitle = false;
            _cachedAlbumKey = null;
            _cachedMusicId = null;
            _cachedOriginalTitle = null;
        }

        /// <summary>
        /// 텍스트 교체 활성화/비활성화
        /// </summary>
        public static void EnableTextReplacement(bool enable)
        {
            InvalidateOriginalTitleCache();

            // 곡 선택 커서가 움직일 때마다 불리므로, 상태가 바뀔 때만 남깁니다(같은 OFF가 수십 번 찍히던 스팸).
            if (_isTextReplacementEnabled == enable)
                return;

            _isTextReplacementEnabled = enable;
            Helpers.ModLog.Verbose($"[TextPatch] 텍스트 교체 스위치: {(enable ? "ON" : "OFF")}");
        }

        /// <summary>씬 이름으로 본 교체 대상 여부입니다. 씬이 로드될 때 SceneDetector가 한 번 정합니다.</summary>
        private static bool _isReplacementSceneByName;

        /// <summary>
        /// 씬이 로드될 때 SceneDetector가 호출합니다. 텍스트 설정마다 활성 씬 이름 문자열을 새로 만들지 않게 미리 정해 둡니다(P3).
        /// 플레이 씬: FairyModeScene, PlayMovieScene / 로딩 씬: RenderCutinScene / 결과 씬: RythmGameResultScene.
        /// </summary>
        public static void OnSceneLoaded(string sceneName)
        {
            InvalidateOriginalTitleCache();
            _isReplacementSceneByName =
                sceneName == GameSceneNames.FairyMode ||
                sceneName == GameSceneNames.PlayMovie ||
                sceneName == GameSceneNames.RenderCutin ||
                sceneName == GameSceneNames.Result;
        }

        private static bool IsPlayOrLoadingScene()
        {
            // BgmBgaInjector의 플레이 씬 상태(FairyModeScene 로드 때 켜짐)와 씬 이름 판정을 함께 씁니다.
            return BgmBgaInjector.IsPlayScene() || _isReplacementSceneByName;
        }

        private static string ResolveCurrentOriginalTitle()
        {
            var currentMusicId = AlbumManager.GetCurrentMusicID();
            if (currentMusicId == null)
                return null;

            string currentAlbumKey = AlbumManager.GetCurrentAlbum()?.AlbumFolderPath;
            if (_hasCachedOriginalTitle &&
                _cachedMusicId == currentMusicId &&
                string.Equals(_cachedAlbumKey, currentAlbumKey, StringComparison.Ordinal))
            {
                return _cachedOriginalTitle;
            }

            string resolved;
            if (MusicScrollViewHooks.TryGetTemplateSong(currentMusicId.Value, out var templateMusicId, out var templateTitle))
            {
                string mapped = AlbumManager.GetOriginalTitle(templateMusicId);
                resolved = !string.IsNullOrEmpty(mapped) ? mapped : templateTitle;
            }
            else
            {
                resolved = AlbumManager.GetOriginalTitle(currentMusicId);
            }

            _cachedMusicId = currentMusicId;
            _cachedAlbumKey = currentAlbumKey;
            _cachedOriginalTitle = resolved;
            _hasCachedOriginalTitle = true;
            return resolved;
        }

        /// <summary>
        /// 문구 안의 원제목을 커스텀 제목으로 바꿉니다. 커스텀 제목이 원제목을 포함하는 경우
        /// 이미 치환된 커스텀 제목 부분이 다시 치환되지 않도록 건너뜁니다.
        /// </summary>
        internal static string ReplaceOriginalTitleSafely(string value, string originalTitle, string songTitle)
        {
            if (string.IsNullOrEmpty(value) ||
                string.IsNullOrEmpty(originalTitle) ||
                string.IsNullOrEmpty(songTitle) ||
                value.Length < originalTitle.Length ||
                string.Equals(originalTitle, songTitle, StringComparison.Ordinal) ||
                value.IndexOf(originalTitle, StringComparison.Ordinal) < 0)
            {
                return value;
            }

            if (songTitle.IndexOf(originalTitle, StringComparison.Ordinal) < 0)
                return value.Replace(originalTitle, songTitle);

            var sb = new System.Text.StringBuilder(value.Length + songTitle.Length);
            int i = 0;
            bool changed = false;
            while (i < value.Length)
            {
                if (string.CompareOrdinal(value, i, songTitle, 0, songTitle.Length) == 0)
                {
                    sb.Append(songTitle);
                    i += songTitle.Length;
                }
                else if (string.CompareOrdinal(value, i, originalTitle, 0, originalTitle.Length) == 0)
                {
                    sb.Append(songTitle);
                    i += originalTitle.Length;
                    changed = true;
                }
                else
                {
                    sb.Append(value[i]);
                    i++;
                }
            }

            return changed ? sb.ToString() : value;
        }

        public static void SetTextPrefix(ref string value)
        {
            try
            {
                // 전역 set_text 훅이므로 가장 싼 상태 플래그부터 먼저 검사합니다(P37).
                if (!_isTextReplacementEnabled || !IsPlayOrLoadingScene() || !CustomAssetManager.IsCustomChartSelected()) return;
                if (string.IsNullOrWhiteSpace(value)) return;

                var currentSongInfo = AlbumManager.GetCurrentSongInfo();
                if (currentSongInfo == null) return;

                string songTitle = currentSongInfo.Title;
                if (string.IsNullOrEmpty(songTitle)) return;
                if (string.Equals(value, songTitle, StringComparison.Ordinal)) return;

                string oldValue = value;

                // 원제목과 완전히 같은 문자열은 통째로 바꾸고, 원제목을 포함한 긴 문자열은 그 부분만 바꿉니다(D3).
                // 예전에는 포함만 해도 문자열 전체를 바꿔서 "원제목이 들어간 문구"가 제목만 남았습니다.
                if (AlbumManager.IsOriginalTitle(value))
                {
                    value = songTitle;
                }
                else
                {
                    string currentOriginalTitle = ResolveCurrentOriginalTitle();
                    if (string.IsNullOrEmpty(currentOriginalTitle) ||
                        value.Length < currentOriginalTitle.Length ||
                        string.Equals(currentOriginalTitle, songTitle, StringComparison.Ordinal) ||
                        value.IndexOf(currentOriginalTitle, StringComparison.Ordinal) < 0)
                    {
                        return;
                    }

                    string replaced = ReplaceOriginalTitleSafely(value, currentOriginalTitle, songTitle);
                    if (string.Equals(replaced, value, StringComparison.Ordinal))
                        return;

                    value = replaced;
                }

                Helpers.ModLog.Verbose($"[TextPatch] ✅ 텍스트 교체: '{oldValue}' -> '{value}'");
            }
            catch (Exception ex)
            {
                // set_text마다 불리므로 같은 예외가 반복되면 로그가 폭주합니다(P16).
                Helpers.ModLog.WarningThrottled("text-patch", $"[TextPatch] 제목 치환 오류: {ex.Message}", ex);
            }
        }

        [HarmonyPatch(typeof(UnityEngine.UI.Text), "set_text")]
        private static class UnityTextSetterPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ref string value)
            {
                SetTextPrefix(ref value);
            }
        }

        // TextMeshPro와 TextMeshProUGUI는 TMP_Text의 동일한 setter를 공유합니다.
        [HarmonyPatch(typeof(TMPro.TMP_Text), "set_text")]
        private static class TmpTextSetterPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ref string value)
            {
                SetTextPrefix(ref value);
            }
        }
    }
}
