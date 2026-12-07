using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 44차 감사(2026-12-07, v0.9.23): 플레이 중에야 드러나는 호환성 저하도 시작 점검 보고서에 남기기(R28).
    /// 시작 점검이 통과해도 필드는 처음 쓸 때 실패하고(<c>LazyFieldRef</c>), BGM 매니저 대체 경로(R25)는 플레이 씬에서야 탑니다.
    /// 지금까지는 로그에만 있어 42차 보고서(R27)로는 알 수 없었습니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound44Tests : IDisposable
    {
        private readonly string _temp;

        static AuditRound44Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound44Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r44-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
            GameCompatibility.ResetRuntimeIssuesForTest();
        }

        public void Dispose()
        {
            GameCompatibility.ResetRuntimeIssuesForTest();
            try { Directory.Delete(_temp, true); } catch { }
        }

        private string Folder => Path.Combine(_temp, "UserData", "GRC2");
        private string ReportPath => Path.Combine(Folder, CompatReport.FileName);

        private void Adopt(CompatReport report)
        {
            GameCompatibility.AdoptReport(report, r =>
            {
                Assert.True(CompatReport.TryWrite(Folder, r.Format(), out string path, out string error), error);
                return path;
            });
        }

        [Fact]
        public void Format_HasRuntimeSection_EvenWhenEmpty()
        {
            string text = new CompatReport().Format();

            Assert.Contains("runtime_issues=0\r\n", text);
            Assert.Contains("[실행 중]\r\n- 없음\r\n", text);
        }

        [Fact]
        public void AddRuntimeIssue_CapsLinesButCountsAll()
        {
            var report = new CompatReport();
            for (int i = 0; i < CompatReport.MaxRuntimeIssues + 5; i++)
                report.AddRuntimeIssue("경고 " + i);

            string text = report.Format();

            Assert.Equal(CompatReport.MaxRuntimeIssues + 5, report.RuntimeIssueCount);
            Assert.Equal(CompatReport.MaxRuntimeIssues, report.RuntimeIssues.Count);
            Assert.Contains("runtime_issues=" + (CompatReport.MaxRuntimeIssues + 5) + "\r\n", text);
            Assert.Contains("- … 5건 더(생략)\r\n", text);
            Assert.Equal(0, report.ProblemCount);   // 시작 점검 판정과 따로 셉니다.
            Assert.Contains("verdict=pass\r\n", text);
        }

        /// <summary>시작 점검 전에 들어온 경고는 모았다가 첫 보고서 파일에 함께 들어갑니다.</summary>
        [Fact]
        public void IssuesBeforeStartupReport_AreCarriedIntoFirstFile()
        {
            GameCompatibility.RecordRuntimeIssue("r44-early", "[r44] 시작 전 경고");

            Adopt(new CompatReport());

            string text = File.ReadAllText(ReportPath, Encoding.UTF8);
            // 다른 테스트 클래스가 병렬로 없는 필드를 물을 수 있어(AuditRound15 등) 개수는 "1 이상"만 봅니다.
            var count = System.Text.RegularExpressions.Regex.Match(text, "runtime_issues=([0-9]+)\r\n");
            Assert.True(count.Success && int.Parse(count.Groups[1].Value) >= 1, text);
            Assert.Contains("- [r44] 시작 전 경고\r\n", text);
        }

        /// <summary>시작 점검 뒤의 경고는 같은 파일을 다시 쓰고(직전 실행 보관본은 그대로), 같은 키는 한 번만 들어갑니다.</summary>
        [Fact]
        public void IssuesAfterStartup_RewriteSameFile_OncePerKey()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, CompatReport.FileName), "previous run");
            Adopt(new CompatReport());
            Assert.Equal("previous run", File.ReadAllText(Path.Combine(Folder, CompatReport.PreviousFileName)));

            GameCompatibility.RecordRuntimeIssue("r44-key", "[r44] 플레이 중 경고");
            GameCompatibility.RecordRuntimeIssue("r44-key", "[r44] 플레이 중 경고 (두 번째)");

            string text = File.ReadAllText(ReportPath, Encoding.UTF8);
            Assert.Contains("- [r44] 플레이 중 경고\r\n", text);
            Assert.DoesNotContain("두 번째", text);
            Assert.Equal("previous run", File.ReadAllText(Path.Combine(Folder, CompatReport.PreviousFileName)));
        }

        private sealed class Owner
        {
#pragma warning disable CS0649, CS0169
            private int present;
#pragma warning restore CS0649, CS0169
        }

        /// <summary>필드를 처음 쓸 때 못 찾으면 로그와 함께 보고서의 [실행 중]에 남습니다.</summary>
        [Fact]
        public void LazyFieldRef_MissingField_IsRecordedAsRuntimeIssue()
        {
            Adopt(new CompatReport());
            var missing = new LazyFieldRef<Owner, int>("r44MissingField");

            Assert.False(missing.IsAvailable);
            Assert.False(missing.IsAvailable);   // 두 번 물어도 한 번만

            string text = File.ReadAllText(ReportPath, Encoding.UTF8);
            int lines = text.Split('\n').Count(l => l.Contains("Owner.r44MissingField"));
            Assert.Equal(1, lines);
            Assert.True(new LazyFieldRef<Owner, int>("present").IsAvailable);
        }

        /// <summary>실행 중 경고를 남기는 대체 경로 세 곳(필드, BGM 매니저 대체, TMP fallback 필드).</summary>
        [Theory]
        [InlineData("Helpers/LazyFieldRef.cs", "RecordRuntimeIssue(\"field:\"")]
        [InlineData("Injectors/BgaBgmSyncManager.cs", "RecordRuntimeIssue(\"bga-sync-heuristic\"")]
        [InlineData("Core/FontFallback.cs", "RecordRuntimeIssue(\"tmp-fallback-field\"")]
        public void FallbackPaths_RecordRuntimeIssues(string relativePath, string expected)
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", relativePath));
            Assert.Contains(expected, source);
        }

        [Fact]
        public void CheckGameVersion_ShowsRuntimeIssues()
        {
            string game = Path.Combine(_temp, "Game");
            string asm = Path.Combine(game, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(asm));
            File.Copy(typeof(GameCompatibility).Assembly.Location, asm);
            var report = new CompatReport { ModVersion = "0.9.23" };
            report.AddRuntimeIssue("[호환성] cFoo.mBar 필드를 찾지 못해 이 필드를 쓰는 기능만 꺼집니다");
            Assert.True(CompatReport.TryWrite(Path.Combine(game, "UserData", "GRC2"), report.Format(), out _, out string error), error);

            string script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_game_version.ps1");
            string output = AuditRound42Tests.RunScript(script, "-GamePath '" + game.Replace("'", "''") + "' -SteamPath '" +
                Path.Combine(_temp, "no-steam").Replace("'", "''") + "'").Output;

            Assert.Contains("시작 점검 통과", output);
            Assert.Contains("[주의] 같은 실행의 플레이 중 호환성 경고 1건:", output);
            Assert.Contains("- [호환성] cFoo.mBar 필드를 찾지 못해", output);
        }

        [Fact]
        public void KnownIssues_DocumentsR28()
        {
            Assert.Contains("### R28.", File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md")));
        }
    }
}
