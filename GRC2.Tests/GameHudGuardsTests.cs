using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 141차 감사(2026-12-16, v0.10.10): GameHud 비유한 샘플레이트 방어·경고 정리·캡슐 텍스처 메모리 해제 및 TextMarquee 생존 가드.
    /// </summary>
    public class GameHudGuardsTests
    {
        [Fact]
        public void GameHud_AreValidJudgeRanges_RejectsNaNInfinityAndNonMonotonic()
        {
            Assert.True(GameHud.AreValidJudgeRanges(33f, 66f, 99f, 132f));
            Assert.False(GameHud.AreValidJudgeRanges(float.NaN, 66f, 99f, 132f));
            Assert.False(GameHud.AreValidJudgeRanges(33f, float.PositiveInfinity, 99f, 132f));
            Assert.False(GameHud.AreValidJudgeRanges(33f, 30f, 99f, 132f));
        }

        [Fact]
        public void GameHud_ReportHitAndCapsuleTexture_ContainSafetyAndMemoryGuards()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "GameHud.cs"));
            Assert.Contains("IsFinitePositive(samplesPerSecond)", source);
            Assert.Contains("texture.Apply(false, true);", source);
        }

        [Fact]
        public void TextMarquee_Attach_ChecksGameObjectLiveness()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "TextMarquee.cs"));
            Assert.Contains("text == null || text.gameObject == null", source);
        }

        [Fact]
        public void FontFallback_DescribeFallbackOutcome_DistinguishesZeroCandidatesAndFailedCreation()
        {
            Assert.Null(FontFallback.DescribeFallbackOutcome(3, 1));
            Assert.Contains("하나도 찾지 못했습니다", FontFallback.DescribeFallbackOutcome(0, 0));
            Assert.Contains("모두 TMP 폰트로 만들지 못했습니다", FontFallback.DescribeFallbackOutcome(3, 0));
        }

        [Fact]
        public void TextMarquee_LateUpdate_ChecksTextGameObjectLiveness()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "TextMarquee.cs"));
            Assert.Contains("_text == null || _text.gameObject == null || _rect == null", source);
        }

        [Fact]
        public void SmokeTest_CalcTimeoutSeconds_UsesLongerLimitWhenPlaying()
        {
            Assert.True(SmokeTest.CalcTimeoutSeconds(hasActivePlay: true) > SmokeTest.CalcTimeoutSeconds(hasActivePlay: false));
        }

        [Fact]
        public void SmokeTest_CalcMiddleSample_ReturnsHalfOrNegative()
        {
            Assert.Equal(-1f, SmokeTest.CalcMiddleSample(0));
            Assert.Equal(-1f, SmokeTest.CalcMiddleSample(-10));
            Assert.Equal(24000f, SmokeTest.CalcMiddleSample(48000));
        }

        [Fact]
        public void SmokeTest_ShouldPressTouchNote_AppliesLeanAndLateWindow()
        {
            const float sr = 48000f;
            const float middle = 100000f;
            // 앞 절반(noteSample < middle): +0.02s (+960 샘플) 뒤부터 입력
            Assert.False(SmokeTest.ShouldPressTouchNote(50000 + 959, 50000f, middle, sr, 0.02f, 0.1f));
            Assert.True(SmokeTest.ShouldPressTouchNote(50000 + 960, 50000f, middle, sr, 0.02f, 0.1f));
            Assert.False(SmokeTest.ShouldPressTouchNote(50000 + 4801, 50000f, middle, sr, 0.02f, 0.1f));
            // 뒤 절반(noteSample >= middle): -0.02s (-960 샘플)부터 입력
            Assert.False(SmokeTest.ShouldPressTouchNote(150000 - 961, 150000f, middle, sr, 0.02f, 0.1f));
            Assert.True(SmokeTest.ShouldPressTouchNote(150000 - 960, 150000f, middle, sr, 0.02f, 0.1f));
        }
    }
}
