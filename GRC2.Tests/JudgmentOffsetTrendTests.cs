using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>162차: 판정바의 최근 판정 평균 표시(OffsetTrend).</summary>
    public class JudgmentOffsetTrendTests
    {
        /// <summary>평균 표시: 판정이 몇 개 쌓인 뒤 평균 자리에서 나타나고, 지나치지 않고 따라가며, 판정이 끊기면 사라진다.</summary>
        [Fact]
        public void OffsetTrend_FollowsTheMeanWithoutOvershoot_ThenFades()
        {
            var trend = new OffsetTrend();
            Assert.Equal(0f, trend.Step(10d, out _));
            for (int i = 0; i < OffsetTrend.MinHits; i++)
            {
                Assert.Equal(0f, trend.Step(10d, out _));
                trend.Add(20f, 10d);
            }
            Assert.Equal(1f, trend.Step(10d, out float at));
            Assert.Equal(20f, at, 3);

            trend.Add(float.NaN, 10d);
            trend.Add(float.PositiveInfinity, 10d);
            for (int i = 0; i < 200; i++) trend.Add(-30f, 10d);
            float last = at;
            for (int i = 1; i <= 120; i++)
            {
                Assert.Equal(1f, trend.Step(10d + i / 120d, out at));
                Assert.InRange(at, -30.001f, last);
                last = at;
            }
            Assert.InRange(at, -30.001f, -29f);

            float middle = trend.Step(10d + OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds / 2, out _);
            Assert.InRange(middle, 0.45f, 0.55f);
            Assert.Equal(0f, trend.Step(10d + OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds, out _));
        }

        /// <summary>30프레임이든 240프레임이든 같은 시각에는 같은 자리에 있다.</summary>
        [Fact]
        public void OffsetTrend_MovesAtTheSamePaceForAnyFrameRate()
        {
            float Run(int fps)
            {
                var trend = new OffsetTrend();
                for (int i = 0; i < 8; i++) trend.Add(0f, 5d);
                trend.Step(5d, out float at);
                for (int i = 0; i < 100; i++) trend.Add(40f, 5d);
                for (int i = 1; i <= fps / 5; i++) trend.Step(5d + i / (double)fps, out at);
                return at;
            }
            Assert.Equal(Run(240), Run(30), 2);
        }
    }
}
