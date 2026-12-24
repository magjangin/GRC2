using GRC2.Core;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>160차 감사(2026-12-24): 3자리 <c>#BPM001</c>·<c>#STOP001</c> 정의(알려진_문제 H5c)와 판정바의 짧은 반응 계산을 고정합니다.</summary>
    public class AuditRound160Tests
    {
        [Fact]
        public void Pop_StartsFullAndEndsAtZero()
        {
            Assert.Equal(1f, HudMotion.Pop(0f));
            Assert.Equal(0f, HudMotion.Pop(HudMotion.PopSeconds));
            Assert.Equal(0f, HudMotion.Pop(5f));
            Assert.Equal(0f, HudMotion.Pop(-0.01f));
            Assert.Equal(0f, HudMotion.Pop(float.NaN));
            float last = 2f;
            for (int i = 0; i <= 24; i++)
            {
                float now = HudMotion.Pop(HudMotion.PopSeconds * i / 24f);
                Assert.True(now <= last && now >= 0f && now <= 1f);
                last = now;
            }
        }

        /// <summary>강조 중에도 색은 0~1 안에 있고 등급 색이 완전히 사라지지 않는다.</summary>
        [Theory]
        [InlineData(0f)]
        [InlineData(0.35f)]
        [InlineData(1f)]
        public void Whiten_StaysInRangeAndKeepsSomeOfTheGradeColor(float component)
        {
            Assert.Equal(component, HudMotion.Whiten(component, 0f), 5);
            float full = HudMotion.Whiten(component, 1f);
            Assert.InRange(full, component, 1f);
            if (component < 1f)
                Assert.True(full < 1f);
        }

        /// <summary>누른 프레임에 바로 최대 밝기, 뗀 프레임에 바로 어두워지고 ReleaseSeconds 안에 0. 다시 누르면 즉시 최대.</summary>
        [Fact]
        public void KeyGlow_PressIsInstant_ReleaseDropsAtOnceThenFades()
        {
            var glow = new KeyGlow();
            Assert.Equal(0, glow.Step(false, 10d));
            Assert.Equal(HudMotion.KeySteps, glow.Step(true, 10.01d));
            Assert.Equal(HudMotion.KeySteps, glow.Step(true, 12d));
            Assert.Equal(HudMotion.ReleaseStep, glow.Step(false, 12.01d));
            Assert.True(HudMotion.ReleaseStep < HudMotion.KeySteps);
            int middle = glow.Step(false, 12.01d + HudMotion.ReleaseSeconds / 2);
            Assert.InRange(middle, 1, HudMotion.ReleaseStep - 1);
            Assert.Equal(HudMotion.KeySteps, glow.Step(true, 12.08d));
            Assert.Equal(HudMotion.ReleaseStep, glow.Step(false, 12.09d));
            Assert.Equal(0, glow.Step(false, 12.09d + HudMotion.ReleaseSeconds));
            Assert.Equal(0, glow.Step(false, 12.10d));
        }

        /// <summary>한 번 뗄 때 색을 다시 칠하는 횟수는 단계 수를 넘지 않는다(IL2CPP 호출 상한).</summary>
        [Fact]
        public void KeyGlow_RepaintsAtMostOncePerStep()
        {
            var glow = new KeyGlow();
            glow.Step(true, 0d);
            int last = HudMotion.KeySteps, repaints = 0;
            for (int i = 1; i <= 1000; i++)
            {
                int step = glow.Step(false, i / 1000d);
                Assert.True(step <= last);
                if (step != last)
                    repaints++;
                last = step;
            }
            Assert.Equal(0, last);
            Assert.InRange(repaints, 1, HudMotion.ReleaseStep + 1);
        }

        [Fact]
        public void KeyMix_EndsAreExact()
        {
            Assert.Equal(0.2f, HudMotion.KeyMix(0.2f, 0.9f, 0));
            Assert.Equal(0.9f, HudMotion.KeyMix(0.2f, 0.9f, HudMotion.KeySteps));
            Assert.InRange(HudMotion.KeyMix(0.2f, 0.9f, HudMotion.ReleaseStep), 0.2f, 0.9f);
        }

        /// <summary>
        /// 정의 줄이 3자리(<c>#BPM001</c>/<c>#STOP001</c>)뿐이면 채널 08·09도 3자리로 읽습니다(H5c). 예전에는 정의도 채널도 무시해 변속·정지가 통째로 빠졌습니다.
        /// 마디 0(120 BPM, 2초) + 마디 1(240 BPM 1초 + 정지 96/192마디 = 0.5초) 뒤의 노트는 3.5초입니다.
        /// </summary>
        [Fact]
        public void ThreeDigitDefinitions_BpmAndStopChannelsAreThreeDigits()
        {
            const string chart = "#BPM 120\n#WAV001 a.wav\n#BPM001 240\n#STOP001 96\n#00108:001\n#00109:000001\n#00211:001\n";
            var notes = BmsParser.ParseBmsText(chart, "h5b");
            Assert.Single(notes);
            Assert.Equal(3.5f, notes[0].Time, 3);
        }

        [Theory]
        [InlineData("#BPM 120", "#BPM", 2)]
        [InlineData("#BPM01 240", "#BPM", 2)]
        [InlineData("#BPM001 240", "#BPM", 3)]
        [InlineData("  #bpm001: 240", "#BPM", 3)]
        [InlineData("#BPM001 240\n#BPM02 200", "#BPM", 2)]
        [InlineData("#BPMMAX 240", "#BPM", 2)]
        [InlineData("#BPMMIN 100\n#BPMMAX 240", "#BPM", 2)]
        [InlineData("#BPMINFO 240", "#BPM", 2)]
        [InlineData("#BPM001 abc", "#BPM", 2)]
        [InlineData("#BPM001", "#BPM", 2)]
        [InlineData("#STOP001 48", "#STOP", 3)]
        [InlineData("#STOP01 48", "#STOP", 2)]
        [InlineData("", "#STOP", 2)]
        public void DetectIndexWidth_ThreeOnlyWhenEveryDefinitionHasThreeDigits(string text, string command, int expected)
        {
            Assert.Equal(expected, BmsParser.DetectIndexWidth(text.Split('\n'), command));
        }

        [Fact]
        public void DetectIndexWidth_NullLines()
        {
            Assert.Equal(2, BmsParser.DetectIndexWidth(null, "#BPM"));
        }
    }
}
