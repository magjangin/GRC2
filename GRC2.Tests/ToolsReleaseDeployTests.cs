using System.Diagnostics;
using System.IO;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>38차 감사(2026-12-07, v0.9.17): 릴리스 스크립트의 -Deploy(게임 Mods 배포·검증, R24).</summary>
    public class ToolsReleaseDeployTests
    {
        private static string ReleaseScriptPath => Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "release.ps1");

        /// <summary>-Deploy가 게임 실행 중이면 멈추고, 복사 뒤 해시와 파일 버전을 확인합니다.</summary>
        [Fact]
        public void ReleaseScript_Deploy_ChecksRunningGameHashAndVersion()
        {
            string script = File.ReadAllText(ReleaseScriptPath);

            Assert.Contains("[switch]$Deploy", script);
            Assert.Contains("function Invoke-Deploy", script);
            Assert.Contains("Get-Process", script);
            Assert.Contains("게임이 실행 중이라 배포하지 않습니다", script);
            Assert.Contains("$targetSha -ne $dllSha", script);
            Assert.Contains("$targetVer -ne \"$asmVer.0\"", script);
        }

        /// <summary>배포는 게시하지 않을 때는 산출물 직후, 게시할 때는 게시가 끝난 뒤에만 합니다(게임이 켜져 있어도 게시는 끝나도록).</summary>
        [Fact]
        public void ReleaseScript_Deploy_RunsAfterPublish()
        {
            string script = File.ReadAllText(ReleaseScriptPath).Replace("\r\n", "\n");

            int published = script.IndexOf("Write-Host \"게시 완료: $tag\"", System.StringComparison.Ordinal);
            int deployAfterPublish = script.IndexOf("if ($Deploy) {\n    Invoke-Deploy\n}", published, System.StringComparison.Ordinal);
            // 101차: -Deploy 없이 게시하면 배포 대상에 남은 버전을 경고합니다(86~100차 배포 누락 재발 방지).
            int warnWithoutDeploy = script.IndexOf("게시만 했습니다.", published, System.StringComparison.Ordinal);
            Assert.True(warnWithoutDeploy > deployAfterPublish, "-Deploy 없이 게시할 때의 경고가 없습니다.");
            int noPublishBranch = script.IndexOf("if (-not $Publish) {\n    if ($Deploy) { Invoke-Deploy }\n    return\n}", System.StringComparison.Ordinal);

            Assert.True(published > 0, "게시 완료 줄이 없습니다.");
            Assert.True(deployAfterPublish > published, "게시 뒤 배포 호출이 없습니다.");
            Assert.True(noPublishBranch > 0, "게시하지 않을 때의 배포 분기가 없습니다.");
            Assert.True(noPublishBranch < published);
        }

        /// <summary>릴리스 스크립트가 PowerShell 구문 오류 없이 읽힙니다(고친 뒤 릴리스 당일에야 깨진 걸 알지 않도록).</summary>
        [Fact]
        public void ReleaseScripts_ParseWithoutErrors()
        {
            foreach (var name in new[] { "release.ps1", "check_game_version.ps1" })
            {
                string path = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", name);
                string command = "$t=$null;$e=$null;[void][System.Management.Automation.Language.Parser]::ParseFile('" +
                    path.Replace("'", "''") + "',[ref]$t,[ref]$e);if($e.Count -gt 0){$e|ForEach-Object{$_.Message};exit 1}else{'ok'}";
                var info = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" + command + "\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(info))
                {
                    string stdout = proc.StandardOutput.ReadToEnd().Trim();
                    proc.StandardError.ReadToEnd();
                    Assert.True(proc.WaitForExit(60000), name + " 구문 검사가 끝나지 않았습니다.");
                    Assert.True(proc.ExitCode == 0, name + " 구문 오류: " + stdout);
                    Assert.Equal("ok", stdout);
                }
            }
        }

        /// <summary>빌드·릴리스 문서와 인수인계 허브가 -Deploy를 안내합니다.</summary>
        [Fact]
        public void Docs_DescribeDeploySwitch()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string buildDoc = File.ReadAllText(Path.Combine(root, "docs", "handover", "build-and-release.md"));
            string agents = File.ReadAllText(Path.Combine(root, "AGENTS.md"));

            Assert.Contains("-Deploy", buildDoc);
            Assert.Contains("R24", buildDoc);
            Assert.Contains("release.ps1 -Publish -Deploy", agents);
        }
    }
}
