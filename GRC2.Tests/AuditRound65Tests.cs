using System;
using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 65차 감사(2026-12-09, v0.9.44): 버전 점검 스크립트의 보고서 요약(R41).
    /// <c>tools/check_game_version.ps1</c>은 보고서의 <c>[문제]</c>·<c>[실행 중]</c>을 앞 5줄에서 말없이 잘랐습니다. 이제 "외 n건"과 가이드 표 안내를 붙입니다.
    /// </summary>
    public class AuditRound65Tests : IDisposable
    {
        private readonly string _temp;

        public AuditRound65Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r65-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string RunWithReport(Action<CompatReport> fill)
        {
            string game = Path.Combine(_temp, "Game");
            string asm = Path.Combine(game, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed", "Assembly-CSharp.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(asm));
            File.Copy(typeof(GameCompatibility).Assembly.Location, asm);
            var report = new CompatReport { ModVersion = "0.9.44" };
            fill(report);
            Assert.True(CompatReport.TryWrite(Path.Combine(game, "UserData", "GRC2"), report.Format(), out _, out string error), error);

            string script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_game_version.ps1");
            return AuditRound42Tests.RunScript(script, "-GamePath '" + game.Replace("'", "''") + "' -SteamPath '" +
                Path.Combine(_temp, "no-steam").Replace("'", "''") + "'").Output;
        }

        [Fact]
        public void CheckGameVersion_SaysHowManyLinesWereCut()
        {
            string output = RunWithReport(report =>
            {
                for (int i = 1; i <= 7; i++)
                    report.AddProblem($"[호환성] 문제{i}번");
                for (int i = 1; i <= 6; i++)
                    report.AddRuntimeIssue($"[호환성] 실행중{i}번");
            });

            Assert.Contains("문제5번", output);
            Assert.DoesNotContain("문제6번", output);
            Assert.Contains("… 외 2건(전체: ", output);
            Assert.Contains("실행중5번", output);
            Assert.DoesNotContain("실행중6번", output);
            Assert.Contains("… 외 1건(전체: ", output);
        }

        [Fact]
        public void CheckGameVersion_PointsRuntimeIssuesToGuideTable()
        {
            string output = RunWithReport(report => report.AddRuntimeIssue("[호환성] cFoo.mBar 필드를 찾지 못해 이 필드를 쓰는 기능만 꺼집니다"));

            string[] lines = output.Replace("\r\n", "\n").Split('\n');
            Assert.DoesNotContain(lines, l => l.Contains("… 외 "));   // 5줄 이하면 붙이지 않음
            Assert.Contains(lines, l => l.Contains("업데이트_대응_가이드.md '보고서 [실행 중] 항목 표'"));
            string guide = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "업데이트_대응_가이드.md"));
            Assert.Contains("## 보고서 `[실행 중]` 항목 표", guide);   // 안내가 가리키는 절이 살아 있어야 함
        }

        [Fact]
        public void KnownIssues_DocumentsR41()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R41.", text);
        }
    }
}
