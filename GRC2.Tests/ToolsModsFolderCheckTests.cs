using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>25차 감사(2026-12-06, v0.9.4): 버전 점검 스크립트의 Mods 폴더 확인(R21).</summary>
    public class ToolsModsFolderCheckTests
    {
        private static string Script => Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_game_version.ps1");

        [Fact]
        public void CheckGameVersion_ReportsDeployedVersionAndStrayDlls()
        {
            string text = File.ReadAllText(Script);
            Assert.Contains("function Show-ModsState", text);
            Assert.Contains(@"Mods\GRC2.dll", text);
            Assert.Contains("UnityInfoBridge", text);
            // 참고 정보라 종료 코드($ok)를 바꾸지 않아야 합니다.
            int section = text.IndexOf("function Show-ModsState", StringComparison.Ordinal);
            int end = text.IndexOf("if ($ok)", section, StringComparison.Ordinal);
            Assert.DoesNotContain("$ok = $false", text.Substring(section, end - section));
        }

        /// <summary>실제 설치본에 대해 스크립트를 돌려 Mods 줄이 나오는지 봅니다(게임이 없는 PC는 건너뜀).</summary>
        [Fact]
        public void CheckGameVersion_RunsAndPrintsModsLine()
        {
            string managed = Path.Combine(TestAssemblyResolver.GamePath, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll");
            if (!File.Exists(managed))
                return;

            var psi = new ProcessStartInfo("powershell", $"-NoProfile -ExecutionPolicy Bypass -File \"{Script}\" -GamePath \"{TestAssemblyResolver.GamePath}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                CreateNoWindow = true,
            };
            using (var process = Process.Start(psi))
            {
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(60000);
                Assert.Contains(@"Mods\GRC2.dll", output);
            }
        }
    }
}
