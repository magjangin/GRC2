using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>33차 감사(2026-12-06, v0.9.12): 롱노트 채널(LNTYPE 1)을 홀드로(E8).</summary>
    public class BmsLongNoteChannelHoldsTests
    {
        static BmsLongNoteChannelHoldsTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        [Theory]
        [InlineData(51, true)]
        [InlineData(52, true)]
        [InlineData(54, true)]
        [InlineData(55, true)]
        [InlineData(56, true)]
        [InlineData(58, true)]
        [InlineData(53, false)]
        [InlineData(57, false)]
        [InlineData(59, false)]
        [InlineData(61, false)]
        [InlineData(11, false)]
        [InlineData(16, false)]
        public void IsLaneLongNoteChannel_IsLaneChannelPlusForty(int channel, bool expected)
        {
            Assert.Equal(expected, BmsLongNoteChannels.IsLaneLongNoteChannel(channel));
        }

        [Theory]
        [InlineData(null, 1)]
        [InlineData("#LNTYPE 1", 1)]
        [InlineData("#LNTYPE 2", 2)]
        [InlineData("#lntype\t2", 2)]
        [InlineData("#LNTYPE: 2", 2)]
        [InlineData("#LNTYPE x", 1)]
        [InlineData("#LNTYPEX 2", 1)]
        public void DetectLnType_ReadsHeader_DefaultsToOne(string header, int expected)
        {
            var lines = header == null ? new[] { "#BPM 120" } : new[] { "#BPM 120", header };
            Assert.Equal(expected, BmsLongNoteChannels.DetectLnType(lines));
        }

        [Theory]
        [InlineData("  #LNTYPE 2", true, 2)]
        [InlineData("\t#lntype: 1", true, 1)]
        [InlineData("#LNTYPE 0", true, 1)]
        [InlineData("#LNTYPE abc", true, 1)]
        [InlineData("#LNTYPEX 2", false, 1)]
        [InlineData("#BPM 120", false, 1)]
        public void TryReadLnType_ParsesHeaderOrReturnsFalse(string line, bool expectedFound, int expectedLnType)
        {
            Assert.Equal(expectedFound, BmsLongNoteChannels.TryReadLnType(line, out int lnType));
            Assert.Equal(expectedLnType, lnType);
        }

        /// <summary>
        /// 롱노트 채널 56의 두 칸(0마디 시작, 1마디 끝)이 왼쪽 레인 1의 홀드 한 개가 됩니다. 마디를 넘는 짝도 시간순으로 맞고,
        /// 시간(BPM 120, 한 마디 2초)과 길이(2초)도 레인 채널 02/19로 쓴 것과 같습니다.
        /// </summary>
        [Fact]
        public void LongNoteChannel_PairBecomesHold_SameAsLaneChannelHold()
        {
            var fromLn = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNTYPE 1",
                "#00156:AA",
                "#00056:AA"));
            var fromLane = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00016:02",
                "#00116:19"));

            Assert.Equal(2, fromLn.Count);
            Assert.Equal(Describe(fromLane), Describe(fromLn));
            var start = fromLn.Single(n => n.Type == NoteType.Hold);
            Assert.Same(fromLn.Single(n => n.Type == NoteType.HoldEnd), start.EndNote);
            Assert.Equal(0f, start.Time, 3);
            Assert.Equal(2f, start.Duration, 3);
        }

        /// <summary>한 마디 안의 여러 짝: 시간순으로 (1,2), (3,4)가 홀드가 됩니다. 마디 길이 배율(채널 02)도 레인 채널과 같이 반영합니다.</summary>
        [Fact]
        public void LongNoteChannel_MultiplePairs_RespectMeasureLength()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00002:0.5",
                "#00051:01010101",
                "#00111:01"));

            var holds = notes.Where(n => n.Type == NoteType.Hold).OrderBy(n => n.Tick).ToList();
            Assert.Equal(2, holds.Count);
            Assert.Equal(new[] { 0f, 0.25f }, holds.Select(h => h.Tick).ToArray());
            Assert.All(holds, h => Assert.Equal(11, h.Channel));
            Assert.All(holds, h => Assert.NotNull(h.EndNote));
            // 마디 0 길이 0.5 → 마디 1은 tick 0.5에서 시작
            Assert.Equal(0.5f, notes.Single(n => n.Type == NoteType.Touch).Tick, 4);
        }

        /// <summary>시작이 페어리 값(11~18)이고 끝이 페어리 끝(1A/1B)이면 페어리 짝이 됩니다(방향·회전 유지).</summary>
        [Fact]
        public void LongNoteChannel_FairyValues_BecomeFairyPair()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00054:131B"));

            var start = notes.Single(n => n.Type == NoteType.Fairy);
            var end = notes.Single(n => n.Type == NoteType.FairyEnd);
            Assert.Equal(NoteDirection.Up, start.Direction);
            Assert.Equal(NoteDirection.Right, end.Direction);
            Assert.False(start.IsLeft);
            Assert.Equal(0, start.Lane);
        }

        /// <summary>끝 없는 마지막 시작은 홀드가 되면 곡 주입 전체가 취소되므로 일반 노트로 둡니다.</summary>
        [Fact]
        public void LongNoteChannel_UnpairedStart_BecomesTouch()
        {
            var collector = new BmsLongNoteChannels.Collector();
            collector.AddLine(52, "010101", 2, 0f, 1f);

            var notes = collector.BuildNotes(120f, out int pairs, out int unpaired);

            Assert.Equal(1, pairs);
            Assert.Equal(1, unpaired);
            Assert.Equal(new[] { NoteType.Hold, NoteType.HoldEnd, NoteType.Touch }, notes.Select(n => n.Type).ToArray());
            Assert.All(notes, n => Assert.Equal(120f, n.BaseBpm));
        }

        /// <summary>LNTYPE 2는 바꾸지 않습니다(버리고 경고). 레인이 없는 롱노트 채널(53)도 그대로 버립니다.</summary>
        [Fact]
        public void LnType2_AndLanelessLongNoteChannel_AreNotConverted()
        {
            var lnType2 = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNTYPE 2",
                "#00051:0101",
                "#00011:01"));
            var laneless = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00053:0101",
                "#00011:01"));

            Assert.Single(lnType2);
            Assert.Single(laneless);
        }

        /// <summary>BMS 작성 가이드가 롱노트 채널 지원을 설명합니다.</summary>
        [Fact]
        public void ChartGuide_DocumentsLongNoteChannels()
        {
            string guide = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "bms", "BMS_파싱_및_변환_로직_가이드.md"));

            Assert.Contains("E8", guide);
            Assert.Contains("LNTYPE 1", guide);
        }

        /// <summary>
        /// 두 차트를 여러 스레드에서 동시에 변환해도 결과가 혼자 변환한 것과 같습니다(F4). 예전에는 <c>NoteCreateDataBuilder</c>의
        /// 정적 조회 캐시를 스레드끼리 지우고 바꿔, 병렬로 도는 골든 테스트가 가끔 "변환 취소(null)"로 실패했습니다.
        /// </summary>
        [Fact]
        public async System.Threading.Tasks.Task Conversion_IsIsolatedPerThread()
        {
            // 페어리 시작마다 조회 캐시를 씁니다(FairyNoteProcessor.BuildFairyStartLookup). 페어리가 많을수록 경쟁 구간이 넓어집니다.
            string chartA = FairyHeavyChart(150, 48);
            string chartB = FairyHeavyChart(97, 40);
            string expectedA = GRC2.Converters.ChartConversionProbe.Run(chartA).Fingerprint;
            string expectedB = GRC2.Converters.ChartConversionProbe.Run(chartB).Fingerprint;
            Assert.DoesNotContain("notes=0 ", expectedA);
            Assert.DoesNotContain("notes=0 ", expectedB);

            var mismatches = new System.Collections.Concurrent.ConcurrentBag<string>();
            // 공유 Dictionary를 여러 스레드가 동시에 쓰면 내부가 깨져 무한 루프에 빠질 수 있습니다(수정 전 코드로 실제로 멈췄음).
            // 테스트 실행 전체가 멈추지 않도록 제한 시간 안에 끝나는지도 확인합니다.
            var run = System.Threading.Tasks.Task.Run(() =>
                System.Threading.Tasks.Parallel.For(0, 400, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
                {
                    bool useA = i % 2 == 0;
                    // 스레드마다 따로 파싱합니다(같은 노트 목록을 공유하지 않음). 남는 공유 상태는 정적 필드뿐입니다.
                    string actual = GRC2.Converters.ChartConversionProbe.Run(useA ? chartA : chartB).Fingerprint;
                    if (actual != (useA ? expectedA : expectedB))
                        mismatches.Add(actual);
                }));

            var finished = await System.Threading.Tasks.Task.WhenAny(run, System.Threading.Tasks.Task.Delay(System.TimeSpan.FromSeconds(120)));
            Assert.True(ReferenceEquals(finished, run), "병렬 변환이 120초 안에 끝나지 않았습니다(공유 정적 상태 경쟁 의심).");
            await run;
            Assert.Empty(mismatches);
        }

        /// <summary>변환 캐시처럼 한 번의 변환 동안만 쓰는 정적 필드는 [ThreadStatic]이어야 합니다(F4 재발 방지).</summary>
        [Fact]
        public void NoteCreateDataBuilder_MutableStatics_AreThreadStatic()
        {
            var fields = typeof(GRC2.Builders.NoteCreateDataBuilder).GetFields(
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            var mutable = fields.Where(f => !f.IsInitOnly && !f.IsLiteral).ToList();

            Assert.NotEmpty(mutable);
            Assert.All(mutable, f => Assert.True(f.IsDefined(typeof(System.ThreadStaticAttribute), false), f.Name + "에 [ThreadStatic]이 없습니다."));
        }

        private static string FairyHeavyChart(int bpm, int measures)
        {
            var lines = new System.Collections.Generic.List<string> { "#BPM " + bpm.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            for (int m = 0; m < measures; m++)
            {
                string measure = m.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
                lines.Add("#" + measure + "14:13001A00");
                lines.Add("#" + measure + "12:150000001B000000");
                lines.Add("#" + measure + "16:0200190000000000");
                lines.Add("#" + measure + "11:01010101");
            }
            return string.Join("\n", lines);
        }

        private static string Describe(System.Collections.Generic.List<BmsNote> notes) =>
            string.Join(";", notes.OrderBy(n => n.Tick).Select(n =>
                $"{n.Channel}/{n.Lane}/{n.IsLeft}/{n.Type}/{n.Tick:F4}/{n.Time:F4}/{n.Duration:F4}"));
    }
}
