using System.Collections.Generic;
using System.Globalization;
using GRC2.Converters;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 49차 감사(2026-12-07, v0.9.28): 차트/오디오/BGA/판정/오프라인 보존 경로 점검·개선.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AudioBgaJudgeGuardsTests
    {
        static AudioBgaJudgeGuardsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BgaSyncPolicy_Decide_NanSecondsSinceSeek_DoesNotSeekImmediately()
        {
            var decision = BgaSyncPolicy.Decide(
                bgmTime: 10.0,
                previousBgmTime: 9.9,
                videoTime: 0.0,
                videoLength: 30.0,
                videoPlaying: true,
                secondsSinceSeek: double.NaN,
                canSetSpeed: true);

            Assert.Equal(BgaSyncAction.None, decision.Action);
        }

        [Fact]
        public void BgaSyncPolicy_Decide_PositiveInfinitySecondsSinceSeek_AllowsSeekWhenDrifted()
        {
            var decision = BgaSyncPolicy.Decide(
                bgmTime: 10.0,
                previousBgmTime: 9.9,
                videoTime: 0.0,
                videoLength: 30.0,
                videoPlaying: true,
                secondsSinceSeek: double.PositiveInfinity,
                canSetSpeed: true);

            Assert.Equal(BgaSyncAction.Seek, decision.Action);
        }

        [Fact]
        public void BmsNoteConverter_ConvertBmsNotes_MissingHoldEnd_ReturnsNullToPreventCrash()
        {
            var notes = new List<BmsNote>
            {
                new BmsNote
                {
                    Tick = 1.0f,
                    Time = 2.0f,
                    Lane = 1,
                    Type = NoteType.Hold
                }
            };

            var method = typeof(BmsNoteConverter).GetMethod(nameof(BmsNoteConverter.ConvertBmsNotesToNoteCreateData));
            Assert.NotNull(method);
            var result = method.Invoke(null, new object[] { notes });
            Assert.Null(result);
        }

        [Fact]
        public void NoteSampleTime_DescribeSampleRateMismatch_HandlesZeroNegativeAndNon48kHz()
        {
            Assert.Null(NoteSampleTime.DescribeSampleRateMismatch(0));
            Assert.Null(NoteSampleTime.DescribeSampleRateMismatch(-48000));
            Assert.Null(NoteSampleTime.DescribeSampleRateMismatch(48000));

            string warning = NoteSampleTime.DescribeSampleRateMismatch(44100);
            Assert.NotNull(warning);
            Assert.Contains("44100Hz", warning);
        }

        private sealed class UppercaseIsoCultureInfo : CultureInfo
        {
            private readonly string _iso;
            public UppercaseIsoCultureInfo(string name, string iso) : base(name) => _iso = iso;
            public override string TwoLetterISOLanguageName => _iso;
        }

        [Fact]
        public void SteamLanguage_FromCulture_HandlesNullAndUppercaseCustomCulture()
        {
            Assert.Equal("english", SteamLanguage.FromCulture(null));
            Assert.Equal("koreana", SteamLanguage.FromCulture(new UppercaseIsoCultureInfo("ko-KR", "KO")));
            Assert.Equal("tchinese", SteamLanguage.FromCulture(CultureInfo.GetCultureInfo("zh-TW")));
            Assert.Equal("schinese", SteamLanguage.FromCulture(CultureInfo.GetCultureInfo("zh-CN")));
        }

        [Fact]
        public void BgmFinishTimePolicy_CalculateFadeSamples_PreventsZeroDivisionOnShortClip()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 0.01f,
                clipSamples: 480,
                lastNoteTimeSeconds: 0.01f,
                startSampleOffset: 0);

            Assert.True(window.ScreenFadeEnd >= 2);
            Assert.True(window.ScreenFadeEnd > window.ScreenFadeStart);
            Assert.True(window.MusicFadeEnd > window.MusicFadeStart);
        }
    }
}
