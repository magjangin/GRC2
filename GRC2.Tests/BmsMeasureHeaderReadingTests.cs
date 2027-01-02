using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 117차 감사(2026-12-12, v0.9.96): BMS 마디 줄 머리(<c>#mmmcc:</c>)를 줄마다 정규식으로 읽던 병목(알려진_문제 P46).
    /// 게임 Mono에서 마디 300개·노트 4,800개 차트의 반복 파싱이 7.80 ms → 3.19 ms가 됐습니다(<c>GRC2_PERF</c>, SongSortSpeedTests).
    /// 손으로 읽는 쪽이 예전 정규식과 똑같은 줄만 받는지 무작위 입력으로 대조합니다.
    /// </summary>
    public class BmsMeasureHeaderReadingTests
    {
        private static readonly Regex OldMeasureRegex = new Regex("^#([0-9]{3})([0-9]{2}):");

        [Theory]
        [InlineData("#00111:01", true, 1, 11)]
        [InlineData("#99902:0.75", true, 999, 2)]
        [InlineData("#00003:", true, 0, 3)]
        [InlineData("#0011:01", false, 0, 0)]
        [InlineData("#00111 01", false, 0, 0)]
        [InlineData("#０0111:01", false, 0, 0)]
        [InlineData("#001１1:01", false, 0, 0)]
        [InlineData("#00111", false, 0, 0)]
        [InlineData("#WAV01 a.wav", false, 0, 0)]
        [InlineData("", false, 0, 0)]
        public void TryReadMeasureHeader_ReadsOnlyAsciiMeasureHeaders(string line, bool ok, int measure, int channel)
        {
            Assert.Equal(ok, BmsParser.TryReadMeasureHeader(line, out int m, out int c));
            Assert.Equal(measure, m);
            Assert.Equal(channel, c);
        }

        [Fact]
        public void TryReadMeasureHeader_AgreesWithOldRegex_OnRandomLines()
        {
            const string alphabet = "#0123456789:０١ aZ";
            var random = new Random(117);
            for (int n = 0; n < 20000; n++)
            {
                var sb = new StringBuilder();
                int length = random.Next(0, 10);
                for (int i = 0; i < length; i++)
                    sb.Append(i == 0 && random.Next(2) == 0 ? '#' : alphabet[random.Next(alphabet.Length)]);
                string line = sb.ToString();

                var match = OldMeasureRegex.Match(line);
                bool ok = BmsParser.TryReadMeasureHeader(line, out int measure, out int channel);
                Assert.True(match.Success == ok, "결과가 다릅니다: \"" + line + "\"");
                if (ok)
                {
                    Assert.Equal(int.Parse(match.Groups[1].Value), measure);
                    Assert.Equal(int.Parse(match.Groups[2].Value), channel);
                    Assert.Equal(BmsParser.MeasureHeaderLength, match.Length);
                }
            }
        }

        /// <summary>성능 측정에 쓰는 큰 차트가 실제로 노트 4,800개로 읽히는지(측정이 빈 차트를 재지 않게).</summary>
        [Fact]
        public void PerfLargeChart_ParsesAllNotes()
        {
            var notes = BmsParser.ParseBmsText(SongSortSpeedTests.LargeChart(), "large");
            Assert.Equal(4800, notes.Count);
        }

        [Fact]
        public void BmsParser_NoLongerRunsRegexPerMeasureLine()
        {
            string parsersDir = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Parsers");
            string source = TestSourceHelper.StripComments(string.Join("\n",
                Array.ConvertAll(Directory.GetFiles(parsersDir, "BmsParser*.cs"), File.ReadAllText)));
            Assert.DoesNotContain("MeasureRegex", source);
            Assert.Equal(2, Regex.Matches(source, "TryReadMeasureHeader\\(trimmed").Count);
        }

        [Fact]
        public void PerfGuest_WarmsRegexEngineSeparately()
        {
            string guest = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests", "GameMono", "GameMonoGuest.cs"));
            int warm = guest.IndexOf("Measure(report, \"정규식 엔진 준비(해석형)\"", StringComparison.Ordinal);
            int songInfo = guest.IndexOf("Measure(report, \"SongInfoParser 준비\"", StringComparison.Ordinal);
            Assert.True(warm >= 0 && warm < songInfo, "정규식 엔진 준비를 파서 준비보다 먼저 재야 합니다.");
        }
    }
}
