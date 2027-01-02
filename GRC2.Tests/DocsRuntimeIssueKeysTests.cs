using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 63차 감사(2026-12-09, v0.9.42): 업데이트 대응 문서(R39).
    /// 보고서 <c>[실행 중]</c> 항목 키 12개와 접두사 2개가 업데이트 가이드에 하나도 없어, 보고서 문구를 보고 어디를 고칠지 코드를 뒤져야 했습니다.
    /// 이제 가이드에 키별 표가 있고, 코드와 표를 양쪽으로 대조합니다. HOOK_MAP이 기대 패치 메서드를 모두 다루는지도 대조합니다.
    /// </summary>
    public class DocsRuntimeIssueKeysTests
    {
        private static readonly string Root = TestSourceHelper.FindRepoRoot();

        static DocsRuntimeIssueKeysTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string Doc(params string[] parts) => File.ReadAllText(Path.Combine(Root, Path.Combine(parts)));

        /// <summary>코드의 <c>RecordRuntimeIssue("키"</c>. 키가 <c>"접두사:" +</c>로 시작하면 접두사(콜론까지)만 셉니다.</summary>
        private static HashSet<string> CodeKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var call = new Regex("RecordRuntimeIssue\\(\\s*\"([^\"]+)\"\\s*(\\+)?");
            foreach (string file in Directory.GetFiles(Path.Combine(Root, "GRC2"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match m in call.Matches(File.ReadAllText(file)))
                {
                    string key = m.Groups[1].Value;
                    Assert.True(!m.Groups[2].Success || key.EndsWith(":", StringComparison.Ordinal),
                        $"{Path.GetFileName(file)}: 이어 붙이는 키는 '접두사:' 꼴이어야 표와 대조할 수 있습니다({key}).");
                    keys.Add(key);
                }
            }
            return keys;
        }

        private static string RuntimeTable()
        {
            string guide = Doc("GRC 리드미", "maintenance", "업데이트_대응_가이드.md");
            int start = guide.IndexOf("## 보고서 `[실행 중]` 항목 표", StringComparison.Ordinal);
            Assert.True(start >= 0, "업데이트 가이드에 [실행 중] 항목 표가 없습니다.");
            int end = guide.IndexOf("\n## ", start + 5, StringComparison.Ordinal);
            return end < 0 ? guide.Substring(start) : guide.Substring(start, end - start);
        }

        /// <summary>표의 각 행 첫 칸에 적힌 키(백틱 안).</summary>
        private static HashSet<string> TableKeys() =>
            new HashSet<string>(
                Regex.Matches(RuntimeTable(), "(?m)^\\| `([a-z0-9:-]+)`").Cast<Match>().Select(m => m.Groups[1].Value),
                StringComparer.Ordinal);

        [Fact]
        public void EveryRuntimeIssueKeyInCode_IsExplainedInUpdateGuide()
        {
            var code = CodeKeys();
            Assert.True(code.Count >= 14, "키를 너무 적게 찾았습니다: " + code.Count);
            var missing = code.Where(k => !TableKeys().Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
            Assert.True(missing.Count == 0, "업데이트_대응_가이드.md의 [실행 중] 항목 표에 없는 키: " + string.Join(", ", missing));
        }

        [Fact]
        public void EveryKeyInUpdateGuideTable_StillExistsInCode()
        {
            var stale = TableKeys().Where(k => !CodeKeys().Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
            Assert.True(stale.Count == 0, "코드에서 사라진 키가 표에 남아 있습니다: " + string.Join(", ", stale));
        }

        /// <summary>업데이트 뒤 보고서의 "빠진 패치 메서드" 이름으로 HOOK_MAP을 찾으므로, 기대 목록의 모든 이름이 HOOK_MAP에 있어야 합니다.</summary>
        [Fact]
        public void HookMap_CoversEveryExpectedPatchedMethod()
        {
            string hookMap = Doc("GRC 리드미", "maintenance", "HOOK_MAP.md");
            var expected = (string[])typeof(GameCompatibility)
                .GetField("ExpectedPatchedMethods", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);

            Assert.Equal(GameCompatibility.ExpectedPatchedMethodCount, expected.Length);
            var missing = expected.Where(name => hookMap.IndexOf(name, StringComparison.Ordinal) < 0).ToList();
            Assert.True(missing.Count == 0, "HOOK_MAP.md에 없는 패치 대상: " + string.Join(", ", missing));
        }

        [Fact]
        public void KnownIssues_DocumentsR39()
        {
            string text = TestSourceHelper.ReadKnownIssues();
            Assert.Contains("### R39.", text);
        }
    }
}
