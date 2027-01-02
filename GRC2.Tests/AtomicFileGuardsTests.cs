using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 156차 감사(풀코스 5회차): AtomicFile null·빈 경로 방어 및 쓰기 실패 시 임시 파일 정리,
    /// SongInfoParser.DifficultyKeyRegex 컴파일 적용 및 모드 전체 Regex의 Compiled+CultureInvariant 고정.
    /// </summary>
    public class AtomicFileGuardsTests
    {
        [Fact]
        public void AtomicFile_WriteAllText_NullEncoding_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => AtomicFile.WriteAllText("dummy.txt", "hello", null));
        }

        [Fact]
        public void AtomicFile_ReplaceWith_EmptyArguments_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => AtomicFile.ReplaceWith("", "dest.txt"));
            Assert.Throws<ArgumentException>(() => AtomicFile.ReplaceWith("temp.txt", ""));
        }

        [Fact]
        public void AtomicFile_WriteAllBytes_CleansUpTempFileOnStreamFailure()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Helpers", "AtomicFile.cs"));
            int writeIndex = source.IndexOf("using (var stream = new FileStream(temp,", StringComparison.Ordinal);
            Assert.True(writeIndex >= 0);
            int replaceIndex = source.IndexOf("ReplaceWith(temp, path, backupPath);", writeIndex, StringComparison.Ordinal);
            Assert.True(replaceIndex > writeIndex);

            string segment = source.Substring(writeIndex, replaceIndex - writeIndex);
            Assert.Contains("TryDelete(temp);", segment, StringComparison.Ordinal);
        }

        [Fact]
        public void AllRegexFieldsInMod_AreCompiledAndCultureInvariant()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string modDir = Path.Combine(root, "GRC2");
            var regexDecl = new Regex(@"new\s+Regex\(([^\n;]+)\)", RegexOptions.Compiled);

            foreach (string file in Directory.GetFiles(modDir, "*.cs", SearchOption.AllDirectories))
            {
                if (file.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    file.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                string text = File.ReadAllText(file);
                foreach (Match m in regexDecl.Matches(text))
                {
                    string args = m.Groups[1].Value;
                    Assert.True(args.Contains("RegexOptions.Compiled"),
                        Path.GetFileName(file) + ": RegexOptions.Compiled 누락 → " + m.Value);
                    Assert.True(args.Contains("RegexOptions.CultureInvariant"),
                        Path.GetFileName(file) + ": RegexOptions.CultureInvariant 누락 → " + m.Value);
                }
            }
        }

        [Fact]
        public void SongInfoParser_NonNumericDifficultyKey_IsRecordedAsIgnoredLine()
        {
            SongInfo info = SongInfoParser.ParseText("title: Test\nexpert 하");
            Assert.Equal("Test", info.Title);
            Assert.NotEmpty(info.IgnoredLines);
        }
    }
}
