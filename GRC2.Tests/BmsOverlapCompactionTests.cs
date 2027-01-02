using System.Collections.Generic;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 133차 감사(2026-12-16, v0.10.2): BmsOverlaps 널·범위 밖 레인 방어·제자리 압축 및 BmsNoteDataParser 단일 조회 최적화.
    /// </summary>
    public class BmsOverlapCompactionTests
    {
        [Fact]
        public void BmsOverlaps_NullOrEmptyList_ReturnsZeroWithoutThrowing()
        {
            Assert.Equal(0, BmsOverlaps.Remove(null, out var firstNull));
            Assert.Null(firstNull);

            var empty = new List<BmsNote>();
            Assert.Equal(0, BmsOverlaps.Remove(empty, out var firstEmpty));
            Assert.Null(firstEmpty);
        }

        [Fact]
        public void BmsOverlaps_OutOfRangeLane_DoesNotWrapBitmaskAndCollideWithValidLane()
        {
            var notes = new List<BmsNote>
            {
                new BmsNote { Tick = 1f, Lane = 0, IsLeft = true, Type = NoteType.Touch },
                new BmsNote { Tick = 1f, Lane = 99, IsLeft = true, Type = NoteType.Touch }
            };

            int removed = BmsOverlaps.Remove(notes, out var first);
            Assert.Equal(0, removed);
            Assert.Null(first);
            Assert.Equal(2, notes.Count);
        }

        [Fact]
        public void BmsOverlaps_InPlaceCompaction_PreservesLaterDuplicateAndOrder()
        {
            var early = new BmsNote { Tick = 1f, Lane = 1, IsLeft = true, Type = NoteType.Touch, Channel = 11 };
            var later = new BmsNote { Tick = 1f, Lane = 1, IsLeft = true, Type = NoteType.Hold, Channel = 11 };
            var other = new BmsNote { Tick = 2f, Lane = 2, IsLeft = false, Type = NoteType.Flick, Channel = 18 };
            var notes = new List<BmsNote> { early, later, other };

            int removed = BmsOverlaps.Remove(notes, out var first);
            Assert.Equal(1, removed);
            Assert.Same(early, first);
            Assert.Equal(2, notes.Count);
            Assert.Same(later, notes[0]);
            Assert.Same(other, notes[1]);
        }

        [Fact]
        public void BmsNoteDataParser_EmptyOrUnmappedChannel_ReturnsEmpty()
        {
            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 99, "0101"));
            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 11, ""));
            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 11, "   "));
        }
    }
}
