using System;
using System.IO;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 42차 감사(2026-12-07, v0.9.21): 시작 호환성 점검 결과를 파일로 남기고, 패치된 게임 메서드 수를 기대값과 비교합니다(R27).
    /// 게임이 업데이트되면 지금까지는 Latest.log를 뒤져야 했고, 다음 실행이 로그를 덮으면 결과가 사라졌습니다.
    /// </summary>
    public class AuditRound42Tests
    {
        static AuditRound42Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "grc2-r42-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static CompatReport SampleReport()
        {
            var report = new CompatReport
            {
                Time = new DateTimeOffset(2026, 12, 7, 12, 34, 56, TimeSpan.FromHours(9)),
                ModVersion = "0.9.21",
                BuildId = null,
                Mvid = GameCompatibility.TestedAssemblyMvid,
                UnityVersion = "2021.3.31f1",
                MelonLoaderVersion = "0.7.3",
                FieldCount = 51,
                ConstantCount = 37,
                SceneCount = 7,
                PatchedMethods = 47,
                GameReferences = 300,
            };
            report.AddNote("Steam Build ID를 읽지 못함");
            return report;
        }

        [Fact]
        public void Format_PassingReport_HasMachineReadableHeader()
        {
            string text = SampleReport().Format();

            Assert.Contains("time=2026-12-07T12:34:56+09:00\r\n", text);
            Assert.Contains("mod=0.9.21\r\n", text);
            Assert.Contains("verdict=pass\r\n", text);
            Assert.Contains("problems=0\r\n", text);
            Assert.Contains("build=-\r\n", text);   // 독립 사본: .acf 없음
            Assert.Contains("tested_build=" + GameCompatibility.TestedBuildId + "\r\n", text);
            Assert.Contains("patched_methods=47\r\n", text);
            Assert.Contains("expected_patched_methods=" + GameCompatibility.ExpectedPatchedMethodCount + "\r\n", text);
            Assert.Contains("[문제]\r\n- 없음\r\n", text);
            Assert.Contains("[참고]\r\n- Steam Build ID를 읽지 못함\r\n", text);
        }

        [Fact]
        public void Format_Problems_CountElidedLinesAndFlattenNewlines()
        {
            var report = SampleReport();
            report.AddProblem("훅 적용 실패: A\r\n두 번째 줄");
            report.AddProblem("참조 실패 30건 더 있음(생략)", 30);

            string text = report.Format();

            Assert.Equal(31, report.ProblemCount);
            Assert.Contains("verdict=problems\r\n", text);
            Assert.Contains("problems=31\r\n", text);
            Assert.Contains("- 훅 적용 실패: A 두 번째 줄\r\n", text);
            Assert.Contains("- 참조 실패 30건 더 있음(생략)\r\n", text);
        }

        [Fact]
        public void TryWrite_KeepsPreviousRunOnce()
        {
            string temp = NewTempDir();
            try
            {
                string folder = Path.Combine(temp, "UserData", "GRC2");
                Assert.True(CompatReport.TryWrite(folder, "first", out string path, out string error), error);
                Assert.True(CompatReport.TryWrite(folder, "second", out _, out error), error);
                Assert.True(CompatReport.TryWrite(folder, "third", out _, out error), error);

                Assert.Equal("third", File.ReadAllText(path));
                Assert.Equal("second", File.ReadAllText(Path.Combine(folder, CompatReport.PreviousFileName)));
                Assert.Equal(2, Directory.GetFiles(folder).Length);
                var bytes = File.ReadAllBytes(path);
                Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "BOM 없이 써야 합니다.");
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        [Fact]
        public void TryWrite_NoFolder_ReturnsReasonWithoutThrowing()
        {
            Assert.False(CompatReport.TryWrite(null, "x", out string path, out string error));
            Assert.Null(path);
            Assert.False(string.IsNullOrEmpty(error));
        }

        /// <summary>기대 패치 수가 모드의 실제 패치 대상 수와 같습니다(훅을 넣고 기대값을 안 고치면 실패).</summary>
        [Fact]
        public void ExpectedPatchedMethodCount_MatchesModPatchTargets()
        {
            Assert.Equal(GameCompatibility.ExpectedPatchedMethodCount, AuditRound31Tests.CollectPatchTargets().Count);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData(47, false)]
        [InlineData(48, false)]
        [InlineData(45, true)]
        [InlineData(0, true)]
        public void PatchedMethodShortfall_OnlyWhenFewer(int? actual, bool isProblem)
        {
            string message = GameCompatibility.DescribePatchedMethodShortfall(actual, 47);

            Assert.Equal(isProblem, message != null);
            if (isProblem)
                Assert.Contains("HOOK_MAP.md", message);
        }

        [Fact]
        public void ResolveModDataFolder_FallsBackToGameFolderUserData()
        {
            // 테스트 호스트에는 MelonLoader 환경 값이 없거나 비어 있을 수 있습니다. 어느 쪽이든 끝은 UserData\GRC2입니다.
            string folder = PathHelper.ResolveModDataFolder(@"C:\Game");

            Assert.NotNull(folder);
            Assert.Equal("GRC2", Path.GetFileName(folder));
            Assert.Equal("UserData", Path.GetFileName(Path.GetDirectoryName(folder)), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>UserData 경로를 구하는 곳이 한 곳(PathHelper)뿐입니다.</summary>
        [Fact]
        public void UserDataDirectory_IsResolvedOnlyInPathHelper()
        {
            foreach (var file in Directory.GetFiles(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (string.Equals(Path.GetFileName(file), "PathHelper.cs", StringComparison.OrdinalIgnoreCase))
                    continue;
                Assert.DoesNotContain("MelonEnvironment.UserDataDirectory", File.ReadAllText(file));
            }
        }

        /// <summary>버전 점검 스크립트가 게임을 켜지 않고 마지막 실행의 점검 결과를 보여 줍니다.</summary>
        [Fact]
        public void CheckGameVersion_ShowsLastStartupReport()
        {
            string temp = NewTempDir();
            try
            {
                string game = Path.Combine(temp, "Game");
                string asm = Path.Combine(game, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll");
                Directory.CreateDirectory(Path.GetDirectoryName(asm));
                File.Copy(typeof(GameCompatibility).Assembly.Location, asm);
                string script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_game_version.ps1");
                string args = "-GamePath '" + game.Replace("'", "''") + "' -SteamPath '" + Path.Combine(temp, "no-steam").Replace("'", "''") + "'";

                var none = RunScript(script, args);
                Assert.Contains("점검 보고서 없음", none.Output);

                var report = SampleReport();
                report.AddProblem("[호환성] 훅 적용 실패: 패치 클래스 X");
                Assert.True(CompatReport.TryWrite(Path.Combine(game, "UserData", "GRC2"), report.Format(), out _, out string error), error);

                var shown = RunScript(script, args);
                Assert.Contains("[주의] 마지막 게임 실행(2026-12-07T12:34:56+09:00, 모드 0.9.21): 시작 점검 문제 1건", shown.Output);
                Assert.Contains("- [호환성] 훅 적용 실패: 패치 클래스 X", shown.Output);
                Assert.Equal(1, shown.ExitCode);   // MVID가 달라서(가짜 어셈블리). 보고서는 종료 코드에 넣지 않음.
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        internal static (int ExitCode, string Output) RunScript(string scriptPath, string arguments)
        {
            string command = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; & '" + scriptPath.Replace("'", "''") + "' " + arguments + "; exit $LASTEXITCODE";
            var info = new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };
            using (var proc = System.Diagnostics.Process.Start(info))
            {
                var stderr = proc.StandardError.ReadToEndAsync();
                string stdout = proc.StandardOutput.ReadToEnd();
                Assert.True(proc.WaitForExit(120000), "스크립트 실행이 끝나지 않았습니다.");
                return (proc.ExitCode, stdout + stderr.Result);
            }
        }

        /// <summary>
        /// PowerShell은 한글도 변수 이름 글자로 읽어 <c>"$steamBuild로"</c>를 <c>$steamBuild로</c>라는 없는 변수(빈 값)로 바꿉니다.
        /// 42차에 스팀판이 업데이트됐을 때만 나오는 안내 줄에서 실제로 찾았습니다. 한글을 붙일 때는 <c>${이름}</c>으로 씁니다.
        /// </summary>
        [Fact]
        public void Scripts_DoNotGlueHangulToVariableNames()
        {
            var pattern = new System.Text.RegularExpressions.Regex("\\$[A-Za-z_][A-Za-z0-9_]*[\\uAC00-\\uD7A3]");
            string root = TestSourceHelper.FindRepoRoot();
            var files = new System.Collections.Generic.List<string>(Directory.GetFiles(Path.Combine(root, "tools"), "*.ps1"));
            files.AddRange(Directory.GetFiles(root, "*.bat"));
            foreach (var file in files)
            {
                string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    var match = pattern.Match(lines[i]);
                    Assert.False(match.Success, Path.GetFileName(file) + ":" + (i + 1) + " '" + match.Value + "' - 한글이 변수 이름에 붙습니다. ${이름}으로 쓰세요.");
                }
            }
        }

        /// <summary>스팀 설치본만 업데이트된 경우(사본 점검) 새 Build ID가 안내 줄에 실제로 찍힙니다.</summary>
        [Fact]
        public void CheckGameVersion_SteamUpdated_ShowsNewBuildId()
        {
            string temp = NewTempDir();
            try
            {
                string copy = Path.Combine(temp, "Copy");
                string asm = Path.Combine(copy, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll");
                Directory.CreateDirectory(Path.GetDirectoryName(asm));
                File.Copy(typeof(GameCompatibility).Assembly.Location, asm);
                string steamGame = Path.Combine(temp, "steamapps", "common", "Game");
                Directory.CreateDirectory(steamGame);
                File.WriteAllText(Path.Combine(temp, "steamapps", "appmanifest_2585040.acf"),
                    "\"AppState\"\n{\n\t\"buildid\"\t\t\"99999999\"\n}\n");

                var result = RunScript(Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_game_version.ps1"),
                    "-GamePath '" + copy.Replace("'", "''") + "' -SteamPath '" + steamGame.Replace("'", "''") + "'");

                Assert.Contains("스팀 설치본이 Build ID 99999999로 업데이트됨(검증 " + GameCompatibility.TestedBuildId + ")", result.Output);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        [Fact]
        public void KnownIssues_DocumentsR27()
        {
            Assert.Contains("### R27.", File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md")));
        }
    }
}
