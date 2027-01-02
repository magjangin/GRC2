using System;
using System.Collections.Generic;
using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 123차 감사(2026-12-12, v0.9.102): 정상 차트에 이상한 줄 하나를 끼워 넣는 무작위 점검으로 찾은 것(알려진_문제 E13).
    /// <c>#00102:0101…01</c>(약 1e38배 마디)처럼 큰 마디 길이는 그 뒤 노트의 시각을 무한대로 넘겨, 노트가 게임에 <c>int.MaxValue</c> 샘플로 들어갔습니다.
    /// </summary>
    public class BmsOversizedValuesTests
    {
        private const string BaseChart =
            "#BPM 150\n#WAV01 a.wav\n#BPM01 200\n#STOP01 96\n#00111:01000100\n#00112:02001900\n#00214:110000001A\n" +
            "#00308:0001\n#00309:0100\n#00402:0.75\n#00511:0101\n";

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        [Fact]
        public void HugeMeasureLength_FromFuzz_KeepsEveryNoteFinite()
        {
            var notes = BmsParser.ParseBmsText("#BPM 120\n#00102:0101010101010101010101010101010101010101\n#00111:01\n#00211:01\n#00311:01", "e13");
            Assert.Equal(3, notes.Count);
            Assert.All(notes, n => Assert.True(Finite(n.Time), "시각이 무한대입니다: " + n.Time));
        }

        /// <summary>1000까지는 그대로, 넘으면 1로 읽습니다. 120 BPM 마디 하나는 2초입니다.</summary>
        [Theory]
        [InlineData("1000", 2002f)]
        [InlineData("1001", 4f)]
        [InlineData("0.5", 3f)]
        public void MeasureLength_UpTo1000(string length, float expectedSeconds)
        {
            var notes = BmsParser.ParseBmsText("#BPM 120\n#00102:" + length + "\n#00211:01", "e13");
            Assert.Equal(expectedSeconds, Assert.Single(notes).Time, 2);
        }

        /// <summary>마지막 안전망: 그래도 시각이 넘친 노트는 빼고 나머지는 살립니다(1e-36 BPM은 마디 하나가 2.4e38초).</summary>
        [Fact]
        public void OverflowingTimes_AreDropped_RestKept()
        {
            var notes = BmsParser.ParseBmsText("#BPM 0.000000000000000000000000000000000001\n#00111:01\n#00211:01", "e13");
            var note = Assert.Single(notes);
            Assert.True(Finite(note.Time));
        }

        /// <summary>
        /// 무작위 점검(짧게): 이상한 줄 하나로 차트 전체가 비거나(파서 예외) 시각이 넘친 노트가 나오지 않습니다.
        /// 123차에 3만 번 돌려 위 사례 하나만 나왔고, 여기서는 시드를 고정해 2천 번만 돌립니다(게임 Mono에서도 돎).
        /// </summary>
        [Fact]
        public void OneOddLine_NeverEmptiesChart_OrOverflowsTime()
        {
            string[] heads = { "#BPM", "#BPM01", "#BPMZZ", "#STOP", "#STOP01", "#LNTYPE", "#WAV", "#WAV001", "#TITLE", "#ARTIST",
                "#00102:", "#00103:", "#00108:", "#00109:", "#00111:", "#00151:", "#99911:", "#00001:", "#000", "#", "//", "#99902:" };
            string[] values = { "", " ", "0", "-1", "1e40", "NaN", "Infinity", "00", "ZZ", "FF", "1.5.3", ":", "０１", "٠١", "\t1", "01 02",
                "0101010101010101010101010101010101010101", "99999999999", "2147483648", "1e-45", "가", "0G", "1e-30", "1e30", "3.4e38", "1001", "0.0001" };
            int baseline = BmsParser.ParseBmsText(BaseChart, "base").Count;
            Assert.True(baseline > 0);

            var random = new Random(123);
            var problems = new List<string>();
            for (int n = 0; n < 2000; n++)
            {
                string head = heads[random.Next(heads.Length)];
                string separator = head.EndsWith(":", StringComparison.Ordinal) ? "" : (random.Next(2) == 0 ? " " : ":");
                string line = head + separator + values[random.Next(values.Length)];
                var lines = new List<string>(BaseChart.Split('\n'));
                lines.Insert(random.Next(lines.Count + 1), line);

                var notes = BmsParser.ParseBmsText(string.Join("\n", lines), "fuzz");
                if (notes.Count == 0 || notes.Any(x => !Finite(x.Time) || x.Time < 0f || !Finite(x.Duration)))
                    problems.Add(line);
            }
            Assert.True(problems.Count == 0, string.Join(" | ", problems.Distinct().Take(5)));
        }
    }
}
