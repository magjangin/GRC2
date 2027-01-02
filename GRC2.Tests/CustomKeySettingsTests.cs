using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    public class CustomKeySettingsTests
    {
        [Theory]
        [InlineData("켬", true)]
        [InlineData("사용", true)]
        [InlineData("활성", true)]
        [InlineData("예", true)]
        [InlineData("开", true)]
        [InlineData("启用", true)]
        [InlineData("有効", true)]
        [InlineData("t", true)]
        [InlineData("끔", false)]
        [InlineData("사용안함", false)]
        [InlineData("사용 안 함", false)]
        [InlineData("미사용", false)]
        [InlineData("아니오", false)]
        [InlineData("关", false)]
        [InlineData("禁用", false)]
        [InlineData("無効", false)]
        [InlineData("f", false)]
        public void ParseBool_AcceptsWordsTheOtherModsAccept(string raw, bool expected)
            => Assert.Equal(expected, CustomKeySettings.ParseBool(raw, fallback: !expected));

        [Theory]
        [InlineData("AutoPlay: 1")]
        [InlineData("AutoPlay＝1")]
        [InlineData("AutoPlay：1 // 메모")]
        public void ParseLines_AcceptsColonAndFullWidthSeparators(string line)
            => Assert.Equal("1", CustomKeySettings.ParseLines(line, out _)["AutoPlay"]);

        [Theory]
        [InlineData("true", true)]
        [InlineData("트루", true)]
        [InlineData("참", true)]
        [InlineData("켜기", true)]
        [InlineData("켜짐", true)]
        [InlineData("활성화", true)]
        [InlineData("on", true)]
        [InlineData("ON", true)]
        [InlineData("1", true)]
        [InlineData("enable", true)]
        [InlineData("ENABLED", true)]
        [InlineData("y", true)]
        [InlineData("yes", true)]
        [InlineData("false", false)]
        [InlineData("폴스", false)]
        [InlineData("거짓", false)]
        [InlineData("비활성화", false)]
        [InlineData("끄기", false)]
        [InlineData("꺼짐", false)]
        [InlineData("off", false)]
        [InlineData("OFF", false)]
        [InlineData("0", false)]
        [InlineData("disable", false)]
        [InlineData("DISABLED", false)]
        [InlineData("n", false)]
        [InlineData("no", false)]
        public void ParseBool_SupportsExtendedKeywords(string valueRaw, bool expected)
        {
            // Act
            bool result = CustomKeySettings.ParseBool(valueRaw, fallback: !expected);

            // Assert
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("모름", true)]
        [InlineData("maybe", false)]
        [InlineData("2", true)]
        public void ParseBool_UnknownValueReturnsFallback(string valueRaw, bool fallback)
        {
            Assert.Equal(fallback, CustomKeySettings.ParseBool(valueRaw, fallback));
        }

        [Theory]
        [InlineData("a=1\r\nb=2", "\r\n")]
        [InlineData("a=1\nb=2", "\n")]
        public void DetectNewline_PreservesCrlfAndLf(string text, string expected)
        {
            Assert.Equal(expected, CustomKeySettings.DetectNewline(text));
        }

        [Fact]
        public void DetectNewline_EmptyReturnsEnvironmentNewLine()
        {
            Assert.Equal(System.Environment.NewLine, CustomKeySettings.DetectNewline(string.Empty));
        }

        [Fact]
        public void NormalizeNumberText_NormalizesFullWidthAndDecimalComma()
        {
            Assert.Equal("1.5", CustomKeySettings.NormalizeNumberText("１．５"));
            Assert.Equal("-2.5", CustomKeySettings.NormalizeNumberText("－２．５"));
            Assert.Equal("1.5", CustomKeySettings.NormalizeNumberText("1,5"));
            Assert.Equal("1.5", CustomKeySettings.NormalizeNumberText("1.5"));
        }

        [Fact]
        public void StripInlineComment_StripsAfterWhitespaceOnly()
        {
            Assert.Equal("1", CustomKeySettings.StripInlineComment("1 # 주석"));
            Assert.Equal("1", CustomKeySettings.StripInlineComment("1 // 주석"));
            Assert.Equal("1#x", CustomKeySettings.StripInlineComment("1#x"));
        }
    }
}
