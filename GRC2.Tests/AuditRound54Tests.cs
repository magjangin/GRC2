using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 54차 감사(2026-12-09, v0.9.33): 53차(R30)에서 남긴 빈틈 — 예외 객체 없이 <c>ex.Message</c>만 남기던 로그 호출 — 을 메웁니다(R30b).
    /// 훅·주입·핵심 코드의 catch는 이제 예외 객체를 넘겨, 사라진 게임 멤버 예외면 호환성 보고서에도 남깁니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound54Tests : IDisposable
    {
        private readonly string _temp;

        static AuditRound54Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound54Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r54-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
            GameCompatibility.ResetRuntimeIssuesForTest();
        }

        public void Dispose()
        {
            GameCompatibility.ResetRuntimeIssuesForTest();
            try { Directory.Delete(_temp, true); } catch { }
        }

        private string Adopt()
        {
            string folder = Path.Combine(_temp, "UserData", "GRC2");
            string written = null;
            GameCompatibility.AdoptReport(new CompatReport(), r =>
            {
                Assert.True(CompatReport.TryWrite(folder, r.Format(), out string path, out string error), error);
                written = path;
                return path;
            });
            return written;
        }

        private static int Lines(string text, string needle) => text.Split('\n').Count(l => l.Contains(needle));

        [Fact]
        public void ExceptionOverloads_RecordOnlyUpdateSignals()
        {
            string path = Adopt();

            ModLog.WarningThrottled("r54-throttled", "[R54Hook] 오류: x", new MissingFieldException("cR54", "mGone"));
            ModLog.WarningThrottled("r54-throttled", "[R54Hook] 오류: x", new MissingFieldException("cR54", "mGone"));
            ModLog.Warning("[R54Warn] 실패: y", new MissingMethodException("cR54", "gone"));
            ModLog.Error("[R54Err] 실패: z", new InvalidOperationException("평범한 r54 오류"));
            ModLog.Warning("[R54Null] 실패", null);

            string text = File.ReadAllText(path, Encoding.UTF8);
            Assert.Equal(1, Lines(text, "r54-throttled에서 MissingFieldException"));
            Assert.Equal(1, Lines(text, "[R54Warn]에서 MissingMethodException"));
            Assert.Equal(0, Lines(text, "평범한 r54 오류"));
            Assert.Equal(0, Lines(text, "[R54Null]"));
        }

        [Theory]
        [InlineData("[BgaInjector] 실패", "[BgaInjector]")]
        [InlineData("[제목 스크롤] 중단: x", "[제목 스크롤]")]
        [InlineData("태그 없음 [X]", null)]
        [InlineData("[닫히지 않음", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void TagOf_ReadsLeadingBracketTag(string message, string expected)
        {
            Assert.Equal(expected, ModLog.TagOf(message));
        }

        /// <summary>
        /// 훅·주입·핵심 코드에서 <c>ex.Message</c>를 로그로 남기는 호출은 예외 객체도 넘겨야 합니다(<c>MelonLogger</c> 직접 호출 금지).
        /// 예외: 상세 로그(<c>ModLog.Verbose</c>), 앨범 스캔(파일 I/O, 테스트 호스트용 SafeLog), 시작 점검 자체.
        /// </summary>
        [Fact]
        public void CatchLogs_PassExceptionObject()
        {
            string root = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2");
            string[] folders = { "Harmony", "Injectors", "Core" };
            string[] exempt =
            {
                "GameCompatibility.cs", "GameCompatibility.Contracts.cs", "GameCompatibility.Report.cs",
                "CompatReport.cs",
                "AlbumManager.cs", "AlbumManager.Scanning.cs", "AlbumManager.FolderReader.cs",
                "ResultScreenDiagnostics.cs"
            };
            var exMessage = new Regex(@"\bex\.Message\b");
            var offenders = folders
                .SelectMany(f => Directory.GetFiles(Path.Combine(root, f), "*.cs", SearchOption.AllDirectories))
                .Where(p => !exempt.Contains(Path.GetFileName(p)))
                .SelectMany(p =>
                {
                    var lines = File.ReadAllLines(p);
                    return Enumerable.Range(0, lines.Length)
                        .Where(i => exMessage.IsMatch(lines[i]) &&
                                    !lines[i].Contains("ModLog.Verbose(") &&
                                    !lines[i].Contains("RecordHookFailure(") &&
                                    !Regex.IsMatch(lines[i], @",\s*ex\)\s*;"))
                        .Select(i => Path.GetFileName(p) + ":" + (i + 1) + " " + lines[i].Trim());
                })
                .ToList();

            Assert.True(offenders.Count == 0, "예외 객체를 넘기지 않는 로그:\n" + string.Join("\n", offenders));
        }

        [Fact]
        public void CustomSeriesFilterLayoutMismatch_RecordsRuntimeIssue()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Harmony", "CustomSeriesFilterPatch.cs"));
            Assert.Contains("RecordRuntimeIssue(\"custom-series-filter-layout\", message)", source);
        }

        [Fact]
        public void KnownIssues_DocumentsR30b()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R30b.", text);
        }
    }
}
