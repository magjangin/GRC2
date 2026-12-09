using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GRC2.Converters;
using Xunit;
using Xunit.Abstractions;

namespace GRC2.Tests
{
    /// <summary>
    /// 55차 감사(2026-12-09, v0.9.34): 무작위 BMS로 파싱→변환 전체를 두들기는 퍼즈 테스트(F6).
    /// 지금까지 테스트는 사람이 고른 예시와 실제 차트 5곡(골든)뿐이라, 이상한 헤더·채널·값이 섞인 차트에서 예외나 게임에 넘기면 안 되는 상태
    /// (시각 역순·0 이하, 끝 없는 홀드·페어리, isLast 위치)가 생기는지는 몰랐습니다. 시드가 고정이라 실패는 항상 재현됩니다.
    /// </summary>
    public class AuditRound55Tests
    {
        private readonly ITestOutputHelper _output;

        static AuditRound55Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound55Tests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static readonly string[] BpmValues = { "120", "0", "-5", "1e9", "abc", "", "300.5", "0.0001", "1e-30", "NaN", "Infinity", "999999" };
        private static readonly string[] Channels =
        {
            "01", "02", "03", "08", "09", "11", "12", "13", "14", "15", "16", "17", "18", "19", "1A",
            "21", "22", "29", "51", "52", "53", "58", "59", "61", "68", "ZZ", "0G",
        };
        private static readonly string[] Values =
        {
            "00", "01", "02", "03", "04", "05", "06", "07", "08", "09", "0A", "0I",
            "11", "12", "13", "14", "15", "16", "17", "18", "19", "1A", "1B", "ZZ", "0G", "G0", "zz", "!!", "1",
        };
        private static readonly string[] MeasureLengths = { "0.5", "0", "-1", "2", "abc", "1e10", "0.0001", "1.75", "" };

        private static string Pick(Random rng, string[] values) => values[rng.Next(values.Length)];

        internal static string MakeChart(Random rng)
        {
            var sb = new StringBuilder();
            int headers = rng.Next(0, 6);
            for (int i = 0; i < headers; i++)
            {
                switch (rng.Next(9))
                {
                    case 0: sb.Append("#BPM ").Append(Pick(rng, BpmValues)); break;
                    case 1: sb.Append("#BPM").Append(Pick(rng, Values)).Append(' ').Append(Pick(rng, BpmValues)); break;
                    case 2: sb.Append("#STOP").Append(Pick(rng, Values)).Append(' ').Append(rng.Next(-10, 400)); break;
                    case 3: sb.Append("#LNOBJ ").Append(Pick(rng, Values)); break;
                    case 4: sb.Append("#LNTYPE ").Append(rng.Next(0, 3)); break;
                    case 5: sb.Append("#RANDOM ").Append(rng.Next(0, 4)).Append("\n#IF ").Append(rng.Next(0, 4)); break;
                    case 6: sb.Append("#ENDIF"); break;
                    case 7: sb.Append("#SWITCH ").Append(rng.Next(0, 3)).Append("\n#CASE ").Append(rng.Next(0, 3)).Append(rng.Next(2) == 0 ? "\n#SKIP" : "\n#DEF"); break;
                    default: sb.Append("#ENDSW"); break;
                }
                sb.Append('\n');
            }

            int lines = rng.Next(1, 40);
            for (int i = 0; i < lines; i++)
            {
                int measure = rng.Next(0, 12);
                string channel = Pick(rng, Channels);
                sb.Append('#').Append(measure.ToString("000")).Append(channel).Append(':');
                if (channel == "02")
                {
                    sb.Append(Pick(rng, MeasureLengths));
                }
                else
                {
                    int pairs = rng.Next(1, 17);
                    for (int p = 0; p < pairs; p++)
                        sb.Append(rng.Next(3) == 0 ? "00" : Pick(rng, Values));
                    if (rng.Next(10) == 0)
                        sb.Append('1'); // 홀수 자릿수
                }
                sb.Append(rng.Next(4) == 0 ? "\r\n" : "\n");
            }
            return sb.ToString();
        }

        /// <summary>시드 하나로 차트를 차례로 만듭니다. 변환은 병렬로 돌려도 차트(그리고 실패 번호)는 늘 같습니다.</summary>
        internal static string[] MakeCharts(int seed, int count)
        {
            var rng = new Random(seed);
            var charts = new string[count];
            for (int i = 0; i < count; i++)
                charts[i] = MakeChart(rng);
            return charts;
        }

        /// <summary>
        /// 차트마다 <paramref name="check"/>를 병렬로 돌리고, 실패 문구를 차트 번호순으로 앞 5개만 돌려줍니다.
        /// 한 스레드로 3000개를 돌리던 때는 이 테스트 하나(9초)가 전체 테스트 시간을 정했습니다(2026-12-09, 64차 감사, R40).
        /// 변환은 스레드마다 격리되어 있어(<c>AuditRound33Tests.Conversion_IsIsolatedPerThread</c>) 병렬로 돌려도 결과가 같고, 이것도 함께 검증됩니다.
        /// </summary>
        internal static List<string> RunParallel(string[] charts, Func<int, string, string> check)
        {
            var failures = new string[charts.Length];
            System.Threading.Tasks.Parallel.For(0, charts.Length, i =>
            {
                try
                {
                    failures[i] = check(i, charts[i]);
                }
                catch (Exception ex)
                {
                    failures[i] = $"#{i} 예외 {ex.GetType().Name}: {ex.Message}\n{charts[i]}";
                }
            });
            return failures.Where(f => f != null).Take(5).ToList();
        }

        /// <summary>무작위 차트 3000개: 예외가 나지 않고, 변환됐으면 게임에 넘기면 안 되는 상태가 없어야 합니다.</summary>
        [Fact]
        public void RandomCharts_NeverThrow_AndConvertedNotesAreValid()
        {
            int converted = 0;
            var failures = RunParallel(MakeCharts(55, 3000), (i, chart) =>
            {
                var summary = ChartConversionProbe.Run(chart);
                if (summary.Converted)
                    System.Threading.Interlocked.Increment(ref converted);
                return summary.Violations.Count > 0
                    ? $"#{i} 위반 {string.Join(" / ", summary.Violations.Take(3))}\n{chart}"
                    : null;
            });

            _output.WriteLine($"변환된 차트 {converted}개");
            Assert.True(failures.Count == 0, string.Join("\n----\n", failures));
            Assert.True(converted > 300, "퍼즈 입력이 너무 자주 변환 취소돼 검사가 약합니다: " + converted);
        }

        /// <summary>같은 노트 목록을 두 번 변환해도 결과가 같아야 합니다(SceneDetector 캐시, H5b와 같은 성질을 무작위로).</summary>
        [Fact]
        public void RandomCharts_ConvertDeterministically_FromCachedNotes()
        {
            var failures = RunParallel(MakeCharts(5502, 500), (i, chart) =>
            {
                var notes = GRC2.Parsers.BmsParser.ParseBmsText(chart);
                var first = ChartConversionProbe.RunNotes(notes);
                var second = ChartConversionProbe.RunNotes(notes);
                return first.Fingerprint == second.Fingerprint
                    ? null
                    : $"#{i} 두 번째 변환이 다름\n{first.Fingerprint}\n{second.Fingerprint}\n{chart}";
            });

            Assert.True(failures.Count == 0, string.Join("\n----\n", failures));
        }

        /// <summary>퍼즈 테스트가 처음 찾은 차트(시드 55, 2645번). 같은 레인의 페어리 끝(1A)이 뒤의 페어리 시작(18)과 짝이 됐습니다(R31).</summary>
        private const string FuzzReversedFairyChart =
            "#BPM 999999\n#LNTYPE 2\n#ENDSW\n#00653:001605061A0002020011\n#00913:001A!!130G00001B09151113061413\n" +
            "#00458:0000041413000000010812001100\n#00912:00061A070018000000!!000000\n#01102:\n#00861:0Azzzz060014\n" +
            "#01068:08140A040A030701G00702\n#00721:1A000000110700041500!!00\n";

        /// <summary>보통 BPM에서 페어리 끝(1A)이 시작(11)보다 1/192마디(약 0.01초, 허용 오차 0.05초 안) 앞에 있고 뒤에는 끝이 없는 차트.</summary>
        internal static string MakeEndJustBeforeStartChart()
        {
            var pairs = new string[192];
            for (int i = 0; i < pairs.Length; i++) pairs[i] = "00";
            pairs[95] = "1A";
            pairs[96] = "11";
            return "#BPM 120\n#00111:" + string.Concat(pairs) + "\n#00211:01\n";
        }

        [Fact]
        public void FuzzChart_FairyEndBeforeStart_IsNeverPairedOrPassedToGame()
        {
            foreach (string chart in new[] { FuzzReversedFairyChart, MakeEndJustBeforeStartChart() })
            {
                var notes = GRC2.Parsers.BmsParser.ParseBmsText(chart);
                foreach (var start in notes.Where(n => n.Type == GRC2.Parsers.NoteType.Fairy && n.EndNote != null))
                    Assert.False(GRC2.Processors.FairyNoteProcessor.EndsBeforeStart(start, start.EndNote), $"시작보다 이른 끝과 짝: {start.Time} ← {start.EndNote.Time}");

                var summary = ChartConversionProbe.RunNotes(notes);
                Assert.Empty(summary.Violations);
                // 뒤에 끝이 없으므로 짝 없는 페어리가 남아 주입이 취소돼야 합니다(예전에는 앞의 끝과 짝지어 변환됨).
                Assert.False(summary.Converted);
            }
        }

        [Fact]
        public void EndJustBeforeStart_WithLaterEnd_PairsWithTheLaterEnd()
        {
            var pairs = new string[192];
            for (int i = 0; i < pairs.Length; i++) pairs[i] = "00";
            pairs[95] = "1A";
            pairs[96] = "11";
            pairs[144] = "1A";
            var notes = GRC2.Parsers.BmsParser.ParseBmsText("#BPM 120\n#00111:" + string.Concat(pairs) + "\n");
            var start = notes.Single(n => n.Type == GRC2.Parsers.NoteType.Fairy);
            Assert.NotNull(start.EndNote);
            Assert.True(start.EndNote.Time > start.Time);

            var summary = ChartConversionProbe.RunNotes(notes);
            Assert.True(summary.Converted);
            Assert.Empty(summary.Violations);
            Assert.Equal(1, summary.ConnectedCount);
        }

        /// <summary>짝짓기를 거치지 않고 앞의 끝을 직접 이어 붙여도 변환기 마지막 방어선이 주입을 취소합니다.</summary>
        [Fact]
        public void HandLinkedReversedFairy_IsCancelledByFinalCheck()
        {
            var start = new GRC2.Parsers.BmsNote { Type = GRC2.Parsers.NoteType.Fairy, Channel = 11, Lane = 0, IsLeft = true, Tick = 1.5f, Time = 3.0f, BaseBpm = 120f, Direction = GRC2.Parsers.NoteDirection.Up };
            var end = new GRC2.Parsers.BmsNote { Type = GRC2.Parsers.NoteType.FairyEnd, Channel = 0x1A, Lane = 0, IsLeft = true, Tick = 1.49f, Time = 2.98f, BaseBpm = 120f };
            start.EndNote = end;
            end.StartNote = start;
            start.Duration = 0.005f;

            var summary = ChartConversionProbe.RunNotes(new List<GRC2.Parsers.BmsNote> { end, start });
            Assert.False(summary.Converted);
            Assert.Empty(summary.Violations);
        }

        [Fact]
        public void KnownIssues_DocumentsR31()
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R31.", text);
            Assert.Contains("EndsBeforeStart", text);
            Assert.Contains("CheckReversedConnectedNotes", text);
        }
    }
}
