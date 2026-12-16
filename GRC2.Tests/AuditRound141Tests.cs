using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 141차 감사(2026-12-16, v0.10.10): GameHud 비유한 샘플레이트 방어·경고 정리·캡슐 텍스처 메모리 해제 및 TextMarquee 생존 가드.
    /// </summary>
    public class AuditRound141Tests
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
    }
}
