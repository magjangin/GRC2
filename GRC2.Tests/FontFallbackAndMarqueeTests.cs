using System.IO;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 59차 감사(2026-12-09, v0.9.38): 글꼴 fallback(<c>FontFallback</c>)과 제목 흐르기(<c>TextMarquee</c>)(R35).
    /// fallback 글꼴을 하나도 못 만들면 호환성 보고서에 남기고, 씬마다 반복되던 경고를 한 번으로 줄입니다.
    /// </summary>
    public class FontFallbackAndMarqueeTests
    {
        static FontFallbackAndMarqueeTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string Source(params string[] parts) =>
            File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), Path.Combine(parts)));

        [Fact]
        public void DescribeFallbackOutcome_OnlyWhenNothingCreated()
        {
            Assert.Null(FontFallback.DescribeFallbackOutcome(3, 1));
            Assert.Null(FontFallback.DescribeFallbackOutcome(1, 1));

            string none = FontFallback.DescribeFallbackOutcome(0, 0);
            Assert.StartsWith("[호환성]", none);
            Assert.Contains("찾지 못했습니다", none);

            string failed = FontFallback.DescribeFallbackOutcome(4, 0);
            Assert.StartsWith("[호환성]", failed);
            Assert.Contains("4개", failed);
            Assert.Contains("TextMeshPro", failed);
        }

        [Fact]
        public void CreateFallbackFonts_RecordsBothFailureBranches_AndThrottlesTmpSettingsWarning()
        {
            string source = Source("GRC2", "Core", "FontFallback.cs");
            Assert.Contains("RecordFallbackOutcome(0, 0);", source);
            Assert.Contains("RecordFallbackOutcome(paths.Count, _fallbackFonts.Count);", source);
            Assert.Contains("RecordRuntimeIssue(\"font-fallback-none\", message)", source);
            Assert.Contains("ModLog.WarningThrottled(\"font-tmp-settings-null\"", source);
        }

        /// <summary>오래 멈춘 뒤의 큰 프레임 시간도 한 번에 끝까지 가고, 끝 대기 뒤 처음으로 돌아갑니다(되부름은 한 번뿐).</summary>
        [Fact]
        public void MarqueeTimeline_HugeDelta_ReachesEndThenRestarts()
        {
            var timeline = new MarqueeTimeline(1f, 1f, 100f);
            timeline.Reset(50f);

            Assert.Equal(50f, timeline.Advance(1000f));
            Assert.Equal(50f, timeline.Advance(0.5f));
            Assert.Equal(0f, timeline.Advance(0.6f));
            Assert.Equal(0f, timeline.Advance(float.NaN));
            Assert.Equal(0f, timeline.Advance(float.PositiveInfinity));
        }

        [Fact]
        public void KnownIssues_DocumentsR35()
        {
            string text = TestSourceHelper.ReadKnownIssues();
            Assert.Contains("### R35.", text);
            Assert.Contains("FontFallback.DescribeFallbackOutcome", text);
        }
    }
}
