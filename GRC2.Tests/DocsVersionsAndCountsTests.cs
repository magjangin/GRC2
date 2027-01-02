using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 40차 감사(2026-12-07, v0.9.19): 인수인계 문서의 버전·테스트 수·계약 수가 코드와 어긋나지 않게(F5).
    /// 문서 숫자는 손으로 고쳐 왔고, 고치는 걸 잊으면 다음 세션이 틀린 기준으로 시작합니다.
    /// </summary>
    public class DocsVersionsAndCountsTests
    {
        static DocsVersionsAndCountsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        private const string HistoryHeading = "### 7.2 회차별 기록 (최신이 위)";

        private static string ReadRepo(params string[] parts)
        {
            return File.ReadAllText(Path.Combine(new[] { TestSourceHelper.FindRepoRoot() }.Concat(parts).ToArray()));
        }

        private static string SessionNotes()
        {
            return ReadRepo("docs", "handover", "session-notes.md").Replace("\r\n", "\n");
        }

        private static string ModVersion()
        {
            var match = Regex.Match(ReadRepo("GRC2", "Properties", "AssemblyInfo.cs"), "\"GUNVOLT RECORDS Cychronicle\", \"([0-9]+\\.[0-9]+\\.[0-9]+)\"");
            Assert.True(match.Success, "AssemblyInfo.cs에서 MelonInfo 버전을 찾지 못했습니다.");
            return match.Groups[1].Value;
        }

        /// <summary>허브·README·환경 문서·CHANGELOG가 말하는 현재 버전이 AssemblyInfo와 같습니다.</summary>
        [Fact]
        public void VersionMentions_MatchAssemblyInfo()
        {
            string version = ModVersion();
            string env = ReadRepo("docs", "handover", "environment-and-hooks.md");
            var changelogTop = Regex.Match(ReadRepo("CHANGELOG.md"), "^## \\[([0-9]+\\.[0-9]+\\.[0-9]+)\\]", RegexOptions.Multiline);

            Assert.Contains($"(v{version}, ", ReadRepo("AGENTS.md"));
            Assert.Contains($" v{version} 기준", ReadRepo("README.md"));
            Assert.Contains($"커스텀 차트 모드(v{version}, ", env);
            Assert.Contains($"\"GUNVOLT RECORDS Cychronicle\", \"{version}\", \"화영왕\"", env);
            Assert.True(changelogTop.Success, "CHANGELOG.md에 ## [버전] 제목이 없습니다.");
            Assert.Equal(version, changelogTop.Groups[1].Value);
        }

        /// <summary>회차별 기록의 맨 위 항목이 현재 버전입니다(새 회차를 적지 않고 릴리스하면 실패).</summary>
        [Fact]
        public void SessionNotes_LatestEntryIsCurrentVersion()
        {
            string notes = SessionNotes();
            int heading = notes.IndexOf(HistoryHeading + "\n\n", StringComparison.Ordinal);
            Assert.True(heading >= 0, "session-notes.md에 '" + HistoryHeading + "' 절이 없습니다.");

            string first = notes.Substring(heading + HistoryHeading.Length + 2).Split('\n')[0];
            Assert.StartsWith("- **", first);
            Assert.Contains($" v{ModVersion()}(", first);
        }

        /// <summary>
        /// "게임 PC 기준 n개"가 실제 테스트 수와 같습니다. xUnit이 찾는 것과 같게 [Fact]는 1개, [Theory]는 [InlineData] 줄 수로 셉니다
        /// (이 저장소의 테스트는 MemberData·ClassData·Skip을 쓰지 않음 — 쓰게 되면 이 셈도 고칠 것).
        /// </summary>
        [Fact]
        public void SessionNotes_TestCountMatchesDiscoveredTests()
        {
            int count = CountDiscoverableTests(typeof(DocsVersionsAndCountsTests).Assembly);
            var match = Regex.Match(SessionNotes(), "후 게임 PC 기준 ([0-9]+)개");

            Assert.True(match.Success, "session-notes.md에 '후 게임 PC 기준 n개'가 없습니다.");
            Assert.Equal(count, int.Parse(match.Groups[1].Value));
        }

        internal static int CountDiscoverableTests(Assembly assembly)
        {
            int count = 0;
            foreach (var type in assembly.GetTypes())
            {
                if (!type.IsClass || type.IsAbstract && !type.IsSealed || !(type.IsPublic || type.IsNestedPublic))
                    continue;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (!method.IsDefined(typeof(FactAttribute), true))
                        continue;
                    Assert.False(method.IsDefined(typeof(MemberDataAttribute), true), type.Name + "." + method.Name + ": MemberData는 이 셈이 모릅니다.");
                    Assert.False(method.IsDefined(typeof(ClassDataAttribute), true), type.Name + "." + method.Name + ": ClassData는 이 셈이 모릅니다.");
                    count += method.IsDefined(typeof(TheoryAttribute), true)
                        ? method.GetCustomAttributes(typeof(InlineDataAttribute), true).Length
                        : 1;
                }
            }
            return count;
        }

        /// <summary>"필드 n개·상수 n개·씬 n개"가 시작 점검 로그가 낼 숫자와 같습니다(인게임 로그와 대조할 기준).</summary>
        [Fact]
        public void SessionNotes_ContractCountsMatchCode()
        {
            var match = Regex.Match(SessionNotes(), "필드 ([0-9]+)개·상수 ([0-9]+)개·씬 ([0-9]+)개");

            Assert.True(match.Success, "session-notes.md에 '필드 n개·상수 n개·씬 n개'가 없습니다.");
            Assert.Equal(GameCompatibility.FieldContracts.Length, int.Parse(match.Groups[1].Value));
            Assert.Equal(GameCompatibility.ConstantContracts.Length, int.Parse(match.Groups[2].Value));
            Assert.Equal(GameSceneNames.ExactNames.Length + 1, int.Parse(match.Groups[3].Value));
        }

        /// <summary>
        /// 상시 메모 → 회차별 기록 → 옛 인게임 기록 → 개관 순서를 지키고, 위쪽 절에는 한 줄짜리 거대 문단이 다시 생기지 않습니다
        /// (예전에는 5천 자 넘는 머리말이 문서 맨 위에 있어 정작 다음 할 일을 찾기 어려웠음).
        /// </summary>
        [Fact]
        public void SessionNotes_KeepsReadableStructure()
        {
            string notes = SessionNotes();
            string[] headings =
            {
                "### 7.1 상시 메모 (작업 전에 읽을 것)",
                HistoryHeading,
                "### 7.3 2026-11-16~11-20 인게임 확인·미확인 기록",
                "## 감사 이력 개관",
            };
            int previous = -1;
            foreach (var heading in headings)
            {
                int index = notes.IndexOf(heading, StringComparison.Ordinal);
                Assert.True(index > previous, "session-notes.md 절 순서가 다릅니다: " + heading);
                previous = index;
            }

            string upper = notes.Substring(0, previous);
            foreach (var line in upper.Split('\n'))
                Assert.True(line.Length <= 2000, "session-notes.md 위쪽 절의 줄이 너무 깁니다(" + line.Length + "자): " + line.Substring(0, Math.Min(60, line.Length)));

            string always = notes.Substring(notes.IndexOf(headings[0], StringComparison.Ordinal), notes.IndexOf(HistoryHeading, StringComparison.Ordinal) - notes.IndexOf(headings[0], StringComparison.Ordinal));
            Assert.Contains("release.ps1 -Publish -Deploy", always);
            Assert.DoesNotContain("1절의 Build ID", notes.Replace("environment-and-hooks.md) 1절의 Build ID", ""));
        }

        [Fact]
        public void KnownIssues_DocumentsF5()
        {
            Assert.Contains("### F5.", TestSourceHelper.ReadKnownIssues());
        }
    }
}
