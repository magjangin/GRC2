using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 21차 감사(v0.8.10) 빌드·검증·분석 도구 및 마크다운 링크 파서 보강을 검증합니다.
    /// </summary>
    public class ToolsScriptParsingTests
    {
        [Fact]
        public void CheckGameVersionScript_HandlesTrailingSlashAndMatchesTestedBuild()
        {
            string repoRoot = TestSourceHelper.FindRepoRoot();
            string scriptPath = Path.Combine(repoRoot, "tools", "check_game_version.ps1");
            string gamePathWithSlash = TestAssemblyResolver.GamePath.TrimEnd('\\', '/') + "/";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" -GamePath \"{gamePathWithSlash}\"",
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                Assert.NotNull(proc);
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                Assert.True(proc.WaitForExit(15000), "check_game_version.ps1 시간 초과");
                Assert.True(proc.ExitCode == 0, $"ExitCode={proc.ExitCode}\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
                Assert.Contains("Assembly-CSharp MVID", stdout);
                Assert.True(string.IsNullOrWhiteSpace(stderr), $"Unexpected stderr: {stderr}");
            }
        }

        [Fact]
        public void ExtractRelativeMarkdownLinks_IgnoresInlineCodeAndParsesTitleAndAngleBrackets()
        {
            const string md =
                "인라인 코드 ``[fake](missing1.md)``와 `[fake2](missing2.md)`는 무시합니다.\n" +
                "- 제목 포함: [가이드](README.md \"문서 설명\")\n" +
                "- 공백 경로: [공백 링크](<GRC 리드미/README.md> 'title')\n" +
                "- 외부 링크: [GitHub](https://example.com) 및 [앵커](#top)\n";

            var links = DocsLinksAndNullGuardsTests.ExtractRelativeMarkdownLinks(md).ToList();

            Assert.Equal(2, links.Count);
            Assert.Equal("README.md", links[0]);
            Assert.Equal("GRC 리드미/README.md", links[1]);
        }

        [Fact]
        public void MethodLengthScan_IgnoresBracesInsideVerbatimAndMultilineStrings()
        {
            string repoRoot = TestSourceHelper.FindRepoRoot();
            string pyScript = Path.Combine(repoRoot, "tools", "method_length_scan.py");

            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"-c \"import importlib.util; s=importlib.util.spec_from_file_location('mls', r'{pyScript}'); m=importlib.util.module_from_spec(s); s.loader.exec_module(m); b1,c,v=m.braces_on_line('string s = @\\\"{{}}a\\\"\\\"', False, False); b2,c,v=m.braces_on_line('}}{{}}\\\"; {{', c, v); print(''.join(b1),'|',''.join(b2),c,v)\"",
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                Assert.NotNull(proc);
                string stdout = proc.StandardOutput.ReadToEnd().Trim();
                string stderr = proc.StandardError.ReadToEnd();
                if (proc.ExitCode != 0)
                    Assert.Fail($"python execution failed: {stderr}");
                Assert.Equal("| { False False", stdout);
            }
        }

        [Fact]
        public void ReleaseScript_ContainsTrailingSlashTrimAndUnsetEnvRestore()
        {
            string repoRoot = TestSourceHelper.FindRepoRoot();
            string releasePs1 = File.ReadAllText(Path.Combine(repoRoot, "tools", "release.ps1"));

            Assert.Contains(".TrimEnd('\\', '/')", releasePs1);
            Assert.Contains("Remove-Item Env:GRC2_GAME_PATH", releasePs1);
        }
    }
}
