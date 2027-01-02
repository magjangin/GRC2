using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 136차 감사(2026-12-16, v0.10.5): SongInfoParser 난이도 키 상수 정규화 및 BmsSummaryPrinter 예외 로깅.
    /// </summary>
    public class SongDifficultyKeysTests
    {
        [Fact]
        public void CanonicalDifficultyKey_ReturnsInternedStaticKeyReference()
        {
            Assert.Same(SongInfo.DifficultyKeys[0], SongInfoParser.CanonicalDifficultyKey("EASY"));
            Assert.Same(SongInfo.DifficultyKeys[1], SongInfoParser.CanonicalDifficultyKey("Normal"));
            Assert.Same(SongInfo.DifficultyKeys[2], SongInfoParser.CanonicalDifficultyKey("hArD"));
            Assert.Same(SongInfo.DifficultyKeys[3], SongInfoParser.CanonicalDifficultyKey("EXPERT"));
        }

        [Fact]
        public void CanonicalDifficultyKey_NullOrEmpty_ReturnsEmpty()
        {
            Assert.Equal(string.Empty, SongInfoParser.CanonicalDifficultyKey(null));
            Assert.Equal(string.Empty, SongInfoParser.CanonicalDifficultyKey(string.Empty));
        }

        [Fact]
        public void ParseText_MixedCaseDifficultyNumbers_PopulateCanonicalKeys()
        {
            var info = SongInfoParser.ParseText("EASY: 3\nNormal = 6\nHARD: 9\nEXPERT: 12\n");
            Assert.Equal(3, info.DifficultyNumbers["easy"]);
            Assert.Equal(6, info.DifficultyNumbers["normal"]);
            Assert.Equal(9, info.DifficultyNumbers["hard"]);
            Assert.Equal(12, info.DifficultyNumbers["expert"]);
        }

        [Fact]
        public void BmsSummaryPrinter_PrintParseSummary_HandlesNullAndEmptySafely()
        {
            Assert.Null(Record.Exception(() => BmsSummaryPrinter.PrintParseSummary(null, "test.bms")));
            Assert.Null(Record.Exception(() => BmsSummaryPrinter.PrintParseSummary(new System.Collections.Generic.List<BmsNote>(), "")));
        }
    }
}
