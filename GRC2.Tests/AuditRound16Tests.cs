using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Injectors;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 16차 감사(v0.8.5) 테스트 게이트·BGA/노트/아트워크 안전성 및 문서 링크 무결성을 검증합니다.
    /// </summary>
    public class AuditRound16Tests
    {
        private static readonly string[] IgnoredDocSegments =
        {
            "archive",
            "Decompiled",
            "Decompiled-outline",
            "GRC2-outline",
            "dist",
            ".git",
            "bin",
            "obj"
        };

        [Fact]
        public void MarkdownDocs_AllRelativeLinksResolveToExistingFiles()
        {
            string repoRoot = FindRepoRoot();
            var linkRegex = new Regex(@"\[[^\]]*\]\(([^)]+)\)", RegexOptions.Compiled);
            var fencedBlockRegex = new Regex(@"```.*?```", RegexOptions.Singleline | RegexOptions.Compiled);
            var broken = new List<string>();
            int checkedFiles = 0;

            foreach (string mdPath in Directory.EnumerateFiles(repoRoot, "*.md", SearchOption.AllDirectories))
            {
                if (IsIgnoredPath(repoRoot, mdPath))
                    continue;

                checkedFiles++;
                string text = fencedBlockRegex.Replace(File.ReadAllText(mdPath), string.Empty);
                string mdDir = Path.GetDirectoryName(mdPath) ?? repoRoot;

                foreach (Match match in linkRegex.Matches(text))
                {
                    string href = match.Groups[1].Value.Trim();
                    if (string.IsNullOrEmpty(href) ||
                        href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                        href.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int hashIdx = href.IndexOf('#');
                    string pathPart = hashIdx >= 0 ? href.Substring(0, hashIdx) : href;
                    if (string.IsNullOrEmpty(pathPart))
                        continue;

                    string unescaped = Uri.UnescapeDataString(pathPart);
                    string targetPath = Path.GetFullPath(Path.Combine(mdDir, unescaped));
                    if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
                    {
                        string rel = mdPath.Substring(repoRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        broken.Add($"{rel} -> {href}");
                    }
                }
            }

            Assert.True(checkedFiles >= 20, $"검사한 마크다운 문서 수가 너무 적습니다: {checkedFiles}");
            Assert.True(broken.Count == 0, "깨진 상대 링크가 있습니다:\n" + string.Join("\n", broken));
        }

        [Fact]
        public void GameCompatibilityTests_StripComments_PreservesUrlInsideStringLiteral()
        {
            var method = typeof(GameCompatibilityTests).GetMethod("StripComments", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);

            const string sample = "string url = \"https://example.com//path\"; /* block */ int x = 1; // line\nstring ok = \"NoteSize.Scale1\";";
            string stripped = (string)method.Invoke(null, new object[] { sample });

            Assert.Contains("\"https://example.com//path\"", stripped);
            Assert.Contains("\"NoteSize.Scale1\"", stripped);
            Assert.DoesNotContain("block", stripped);
            Assert.DoesNotContain("line", stripped);
        }

        [Fact]
        public void NoteArrayHooks_UpdateBmsNotes_NullClearsPreviousNotes()
        {
            var field = typeof(NoteArrayHooks).GetField("_bmsNotes", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            var original = field.GetValue(null) as List<BmsNote>;

            try
            {
                NoteArrayHooks.UpdateBmsNotes(new List<BmsNote> { new BmsNote { Time = 1.0f } });
                var loaded = field.GetValue(null) as List<BmsNote>;
                Assert.NotNull(loaded);
                Assert.Single(loaded);

                NoteArrayHooks.UpdateBmsNotes(null);
                var cleared = field.GetValue(null) as List<BmsNote>;
                Assert.NotNull(cleared);
                Assert.Empty(cleared);
            }
            finally
            {
                field.SetValue(null, original ?? new List<BmsNote>());
            }
        }

        [Fact]
        public void BgaInjector_Reset_ClearsInjectedAndIncrementsGeneration()
        {
            var genField = typeof(BgaInjector).GetField("_generation", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(genField);

            int before = (int)genField.GetValue(null);
            try
            {
                BgaInjector.Reset();
                int after = (int)genField.GetValue(null);

                Assert.Equal(before + 1, after);
                Assert.False(BgaInjector.IsInjected);
                Assert.False(BgaInjector.IsExhausted);
            }
            finally
            {
                genField.SetValue(null, before);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void ArtworkImageFinder_NullOrEmptyName_ReturnsNull(string objectName)
        {
            var method = typeof(ArtworkImageFinder).GetMethod("FindArtworkImage", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(method);
            Assert.Null(method.Invoke(null, new object[] { objectName }));
        }

        private static bool IsIgnoredPath(string repoRoot, string fullPath)
        {
            string rel = fullPath.Substring(repoRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string[] parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (string part in parts)
            {
                foreach (string ignored in IgnoredDocSegments)
                {
                    if (string.Equals(part, ignored, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GRC2.sln")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return dir.FullName;
        }
    }
}
