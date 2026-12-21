using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 소스 규칙·호환성 테스트가 공용으로 쓰는 저장소 경로·소스 열거·주석 제거 도우미입니다.
    /// </summary>
    internal static class TestSourceHelper
    {
        private static readonly Regex CommentOrStringPattern = new Regex(
            @"(@""(?:""""|[^""])*""|""(?:\\.|[^""\\])*"")|/\*.*?\*/|//[^\n]*",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex NonNewlinePattern = new Regex(@"[^\n]", RegexOptions.Compiled);

        public static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GRC2.sln")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return dir.FullName;
        }

        /// <summary>알려진 문제 허브 문서와 분리 보관된 감사 로그(archive/알려진_문제_감사로그.md)를 합쳐 읽습니다.</summary>
        public static string ReadKnownIssues()
        {
            string maintenance = Path.Combine(FindRepoRoot(), "GRC 리드미", "maintenance");
            string hub = File.ReadAllText(Path.Combine(maintenance, "알려진_문제.md"));
            string archivePath = Path.Combine(maintenance, "archive", "알려진_문제_감사로그.md");
            if (!File.Exists(archivePath))
                return hub;
            return hub + "\n" + File.ReadAllText(archivePath);
        }

        public static IEnumerable<string> EnumerateModSourceFiles()
        {
            var modDir = Path.Combine(FindRepoRoot(), "GRC2");
            return Directory.EnumerateFiles(modDir, "*.cs", SearchOption.AllDirectories)
                .Where(p => !p.Contains(@"\obj\") && !p.Contains("/obj/") &&
                            !p.Contains(@"\bin\") && !p.Contains("/bin/"));
        }

        /// <summary>
        /// 문자열 리터럴(일반·축어적 @"...")은 보존하고 블록(/*...*/)과 줄(//...) 주석을 제거합니다.
        /// 블록 주석 안의 줄바꿈(\n)은 유지하므로 줄 번호가 어긋나지 않습니다.
        /// </summary>
        public static string StripComments(string source)
        {
            if (string.IsNullOrEmpty(source))
                return source;

            return CommentOrStringPattern.Replace(source, m =>
            {
                if (m.Groups[1].Success)
                    return m.Groups[1].Value;

                // 줄바꿈만 남겨 뒤쪽 코드 줄 번호를 보존합니다.
                return NonNewlinePattern.Replace(m.Value, string.Empty);
            });
        }
    }
}
