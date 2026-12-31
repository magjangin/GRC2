using GRC2.Helpers;
using MelonLoader;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace GRC2.Harmony
{
    /// <summary>
    /// 커스텀 곡 프리뷰를 지연 로드하고 최근 클립을 재사용합니다.
    /// 빠르게 스크롤하는 동안에는 마지막으로 멈춘 곡만 실제로 로드합니다.
    /// </summary>
    public static class CustomBgmPlayer
    {
        private const int MaxCachedClips = 3;
        private const float SelectionDebounceSeconds = 0.15f;

        private static readonly Dictionary<string, AudioClip> ClipCache =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> ClipCacheWriteTimeUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Helpers.RecentKeys CacheOrder = new Helpers.RecentKeys(MaxCachedClips, StringComparer.OrdinalIgnoreCase);

        private static AudioSource _customBgmAudioSource;
        private static UnityWebRequest _activeRequest;
        private static string _currentPath;
        private static int _requestVersion;

        public static bool IsPlaying =>
            _customBgmAudioSource != null && _customBgmAudioSource.isPlaying;

        public static IEnumerator InjectCustomBgm(string bgmFilePath)
        {
            string normalizedPath = PathHelper.GetExistingFullPathOrNull(bgmFilePath);
            if (string.IsNullOrEmpty(normalizedPath))
            {
                yield break;
            }

            if (string.Equals(_currentPath, normalizedPath, StringComparison.OrdinalIgnoreCase) &&
                IsPlaying)
            {
                yield break;
            }

            int requestVersion = ++_requestVersion;
            CancelActiveRequest();
            StopPlayback();

            // 휠/키 연속 입력 중 매 곡의 대용량 오디오를 디코딩하지 않습니다.
            yield return new WaitForSecondsRealtime(SelectionDebounceSeconds);
            if (requestVersion != _requestVersion || !Core.CustomAssetManager.IsCustomChartSelected())
            {
                yield break;
            }

            EnsureAudioSource();

            if (TryGetCachedClip(normalizedPath, out AudioClip cachedClip))
            {
                PlayClip(normalizedPath, cachedClip);
                yield break;
            }

            yield return DownloadAndPlayBgmCoroutine(normalizedPath, requestVersion);
        }

        private static IEnumerator DownloadAndPlayBgmCoroutine(string normalizedPath, int requestVersion)
        {
            UnityWebRequest request = null;
            try
            {
                string fileUri = PathHelper.ToFileUri(normalizedPath);
                // 플레이 경로(BgmLoader)와 같은 확장자 → 형식 표를 씁니다(152차 감사). 예전에는 AudioType.UNKNOWN으로 FMOD의 추측에 맡겨,
                // 확장자와 내용이 다른 파일이 미리듣기에서는 나오고 플레이에서는 안 나오는 식으로 두 경로가 갈릴 수 있었습니다.
                request = UnityWebRequestMultimedia.GetAudioClip(fileUri, Injectors.BgmLoader.GetAudioType(normalizedPath));
            }
            catch (Exception ex)
            {
                try { request?.Dispose(); } catch { }
                ModLog.Warning($"[CustomBgmPlayer] 프리뷰 요청 생성 실패 ({Path.GetFileName(normalizedPath)}): {ex.Message}", ex);
                yield break;
            }

            using (request)
            {
                _activeRequest = request;
                DownloadHandlerAudioClip handler =
                    request.downloadHandler as DownloadHandlerAudioClip;
                if (handler != null)
                {
                    // 전체 파일을 한 번에 PCM으로 풀지 않아 선택 순간의 프레임 멈춤을 줄입니다.
                    handler.streamAudio = true;
                }

                yield return request.SendWebRequest();
                if (ReferenceEquals(_activeRequest, request))
                    _activeRequest = null;

                if (requestVersion != _requestVersion || !Core.CustomAssetManager.IsCustomChartSelected())
                    yield break;

                if (request.result != UnityWebRequest.Result.Success)
                {
                    MelonLogger.Warning($"[CustomBgmPlayer] 프리뷰 로드 실패({Path.GetFileName(normalizedPath)}): {request.error}");
                    yield break;
                }

                AudioClip loadedClip = TryExtractAudioClip(request);
                if (loadedClip == null)
                {
                    // 예전에는 빈 클립(0 샘플)·해석 실패를 말없이 넘겨, 미리듣기만 조용히 안 나왔습니다(152차 감사).
                    ModLog.WarningThrottled("preview-empty-clip:" + normalizedPath,
                        $"[CustomBgmPlayer] 미리듣기 오디오를 해석하지 못했습니다(빈 클립이거나 형식이 확장자와 다름): {Path.GetFileName(normalizedPath)}");
                    yield break;
                }

                loadedClip.name = Path.GetFileNameWithoutExtension(normalizedPath);
                AudioClip clipToPlay = AddToCache(normalizedPath, loadedClip);
                PlayClip(normalizedPath, clipToPlay);
            }
        }

        private static AudioClip TryExtractAudioClip(UnityWebRequest request)
        {
            try
            {
                var clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip != null && (clip.samples <= 0 || clip.length <= 0f || float.IsNaN(clip.length) || float.IsInfinity(clip.length)))
                {
                    UnityEngine.Object.Destroy(clip);
                    return null;
                }
                return clip;
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[CustomBgmPlayer] 프리뷰 클립 생성 실패: {ex.Message}", ex);
                return null;
            }
        }

        public static void Cleanup()
        {
            ++_requestVersion;
            CancelActiveRequest();
            StopPlayback();
        }

        public static void CleanupAndRestore()
        {
            Cleanup();
            PreviewAudioManager.RestoreMutedAudioSources();
        }

        private static void EnsureAudioSource()
        {
            if (_customBgmAudioSource != null && _customBgmAudioSource.gameObject != null)
            {
                return;
            }

            var customBgmGameObject = new GameObject("CustomPreviewBGM");
            UnityEngine.Object.DontDestroyOnLoad(customBgmGameObject);

            _customBgmAudioSource = customBgmGameObject.AddComponent<AudioSource>();
            _customBgmAudioSource.playOnAwake = false;
            _customBgmAudioSource.loop = true;
            _customBgmAudioSource.volume = 1f;
            _customBgmAudioSource.priority = 0;
        }

        private static void PlayClip(string path, AudioClip clip)
        {
            if (_customBgmAudioSource == null || _customBgmAudioSource.gameObject == null || clip == null)
            {
                return;
            }

            _customBgmAudioSource.volume = PreviewAudioManager.LastPreviewVolume;
            // 원본 미리듣기와 같은 믹서 그룹(BGM_SUB)으로 보내 마스터·BGM 옵션 음량을 따릅니다(116차, D3). 예전에는 그룹이 없어
            // 게임의 마스터 음량(기본 0.23)을 건너뛰어 커스텀 곡 미리듣기만 원곡보다 크게 났고 옵션 음량을 바꿔도 그대로였습니다.
            var mixerGroup = PreviewAudioManager.LastPreviewMixerGroup;
            if (mixerGroup != null && _customBgmAudioSource.outputAudioMixerGroup != mixerGroup)
                _customBgmAudioSource.outputAudioMixerGroup = mixerGroup;
            _customBgmAudioSource.clip = clip;
            _customBgmAudioSource.time = 0f;
            _customBgmAudioSource.Play();
            _currentPath = path;
        }

        private static void StopPlayback()
        {
            _currentPath = null;
            if (_customBgmAudioSource == null)
            {
                return;
            }

            if (_customBgmAudioSource.isPlaying)
            {
                _customBgmAudioSource.Stop();
            }

            _customBgmAudioSource.clip = null;
        }

        private static void CancelActiveRequest()
        {
            if (_activeRequest == null)
            {
                return;
            }

            try
            {
                _activeRequest.Abort();
            }
            catch
            {
                // 이미 완료/폐기 중인 요청은 다음 코루틴 프레임에서 정리됩니다.
            }

            _activeRequest = null;
        }

        private static bool IsClipCacheStale(string path)
        {
            return !ClipCacheWriteTimeUtc.TryGetValue(path, out var cachedAt) ||
                   cachedAt != PathHelper.GetLastWriteTimeUtcOrMin(path);
        }

        private static void DestroyClipSafely(AudioClip clip)
        {
            if (clip == null)
                return;

            if (_customBgmAudioSource != null && _customBgmAudioSource.gameObject != null && _customBgmAudioSource.clip == clip)
            {
                if (_customBgmAudioSource.isPlaying)
                    _customBgmAudioSource.Stop();
                _customBgmAudioSource.clip = null;
            }

            UnityEngine.Object.Destroy(clip);
        }

        private static void EvictCachedClip(string path)
        {
            CacheOrder.Remove(path);
            ClipCacheWriteTimeUtc.Remove(path);
            if (ClipCache.TryGetValue(path, out AudioClip staleClip))
            {
                ClipCache.Remove(path);
                DestroyClipSafely(staleClip);
            }
        }

        private static bool TryGetCachedClip(string path, out AudioClip clip)
        {
            if (ClipCache.TryGetValue(path, out clip) && clip != null && !IsClipCacheStale(path))
            {
                CacheOrder.Touch(path); // 다시 고른 곡은 가장 최근으로(예전에는 먼저 넣은 순서로만 버림)
                return true;
            }

            // 클립이 밖에서 파괴됐거나 파일이 수정됐으면 항목을 지웁니다.
            EvictCachedClip(path);
            clip = null;
            return false;
        }

        /// <summary>
        /// 예전 Queue 방식은 파괴된 클립을 다시 넣으면 경로가 큐에 두 번 들어가, 나중에 옛 항목을 꺼낼 때
        /// 방금 넣은 클립을 캐시에서 빼 버렸습니다(2026-11-26, 알려진_문제 P19). RecentKeys는 키당 한 칸만 씁니다.
        /// </summary>
        private static AudioClip AddToCache(string path, AudioClip clip)
        {
            if (clip == null)
                return null;

            if (ClipCache.TryGetValue(path, out AudioClip existing))
            {
                if (existing != null && !IsClipCacheStale(path))
                {
                    if (!ReferenceEquals(existing, clip))
                    {
                        UnityEngine.Object.Destroy(clip);
                    }
                    CacheOrder.Touch(path);
                    return existing;
                }

                EvictCachedClip(path);
            }

            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            ClipCache[path] = clip;
            ClipCacheWriteTimeUtc[path] = PathHelper.GetLastWriteTimeUtcOrMin(path);
            string evictedPath = CacheOrder.Touch(path);
            if (evictedPath == null)
            {
                return clip;
            }

            ClipCacheWriteTimeUtc.Remove(evictedPath);
            if (ClipCache.TryGetValue(evictedPath, out AudioClip evictedClip))
            {
                ClipCache.Remove(evictedPath);
                if (evictedClip != null && evictedClip != clip)
                {
                    DestroyClipSafely(evictedClip);
                }
            }

            return clip;
        }

    }
}
