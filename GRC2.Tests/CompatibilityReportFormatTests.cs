using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 139차 감사(2026-12-16, v0.10.8): SteamBuildInfo 정규식 캐시, CompatReport 포맷 최적화, GameCompatibility null 방어.
    /// </summary>
    public class CompatibilityReportFormatTests
    {
        [Fact]
        public void SteamBuildInfo_ParseBuildId_ExtractsDigitsCaseInsensitively()
        {
            Assert.Equal("13530823", SteamBuildInfo.ParseBuildId("\"AppState\" { \"BuildID\" \"13530823\" }"));
            Assert.Null(SteamBuildInfo.ParseBuildId(null));
            Assert.Null(SteamBuildInfo.ParseBuildId(""));
            Assert.Null(SteamBuildInfo.ParseBuildId("\"buildid\" \"abc\""));
        }

        [Fact]
        public void CompatReport_Format_CleansNewlinesAndPreservesSingleLineValues()
        {
            var report = new CompatReport
            {
                ModVersion = "0.10.8",
                BuildId = "13530823"
            };
            report.AddProblem("line1\r\nline2\nline3");
            report.AddNote("  clean note  ");

            string formatted = report.Format();
            Assert.Contains("- line1 line2 line3\r\n", formatted);
            Assert.Contains("- clean note\r\n", formatted);
            Assert.Contains("verdict=problems\r\n", formatted);
        }

        [Fact]
        public void GameCompatibility_RuntimeConstValue_NullOrEmptyInputs_ReturnsNull()
        {
            Assert.Null(GameCompatibility.RuntimeConstValue(null, "field"));
            Assert.Null(GameCompatibility.RuntimeConstValue(typeof(GameCompatibility), null));
            Assert.Null(GameCompatibility.RuntimeConstValue(typeof(GameCompatibility), ""));
            Assert.Equal(54, GameCompatibility.RuntimeConstValue(typeof(GameCompatibility), nameof(GameCompatibility.TestedCustomMusicIdStart)));
        }

        [Fact]
        public void GameSceneNames_FindMissing_HandlesNullAndEmptyGracefully()
        {
            Assert.Empty(GameSceneNames.FindMissing(null));
            Assert.Empty(GameSceneNames.FindMissing(new string[0]));
        }
    }
}
