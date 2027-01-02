using System.Collections.Generic;
using System.Linq;
using GRC2.Converters;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>109차 감사(2026-12-12, v0.9.88): 같은 위치에 겹친 정지는 뒤의 것만 쓰고(E11), 읽지 못한 마디 길이를 알림.</summary>
    public class BmsOverlappingStopsTests
    {
        // BPM 120에서 #STOP 192 = 4박 = 2초, 96 = 1초.
        private const string Head = "#BPM 120\n#STOP01 192\n#STOP02 96\n#STOP03 0\n#00111:01\n#00311:01\n";

        private static float LastNoteTime(string extra) => BmsParser.ParseBmsText(Head + extra).Last().Time;

        [Theory]
        [InlineData("", 6f)]                                        // 정지 없음: 3마디 x 2초
        [InlineData("#00109:01", 8f)]
        [InlineData("#00109:01\n#00109:01", 8f)]                    // 같은 줄 두 번: 예전에는 10초
        [InlineData("#00109:01\n#00109:02", 7f)]                    // 뒤에 적힌 정지
        [InlineData("#00109:0001\n#00109:00000100", 8f)]            // 나눈 수가 달라도 같은 위치
        [InlineData("#00109:0100\n#00109:0002", 9f)]                // 다른 위치는 둘 다
        [InlineData("#00109:01\n#00109:03", 6f)]                    // 뒤에 적힌 정지 길이가 0
        [InlineData("#00109:01\n#00109:00", 8f)]                    // 00은 빈칸
        public void OverlappingStops_UseTheLaterOne(string extra, float expected)
        {
            Assert.Equal(expected, LastNoteTime(extra), 3);
        }

        [Fact]
        public void Build_ReportsOverriddenAndUndefinedStops()
        {
            string[] lines = (Head + "#00109:0101\n#00109:0200\n#00209:03\n#00209:0X").Split('\n');
            var stops = BmsStops.Build(lines, (measure, position) => measure + position, _ => 0.5f);
            Assert.Equal(2, stops.Count);             // 마디 1의 96과 192. 길이 0인 정지는 세지 않음
            Assert.Equal(3f, stops.TotalSeconds, 3);
            Assert.Equal(1, stops.Overridden);
            Assert.Equal(1, stops.UndefinedReferences);  // 0X만. 길이 0으로 정의한 03은 정의된 것
        }

        [Fact]
        public void MeasureLengths_ReportUnreadableLines()
        {
            var rejected = new List<string>();
            var lengths = BmsParser.CollectMeasureLengths(
                new[] { "#00102:0.75", "#00202:0,75", "#00302:0", " #00402:-1 ", "#00502:", "#00602:1.5", "#00702:NaN", "#00111:01" }, rejected);
            Assert.Equal(new[] { 1, 6 }, lengths.Keys.OrderBy(k => k));
            Assert.Equal(new[] { "#00202:0,75", "#00302:0", "#00402:-1", "#00702:NaN" }, rejected);
        }

        /// <summary>정지·BPM 변화·마디 길이 줄까지 통째로 두 번 적어도 한 번 적은 차트와 같습니다(뒤에 적힌 같은 값이 앞을 덮음).</summary>
        [Fact]
        public void WholeChartWrittenTwice_ConvertsTheSame()
        {
            const string body = "#00102:0.75\n#00108:0001\n#00109:00010002\n#00111:02001900\n#00203:78B4\n#00214:0103\n#00312:11\n#00412:1A";
            const string head = "#BPM 150\n#BPM01 90\n#STOP01 48\n#STOP02 24\n";
            Assert.Equal(ChartConversionProbe.Run(head + body).Fingerprint, ChartConversionProbe.Run(head + body + "\n" + body).Fingerprint);
        }
    }
}
