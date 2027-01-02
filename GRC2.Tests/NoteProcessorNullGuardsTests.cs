using System.Collections.Generic;
using GRC2.Converters;
using GRC2.Parsers;
using GRC2.Processors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 135차 감사(2026-12-16, v0.10.4): HoldNoteProcessor 빈 홀드 조기 반환, FairyNoteProcessor null 가드, NoteProcessorHelper 허용 오차 검증.
    /// </summary>
    public class NoteProcessorNullGuardsTests
    {
        [Fact]
        public void NoteProcessorHelper_CalculateTimeTolerance_HandlesInvalidBpmAndBounds()
        {
            Assert.Equal(0.05f, NoteProcessorHelper.CalculateTimeTolerance(0f), 5);
            Assert.Equal(0.05f, NoteProcessorHelper.CalculateTimeTolerance(-120f), 5);
            Assert.Equal(0.05f, NoteProcessorHelper.CalculateTimeTolerance(float.NaN), 5);
            Assert.Equal(0.05f, NoteProcessorHelper.CalculateTimeTolerance(float.PositiveInfinity), 5);
            Assert.Equal(0.02f, NoteProcessorHelper.CalculateTimeTolerance(10000f), 5);
            Assert.Equal(0.15f, NoteProcessorHelper.CalculateTimeTolerance(10f), 5);
        }

        [Fact]
        public void ChartConversionProbe_TouchOnlyChart_ConvertsCleanlyWithHoldEarlyReturn()
        {
            var probe = ChartConversionProbe.Run("#BPM 120\n#00111:0101\n#00214:0100\n");
            Assert.True(probe.Converted);
            Assert.Equal(3, probe.NoteCount);
            Assert.Empty(probe.Violations);
        }

        [Fact]
        public void MatchHoldNotes_NullOrEmpty_DoesNotThrow()
        {
            Assert.Null(Record.Exception(() => HoldNoteProcessor.MatchHoldNotes(null)));
            Assert.Null(Record.Exception(() => HoldNoteProcessor.MatchHoldNotes(new List<BmsNote>())));
        }

        [Fact]
        public void MatchAndReconcileFairyNotes_NullOrEmpty_DoesNotThrow()
        {
            Assert.Null(Record.Exception(() => FairyNoteProcessor.MatchFairyNotes(null)));
            Assert.Null(Record.Exception(() => FairyNoteProcessor.ReconcileFairyNotes(null)));
            Assert.Null(Record.Exception(() => FairyNoteProcessor.MatchFairyNotes(new List<BmsNote>())));
            Assert.Null(Record.Exception(() => FairyNoteProcessor.ReconcileFairyNotes(new List<BmsNote>())));
        }
    }
}
