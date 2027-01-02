using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>34차 감사(2026-12-07, v0.9.13): #LNOBJ(레인 채널 안의 롱노트 끝 표시)를 홀드로(E9).</summary>
    public class BmsLnObjHoldsTests
    {
        static BmsLnObjHoldsTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        [Theory]
        [InlineData("#LNOBJ ZZ", "ZZ")]
        [InlineData("#lnobj\tzz", "ZZ")]
        [InlineData("#LNOBJ: 0C", "0C")]
        [InlineData("#LNOBJ ZZ ; comment", "ZZ")]
        public void DetectValues_ReadsHeader(string header, string token)
        {
            var values = BmsLnObj.DetectValues(new[] { "#BPM 120", header }, out var rejected);

            Assert.Empty(rejected);
            Assert.Equal(new[] { BmsNoteDataParser.ParseNoteValues(token, token.Length).Single() }, values.ToArray());
        }

        [Theory]
        [InlineData("#LNOBJX ZZ")]
        [InlineData("#LNOBJ")]
        [InlineData("#LNOBJ 00")]
        [InlineData("#BPM 120")]
        public void DetectValues_IgnoresOtherLines(string header)
        {
            var values = BmsLnObj.DetectValues(new[] { header }, out var rejected);

            Assert.Empty(values);
            Assert.Empty(rejected);
        }

        /// <summary>노트 종류 표의 값(01~0A, 11~1B)은 기존 의미와 겹치므로 LNOBJ로 쓰지 않습니다.</summary>
        [Theory]
        [InlineData("01")]
        [InlineData("19")]
        [InlineData("1B")]
        public void DetectValues_RejectsMappedNoteValues(string token)
        {
            var values = BmsLnObj.DetectValues(new[] { "#LNOBJ " + token }, out var rejected);

            Assert.Empty(values);
            Assert.Equal(new[] { token }, rejected.ToArray());
        }

        [Fact]
        public void LnObj_DetectValues_SupportsTabAndTrailingToken()
        {
            var values = BmsLnObj.DetectValues(new[] { "#LNOBJ\tZZ\tcomment" }, out var rejected);

            Assert.Empty(rejected);
            Assert.Contains(BmsNoteDataParser.ParseNoteValues("ZZ", 2)[0], values);
        }

        /// <summary>01 다음의 LNOBJ 끝 칸은 레인 채널에 02/19로 쓴 홀드와 시간·길이·짝이 같습니다.</summary>
        [Fact]
        public void LnObj_AfterTouch_SameAsLaneChannelHold()
        {
            var fromLnObj = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00016:01",
                "#00116:ZZ"));
            var fromLane = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00016:02",
                "#00116:19"));

            Assert.Equal(Describe(fromLane), Describe(fromLnObj));
            var start = fromLnObj.Single(n => n.Type == NoteType.Hold);
            Assert.Same(fromLnObj.Single(n => n.Type == NoteType.HoldEnd), start.EndNote);
            Assert.Equal(2f, start.Duration, 3);
        }

        /// <summary>키음 값(종류 표에 없는 값, 일반 노트)으로 찍은 시작도 홀드가 됩니다. 에디터가 LNOBJ 차트를 저장하는 보통 모양입니다.</summary>
        [Fact]
        public void LnObj_AfterKeysoundValue_BecomesHold()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00011:0I00ZZ00"));

            Assert.Equal(new[] { NoteType.Hold, NoteType.HoldEnd }, notes.Select(n => n.Type).ToArray());
            Assert.Equal(0.5f, notes[1].Tick, 4);
            Assert.Same(notes[1], notes[0].EndNote);
        }

        /// <summary>플릭은 홀드 시작이 될 수 없어 끝 칸을 버리고 플릭은 그대로 둡니다.</summary>
        [Fact]
        public void LnObj_AfterFlick_DropsEnd()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00014:05ZZ"));

            var only = Assert.Single(notes);
            Assert.Equal(NoteType.Flick, only.Type);
        }

        /// <summary>연달은 끝 칸의 두 번째, 앞 노트가 없는 끝 칸, 다른 채널의 앞 노트는 짝이 되지 않습니다.</summary>
        [Fact]
        public void LnObj_WithoutStartInSameChannel_DropsEnd()
        {
            var doubled = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00012:01ZZZZ00"));
            var otherChannel = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00011:01000000",
                "#00012:0000ZZ00"));
            var leading = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ ZZ",
                "#00015:ZZ01"));

            Assert.Equal(new[] { NoteType.Hold, NoteType.HoldEnd }, doubled.Select(n => n.Type).ToArray());
            Assert.Equal(new[] { NoteType.Touch }, otherChannel.Select(n => n.Type).ToArray());
            Assert.Equal(new[] { NoteType.Touch }, leading.Select(n => n.Type).ToArray());
        }

        /// <summary>#LNOBJ가 없거나 쓸 수 없는 값이면 예전처럼 일반 노트입니다(기존 차트 불변).</summary>
        [Fact]
        public void WithoutUsableLnObj_ValuesStayTouch()
        {
            var noHeader = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00011:01ZZ"));
            var rejected = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#LNOBJ 01",
                "#00011:0101"));

            Assert.Equal(new[] { NoteType.Touch, NoteType.Touch }, noHeader.Select(n => n.Type).ToArray());
            Assert.Equal(new[] { NoteType.Touch, NoteType.Touch }, rejected.Select(n => n.Type).ToArray());
        }

        /// <summary>
        /// LNOBJ로 만든 홀드가 게임 노트 변환까지 위반 없이 이어집니다(끝 없는 홀드로 주입이 취소되지 않음).
        /// 0초 노트는 변환기가 더미로 거르므로(FilterZeroTimeNotes) 1마디부터 둡니다.
        /// </summary>
        [Fact]
        public void LnObj_ConvertsToGameNotesWithoutViolations()
        {
            var summary = GRC2.Converters.ChartConversionProbe.Run(string.Join("\n",
                "#BPM 150",
                "#LNOBJ ZZ",
                "#00116:0I000000ZZ000000",
                "#00114:0100ZZ00",
                "#00211:01010101"));

            Assert.True(summary.Converted);
            Assert.Empty(summary.Violations);
            Assert.True(summary.ConnectedCount == 2 && summary.NoteCount == 6, summary.Fingerprint);
        }

        /// <summary>BMS 작성 가이드가 #LNOBJ 지원을 설명합니다.</summary>
        [Fact]
        public void ChartGuide_DocumentsLnObj()
        {
            string guide = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "bms", "BMS_파싱_및_변환_로직_가이드.md"));

            Assert.Contains("E9", guide);
            Assert.Contains("#LNOBJ", guide);
        }

        private static string Describe(System.Collections.Generic.List<BmsNote> notes) =>
            string.Join(";", notes.OrderBy(n => n.Tick).Select(n =>
                $"{n.Channel}/{n.Lane}/{n.IsLeft}/{n.Type}/{n.Tick:F4}/{n.Time:F4}/{n.Duration:F4}"));
    }
}
