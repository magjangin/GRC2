using System.Linq;
using System.Reflection;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>36차 감사(2026-12-07, v0.9.15): 설정 파일의 줄 끝 주석·중복 키·빠진 키 안내(H3b).</summary>
    public class SettingsCommentsAndDuplicatesTests
    {
        static SettingsCommentsAndDuplicatesTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        [Theory]
        [InlineData("1 # 켜기", "1")]
        [InlineData("0\t// off", "0")]
        [InlineData("1.25   # 폭", "1.25")]
        [InlineData(" # 비움", "")]
        [InlineData("1#붙음", "1#붙음")]
        [InlineData("#1", "#1")]
        [InlineData("  yes  ", "yes")]
        [InlineData("", "")]
        public void StripInlineComment_RemovesTrailingCommentAfterWhitespace(string raw, string expected)
        {
            Assert.Equal(expected, CustomKeySettings.StripInlineComment(raw));
        }

        /// <summary>줄 끝 주석이 붙은 값도 읽힙니다. 예전에는 "1 # 켜기" 전체가 알 수 없는 값이 되어 기본값으로 돌아갔습니다.</summary>
        [Fact]
        public void ParseLines_ReadsValuesWithInlineComments()
        {
            var values = CustomKeySettings.ParseLines(string.Join("\n",
                "# 주석 줄",
                "// 이것도 주석",
                "AutoPlay=1 # 켜기",
                "noteswayamplitude = 35 // 폭",
                "BlockSave=0",
                "잘못된 줄"), out var duplicates);

            Assert.Equal("1", values["AutoPlay"]);
            Assert.Equal("35", values["NoteSwayAmplitude"]);
            Assert.Equal("0", values["blocksave"]);
            Assert.Equal(3, values.Count);
            Assert.Empty(duplicates);
            Assert.True(CustomKeySettings.ParseBool(values, "AutoPlay", false));
        }

        /// <summary>같은 키가 여러 번 있으면 마지막 값을 쓰고, 중복 키는 대소문자와 무관하게 한 번만 알립니다.</summary>
        [Fact]
        public void ParseLines_DuplicateKeys_LastWinsAndReportedOnce()
        {
            var values = CustomKeySettings.ParseLines("AutoPlay=1\nautoplay=0\nAUTOPLAY=1\nBlockSave=1", out var duplicates);

            Assert.Equal("1", values["AutoPlay"]);
            Assert.Equal(new[] { "autoplay" }, duplicates.ToArray());
        }

        /// <summary>빠진 키는 새 설정 파일 순서로 돌려줍니다(옛 버전이 만든 파일 안내용).</summary>
        [Fact]
        public void FindMissingKeys_ListsKnownKeysInFileOrder()
        {
            var values = CustomKeySettings.ParseLines("AutoPlay=0\nVerboseLog=1", out _);

            var missing = CustomKeySettings.FindMissingKeys(values);

            Assert.Equal(CustomKeySettings.KnownKeyOrder.Length - 2, missing.Count);
            Assert.DoesNotContain("AutoPlay", missing);
            Assert.DoesNotContain("VerboseLog", missing);
            Assert.Equal("AllPerfect", missing[0]);
        }

        /// <summary>
        /// 새로 만드는 설정 파일(DefaultLines)이 아는 키를 모두 한 번씩 담고, 그 값이 그대로 읽혀야 합니다.
        /// 새 키를 KnownKeyOrder에만 넣고 템플릿에 빠뜨리면(또는 반대로) 여기서 실패합니다.
        /// </summary>
        [Fact]
        public void DefaultTemplate_CoversEveryKnownKeyOnce()
        {
            var field = typeof(CustomKeySettings).GetField("DefaultLines", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            var lines = (string[])field.GetValue(null);

            var values = CustomKeySettings.ParseLines(string.Join("\n", lines), out var duplicates);

            Assert.Empty(duplicates);
            Assert.Empty(CustomKeySettings.FindMissingKeys(values));
            Assert.Equal(CustomKeySettings.KnownKeyOrder.Length, values.Count);
            Assert.Equal(CustomKeySettings.KnownKeyOrder.Length,
                CustomKeySettings.KnownKeyOrder.Distinct(System.StringComparer.OrdinalIgnoreCase).Count());
        }

        /// <summary>사용자 설명서가 줄 끝 주석과 빠진 키 동작을 설명합니다.</summary>
        [Fact]
        public void Readme_DocumentsInlineCommentsAndMissingKeys()
        {
            string readme = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "README.md"));

            Assert.Contains("H3b", readme);
            Assert.Contains("줄 끝 주석", readme);
        }
    }
}
