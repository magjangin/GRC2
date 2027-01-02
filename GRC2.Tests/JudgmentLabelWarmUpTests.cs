using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>173차: 첫 판정 순간의 멈춤. 판정 라벨의 글자를 곡 시작 전에 모두 미리 그려 두는지.</summary>
    [Collection("ModLog 전역 상태")]
    public class JudgmentLabelWarmUpTests
    {
        /// <summary>미리 그린 글자에 빠진 것이 있으면 그 글자가 처음 나오는 판정에서 다시 멈춘다.</summary>
        [Fact]
        public void LabelGlyphs_CoverEveryHitText()
        {
            for (int judge = 0; judge < 5; judge++)
                for (int tenth = -2000; tenth <= 2000; tenth++)
                {
                    string text = GameHud.HitText(judge, tenth / 10f);
                    Assert.True(text.All(c => GameHud.LabelGlyphs.IndexOf(c) >= 0), text);
                }
        }

        [Fact]
        public void HitText_KeepsItsFormat()
        {
            Assert.Equal("+12.3 ms · PERFECT (FAST)", GameHud.HitText(0, 12.3f));
            Assert.Equal("-4.0 ms · GREAT (LATE)", GameHud.HitText(1, -4f));
            Assert.Equal("0.0 ms · PERFECT", GameHud.HitText(0, 0.04f));
        }

        /// <summary>그리기는 Unity 없이 돌릴 수 없어, 판정바보다 먼저 부르는지와 곡마다 다시 하는지만 소스로 본다.</summary>
        [Fact]
        public void WarmUp_RunsBeforeTheBarAndAgainEachSong()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "GameHud.cs"));
            int warm = source.IndexOf("WarmUpLabel();", System.StringComparison.Ordinal);
            Assert.True(warm > 0 && warm < source.IndexOf("DrawJudgmentBar();", System.StringComparison.Ordinal));
            Assert.Contains("_labelWarm = false;", source);
        }
    }
}
