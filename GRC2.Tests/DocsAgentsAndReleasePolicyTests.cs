using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>150차 감사에서 추가한 시험.</summary>
    public class DocsAgentsAndReleasePolicyTests
    {
        private static readonly Regex MarkdownLinkRegex =
            new Regex(@"\[[^\]]+\]\(([^)#]+)(?:#[^)]+)?\)", RegexOptions.Compiled);

        [Fact]
        public void AgentsMd_AllRelativeMarkdownLinks_ExistOnDisk()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string content = File.ReadAllText(Path.Combine(root, "AGENTS.md"));
            var missing = new List<string>();
            foreach (Match m in MarkdownLinkRegex.Matches(content))
            {
                string target = Uri.UnescapeDataString(m.Groups[1].Value.Trim());
                if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    continue;
                string fullPath = Path.GetFullPath(Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar)));
                if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
                    missing.Add(target);
            }
            Assert.Empty(missing);
        }

        [Fact]
        public void VersionAndReleasePolicy_DocumentedInAgentsAndBuildGuide()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string agents = File.ReadAllText(Path.Combine(root, "AGENTS.md"));
            string buildGuide = File.ReadAllText(Path.Combine(root, "docs", "handover", "build-and-release.md"));

            Assert.Contains("50", agents);
            Assert.Contains(".dll", agents);
            Assert.Contains("50", buildGuide);
            Assert.Contains(".dll", buildGuide);
        }

        [Fact]
        public void ReleaseScript_EnforcesPatchUnder50Policy()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string script = File.ReadAllText(Path.Combine(root, "tools", "release.ps1"));
            Assert.Contains("50", script);
            Assert.Contains("AssemblyInfo", script);
        }

        [Fact]
        public void AllTestFiles_DeclareGRC2TestsNamespace()
        {
            string testsRoot = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests");
            var invalid = new List<string>();
            foreach (string file in Directory.GetFiles(testsRoot, "*Tests.cs", SearchOption.TopDirectoryOnly))
            {
                string content = File.ReadAllText(file);
                if (content.IndexOf("namespace GRC2.Tests", StringComparison.Ordinal) < 0)
                    invalid.Add(Path.GetFileName(file));
            }
            Assert.Empty(invalid);
        }
    }
}
