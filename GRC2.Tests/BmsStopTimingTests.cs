using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>27차 감사(2026-12-06, v0.9.6): #STOP 시간 반영(E5).</summary>
    public class BmsStopTimingTests
    {
        static BmsStopTimingTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>
        /// BPM 120에서 #STOP01 192(온음표 하나 = 2초)를 마디 1 시작에 두면: 정지 앞 노트(0.5마디 = 1초)와 같은 위치 노트(1마디 = 2초)는 그대로,
        /// 뒤 노트(2마디 = 4초)는 2초 늦은 6초가 됩니다.
        /// </summary>
        [Fact]
        public void Stop_DelaysOnlyLaterNotes_ByBpmScaledDuration()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#STOP01 192",
                "#00016:0001",
                "#00109:01",
                "#00116:01",
                "#00216:01"));

            Assert.Equal(new[] { 1f, 2f, 6f }, notes.Select(n => n.Time).ToArray());
        }

        /// <summary>정지 길이는 그 위치의 BPM으로 셉니다. 같은 위치의 BPM 변화가 먼저 적용됩니다(60 BPM이면 같은 192가 4초).</summary>
        [Fact]
        public void Stop_UsesBpmAtStopPosition()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#STOP01 192",
                "#00103:3C",   // 마디 1에서 BPM 60(16진 3C)
                "#00109:01",
                "#00216:01")); // 마디 2 = 2초(@120) + 4초(@60 한 마디) + 정지 4초

            Assert.Single(notes);
            Assert.Equal(10f, notes[0].Time, 3);
        }

        /// <summary>홀드가 정지를 가로지르면 길이에 정지 시간이 들어갑니다(끝 노트가 늦어지므로).</summary>
        [Fact]
        public void Stop_InsideHold_ExtendsDuration()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#STOP01 96",      // 반 마디 = 1초
                "#00116:02",       // 홀드 시작(마디 1 = 2초)
                "#00109:0001",     // 마디 1.5에 정지
                "#00216:19"));     // 홀드 끝(마디 2 = 4초 + 1초)

            var hold = notes.First(n => n.Type == NoteType.Hold);
            Assert.Equal(2f, hold.Time, 3);
            Assert.Equal(3f, hold.Duration, 3);
        }

        [Fact]
        public void Stop_UndefinedIndexIsSkipped_AndNoStopsMeansNoShift()
        {
            var withUndefined = BmsParser.ParseBmsText("#BPM 120\n#00109:01\n#00216:01");
            Assert.Equal(4f, withUndefined.Single().Time, 3);

            var stops = BmsStops.Build(new[] { "#STOP0A 48", "#00109:000A" }, (m, p) => m + p, t => 0.5f);
            Assert.Equal(1, stops.Count);
            Assert.Equal(0.5f, stops.TotalSeconds, 3);       // 48/192 마디 = 1박 = 0.5초
            Assert.Equal(0f, stops.SecondsBefore(1.5f), 3);  // 같은 위치는 밀지 않음
            Assert.Equal(0.5f, stops.SecondsBefore(1.6f), 3);
            Assert.Equal(0f, BmsStops.None.SecondsBefore(100f));
        }
    }
}
