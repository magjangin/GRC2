using System.Collections.Generic;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>148차 감사에서 추가한 시험.</summary>
    public class Base36AndMusicIdAllocationTests
    {
        [Fact]
        public void FormatBase36_TwoCharFastPath_MatchesExpectedValues()
        {
            Assert.Equal("00", BmsNoteDataParser.FormatBase36(0, 2));
            Assert.Equal("01", BmsNoteDataParser.FormatBase36(1, 2));
            Assert.Equal("0I", BmsNoteDataParser.FormatBase36(18, 2));
            Assert.Equal("ZZ", BmsNoteDataParser.FormatBase36(36 * 36 - 1, 2));
        }

        [Fact]
        public void FormatBase36_WidthBoundsAndOverflow_HandledCorrectly()
        {
            Assert.Equal("-5", BmsNoteDataParser.FormatBase36(-5, 2));
            Assert.Equal("0", BmsNoteDataParser.FormatBase36(0, 0));
            Assert.Equal("0", BmsNoteDataParser.FormatBase36(0, -3));
            Assert.Equal("100", BmsNoteDataParser.FormatBase36(36 * 36, 2));
            Assert.Equal("00I", BmsNoteDataParser.FormatBase36(18, 3));
        }

        [Fact]
        public void CustomMusicIdAllocator_DeterministicTieBreak_WhenExistingIdsDuplicate()
        {
            var existing = new Dictionary<string, int>
            {
                ["song_b"] = 54,
                ["song_a"] = 54,
            };
            var result = CustomMusicIdAllocator.Allocate(
                new[] { "song_a", "song_b" }, existing, 54, 100, null);

            Assert.Equal(54, result.Assigned["song_a"]);
            Assert.Equal(55, result.Assigned["song_b"]);
            Assert.True(result.Changed);
        }

        [Fact]
        public void CustomMusicIdAllocator_NullReservedPredicate_AllocatesAllCleanly()
        {
            var result = CustomMusicIdAllocator.Allocate(
                new[] { "z_song", "a_song" }, null, 54, 100, null);

            Assert.Equal(54, result.Assigned["a_song"]);
            Assert.Equal(55, result.Assigned["z_song"]);
            Assert.Empty(result.Skipped);
        }
    }
}
