using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 62차 감사(2026-12-09, v0.9.41): 도구 스크립트(<c>tools/</c>)(R38).
    /// 릴리스 스크립트는 태그를 푸시한 뒤 GitHub 릴리스 생성이 실패하면 다시 실행해도 "태그가 이미 있음"에서 막혔습니다. 이제 이어서 게시합니다.
    /// 곡 점검 스크립트는 PNG/JPG가 아닌 이미지(모드가 아트워크로 쓰지 못함, R36)도 알립니다. 모드와 고르는 확장자가 같은지도 대조합니다.
    /// </summary>
    public class AuditRound62Tests : IDisposable
    {
        private static readonly string Root = TestSourceHelper.FindRepoRoot();
        private static readonly string CheckSongs = Path.Combine(Root, "tools", "check_songs.ps1");
        private readonly string _temp;
        private readonly string _game;

        static AuditRound62Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound62Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r62-" + Guid.NewGuid().ToString("N"));
            _game = Path.Combine(_temp, "Game");
            Directory.CreateDirectory(Path.Combine(_game, "hwa"));
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private void Song(string name, params (string File, byte[] Bytes)[] files)
        {
            string dir = Path.Combine(_game, "hwa", name);
            Directory.CreateDirectory(dir);
            foreach (var (file, bytes) in files)
                File.WriteAllBytes(Path.Combine(dir, file), bytes);
        }

        private static readonly byte[] Bms = Encoding.ASCII.GetBytes("#TITLE x");
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };
        private static readonly byte[] Jpg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46 };

        [Fact]
        public void CheckSongs_NotesImagesThatAreNotPngOrJpg()
        {
            Song("Bad", ("a.bms", Bms), ("cover.png", new byte[] { 1, 2, 3 }));
            Song("Empty", ("a.bms", Bms), ("cover.jpg", new byte[0]));
            Song("GoodPng", ("a.bms", Bms), ("cover.png", Png));
            Song("JpgNamedPng", ("a.bms", Bms), ("cover.png", Jpg));   // 모드는 내용으로 가리므로 문제 아님

            var result = AuditRound42Tests.RunScript(CheckSongs, "-GamePath '" + _game.Replace("'", "''") + "'");

            Assert.Equal(0, result.ExitCode);   // 아트워크만 빠지고 곡은 플레이되므로 참고(·)로만 알림
            string[] lines = result.Output.Replace("\r\n", "\n").Split('\n');
            Assert.Equal(2, lines.Count(l => l.Contains("PNG/JPG가 아닙니다")));
            Assert.Contains(lines, l => l.Contains("이미지 cover.png이(가) PNG/JPG가 아닙니다"));
            Assert.Contains(lines, l => l.Contains("이미지 cover.jpg이(가) PNG/JPG가 아닙니다"));
        }

        private static HashSet<string> ModExtensions(string field) =>
            new HashSet<string>(
                (HashSet<string>)typeof(AlbumManager).GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null),
                StringComparer.OrdinalIgnoreCase);

        private static HashSet<string> ScriptExtensions(string variable)
        {
            string script = File.ReadAllText(CheckSongs);
            Match m = Regex.Match(script, @"\$" + variable + @" = First-ByName \$files @\(([^)]*)\)");
            Assert.True(m.Success, variable + " 선택 줄을 찾지 못했습니다.");
            return new HashSet<string>(Regex.Matches(m.Groups[1].Value, @"'([^']+)'").Cast<Match>().Select(x => x.Groups[1].Value), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>모드에 확장자를 더하거나 빼면 곡 점검 스크립트도 같이 고쳐야 합니다(다르면 스크립트가 엉뚱한 파일을 보여 줌).</summary>
        [Fact]
        public void CheckSongs_UsesSameExtensionsAsMod()
        {
            Assert.True(ModExtensions("BmsExtensions").SetEquals(ScriptExtensions("bms")), "BMS 확장자가 모드(AlbumManager.BmsExtensions)와 다릅니다.");
            Assert.True(ModExtensions("ImageExtensions").SetEquals(ScriptExtensions("image")), "이미지 확장자가 모드(AlbumManager.ImageExtensions)와 다릅니다.");
        }

        [Fact]
        public void ReleaseScript_ResumesWhenTagExistsWithoutRelease()
        {
            string script = File.ReadAllText(Path.Combine(Root, "tools", "release.ps1")).Replace("\r\n", "\n");

            Assert.DoesNotContain("if (git tag --list $tag) { throw", script);
            Assert.Contains("if ($tagCommit -ne (git rev-parse HEAD).Trim()) { throw", script);
            Assert.Contains("if (Test-NativeSucceeds { gh release view $tag }) { throw", script);
            Assert.Contains("if (-not $resumeTag) { Invoke-Native 'git tag' { git tag -a $tag -m \"GRC2 $tag\" } }", script);

            int resume = script.IndexOf("$resumeTag = $true", StringComparison.Ordinal);
            int push = script.IndexOf("Invoke-Native 'git push (태그)'", StringComparison.Ordinal);
            int release = script.IndexOf("Invoke-Native 'gh release create'", StringComparison.Ordinal);
            Assert.True(resume > 0 && push > resume && release > push, "이어서 게시할 때도 태그 푸시와 릴리스 생성을 거쳐야 합니다.");
        }

        [Fact]
        public void KnownIssues_DocumentsR38()
        {
            string text = File.ReadAllText(Path.Combine(Root, "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R38.", text);
        }
    }
}
