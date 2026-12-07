using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 41차 감사(2026-12-07, v0.9.20): 게임 업데이트 당일에만 도는 분기를 미리 돌려 보기(R26).
    /// 버전 점검 스크립트의 "다름"·"파일 없음" 분기와 릴리스 스크립트의 버전 불일치 분기는 지금껏 실제로 실행된 적이 없었습니다.
    /// </summary>
    public class AuditRound41Tests
    {
        static AuditRound41Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static string ToolsDir => Path.Combine(TestSourceHelper.FindRepoRoot(), "tools");

        /// <summary>스크립트를 별도 PowerShell로 실행해 종료 코드와 출력(UTF-8)을 돌려줍니다.</summary>
        private static (int ExitCode, string Output) RunScript(string scriptPath, string arguments)
        {
            string command = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; & '" + scriptPath.Replace("'", "''") + "' " + arguments + "; exit $LASTEXITCODE";
            var info = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(info))
            {
                var stderr = proc.StandardError.ReadToEndAsync();
                string stdout = proc.StandardOutput.ReadToEnd();
                Assert.True(proc.WaitForExit(120000), Path.GetFileName(scriptPath) + " 실행이 끝나지 않았습니다.");
                return (proc.ExitCode, stdout + stderr.Result);
            }
        }

        private static string Quote(string path) => "'" + path.Replace("'", "''") + "'";

        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "grc2-r41-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>
        /// 게임이 업데이트된 상황(다른 Build ID·MVID·MelonLoader·Unity, Mods에 조사용 DLL)을 가짜 폴더로 만들면
        /// 네 가지를 모두 "다름"으로 보고하고 종료 코드 1을 냅니다.
        /// </summary>
        [Fact]
        public void CheckGameVersion_UpdatedGame_ReportsEveryMismatch()
        {
            string temp = NewTempDir();
            try
            {
                string game = Path.Combine(temp, "steamapps", "common", "Game");
                string anyDll = typeof(GameCompatibility).Assembly.Location;
                foreach (var rel in new[]
                {
                    Path.Combine("GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll"),
                    Path.Combine("MelonLoader", "net35", "MelonLoader.dll"),
                    "UnityPlayer.dll",
                    Path.Combine("Mods", "UnityInfoBridge.dll"),
                })
                {
                    string target = Path.Combine(game, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(anyDll, target);
                }
                File.WriteAllText(Path.Combine(temp, "steamapps", "appmanifest_2585040.acf"),
                    "\"AppState\"\n{\n\t\"appid\"\t\t\"2585040\"\n\t\"buildid\"\t\t\"1\"\n\t\"AutoUpdateBehavior\"\t\t\"0\"\n}\n");

                var result = RunScript(Path.Combine(ToolsDir, "check_game_version.ps1"),
                    "-GamePath " + Quote(game) + " -SteamPath " + Quote(Path.Combine(temp, "no-steam")));

                Assert.True(result.ExitCode == 1, "종료 코드 " + result.ExitCode + ":\n" + result.Output);
                Assert.Contains("[다름] Steam Build ID 1 (검증 " + GameCompatibility.TestedBuildId + ")", result.Output);
                Assert.Contains("[다름] Assembly-CSharp MVID", result.Output);
                Assert.Contains("(검증 " + GameCompatibility.TestedMelonLoaderVersion + ")", result.Output);
                Assert.Contains("(검증 " + GameCompatibility.TestedUnityVersion + ")", result.Output);
                Assert.Contains("UnityInfoBridge.dll", result.Output);
                Assert.Contains("업데이트_대응_가이드.md", result.Output);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        /// <summary>게임 파일이 없으면 종료 코드 2(릴리스 스크립트는 이를 "점검 건너뜀"으로 다룸).</summary>
        [Fact]
        public void CheckGameVersion_MissingGame_Exits2()
        {
            string temp = NewTempDir();
            try
            {
                var result = RunScript(Path.Combine(ToolsDir, "check_game_version.ps1"),
                    "-GamePath " + Quote(Path.Combine(temp, "no-game")) + " -SteamPath " + Quote(Path.Combine(temp, "no-steam")));

                Assert.True(result.ExitCode == 2, "종료 코드 " + result.ExitCode + ":\n" + result.Output);
                Assert.Contains("Assembly-CSharp.dll", result.Output);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        /// <summary>
        /// 릴리스 스크립트는 AssemblyInfo와 CHANGELOG 버전이 다르면 빌드·게시보다 먼저 멈춥니다.
        /// 저장소 밖 임시 폴더에 스크립트를 복사해 그 폴더를 저장소 루트로 쓰게 하므로 실제 저장소·태그에는 닿지 않습니다.
        /// </summary>
        [Fact]
        public void ReleaseScript_VersionMismatch_StopsBeforeBuild()
        {
            string temp = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(temp, "tools"));
                Directory.CreateDirectory(Path.Combine(temp, "GRC2", "Properties"));
                string script = Path.Combine(temp, "tools", "release.ps1");
                File.Copy(Path.Combine(ToolsDir, "release.ps1"), script);
                File.WriteAllText(Path.Combine(temp, "GRC2", "Properties", "AssemblyInfo.cs"),
                    "[assembly: AssemblyVersion(\"1.2.3.0\")]\n[assembly: AssemblyFileVersion(\"1.2.3.0\")]\n" +
                    "[assembly: MelonInfo(typeof(X.Y), \"name\", \"1.2.3\", \"author\")]\n");
                File.WriteAllText(Path.Combine(temp, "CHANGELOG.md"), "# Changelog\n\n## [1.2.4] - 2026-12-07\n\n- x\n");

                var result = RunScript(script, "-GamePath " + Quote(Path.Combine(temp, "no-game")));

                Assert.True(result.ExitCode != 0, "버전이 다른데 통과했습니다:\n" + result.Output);
                Assert.Contains("CHANGELOG=1.2.4", result.Output);
                Assert.False(Directory.Exists(Path.Combine(temp, "dist")), "버전 확인 전에 산출물을 만들었습니다.");
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        /// <summary>게시할 때 설치본이 기준 빌드와 다르면 멈추고, 릴리즈 노트에 검증한 게임 빌드를 적습니다.</summary>
        [Fact]
        public void ReleaseScript_RecordsTestedGameBuild_AndBlocksPublishOnMismatch()
        {
            string script = File.ReadAllText(Path.Combine(ToolsDir, "release.ps1")).Replace("\r\n", "\n");

            Assert.Contains("$gameCheck = $LASTEXITCODE", script);
            Assert.Contains("설치본이 검증 기준 빌드와 달라 게시하지 않습니다", script);
            Assert.Contains("### 검증한 게임 버전", script);
            foreach (var name in new[] { "TestedBuildId", "TestedAssemblyMvid", "TestedUnityVersion", "TestedMelonLoaderVersion" })
                Assert.Contains("Get-TestedValue '" + name + "'", script);

            int block = script.IndexOf("설치본이 검증 기준 빌드와 달라 게시하지 않습니다", StringComparison.Ordinal);
            int build = script.IndexOf("& dotnet build", StringComparison.Ordinal);
            Assert.True(block < build, "게시 차단은 빌드보다 앞에 있어야 합니다(빨리 멈추도록).");
        }

        [Fact]
        public void KnownIssues_DocumentsR26()
        {
            string doc = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));

            Assert.Contains("### R26.", doc);
        }
    }
}
