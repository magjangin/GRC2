using System.Collections.Generic;
using GRC2.Converters;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 134차 감사(2026-12-16, v0.10.3): BmsNoteConverter 후처리 제자리 압축·오버플로우 방어 및 FindMissingEndNotes 빠른 경로.
    /// </summary>
    public class ConversionPostProcessingTests
    {
        [Fact]
        public void FindMissingEndNotes_WhenEndNotesEmpty_ReturnsAllNonNullStarts()
        {
            var s1 = new BmsNote { Type = NoteType.Hold, Time = 1f, Duration = 1f, Lane = 0, IsLeft = true };
            var s2 = new BmsNote { Type = NoteType.Hold, Time = 3f, Duration = 1f, Lane = 1, IsLeft = false };
            var starts = new List<BmsNote> { s1, null, s2 };

            var missingFromNull = BmsNoteConverter.FindMissingEndNotes(starts, null);
            Assert.Equal(2, missingFromNull.Count);
            Assert.Same(s1, missingFromNull[0]);
            Assert.Same(s2, missingFromNull[1]);

            var missingFromEmpty = BmsNoteConverter.FindMissingEndNotes(starts, new List<BmsNote>());
            Assert.Equal(2, missingFromEmpty.Count);
        }

        [Fact]
        public void BmsPostProcessingSmokeHelper_StillProducesExpectedFlagsAndOrder()
        {
            var result = BmsPostProcessingSmokeHelper.RunSamplePostProcessing();
            Assert.Equal(new[] { 10000, 10000, 20000 }, result.SortedSamples);
            Assert.True(result.LastNoteMarked);
            Assert.False(result.FirstNoteMarkedLast);
            Assert.True(result.SimultaneousLinked);
            Assert.True(result.NearFlickFlagged);
        }

        [Fact]
        public void OrderForConversion_NullOrEmpty_ReturnsEmpty()
        {
            Assert.Empty(BmsNoteConverter.OrderForConversion(null));
            Assert.Empty(BmsNoteConverter.OrderForConversion(new List<BmsNote>()));
        }

        [Fact]
        public void ChartConversionProbe_UnpairedHold_CancelsConversion()
        {
            var probe = ChartConversionProbe.Run("#BPM 120\n#00111:02\n");
            Assert.False(probe.Converted);
        }
    }
}
