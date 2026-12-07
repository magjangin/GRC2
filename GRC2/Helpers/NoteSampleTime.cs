using System;

namespace GRC2.Helpers
{
    /// <summary>
    /// BMS 초 단위 시간과 게임 NoteCreateData.perfectSample 사이의 변환을 한 곳에 모읍니다.
    ///
    /// 예전에는 노트를 만들 때는 (int) 절삭을, 홀드/페어리 끝 노트를 되찾을 때는
    /// Math.Round(AwayFromZero)를 써서 같은 시각이 최대 1샘플 어긋났고,
    /// 그 오차를 프로세서 쪽 ±2 샘플 탐색이 대신 흡수하고 있었습니다.
    /// 변환식이 하나면 그 오차 자체가 생기지 않습니다.
    /// </summary>
    public static class NoteSampleTime
    {
        /// <summary>게임 오디오 샘플레이트입니다.</summary>
        public const int SampleRate = 48000;

        /// <summary>초 단위 시간을 perfectSample 값으로 변환합니다.</summary>
        public static int ToSamples(float seconds)
        {
            if (float.IsNaN(seconds) || seconds <= 0f)
                return 0;
            if (float.IsPositiveInfinity(seconds))
                return int.MaxValue;

            double scaled = Math.Round(seconds * (double)SampleRate, MidpointRounding.AwayFromZero);
            if (scaled >= int.MaxValue)
                return int.MaxValue;
            if (scaled <= 0d)
                return 0;
            return (int)scaled;
        }

        /// <summary>perfectSample 값을 초 단위 시간으로 되돌립니다.</summary>
        public static float ToSeconds(int samples)
        {
            return samples / (float)SampleRate;
        }

        /// <summary>
        /// BGM 샘플레이트가 <see cref="SampleRate"/>가 아닐 때 노트가 몇 % 늦게(음수면 이르게) 오는지입니다(B1).
        /// 게임 노트 시계는 재생 위치(샘플 수)를 48000으로 나눠 초로 보므로, 44100Hz 곡은 노트 시각이 48000/44100배로 늘어 약 8.8% 늦습니다.
        /// 모르는 값(0 이하)이거나 같으면 0입니다. tools/check_songs.ps1도 같은 식을 씁니다.
        /// </summary>
        public static double DriftPercent(int clipFrequency)
        {
            if (clipFrequency <= 0 || clipFrequency == SampleRate)
                return 0d;
            return Math.Round((SampleRate / (double)clipFrequency - 1d) * 100d, 1, MidpointRounding.AwayFromZero);
        }

        /// <summary>샘플레이트가 맞지 않을 때 플레이 화면에 띄울 경고 문구입니다. 맞거나 모르면 null.</summary>
        public static string DescribeSampleRateMismatch(int clipFrequency)
        {
            double drift = DriftPercent(clipFrequency);
            if (drift == 0d)
                return null;
            string amount = Math.Abs(drift).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string direction = drift > 0d ? "늦게" : "일찍";
            return $"BGM이 {clipFrequency}Hz라 노트가 약 {amount}% {direction} 옵니다 - 48000Hz로 다시 저장하세요 (B1)";
        }
    }
}
