using System.Reflection;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>163차: 정확한 판정이 이어질 때의 기준선 빛(SteadyGlow)과, 곡이 바뀔 때 판정바 상태를 모두 비우는지.</summary>
    [Collection("ModLog 전역 상태")]
    public class JudgmentBarResetTests
    {        /// <summary>정확한 판정이 이어질 때만 서서히 밝아지고, 빗나가면 줄며, 판정이 끊기면 사라진다.</summary>
        [Fact]
        public void SteadyGlow_BrightensOnlyWhileJudgmentsStayExact()
        {
            var glow = new SteadyGlow();
            Assert.Equal(0f, glow.Step(10d));
            double now = 10d;
            float last = 0f;
            for (int i = 0; i < 40; i++)
            {
                now += 0.1d;
                glow.Add(true, now);
                float alpha = glow.Step(now);
                if (i < 5) Assert.Equal(0f, alpha); // 몇 개 맞은 것만으로는 켜지지 않는다
                Assert.InRange(alpha, last, SteadyGlow.MaxAlpha);
                Assert.True(alpha - last < 0.05f, "번쩍이면 안 된다");
                last = alpha;
            }
            Assert.InRange(last, SteadyGlow.MaxAlpha * 0.95f, SteadyGlow.MaxAlpha);

            glow.Add(false, now);
            float after = glow.Step(now + 0.3d);
            Assert.InRange(after, 0f, last * 0.4f);

            Assert.Equal(0f, glow.Step(now + OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds));
            glow.Add(true, now + 60d);
            Assert.Equal(0f, glow.Step(now + 60d)); // 쉬었다 다시 칠 때 갑자기 켜지지 않는다
        }

        /// <summary>전에는 곡을 다시 시작하거나 바꿔도 이전 곡의 평균이 남아, 첫 판정부터 이전 곡의 치우침이 표시됐다.</summary>
        [Fact]
        public void Reset_ForgetsTheTrendAndGlowOfThePreviousSong()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            FieldInfo trendField = typeof(GameHud).GetField("_trend", flags);
            FieldInfo glowField = typeof(GameHud).GetField("_glow", flags);
            var trend = new OffsetTrend();
            var glow = new SteadyGlow();
            for (int i = 0; i < 30; i++)
            {
                trend.Add(40f, 10d);
                glow.Add(true, 10d);
            }
            trendField.SetValue(null, trend);
            glowField.SetValue(null, glow);

            GameHud.Reset();

            Assert.Equal(default(OffsetTrend), trendField.GetValue(null));
            Assert.Equal(default(SteadyGlow), glowField.GetValue(null));
        }
    }
}
