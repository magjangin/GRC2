using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GRC2.Harmony;
using IntiCreates;
using MelonLoader;
using GRC2.Helpers;
using UnityEngine;
using UnityEngine.Video;

namespace GRC2.Injectors
{
    internal static class BgaInjector
    {
        private const int MaxAttemptCount = 5;
        private const int MaxEmptySearchCount = 10;
        private const float PlayStartVerifyDelaySeconds = 0.5f;
        private const float BasePrepareTimeoutSeconds = 5f;
        private const float MaxPrepareTimeoutSeconds = 60f;
        private const double BytesPerMb = 1024.0 * 1024.0;
        private const double MbPerExtraSecond = 100.0;

        private static bool _bgaInjected = false;
        private static int _bgaAttemptCount = 0;
        private static int _emptySearchCount = 0;
        private static int _generation = 0;
        private static readonly char[] BgaSpecialChars = { '#', '%', '?' };

        public static bool IsInjected => _bgaInjected;
        public static bool IsExhausted => _bgaAttemptCount >= MaxAttemptCount || _emptySearchCount >= MaxEmptySearchCount;

        public static void Reset()
        {
            _generation++;
            _bgaInjected = false;
            _bgaAttemptCount = 0;
            _emptySearchCount = 0;
            BgaBgmSyncManager.Reset();
        }

        public static IEnumerator TryInjectBgaCoroutine(string bgaFilePath)
        {
            if (string.IsNullOrEmpty(bgaFilePath) || _bgaInjected || IsExhausted)
                yield break;

            int generation = _generation;
            var activeVideoPlayers = FindActiveVideoPlayers();
            if (activeVideoPlayers.Count == 0)
            {
                _emptySearchCount++;
                if (IsExhausted)
                {
                    const string message = "[BgaInjector] 활성 VideoPlayer를 찾지 못해 BGA 주입 시도를 종료합니다(게임의 영상 오브젝트 구성 변경 의심).";
                    MelonLogger.Warning(message);
                    // BGA 파일이 있는 곡에서만 오는 길이라 게임 구조가 바뀐 신호입니다. 보고서에도 남깁니다(53차 감사, R30).
                    Core.GameCompatibility.RecordRuntimeIssue("bga-video-player-missing", message);
                }
                yield break;
            }

            _bgaAttemptCount++;

            string fileUrl = BuildBgaFileUrl(bgaFilePath);
            long fileSizeBytes = GetBgaFileSizeBytes(bgaFilePath);

            MelonLogger.Msg($"[BgaInjector] 커스텀 BGA를 {activeVideoPlayers.Count}개 VideoPlayer에 설정");
            PrepareVideoPlayers(activeVideoPlayers, fileUrl);

            yield return WaitForPlayersPreparedCoroutine(activeVideoPlayers, fileSizeBytes, generation);
            if (generation != _generation)
                yield break;

            MelonLogger.Msg("[BgaInjector] BGA 준비 완료, 재생 시작");
            StartPreparedVideoPlayers(activeVideoPlayers);

            yield return new WaitForSecondsRealtime(PlayStartVerifyDelaySeconds);
            if (generation != _generation)
                yield break;

            var playingVideoPlayers = CollectPlayingVideoPlayers(activeVideoPlayers);
            if (playingVideoPlayers.Length > 0)
            {
                MelonLogger.Msg($"[BGAPlayerHook] BGA 교체 완료 및 재생 시작: {Path.GetFileName(bgaFilePath)}");
                MelonLogger.Msg($"[BgaInjector] BGA 재생 중 ({playingVideoPlayers.Length}/{activeVideoPlayers.Count}개 VideoPlayer)");
                _bgaInjected = true;

                StopOriginalCrossfade();
                StartBgmSync(playingVideoPlayers);
            }
            else
            {
                MelonLogger.Warning("[BgaInjector] BGA 재생 실패 - VideoPlayer가 재생되지 않습니다");
            }
        }

        private static List<VideoPlayer> FindActiveVideoPlayers()
        {
            var activeVideoPlayers = new List<VideoPlayer>();
            try
            {
                var videoPlayers = UnityEngine.Object.FindObjectsOfType<VideoPlayer>();
                if (videoPlayers == null || videoPlayers.Length == 0)
                    return activeVideoPlayers;

                // FindObjectsOfType<VideoPlayer>()는 기본적으로 비활성 오브젝트를 포함하지 않으므로,
                // 여기서 걸러지는 vp는 전부 이미 activeInHierarchy == true입니다.
                foreach (var vp in videoPlayers)
                {
                    if (vp != null && vp.gameObject != null && vp.gameObject.activeInHierarchy)
                        activeVideoPlayers.Add(vp);
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgaInjector] VideoPlayer 찾기 실패: {ex.Message}", ex);
                MelonLogger.Warning($"[BgaInjector] 스택 트레이스: {ex.StackTrace}");
            }

            return activeVideoPlayers;
        }

        internal static string BuildBgaFileUrl(string bgaFilePath)
        {
            // '#', '%', '?'가 든 경로는 문자열을 이어 붙인 URL이 잘못 해석될 수 있습니다(I1). 그런 경로만 file:// 없이
            // 원본 절대 경로를 넘기고, 나머지는 예전 방식을 그대로 둡니다(인게임에서 재생이 확인된 형태).
            // 퍼센트 인코딩 URI(new Uri(...).AbsoluteUri)는 쓰지 않습니다(v0.11.3): Unity 2020.3의 WindowsMediaFoundation은
            // %20·UTF-8 인코딩을 풀지 않고 문자 그대로 열어 "received empty file"·검은 화면을 냈고(sxtg2·MUSYNX 실측),
            // 인코딩 처리는 2022.3.x·6000.2에서야 손봤습니다. 이 게임(2021.3.31f1)에서 풀린다는 근거가 없어, 2020.3·2022.3·
            // Unity 6 모두에서 재생이 확인된 원본 경로를 씁니다. 그러면 공백·일본어도 인코딩되지 않고 그대로 갑니다.
            var fileUrl = "file://" + bgaFilePath.Replace("\\", "/");
            if (bgaFilePath.IndexOfAny(BgaSpecialChars) >= 0)
            {
                try { fileUrl = Path.GetFullPath(bgaFilePath); }
                catch (Exception ex) { ModLog.Warning($"[BgaInjector] 절대 경로 변환 실패, 기본 방식 사용: {ex.Message}", ex); }
            }
            return fileUrl;
        }

        private static long GetBgaFileSizeBytes(string bgaFilePath)
        {
            try
            {
                var fileInfo = new FileInfo(bgaFilePath);
                if (!fileInfo.Exists)
                    return 0;
                long fileSizeBytes = fileInfo.Length;
                var fileSizeMB = fileSizeBytes / (1024.0 * 1024.0);
                MelonLogger.Msg($"[BgaInjector] BGA 주입 시도: {Path.GetFileName(bgaFilePath)} ({fileSizeMB:F2} MB)");

                if (fileSizeMB > 500)
                    MelonLogger.Warning($"[BgaInjector] 대용량 비디오 파일 감지 ({fileSizeMB:F2} MB). Prepare에 시간이 걸릴 수 있습니다.");

                return fileSizeBytes;
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgaInjector] 파일 크기 확인 실패: {ex.Message}", ex);
                return 0;
            }
        }

        private static void PrepareVideoPlayers(List<VideoPlayer> activeVideoPlayers, string fileUrl)
        {
            foreach (var vp in activeVideoPlayers)
            {
                if (vp == null || vp.gameObject == null)
                    continue;

                try
                {
                    ModLog.Verbose($"[BgaInjector] {vp.gameObject.name}에 BGA 설정 중...");
                    vp.source = VideoSource.Url;
                    vp.url = fileUrl;
                    vp.isLooping = true;
                    vp.Prepare();
                }
                catch (Exception ex)
                {
                    string name = vp != null && vp.gameObject != null ? vp.gameObject.name : "(destroyed)";
                    ModLog.Warning($"[BgaInjector] {name} BGA 설정 실패: {ex.Message}", ex);
                }
            }
        }

        internal static float CalcPrepareTimeoutSeconds(long fileSizeBytes)
        {
            if (fileSizeBytes <= 0)
                return BasePrepareTimeoutSeconds;
            double fileSizeMB = fileSizeBytes / BytesPerMb;
            return Math.Min(BasePrepareTimeoutSeconds + (float)(fileSizeMB / MbPerExtraSecond), MaxPrepareTimeoutSeconds);
        }

        private static IEnumerator WaitForPlayersPreparedCoroutine(
            List<VideoPlayer> activeVideoPlayers,
            long fileSizeBytes,
            int generation)
        {
            // 기본 5초 + 파일 크기당 추가 시간 (100MB당 1초, 최대 60초).
            // 프레임이 아니라 실제 시간으로 셉니다. 프레임으로 세면 144Hz 화면에서 2.4배 짧아집니다(F3).
            float maxWaitSeconds = CalcPrepareTimeoutSeconds(fileSizeBytes);

            float waitStart = Time.realtimeSinceStartup;
            float nextLogAt = waitStart + 1f;
            bool allPrepared = false;

            while (generation == _generation && !allPrepared)
            {
                float now = Time.realtimeSinceStartup;
                if (now - waitStart >= maxWaitSeconds)
                    break;

                // 매 프레임 LINQ All(vp => ...) 람다 할당을 피하기 위해 인덱서 루프로 검사(P21).
                allPrepared = AreAllVideoPlayersPrepared(activeVideoPlayers);

                if (!allPrepared && now >= nextLogAt)
                {
                    var elapsed = now - waitStart;
                    int preparedCount = CountPreparedVideoPlayers(activeVideoPlayers);
                    ModLog.Verbose($"[BgaInjector] BGA Prepare 대기 중... ({elapsed:F1}초 경과, {preparedCount}/{activeVideoPlayers.Count} 준비 완료)");
                    nextLogAt = now + 1f;
                }
                yield return null;
            }

            if (generation == _generation && !allPrepared)
            {
                var elapsedSeconds = Time.realtimeSinceStartup - waitStart;
                // VideoPlayer는 못 읽는 코덱도 준비가 끝나지 않는 것으로만 보입니다. 가장 흔한 원인을 같이 적습니다(T3).
                MelonLogger.Warning($"[BgaInjector] 일부 BGA 준비 시간 초과 ({elapsedSeconds:F1}초 경과, 최대 {maxWaitSeconds:F1}초). " +
                    "영상이 H.264 8비트(yuv420p)가 아니면 나오지 않을 수 있습니다. tools\\check_songs.ps1로 코덱을 확인하세요.");
            }
        }

        private static bool AreAllVideoPlayersPrepared(System.Collections.Generic.List<VideoPlayer> players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                var vp = players[i];
                if (vp != null && vp.gameObject != null && !vp.isPrepared)
                    return false;
            }
            return true;
        }

        private static int CountPreparedVideoPlayers(System.Collections.Generic.List<VideoPlayer> players)
        {
            int count = 0;
            for (int i = 0; i < players.Count; i++)
            {
                var vp = players[i];
                if (vp != null && vp.gameObject != null && vp.isPrepared)
                    count++;
            }
            return count;
        }

        private static void StartPreparedVideoPlayers(List<VideoPlayer> activeVideoPlayers)
        {
            foreach (var vp in activeVideoPlayers)
            {
                if (vp == null || vp.gameObject == null)
                    continue;

                try
                {
                    string vpName = vp.gameObject != null ? vp.gameObject.name : "(destroyed)";
                    if (vp.isPrepared)
                    {
                        ModLog.Verbose($"[BgaInjector] {vpName} 재생 시작");
                        vp.Play();
                    }
                    else
                    {
                        MelonLogger.Warning($"[BgaInjector] {vpName} 준비되지 않아 재생 건너뜀");
                    }
                }
                catch (Exception ex)
                {
                    string name = vp != null && vp.gameObject != null ? vp.gameObject.name : "(destroyed)";
                    ModLog.Warning($"[BgaInjector] {name} 재생 시작 실패: {ex.Message}", ex);
                }
            }
        }

        private static VideoPlayer[] CollectPlayingVideoPlayers(List<VideoPlayer> activeVideoPlayers)
        {
            var playingList = new List<VideoPlayer>(activeVideoPlayers.Count);
            for (int i = 0; i < activeVideoPlayers.Count; i++)
            {
                var vp = activeVideoPlayers[i];
                if (vp != null && vp.gameObject != null && vp.isPlaying)
                {
                    playingList.Add(vp);
                    ModLog.Verbose($"[BgaInjector] {vp.gameObject.name} 재생 중 ✓");
                }
            }
            return playingList.ToArray();
        }

        private static void StopOriginalCrossfade()
        {
            // 게임 자체 BGA 크로스페이드 코루틴이 곡 막바지에 원본 클립으로 되돌리는 것을 방지
            try
            {
                var movieSceneManager = UnityEngine.Object.FindObjectOfType<cPlayMovieSceneManager>();
                if (movieSceneManager != null)
                    BgaCrossfadePatch.TryStopSwapCoroutine(movieSceneManager);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgaInjector] 크로스페이드 코루틴 정지 시도 오류: {ex.Message}", ex);
            }
        }

        private static void StartBgmSync(VideoPlayer[] playingVideoPlayers)
        {
            ModLog.Verbose($"[BgaInjector] 동기화 시작 시도: {playingVideoPlayers.Length}개 VideoPlayer 재생 중");
            if (playingVideoPlayers.Length > 0)
            {
                ModLog.Verbose("[BgaInjector] BgaBgmSyncManager.StartSync 호출");
                BgaBgmSyncManager.StartSync(playingVideoPlayers);
            }
            else
            {
                MelonLogger.Warning("[BgaInjector] 재생 중인 VideoPlayer가 없어 동기화를 시작할 수 없습니다");
            }
        }
    }
}
