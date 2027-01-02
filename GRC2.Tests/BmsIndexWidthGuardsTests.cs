using System;
using System.Globalization;
using System.IO;
using System.Threading;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 161차 감사(2026-12-24, v0.12.1): DetectIndexWidth 무효 BPM/STOP 방어, SongInfoParser 문화권 독립 파싱,
    /// BmsStops 명시적 폭 전달, BgmLoader 타임아웃 Abort 가드를 검증합니다.
    /// </summary>
    public class BmsIndexWidthGuardsTests
    {
        [Theory]
        [InlineData("#BPM01 -120\n#BPM001 240", 3)]
        [InlineData("#BPM01 0\n#BPM001 240", 3)]
        [InlineData("#BPM01 NaN\n#BPM001 240", 3)]
        [InlineData("#BPM01 Infinity\n#BPM001 240", 3)]
        [InlineData("#BPM01 1e-39\n#BPM001 240", 3)]
        [InlineData("#BPM001 -120", 2)]
        [InlineData("#BPM001 Infinity", 2)]
        public void DetectIndexWidth_IgnoresInvalidBpmDefinitions(string text, int expected)
        {
            Assert.Equal(expected, BmsParser.DetectIndexWidth(text.Split('\n'), "#BPM"));
        }

        [Theory]
        [InlineData("#STOP01 -10\n#STOP001 48", 3)]
        [InlineData("#STOP01 NaN\n#STOP001 48", 3)]
        [InlineData("#STOP001 -10", 2)]
        [InlineData("#STOP001 Infinity", 2)]
        public void DetectIndexWidth_IgnoresInvalidStopDefinitions(string text, int expected)
        {
            Assert.Equal(expected, BmsParser.DetectIndexWidth(text.Split('\n'), "#STOP"));
        }

        [Fact]
        public void InvalidTwoDigitDefinitions_DoNotDisableValidThreeDigitBpmAndStop()
        {
            const string chart =
                "#BPM 120\n" +
                "#BPM01 -100\n" +
                "#BPM001 240\n" +
                "#STOP01 -5\n" +
                "#STOP001 96\n" +
                "#00108:001\n" +
                "#00109:000001\n" +
                "#00211:01\n";

            var notes = BmsParser.ParseBmsText(chart, "audit161");
            Assert.Single(notes);
            // 마디 0(120 BPM = 2초) + 마디 1(240 BPM = 1초 + 정지 96/192마디 = 0.5초) = 3.5초
            Assert.Equal(3.5f, notes[0].Time, 3);
        }

        [Fact]
        public void SongInfoParser_DifficultyNumber_ParsesUnderNonInvariantCulture()
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var info = SongInfoParser.ParseText("easy = 5\nexpert = 12\n");
                Assert.Equal(5, info.DifficultyNumbers["easy"]);
                Assert.Equal(12, info.DifficultyNumbers["expert"]);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Fact]
        public void BmsStops_Build_AcceptsExplicitIndexWidth_AndIgnoresInvalidLengths()
        {
            string[] lines =
            {
                "#STOP001 96",
                "#STOP002 -48",
                "#STOP003 NaN",
                "#00109:001002003"
            };

            var autoStops = BmsStops.Build(lines, (m, p) => m + p, _ => 0.5f);
            var explicitStops = BmsStops.Build(lines, (m, p) => m + p, _ => 0.5f, 3);

            Assert.Equal(1, autoStops.Count);
            Assert.Equal(1, explicitStops.Count);
            Assert.Equal(autoStops.TotalSeconds, explicitStops.TotalSeconds, 5);
            Assert.Equal(2, explicitStops.UndefinedReferences);
        }

        [Fact]
        public void BgmLoader_TimeoutAbortsRequestBeforeDispose()
        {
            string path = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", "BgmLoader.cs");
            string source = File.ReadAllText(path);
            int timeoutIdx = source.IndexOf("if (!request.isDone)", StringComparison.Ordinal);
            Assert.True(timeoutIdx >= 0, "BgmLoader.cs에서 타임아웃 분기를 찾지 못했습니다.");
            string snippet = source.Substring(timeoutIdx, Math.Min(200, source.Length - timeoutIdx));
            Assert.Contains("WebRequests.Abort(request)", snippet);
        }
    }
}
