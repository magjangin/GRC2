using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 52차 감사(2026-12-09, v0.9.31): 게임 업데이트 뒤 빠진 훅을 개수가 아니라 이름으로 알려 줍니다(R29).
    /// </summary>
    public class HookMissingByNameTests
    {
        static HookMissingByNameTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>모드에 넣은 기대 훅 이름 목록이 실제 패치 대상과 같습니다(훅을 넣거나 빼면 실패).</summary>
        [Fact]
        public void ExpectedPatchedMethods_MatchModPatchTargets()
        {
            var actual = DocsHookMapTests.CollectPatchTargets()
                .Select(GameCompatibility.FormatPatchedMethod)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

            Assert.True(actual.SequenceEqual(GameCompatibility.ExpectedPatchedMethods),
                "GameCompatibility.ExpectedPatchedMethods를 아래 목록으로 바꾸세요:\n" +
                string.Join("\n", actual.Select(n => "            \"" + n + "\",")));
            Assert.Equal(GameCompatibility.ExpectedPatchedMethodCount, GameCompatibility.ExpectedPatchedMethods.Length);
        }

        [Fact]
        public void ExpectedPatchedMethods_AreSortedOrdinal()
        {
            var sorted = GameCompatibility.ExpectedPatchedMethods.OrderBy(s => s, StringComparer.Ordinal).ToArray();
            Assert.Equal(sorted, GameCompatibility.ExpectedPatchedMethods);
        }

        [Fact]
        public void FindMissingPatchedMethods_ComparesWithMultiplicity()
        {
            var expected = new[] { "A.Run", "B.Get", "B.Get", "C.Set" };
            var actual = new[] { "B.Get", "C.Set", "Z.Extra", null };

            var missing = GameCompatibility.FindMissingPatchedMethods(expected, actual);

            Assert.Equal(new[] { "A.Run", "B.Get" }, missing);
            Assert.Empty(GameCompatibility.FindMissingPatchedMethods(null, actual));
            Assert.Equal(new[] { "A.Run" }, GameCompatibility.FindMissingPatchedMethods(new[] { "A.Run" }, null));
        }

        [Fact]
        public void DescribeMissingPatchedMethods_NamesEachHook()
        {
            Assert.Null(GameCompatibility.DescribeMissingPatchedMethods(new string[0]));
            string text = GameCompatibility.DescribeMissingPatchedMethods(new[] { "cA.foo", "cB.bar" });
            Assert.Contains("2개", text);
            Assert.Contains("cA.foo, cB.bar", text);
            Assert.Contains("HOOK_MAP.md", text);
        }

        [Fact]
        public void FormatPatchedMethod_UsesShortDeclaringTypeName()
        {
            var method = typeof(GameCompatibility).GetMethod(nameof(GameCompatibility.RecordHookFailure));
            Assert.Equal("GameCompatibility.RecordHookFailure", GameCompatibility.FormatPatchedMethod(method));
            Assert.Equal("?", GameCompatibility.FormatPatchedMethod(null));
        }

        /// <summary>보고서 끝의 [패치된 메서드] 절을 쓰고 다시 읽습니다. 절이 없는 옛 보고서는 빈 목록입니다.</summary>
        [Fact]
        public void CompatReport_PatchedMethodsSection_RoundTrips()
        {
            var report = new CompatReport { PatchedMethods = 2 };
            report.SetPatchedMethodNames(new[] { "cA.foo", "", null, "cB.bar" });
            report.AddProblem("문제 하나");
            report.AddRuntimeIssue("실행 중 하나");
            string text = report.Format();

            Assert.EndsWith(CompatReport.PatchedMethodsHeading + "\r\n- cA.foo\r\n- cB.bar\r\n", text);
            Assert.Equal(new[] { "cA.foo", "cB.bar" }, CompatReport.ParsePatchedMethodNames(text));

            // 같은 본문의 [문제]·[실행 중] 절은 이름 목록에 섞이지 않습니다.
            string old = "verdict=pass\r\n\r\n[문제]\r\n- 없음\r\n\r\n[실행 중]\r\n- 없음\r\n";
            Assert.Empty(CompatReport.ParsePatchedMethodNames(old));
            Assert.Empty(CompatReport.ParsePatchedMethodNames(new CompatReport().Format()));
        }

        /// <summary>check_game_version.ps1이 빈 줄까지 읽는 [문제] 절 뒤에 새 절이 붙어도 문제 줄만 읽힙니다.</summary>
        [Fact]
        public void CompatReport_ProblemsSectionStillEndsAtBlankLine()
        {
            var report = new CompatReport();
            report.SetPatchedMethodNames(new[] { "cA.foo" });
            report.AddProblem("문제 하나");
            string text = report.Format();

            string problems = Regex.Match(text, "(?ms)^\\[문제\\]\\r?\\n(.*?)(?:\\r?\\n\\r?\\n|\\z)").Groups[1].Value;
            Assert.Equal("- 문제 하나", problems);
        }

        /// <summary>문서 주석이 두 개 겹쳐 붙지 않습니다(CompatReport.TryWrite 설명이 TryRewrite 위에 붙어 있었음).</summary>
        [Fact]
        public void SourceDocComments_AreNotStacked()
        {
            string root = TestSourceHelper.FindRepoRoot();
            var offenders = Directory.GetFiles(Path.Combine(root, "GRC2"), "*.cs", SearchOption.AllDirectories)
                .Where(p => p.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0 &&
                            p.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0)
                .SelectMany(p =>
                {
                    var lines = File.ReadAllLines(p);
                    return Enumerable.Range(1, Math.Max(0, lines.Length - 1))
                        .Where(i => lines[i].Trim().StartsWith("/// <summary>", StringComparison.Ordinal) &&
                                    lines[i - 1].Trim().EndsWith("</summary>", StringComparison.Ordinal) &&
                                    lines[i - 1].Trim().StartsWith("///", StringComparison.Ordinal))
                        .Select(i => Path.GetFileName(p) + ":" + (i + 1));
                })
                .ToList();

            Assert.True(offenders.Count == 0, "겹친 <summary>: " + string.Join(", ", offenders));
        }
    }
}
