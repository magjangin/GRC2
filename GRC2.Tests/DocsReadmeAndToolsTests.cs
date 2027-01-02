using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 50차 감사(2026-12-07, v0.9.29): 도구·스크립트·문서 정합성·테스트 커버리지 보강.
    /// </summary>
    public class DocsReadmeAndToolsTests
    {
        private static int CountCsFiles(string dir)
        {
            return Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Count(p => p.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0 &&
                            p.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0);
        }

        /// <summary>
        /// README.md의 소스 파일 개수가 실제 C# 소스 파일 개수와 일치하는지 검증합니다.
        /// </summary>
        [Fact]
        public void Readme_SourceFileCounts_MatchActualCsFiles()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string readme = File.ReadAllText(Path.Combine(root, "README.md"));

            var match = Regex.Match(readme, "`GRC2`\\s+([0-9]+)개,\\s*`GRC2\\.Tests`\\s+([0-9]+)개");
            Assert.True(match.Success, "README.md에서 소스 파일 개수 줄을 찾지 못했습니다.");

            int actualGrc2 = CountCsFiles(Path.Combine(root, "GRC2"));
            int actualTests = CountCsFiles(Path.Combine(root, "GRC2.Tests"));

            Assert.Equal(actualGrc2, int.Parse(match.Groups[1].Value));
            Assert.Equal(actualTests, int.Parse(match.Groups[2].Value));
        }

        [Fact]
        public void Tools_ScriptsAndProjects_ExistAndPowerShellParsesCleanly()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string[] expectedFiles =
            {
                "tools/check_game_version.ps1",
                "tools/check_songs.ps1",
                "tools/ChartCheck.cs",
                "tools/release.ps1",
                "tools/cs_outline.py",
                "tools/method_length_scan.py",
                "tools/CsSymbolTool/CsSymbolTool.csproj",
            };

            foreach (string rel in expectedFiles)
            {
                Assert.True(File.Exists(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar))),
                    "필수 도구가 없습니다: " + rel);
            }

            string psCommand = "$errors = $null; " +
                "Get-ChildItem -Path 'tools' -Filter '*.ps1' -File | ForEach-Object { " +
                "$null = [System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$null, [ref]$errors); " +
                "if ($errors.Count -gt 0) { throw ($_.Name + ': ' + $errors[0].Message) } }";

            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"" + psCommand + "\"")
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using (var proc = Process.Start(psi))
            {
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(15000);
                Assert.True(proc.ExitCode == 0, "PowerShell 구문 검사 실패: " + stderr);
            }
        }

        [Fact]
        public void ModLog_ShouldLogThrottled_And_ShouldLogOnChange_WorkDeterministically()
        {
            string throttleKey = "audit50-throttle-" + Guid.NewGuid().ToString("N");
            Assert.True(ModLog.ShouldLogThrottled(throttleKey, out int c1));
            Assert.Equal(1, c1);
            Assert.False(ModLog.ShouldLogThrottled(throttleKey, out int c2));
            Assert.Equal(2, c2);

            for (int i = 3; i <= 9; i++)
                Assert.False(ModLog.ShouldLogThrottled(throttleKey, out _));

            Assert.True(ModLog.ShouldLogThrottled(throttleKey, out int c10));
            Assert.Equal(10, c10);

            Assert.True(ModLog.ShouldLogThrottled(null, out int cNull));
            Assert.Equal(1, cNull);

            string changeKey = "audit50-change-" + Guid.NewGuid().ToString("N");
            Assert.True(ModLog.ShouldLogOnChange(changeKey, "msg-a"));
            Assert.False(ModLog.ShouldLogOnChange(changeKey, "msg-a"));
            Assert.True(ModLog.ShouldLogOnChange(changeKey, "msg-b"));
            Assert.True(ModLog.ShouldLogOnChange(null, "msg-c"));
        }

        [Fact]
        public void ErrorLogger_NullAndInnerException_DoNotThrow()
        {
            Assert.Null(Record.Exception(() => ErrorLogger.LogException(null, "[Audit50]")));
            Assert.Null(Record.Exception(() => ErrorLogger.LogWarning(null, "[Audit50]")));

            var inner = new InvalidOperationException("inner");
            var outer = new Exception("outer", inner);
            Assert.Null(Record.Exception(() => ErrorLogger.LogException(outer, "[Audit50]", "ctx")));
            Assert.Null(Record.Exception(() => ErrorLogger.LogWarning(outer, "[Audit50]", "ctx")));
        }
    }
}
