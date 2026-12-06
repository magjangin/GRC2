using System;

namespace GRC2.Helpers
{
    /// <summary>
    /// cRythmGameManager.coMonitorGameEnd가 요구하는 페이드 샘플 구간을 계산합니다.
    /// 원본 코루틴은 currentJudgeSample(timeSamples + startSampleOffset)이 screenFadeEndSample을
    /// 엄격히 초과(>)할 때만 종료하므로, 오디오 끝 전에 도달 가능한 상한으로 클램프합니다.
    /// </summary>
    public static class BgmFinishTimePolicy
    {
        /// <summary>48kHz 기준 0.25초 안전 여유. AudioSource 종료 직전 샘플 리셋(timeSamples -> 0)을 피합니다.</summary>
        public const int SafetyMarginSamples = 12000;

        public readonly struct FadeSampleWindow
        {
            public readonly int MusicFadeStart;
            public readonly int MusicFadeEnd;
            public readonly int ScreenFadeStart;
            public readonly int ScreenFadeEnd;
            public readonly bool ClampedToAudioLength;

            /// <summary>
            /// 마지막 노트 자체가 오디오 끝 도달 한계를 넘어 노트가 잘리는지(2026-12-06, P41). <see cref="ClampedToAudioLength"/>는 BGM 길이만으로도
            /// 켜집니다(시작 오프셋이 0.25초 여유보다 작으면 거의 매 곡). 예전에는 그때마다 "마지막 노트가 넘었다"는 경고를 찍어 실제 문제와 구분이 안 됐습니다.
            /// </summary>
            public readonly bool LastNoteBeyondAudio;

            public FadeSampleWindow(
                int musicFadeStart,
                int musicFadeEnd,
                int screenFadeStart,
                int screenFadeEnd,
                bool clampedToAudioLength,
                bool lastNoteBeyondAudio = false)
            {
                MusicFadeStart = musicFadeStart;
                MusicFadeEnd = musicFadeEnd;
                ScreenFadeStart = screenFadeStart;
                ScreenFadeEnd = screenFadeEnd;
                ClampedToAudioLength = clampedToAudioLength;
                LastNoteBeyondAudio = lastNoteBeyondAudio;
            }
        }

        public static FadeSampleWindow CalculateFadeSamples(
            float bgmLengthSeconds,
            int clipSamples,
            float lastNoteTimeSeconds,
            int startSampleOffset)
        {
            float safeBgm = SanitizeNonNegative(bgmLengthSeconds);
            float safeLastNote = SanitizeNonNegative(lastNoteTimeSeconds);
            float desiredSeconds = Math.Max(safeBgm, safeLastNote);
            int desiredEnd = SafeToSample(desiredSeconds);

            int endSample = desiredEnd;
            bool clamped = false;
            int lastNoteSample = SafeToSample(safeLastNote);
            bool lastNoteBeyond = false;

            if (clipSamples > 0)
            {
                long maxReachable = (long)clipSamples + startSampleOffset - SafetyMarginSamples;
                if (maxReachable >= 2)
                {
                    int reachableLimit = (int)Math.Min(int.MaxValue, maxReachable);
                    if (endSample > reachableLimit)
                    {
                        endSample = reachableLimit;
                        clamped = true;
                    }
                    lastNoteBeyond = lastNoteSample > reachableLimit;
                }
                else
                {
                    long rawLimit = (long)clipSamples + startSampleOffset - 1L;
                    int reachableLimit = rawLimit >= 2 ? (int)Math.Min(int.MaxValue, rawLimit) : 2;
                    if (endSample > reachableLimit)
                    {
                        endSample = reachableLimit;
                        clamped = true;
                    }
                    lastNoteBeyond = lastNoteSample > reachableLimit;
                }
            }

            if (endSample < 2)
                endSample = 2;

            // coMonitorGameEnd는 screenFadeSubSample = screenFadeEnd - screenFadeStart로 나눕니다.
            // endSample - start >= 1을 항상 보장해 0-나눗셈을 막습니다.
            int musicFadeStart = Math.Max(0, Math.Min(endSample - 1, endSample - NoteSampleTime.ToSamples(1.0f)));
            int screenFadeStart = Math.Max(0, Math.Min(endSample - 1, endSample - NoteSampleTime.ToSamples(1.5f)));

            return new FadeSampleWindow(
                musicFadeStart,
                endSample,
                screenFadeStart,
                endSample,
                clamped,
                lastNoteBeyond);
        }

        private static float SanitizeNonNegative(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f)
                return 0f;
            return seconds;
        }

        private static int SafeToSample(float seconds)
        {
            if (seconds <= 0f)
                return 0;
            if (seconds >= int.MaxValue / (double)NoteSampleTime.SampleRate)
                return int.MaxValue;
            return NoteSampleTime.ToSamples(seconds);
        }
    }
}
