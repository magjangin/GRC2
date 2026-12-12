using System;
using System.Collections.Generic;
using System.Linq;
using GRC2.Converters;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>108차 감사(2026-12-12, v0.9.87): 같은 칸·같은 시각에 겹친 노트는 뒤에 적힌 것만 남김(E10).</summary>
    public class AuditRound108Tests
    {
        private static string Describe(string chart) =>
            string.Join(" ", BmsParser.ParseBmsText(chart).Select(n => $"{n.Channel}@{n.Tick.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{n.Type}"));

        [Theory]
        // 같은 줄이 두 번 적힘
        [InlineData("#00111:0100\n#00111:0100", "11@1:Touch")]
        // 뒤에 적힌 것이 남음: 일반 -> 홀드
        [InlineData("#00111:0100\n#00111:0219", "11@1:Hold 11@1.5:HoldEnd")]
        // 나눈 수가 달라도 같은 자리면 겹침
        [InlineData("#00111:000001000000\n#00111:000100", "11@1.333333:Touch")]
        // 겹치지 않는 칸은 합쳐짐(예전과 같음)
        [InlineData("#00111:0100\n#00111:0001", "11@1:Touch 11@1.5:Touch")]
        // 다른 레인은 동시 노트
        [InlineData("#00111:01\n#00112:01\n#00115:01", "11@1:Touch 12@1:Touch 15@1:Touch")]
        // 입력이 다르면 둘 다 칠 수 있으므로 그대로
        [InlineData("#00111:01\n#00111:03", "11@1:Touch 11@1:Flick")]
        // 홀드가 끝나는 자리에서 바로 치는 노트
        [InlineData("#00111:02\n#00211:19\n#00211:01", "11@1:Hold 11@2:HoldEnd 11@2:Touch")]
        // 방향이 다른 플릭 둘은 한 번에 하나만 판정됨
        [InlineData("#00111:03\n#00111:05", "11@1:Flick")]
        // 롱노트 채널(51 = 11 + 40)의 홀드가 일반 노트보다 우선
        [InlineData("#00151:0101\n#00111:0100", "11@1:Hold 11@1.5:HoldEnd")]
        // #LNOBJ 끝 줄이 두 번 적혀도 홀드 하나
        [InlineData("#LNOBJ ZZ\n#00111:01ZZ\n#00111:01ZZ", "11@1:Hold 11@1.5:HoldEnd")]
        public void OverlappingNotes_KeepTheLaterOne(string chart, string expected)
        {
            Assert.Equal(expected, Describe("#BPM 120\n" + chart));
        }

        /// <summary>홀드 줄이 통째로 두 번 적힌 차트가 한 번 적힌 차트와 똑같이 변환됩니다(예전에는 홀드가 둘이 됨).</summary>
        [Fact]
        public void DuplicatedLines_ConvertLikeTheOriginalChart()
        {
            const string body = "#00111:02001900\n#00114:0001\n#00212:11\n#00312:1A\n#00416:0304";
            var once = ChartConversionProbe.Run("#BPM 150\n" + body);
            var twice = ChartConversionProbe.Run("#BPM 150\n" + body + "\n" + body);
            Assert.True(once.Converted);
            Assert.Equal(5, once.NoteCount);
            Assert.Equal(once.Fingerprint, twice.Fingerprint);
        }

        /// <summary>무작위 차트를 파싱하면 같은 칸·같은 시각·같은 입력의 노트가 남지 않습니다. 줄을 모두 두 번 적어도 노트 수가 같습니다.</summary>
        [Fact]
        public void RandomCharts_HaveNoOverlappingNotes()
        {
            string[] charts = AuditRound55Tests.MakeCharts(108, 1500);
            var failures = AuditRound55Tests.RunParallel(charts, (i, chart) =>
            {
                var notes = BmsParser.ParseBmsText(chart);
                int distinct = notes.Select(n => (n.Tick, n.Lane, n.IsLeft, Kind(n.Type))).Distinct().Count();
                return distinct == notes.Count ? null : $"#{i} 겹침 {notes.Count - distinct}개\n{chart}";
            });
            Assert.True(failures.Count == 0, string.Join("\n----\n", failures));
        }

        private static string Kind(NoteType type) => type == NoteType.Hold ? "Touch" : type.ToString();

        [Theory]
        [InlineData(0f, 0)]
        [InlineData(1f, 1)]
        [InlineData(1.4f, 1)]
        [InlineData(1.5f, 2)]    // 1번 마디 길이 0.5
        [InlineData(3.2f, 4)]    // 3번 마디 길이 0
        public void MeasureOf_UsesMeasureLengths(float tick, int expected)
        {
            float[] starts = BmsParser.BuildMeasureStartTicks(new Dictionary<int, float> { { 1, 0.5f }, { 3, 0f } }, 10);
            Assert.Equal(expected, BmsParser.MeasureOf(tick, starts));
            Assert.Equal((int)tick, BmsParser.MeasureOf(tick, null));
        }
    }
}
