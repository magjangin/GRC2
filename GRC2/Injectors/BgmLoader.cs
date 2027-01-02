using System;
using System.Collections;
using System.IO;
using GRC2.Helpers;
using IntiCreates;
using MelonLoader;
using UnityEngine;
using UnityEngine.Networking;

namespace GRC2.Injectors
{
    /// <summary>BGM 한 번 읽기의 결과(2026-12-09, 58차 감사, R34). <see cref="BgmInjector"/>가 다시 시도할지 정합니다.</summary>
    internal enum BgmLoadOutcome
    {
        /// <summary>주입했습니다.</summary>
        Injected,
        /// <summary>다시 시도할 만합니다(시간 초과, 매니저가 사라짐, 주입 중 예외).</summary>
        RetryLater,
        /// <summary>같은 파일을 다시 읽어도 같은 결과입니다(파일 없음·해석 실패·빈 클립·요청 생성 실패).</summary>
        GiveUp
    }

    /// <summary>
    /// BGM 파일 로딩 및 주입 로직을 담당하는 클래스
    /// </summary>
    internal static class BgmLoader
    {
        // 시간은 프레임 수가 아니라 실제 시간(초)으로 셉니다. 프레임으로 세면 144Hz 화면에서 2.4배 짧아집니다(F3).
        private const float BaseTimeoutSeconds = 10f;     // 기본 10초
        private const float MaxTimeoutSeconds = 60f;      // 최대 60초
        private const float LogIntervalSeconds = 2f;      // 2초마다 로딩 진행 로그
        private const double SecondsPerMb = 0.1;          // 10MB당 1초
        private const float SampleRateWarningSeconds = 8f; // 샘플레이트 경고 표시 시간(NoteArrayHooks 경고와 같음)

        private static AudioClip _loadedCustomClip;
        private static UnityWebRequest _activeRequest;

        private static void AbortActiveRequest()
        {
            var active = _activeRequest;
            if (active == null)
                return;

            _activeRequest = null;
            WebRequests.Abort(active);
            WebRequests.Dispose(active);
        }

        /// <summary>이전에 주입했던 커스텀 AudioClip의 네이티브 메모리와 진행 중인 웹 요청을 해제합니다.</summary>
        public static void ReleaseLoadedClip()
        {
            AbortActiveRequest();

            if (_loadedCustomClip != null)
            {
                UnityEngine.Object.Destroy(_loadedCustomClip);
                _loadedCustomClip = null;
            }
        }

        public static void Reset()
        {
            ReleaseLoadedClip();
        }

        /// <summary>
        /// AudioClip을 로드하고 cBGMBeatManager에 주입합니다. 끝날 때 <paramref name="onOutcome"/>을 한 번 부릅니다(코루틴이 도중에 멈추면 부르지 않음).
        /// 예전에는 해석할 수 없는 파일도 실패로만 끝나, 주입기가 같은 파일을 최대 10번 다시 읽고 디코딩했습니다(58차 감사, R34).
        /// </summary>
        public static IEnumerator LoadAndInjectAudioClip(
            string bgmFilePath,
            cBGMBeatManager bgmBeatManager,
            Action<BgmLoadOutcome> onOutcome)
        {
            AbortActiveRequest();

            long fileSizeBytes = GetFileSizeBytes(bgmFilePath);
            float maxWaitSeconds = CalcTimeoutSeconds(fileSizeBytes);

            UnityWebRequest request = null;
            try
            {
                // 문자열을 이어 붙이면 경로에 '#', '%', '?'가 있을 때 URL이 잘못 해석됩니다.
                // 곡 선택 프리뷰(CustomBgmPlayer)가 같은 파일을 이미 이 방식으로 읽습니다.
                var fileUrl = PathHelper.ToFileUri(Path.GetFullPath(bgmFilePath));
                request = UnityWebRequestMultimedia.GetAudioClip(fileUrl, GetAudioType(bgmFilePath));
                _activeRequest = request;
                request.SendWebRequest();
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_activeRequest, request))
                    _activeRequest = null;
                WebRequests.Dispose(request);
                ModLog.Warning($"[BgmLoader] BGM 요청 생성 오류: {ex.Message}", ex);
                Report(onOutcome, BgmLoadOutcome.GiveUp);
                yield break;
            }

            // 로딩 중에 StopInjection으로 코루틴이 멈춰도 요청이 남지 않도록 _activeRequest 및 finally에서 해제합니다(H7).
            try
            {
                yield return WaitForRequest(request, maxWaitSeconds);

                if (ReferenceEquals(_activeRequest, request))
                    _activeRequest = null;

                if (!request.isDone)
                {
                    WebRequests.Abort(request);
                    MelonLogger.Error($"[BgmLoader] BGM 로딩 타임아웃 (최대 {maxWaitSeconds:F1}초)");
                    Report(onOutcome, BgmLoadOutcome.RetryLater);
                    yield break;
                }

                if (request.result == UnityWebRequest.Result.Success)
                {
                    Report(onOutcome, InjectLoadedClip(request, bgmFilePath, bgmBeatManager));
                }
                else
                {
                    // 로컬 파일 요청의 실패(파일 없음·해석 실패)는 다시 읽어도 같습니다.
                    MelonLogger.Warning($"[BgmLoader] BGM 로드 실패({request.result}): {request.error} - 다시 시도하지 않습니다.");
                    Report(onOutcome, BgmLoadOutcome.GiveUp);
                }
            }
            finally
            {
                if (ReferenceEquals(_activeRequest, request))
                    _activeRequest = null;
                WebRequests.Dispose(request);
            }
        }

        private static void Report(Action<BgmLoadOutcome> onOutcome, BgmLoadOutcome outcome)
        {
            try { onOutcome?.Invoke(outcome); }
            catch (Exception ex) { ModLog.Warning($"[BgmLoader] 결과 전달 실패: {ex.Message}", ex); }
        }

        private static BgmLoadOutcome InjectLoadedClip(
            UnityWebRequest request,
            string bgmFilePath,
            cBGMBeatManager bgmBeatManager)
        {
            if (bgmBeatManager == null || bgmBeatManager.gameObject == null)
            {
                ModLog.Verbose("[BgmLoader] BGM 로딩 완료 시점에 cBGMBeatManager가 이미 파괴되어 주입을 건너뜁니다.");
                return BgmLoadOutcome.RetryLater;
            }

            AudioClip audioClip = null;
            bool attached = false;
            try
            {
                if (!TryReadAndValidateAudioClip(request, bgmFilePath, out audioClip, out BgmLoadOutcome failureOutcome))
                    return failureOutcome;

                var fileName = Path.GetFileNameWithoutExtension(bgmFilePath);
                WarnIfSampleRateMismatch(audioClip, fileName);

                AudioSource beatAudioSource = bgmBeatManager.getAudioSorce();
                bool wasPlaying = beatAudioSource != null && beatAudioSource.isPlaying;

                ReleaseLoadedClip();
                bgmBeatManager.setClip(audioClip, false);
                _loadedCustomClip = audioClip;
                attached = true;

                VerifyInjection(bgmBeatManager, audioClip, fileName);
                // 프리게임 화면(mPreGameStartScreen) 동안에는 아직 곡이 시작되지 않았으므로,
                // 이미 재생 중이던 경우에만 setClip으로 끊긴 재생을 다시 이어 줍니다.
                if (wasPlaying)
                    bgmBeatManager.requestPlayAudio();

                MelonLogger.Msg("[BgmLoader] BGM 주입 성공");

                // 주입된 BGM 길이와 샘플 수로 게임 종료 시간 설정
                BgmFinishTimeManager.SetFinishTime(audioClip.length, audioClip.samples);
                return BgmLoadOutcome.Injected;
            }
            catch (Exception ex)
            {
                if (!attached && audioClip != null)
                    UnityEngine.Object.Destroy(audioClip);
                ModLog.Warning($"[BgmLoader] BGM 주입 실패: {ex.Message}", ex);
                return BgmLoadOutcome.RetryLater; // 예전과 같이 다시 시도합니다(붙인 클립은 다음 시도의 ReleaseLoadedClip이 정리).
            }
        }

        private static bool TryReadAndValidateAudioClip(
            UnityWebRequest request,
            string bgmFilePath,
            out AudioClip audioClip,
            out BgmLoadOutcome failureOutcome)
        {
            audioClip = DownloadHandlerAudioClip.GetContent(request);
            if (audioClip == null)
            {
                // 예전에는 아무 로그 없이 돌아가 같은 파일을 다시 읽었습니다(R34).
                MelonLogger.Warning($"[BgmLoader] 오디오를 해석하지 못했습니다(.wav/.ogg/.mp3인지, 파일이 깨지지 않았는지 확인): {Path.GetFileName(bgmFilePath)}");
                failureOutcome = BgmLoadOutcome.GiveUp;
                return false;
            }

            if (!IsValidAudioMetrics(audioClip.samples, audioClip.length))
            {
                UnityEngine.Object.Destroy(audioClip);
                audioClip = null;
                MelonLogger.Warning($"[BgmLoader] 빈 오디오 클립(0 샘플/비정상 길이)이라 주입을 건너뜁니다: {Path.GetFileName(bgmFilePath)}");
                failureOutcome = BgmLoadOutcome.GiveUp;
                return false;
            }

            var fileName = Path.GetFileNameWithoutExtension(bgmFilePath);
            if (string.IsNullOrEmpty(audioClip.name))
            {
                // UnityWebRequest로 만든 클립은 name이 비어 있을 수 있어 파일 이름으로 채웁니다.
                audioClip.name = fileName;
            }

            var clipNameForLog = string.IsNullOrEmpty(audioClip.name) ? fileName : audioClip.name;
            MelonLogger.Msg($"[BgmLoader] 주입할 BGM: {clipNameForLog}, 길이: {audioClip.length:F3}초 ({audioClip.samples} 샘플)");
            failureOutcome = BgmLoadOutcome.Injected;
            return true;
        }

        private static void WarnIfSampleRateMismatch(AudioClip audioClip, string fileName)
        {
            // 노트 시계는 NoteSampleTime.SampleRate(48000Hz)로 계산합니다. 다른 샘플레이트의 BGM이면 노트가 그 비율만큼 밀립니다(B1).
            // 로그만으로는 플레이 중에 알 수 없어 화면에도 띄웁니다(B1b). 곡 폴더는 게임 없이 tools/check_songs.ps1로 미리 점검할 수 있습니다.
            string sampleRateWarning = NoteSampleTime.DescribeSampleRateMismatch(audioClip.frequency);
            if (sampleRateWarning != null)
            {
                MelonLogger.Error($"[BgmLoader] ⚠ BGM 샘플레이트가 {audioClip.frequency}Hz입니다({fileName}). 노트 타이밍이 맞으려면 48000Hz로 다시 저장해야 합니다.");
                Core.GameHud.ShowWarning(sampleRateWarning, SampleRateWarningSeconds);
            }
        }

        private static long GetFileSizeBytes(string bgmFilePath)
        {
            try
            {
                var fileInfo = new FileInfo(bgmFilePath);
                if (!fileInfo.Exists)
                    return 0;

                double fileSizeMB = fileInfo.Length / (1024.0 * 1024.0);
                MelonLogger.Msg($"[BgmLoader] 오디오 파일: {Path.GetFileName(bgmFilePath)} ({fileSizeMB:F2} MB)");

                if (fileSizeMB > 200)
                {
                    MelonLogger.Error($"[BgmLoader] 매우 큰 오디오 파일 ({fileSizeMB:F2} MB). 메모리 부족 가능성이 있습니다. WAV 대신 OGG/MP3 사용을 권장합니다.");
                }
                else if (fileSizeMB > 50)
                {
                    MelonLogger.Warning($"[BgmLoader] 대용량 오디오 파일 감지 ({fileSizeMB:F2} MB). 메모리 사용량이 높을 수 있습니다.");
                }

                return fileInfo.Length;
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgmLoader] 파일 크기 확인 실패: {ex.Message}", ex);
                return 0;
            }
        }

        internal static bool IsValidAudioMetrics(int samples, float lengthSeconds)
        {
            return samples > 0 && lengthSeconds > 0f && !float.IsNaN(lengthSeconds) && !float.IsInfinity(lengthSeconds);
        }

        internal static float CalcTimeoutSeconds(long fileSizeBytes)
        {
            if (fileSizeBytes <= 0) return BaseTimeoutSeconds;
            double fileSizeMB = fileSizeBytes / (1024.0 * 1024.0);
            double additional = fileSizeMB * SecondsPerMb;
            return (float)Math.Min(BaseTimeoutSeconds + additional, MaxTimeoutSeconds);
        }

        private static IEnumerator WaitForRequest(UnityWebRequest request, float maxWaitSeconds)
        {
            float start = Time.realtimeSinceStartup;
            float nextLogAt = start + LogIntervalSeconds;
            while (!request.isDone)
            {
                float now = Time.realtimeSinceStartup;
                if (now - start >= maxWaitSeconds)
                    break;
                if (now >= nextLogAt)
                {
                    float elapsed = now - start;
                    float progress = request.downloadProgress * 100.0f;
                    MelonLogger.Msg($"[BgmLoader] BGM 로딩 중... ({elapsed:F1}초 경과, {progress:F1}%)");
                    nextLogAt = now + LogIntervalSeconds;
                }
                yield return null;
            }
        }

        public static AudioType GetAudioType(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return AudioType.UNKNOWN;

            // 대소문자 무시 비교로 소문자 복사본을 만들지 않습니다(102차 감사, AlbumManager.AddAlbumFile과 같은 규칙).
            var extension = Path.GetExtension(filePath);
            if (string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
                return AudioType.MPEG;
            if (string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
                return AudioType.WAV;
            if (string.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase))
                return AudioType.OGGVORBIS;
            return AudioType.UNKNOWN;
        }

        private static void VerifyInjection(cBGMBeatManager bgmBeatManager, AudioClip audioClip, string fileName)
        {
            var injectedClip = bgmBeatManager.getAudioClip();
            if (injectedClip == null)
            {
                MelonLogger.Error("[BgmLoader] ✗ 주입 후 getAudioClip() 결과: null - 주입 실패 가능성");
                RecordSetClipMismatch("null");
                return;
            }

            var injectedClipName = string.IsNullOrEmpty(injectedClip.name) ? fileName : injectedClip.name;
            if (injectedClip == audioClip)
            {
                MelonLogger.Msg($"[BgmLoader] ✓ BGM 주입 확인: {injectedClipName}, 길이: {injectedClip.length:F3}초 ({injectedClip.samples} 샘플)");
            }
            else
            {
                var clipNameForLog = string.IsNullOrEmpty(audioClip.name) ? fileName : audioClip.name;
                MelonLogger.Warning($"[BgmLoader] ⚠ BGM 주입 불일치: 주입한 클립({clipNameForLog})과 다른 클립({injectedClipName})이 설정되어 있습니다.");
                RecordSetClipMismatch("다른 클립");
            }
        }

        /// <summary>
        /// <c>cBGMBeatManager.setClip</c> 직후 <c>cBGMBeatManager.getAudioClip</c>이 넣은 클립을 돌려주지 않으면, 게임 업데이트로 BGM 매니저의 클립 처리가
        /// 바뀌었을 가능성이 큽니다(커스텀 곡이 원곡 BGM으로 나옴). 로그에만 두면 보고서가 통과로 보여 보고서에도 남깁니다(58차 감사, R34).
        /// </summary>
        private static void RecordSetClipMismatch(string observed)
        {
            Core.GameCompatibility.RecordRuntimeIssue("bgm-setclip-unverified",
                $"[호환성] BGM을 넣은 뒤 cBGMBeatManager.getAudioClip이 넣은 클립 대신 {observed}을(를) 돌려줍니다 - 게임 업데이트로 BGM 매니저의 클립 처리가 바뀌었을 수 있습니다(HOOK_MAP.md).");
        }
    }
}
