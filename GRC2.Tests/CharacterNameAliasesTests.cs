using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>23차 감사(2026-12-06, v0.9.2): 캐릭터 별칭·숫자 거부(R20).</summary>
    public class CharacterNameAliasesTests
    {
        [Theory]
        [InlineData("로로", "Roro")]
        [InlineData("ロロ", "Roro")]
        [InlineData("모르포", "Morpho")]
        [InlineData("モルフォ", "Morpho")]
        [InlineData("ルクシア", "Luxair")]
        [InlineData(" 로로 ", "Roro")]
        public void CharacterNames_MapKoreanAndJapaneseNames(string raw, string expected)
        {
            Assert.Equal(expected, CharacterNames.Normalize(raw));
        }

        [Theory]
        [InlineData("7", true)]
        [InlineData(" -1 ", true)]
        [InlineData("+2", true)]
        [InlineData("0", true)]
        [InlineData("Roro", false)]
        [InlineData("1a", false)]
        [InlineData("-", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void CharacterNames_IsNumericToken(string raw, bool expected)
        {
            Assert.Equal(expected, CharacterNames.IsNumericToken(raw));
        }
    }
}
