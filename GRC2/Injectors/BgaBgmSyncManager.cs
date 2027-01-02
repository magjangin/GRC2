using System;
using IntiCreates;
using MelonLoader;
using GRC2.Helpers;
using UnityEngine;
using UnityEngine.Video;
using System.Collections;

namespace GRC2.Injectors
{
    /// <summary>
    /// BGA와 BGM 동기화를 담당하는 클래스
    /// </summary>
    internal static class BgaBgmSyncManager
    {
        private static object _syncCoroutine = null;
        private static bool _isSyncing = false;
        private static AudioSource _bgmAudioSource = null;
        private static VideoPlayer[] _videoPlayers = null;

        /// <summary>
        /// BGA 재생 시작 시 BGM과 동기화
        /// </summary>
        public static void StartSync(VideoPlayer[] videoPlayers)
        {
            if (_isSyncing)
            {
                return;
            }

            if (videoPlayers == null || videoPlayers.Length == 0)
            {
                MelonLogger.Warning("[BGAPlayerHook] VideoPlayer를 찾을 수 없어 동기화를 시작할 수 없습니다.");
                return;
            }

            // 초기 진입 시 이전 쿨다운 때문에 BGM 검색이 막히지 않도록 타이머를 초기화합니다.
            // 초기에 AudioSource가 아직 준비되지 않았더라도 SyncCoroutine에서 1초 간격으로 재탐색합니다.
            _nextManagerSearchTime = 0f;
            AudioSource bgmAudioSource = GetCurrentAudioSource();

            _videoPlayers = videoPlayers;
            _bgmAudioSource = bgmAudioSource;

            // 여기서 바로 탐색하지 않습니다. BGM은 isPlaying인 채로 약 2초 늦게 흐르기 시작하므로(2026-11-24 로그)
            // 첫 틱에서 BGM이 흐르는지 본 뒤 멈춰 두거나 그 시각에서 재생합니다(BgaSyncPolicy).
            _lastSeekRealtime = new float[_videoPlayers.Length];
            for (int i = 0; i < _lastSeekRealtime.Length; i++)
                _lastSeekRealtime[i] = float.NegativeInfinity;

            // 지속적인 동기화 모니터링 시작
            _isSyncing = true;
            try
            {
                _syncCoroutine = MelonCoroutines.Start(SyncCoroutine());
            }
            catch (Exception ex)
            {
                CleanupSyncCoroutineState();
                ModLog.Warning($"[BGAPlayerHook] BGA-BGM 동기화 코루틴 시작 실패: {ex.Message}", ex);
                return;
            }

            MelonLogger.Msg($"[BGAPlayerHook] BGA-BGM 동기화 시작: {_videoPlayers.Length}개 VideoPlayer");
        }

        /// <summary>
        /// BGM 오디오 소스 찾기 (cBGMBeatManager 우선, 그 다음 일반 검색)
        /// </summary>
        private static AudioSource GetCurrentAudioSource()
        {
            try
            {
                AudioSource bgmAudioSource = GetBgmAudioSourceFromManager();
                if (bgmAudioSource != null)
                {
                    return bgmAudioSource;
                }

                // 게임 타입(cBGMBeatManager)으로 얻지 못했을 때만 이름·재생 상태로 고릅니다. 게임 업데이트로 매니저가 바뀌면 이 길로 오므로,
                // 무엇을 골랐는지 씬마다 한 번 남깁니다(39차 R25). 예전에는 아무 로그 없이 골라, 엉뚱한 소스에 맞춰도 알 수 없었습니다.
                var picked = FindBestAudioSource(UnityEngine.Object.FindObjectsOfType<AudioSource>());
                string scene = ActiveSceneName.Current;
                if (picked != null)
                {
                    string message = $"[BGAPlayerHook] {scene}: cBGMBeatManager에서 BGM 오디오를 얻지 못해 이름·재생 상태로 '{picked.name}'에 맞춥니다(게임 업데이트로 매니저가 바뀌었는지 확인).";
                    ModLog.InfoOnChange("bga-sync-heuristic:" + scene, message);
                    // 매니저 대신 이름으로 고른 것은 게임 업데이트의 신호라 보고서에도 남깁니다(R28). 소스가 없는 경우는 씬 시작 때 잠깐 생길 수 있어 넣지 않습니다.
                    Core.GameCompatibility.RecordRuntimeIssue("bga-sync-heuristic", message);
                }
                else
                    ModLog.InfoOnChange("bga-sync-heuristic:" + scene,
                        $"[BGAPlayerHook] {scene}: BGM으로 볼 오디오 소스가 없어 BGA를 멈춰 두고 1초마다 다시 찾습니다.");
                return picked;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("bga-sync-audio-source", $"[BGMPlayerHook] GetCurrentAudioSource 오류: {ex.Message}", ex);
                return null;
            }
        }

        private static AudioSource FindBestAudioSource(AudioSource[] allAudioSources)
        {
            if (allAudioSources == null || allAudioSources.Length == 0)
            {
                return null;
            }

            var candidates = new (string Name, string ClipName, bool IsPlaying, bool HasClip)[allAudioSources.Length];
            for (int i = 0; i < allAudioSources.Length; i++)
            {
                var audioSource = allAudioSources[i];
                if (audioSource == null)
                {
                    candidates[i] = (null, null, false, false);
                    continue;
                }
                var clip = audioSource.clip;
                candidates[i] = (audioSource.name, clip != null ? clip.name : null, audioSource.isPlaying, clip != null);
            }

            int best = ChooseBgmCandidate(candidates);
            return best >= 0 ? allAudioSources[best] : null;
        }

        /// <summary>
        /// 휴리스틱으로 BGM이라고 볼 최소 점수(39차 R25). 재생 중(+4)이거나 BGM다운 이름(+5)이어야 넘습니다.
        /// 예전에는 0점(재생하지 않고 이름도 클립도 없는 소스)도 골라, 매니저가 없는 씬에서 멈춘 소스에 BGA를 맞출 수 있었습니다.
        /// </summary>
        internal const int MinBgmCandidateScore = 4;

        /// <summary>후보 중 점수가 가장 높고 <see cref="MinBgmCandidateScore"/> 이상인 것의 인덱스. 없으면 -1. 같은 점수면 앞의 것.</summary>
        internal static int ChooseBgmCandidate(System.Collections.Generic.IReadOnlyList<(string Name, string ClipName, bool IsPlaying, bool HasClip)> candidates)
        {
            if (candidates == null)
                return -1;

            int best = -1;
            int bestScore = MinBgmCandidateScore - 1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.Name == null && c.ClipName == null && !c.IsPlaying && !c.HasClip)
                    continue;
                int score = ScoreAudioSourceCandidate(c.Name, c.ClipName, c.IsPlaying, c.HasClip);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }

            return best;
        }

        internal static int ScoreAudioSourceCandidate(string sourceName, string clipName, bool isPlaying, bool hasClip)
        {
            int score = 0;
            string name = sourceName ?? "";
            clipName = clipName ?? "";

            if (ContainsOrdinalIgnoreCase(clipName, "SE_") ||
                ContainsOrdinalIgnoreCase(clipName, "_SE") ||
                ContainsOrdinalIgnoreCase(name, "SFX") ||
                ContainsOrdinalIgnoreCase(name, "Effect") ||
                ContainsOrdinalIgnoreCase(name, "UI"))
            {
                score -= 10;
            }

            if (ContainsOrdinalIgnoreCase(name, "Audio") ||
                ContainsOrdinalIgnoreCase(name, "BGM") ||
                ContainsOrdinalIgnoreCase(name, "Music"))
            {
                score += 5;
            }

            if (isPlaying)
            {
                score += 4;
            }

            if (hasClip)
            {
                score += 2;
            }

            return score;
        }

        private static bool ContainsOrdinalIgnoreCase(string source, string value)
        {
            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// cBGMBeatManager에서 AudioSource 가져오기
        /// </summary>
        private static AudioSource GetBgmAudioSourceFromManager()
        {
            try
            {
                cBGMBeatManager manager = GetBgmBeatManager();
                return manager != null ? manager.getAudioSorce() : null;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("bga-sync-manager-source", $"[BGMPlayerHook] GetBgmAudioSourceFromManager 오류: {ex.Message}", ex);
            }

            return null;
        }

        private static cBGMBeatManager _cachedBgmManager;

        /// <summary>
        /// cBGMBeatManager를 못 찾았을 때 다시 찾기까지의 간격(초). 동기화 루프가 0.1초마다 시간을 읽으므로
        /// 매니저가 없는 씬(무비 씬 등)에서는 0.1초마다 씬 전체를 훑었습니다(2026-11-23 감사).
        /// </summary>
        private const float ManagerSearchRetrySeconds = 1f;
        private static float _nextManagerSearchTime;

        private static cBGMBeatManager GetBgmBeatManager()
        {
            if (_cachedBgmManager != null && _cachedBgmManager.gameObject != null)
            {
                return _cachedBgmManager;
            }
            _cachedBgmManager = null;

            if (Time.unscaledTime < _nextManagerSearchTime)
            {
                return null;
            }
            _nextManagerSearchTime = Time.unscaledTime + ManagerSearchRetrySeconds;

            _cachedBgmManager = UnityEngine.Object.FindObjectOfType<cBGMBeatManager>();
            return _cachedBgmManager;
        }

        private static float GetBgmTimeFromManager()
        {
            try
            {
                cBGMBeatManager manager = GetBgmBeatManager();
                return manager == null
                    ? 0f
                    : manager.getAudioSorceCurrentTime();
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("bga-sync-bgm-time",
                    $"[BGAPlayerHook] GetBgmTimeFromManager 오류: {ex.Message}", ex);
            }

            return 0f;
        }

        // 동기화 판단은 BgaSyncPolicy(단위 테스트 있음)가 하고, 여기서는 VideoPlayer에 적용만 합니다.
        private const float SyncIntervalSeconds = 0.1f;
        private static float[] _lastSeekRealtime;

        private static IEnumerator SyncCoroutine()
        {
            var wait = new WaitForSeconds(SyncIntervalSeconds); // 재사용: 0.1초마다 할당하지 않도록
            float nextSourceSearchTime = 0f;
            double? previousBgmTime = null;
            bool holding = false;

            while (_isSyncing)
            {
                yield return wait;

                if (_videoPlayers == null || _videoPlayers.Length == 0)
                {
                    _isSyncing = false;
                    _syncCoroutine = null;
                    yield break;
                }

                if (_bgmAudioSource == null && !TryEnsureBgmAudioSource(ref nextSourceSearchTime, ref holding, out bool noAlivePlayers))
                {
                    if (noAlivePlayers)
                        yield break;
                    continue;
                }

                try
                {
                    double bgmTime = ReadCurrentBgmTime();
                    bool anyAlive = StepVideoPlayers(bgmTime, previousBgmTime, out bool anyEvaluated, out bool anyHeld);
                    if (!anyAlive)
                    {
                        CleanupSyncCoroutineState();
                        yield break;
                    }

                    if (anyEvaluated && anyHeld != holding)
                    {
                        holding = anyHeld;
                        MelonLogger.Msg(holding
                            ? $"[BGAPlayerHook] BGM이 흐르지 않아 BGA를 멈춰 둡니다 (BGM {bgmTime:F3}초)"
                            : $"[BGAPlayerHook] BGM이 흐르기 시작해 BGA를 이어서 재생합니다 (BGM {bgmTime:F3}초)");
                    }

                    previousBgmTime = bgmTime;
                }
                catch (Exception ex)
                {
                    // 0.1초마다 도는 루프라 같은 예외가 반복되면 초당 10줄이 됩니다(P16).
                    ModLog.WarningThrottled("bga-sync-loop", $"[BGAPlayerHook] 동기화 모니터링 오류: {ex.Message}", ex);
                }
            }
        }

        private static bool TryEnsureBgmAudioSource(ref float nextSourceSearchTime, ref bool holding, out bool noAlivePlayers)
        {
            noAlivePlayers = false;
            if (!HoldPreparedVideoPlayers(ref holding))
            {
                CleanupSyncCoroutineState();
                noAlivePlayers = true;
                return false;
            }

            // 오디오 소스를 잃었을 때 0.1초마다 씬 전체 AudioSource를 훑지 않도록 1초 간격으로만 다시 찾습니다.
            if (Time.unscaledTime < nextSourceSearchTime)
                return false;
            nextSourceSearchTime = Time.unscaledTime + ManagerSearchRetrySeconds;

            _bgmAudioSource = GetCurrentAudioSource();
            return _bgmAudioSource != null;
        }

        private static bool StepVideoPlayers(double bgmTime, double? previousBgmTime, out bool anyEvaluated, out bool anyHeld)
        {
            bool anyAlive = false;
            anyEvaluated = false;
            anyHeld = false;

            for (int i = 0; i < _videoPlayers.Length; i++)
            {
                var videoPlayer = _videoPlayers[i];
                if (videoPlayer == null || videoPlayer.gameObject == null)
                    continue;

                anyAlive = true;
                if (!videoPlayer.isPrepared)
                    continue;

                anyEvaluated = true;
                var decision = BgaSyncPolicy.Decide(
                    bgmTime,
                    previousBgmTime,
                    videoPlayer.time,
                    videoPlayer.length,
                    videoPlayer.isPlaying,
                    Time.realtimeSinceStartup - _lastSeekRealtime[i],
                    videoPlayer.canSetPlaybackSpeed);

                if (decision.Action == BgaSyncAction.Hold)
                    anyHeld = true;
                Apply(videoPlayer, i, decision, bgmTime);
            }

            return anyAlive;
        }

        private static bool HoldPreparedVideoPlayers(ref bool holding)
        {
            if (_videoPlayers == null)
                return false;

            bool anyAlive = false;
            for (int i = 0; i < _videoPlayers.Length; i++)
            {
                var videoPlayer = _videoPlayers[i];
                if (videoPlayer == null || videoPlayer.gameObject == null)
                    continue;

                anyAlive = true;
                if (videoPlayer.isPrepared && videoPlayer.isPlaying)
                {
                    videoPlayer.Pause();
                    SetSpeed(videoPlayer, 1f);
                    holding = true;
                }
            }
            return anyAlive;
        }

        private static void CleanupSyncCoroutineState()
        {
            _isSyncing = false;
            _syncCoroutine = null;
            _videoPlayers = null;
            _bgmAudioSource = null;
            _lastSeekRealtime = null;
        }

        private static void Apply(VideoPlayer videoPlayer, int index, BgaSyncDecision decision, double bgmTime)
        {
            if (videoPlayer == null || videoPlayer.gameObject == null)
                return;

            switch (decision.Action)
            {
                case BgaSyncAction.Hold:
                    if (videoPlayer.isPlaying)
                        videoPlayer.Pause();
                    SetSpeed(videoPlayer, 1f);
                    break;

                case BgaSyncAction.Seek:
                    bool wasPlaying = videoPlayer.isPlaying;
                    SetSpeed(videoPlayer, 1f);
                    videoPlayer.time = decision.SeekTime;
                    if (!wasPlaying)
                        videoPlayer.Play();
                    if (_lastSeekRealtime != null && index >= 0 && index < _lastSeekRealtime.Length)
                        _lastSeekRealtime[index] = Time.realtimeSinceStartup;
                    // 영상이 계속 재생 중이었다면 큰 차이를 바로잡은 것이니 남기고, 멈췄다 다시 시작한 것은 위의 상태 로그로 충분합니다.
                    if (wasPlaying)
                    {
                        string vpName = videoPlayer.gameObject != null ? videoPlayer.gameObject.name : "(destroyed)";
                        MelonLogger.Msg($"[BGABGMSyncHook] 재동기화(탐색): {vpName} BGA가 {decision.Drift:+0.000;-0.000}초 어긋나 {decision.SeekTime:F3}초로 이동 (BGM {bgmTime:F3}초)");
                    }
                    break;

                case BgaSyncAction.AdjustSpeed:
                    SetSpeed(videoPlayer, decision.PlaybackSpeed);
                    ModLog.Verbose($"[BGABGMSyncHook] 배속 보정: {(videoPlayer.gameObject != null ? videoPlayer.gameObject.name : "(destroyed)")} 차이 {decision.Drift:+0.000;-0.000}초 → 배속 {decision.PlaybackSpeed:F3}");
                    break;

                default:
                    SetSpeed(videoPlayer, 1f);
                    break;
            }
        }

        private static void SetSpeed(VideoPlayer videoPlayer, float speed)
        {
            if (videoPlayer != null && videoPlayer.gameObject != null && videoPlayer.canSetPlaybackSpeed && Math.Abs(videoPlayer.playbackSpeed - speed) > 0.0005f)
                videoPlayer.playbackSpeed = speed;
        }

        private static float ReadCurrentBgmTime()
        {
            if (_bgmAudioSource != null && _bgmAudioSource.gameObject != null && _bgmAudioSource.isPlaying)
            {
                float time = _bgmAudioSource.time;
                return time > 0f ? time : GetBgmTimeFromManager();
            }

            return GetBgmTimeFromManager();
        }

        private static void StopSync()
        {
            // 씬이 바뀔 때마다 불립니다. 실제로 동기화하던 때만 남겨 부팅·메뉴 씬마다 같은 줄이 찍히지 않게 합니다.
            bool wasSyncing = _isSyncing;

            if (_syncCoroutine != null)
            {
                MelonCoroutines.Stop(_syncCoroutine);
                _syncCoroutine = null;
            }

            _isSyncing = false;
            if (_videoPlayers != null)
                RestoreNormalSpeed();
            _bgmAudioSource = null;
            _videoPlayers = null;
            _lastSeekRealtime = null;
            _cachedBgmManager = null;
            _nextManagerSearchTime = 0f;

            if (wasSyncing)
                MelonLogger.Msg("[BGAPlayerHook] 오디오 동기화 모니터링 중지");
        }

        public static void Reset()
        {
            StopSync();
        }

        /// <summary>배속 보정 중에 멈췄다면 VideoPlayer를 1배속으로 되돌립니다(씬에 남아 다시 쓰일 수 있음).</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RestoreNormalSpeed()
        {
            if (_videoPlayers == null)
                return;

            foreach (var videoPlayer in _videoPlayers)
            {
                try
                {
                    if (videoPlayer != null && videoPlayer.gameObject != null)
                        SetSpeed(videoPlayer, 1f);
                }
                catch (Exception ex)
                {
                    ModLog.RecordUpdateSignal("[BGAPlayerHook]", ex);
                    ModLog.Verbose($"[BGAPlayerHook] 배속 복원 실패: {ex.Message}");
                }
            }
        }
    }
}
