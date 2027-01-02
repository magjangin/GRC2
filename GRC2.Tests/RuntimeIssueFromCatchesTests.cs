using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 153차 감사(풀코스 2회차): catch가 예외 객체를 넘기지 않아 게임 업데이트 신호(MissingMemberException 등)가
    /// compat_report.txt에 남지 않던 곳(AlbumManager 5곳, NoteCreateDataBuilder 역조회).
    /// </summary>
    [Collection("ModLog 전역 상태")]   // 실행 중 경고(전역)를 더함
    public class RuntimeIssueFromCatchesTests
    {
        private static readonly Regex MessageOnlySafeLog =
            new Regex(@"ModLog\.Safe(?:Error|Warning)\(\$""[^""]*\{ex\.Message\}""\);", RegexOptions.Compiled);

        private static string ReadSource(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        [Theory]
        [InlineData("AlbumManager.cs")]
        [InlineData("AlbumManager.FolderReader.cs")]
        [InlineData("AlbumManager.Scanning.cs")]
        public void AlbumManager_CatchLogsPassExceptionObject(string file)
        {
            string source = ReadSource("GRC2", "Core", file);
            Match bad = MessageOnlySafeLog.Match(source);
            Assert.False(bad.Success, file + ": 예외 객체 없이 ex.Message만 찍습니다 → " + bad.Value);
        }

        [Fact]
        public void ModLog_SafeErrorWithException_RecordsUpdateSignal()
        {
            MethodInfo method = typeof(ModLog).GetMethod("SafeError",
                BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string), typeof(Exception) }, null);
            Assert.NotNull(method);

            int before = GameCompatibility.RuntimeIssueKeyCount;
            string unique = "noticeChanged153_" + Guid.NewGuid().ToString("N");
            method.Invoke(null, new object[] { "[AlbumManager] 앨범 선택 오류: 시험", new MissingMethodException("cMusicSelectSceneUIUpdater", unique) });
            Assert.True(GameCompatibility.RuntimeIssueKeyCount > before, "MissingMethodException이 보고서 실행 중 경고로 남지 않았습니다.");
        }

        [Fact]
        public void NoteCreateDataBuilder_LookupCatchIsLoggedWithException()
        {
            string source = ReadSource("GRC2", "Builders", "NoteCreateDataBuilder.cs");
            Assert.DoesNotContain("catch\r\n            {\r\n                return null;", source.Replace("\r\n", "\n").Replace("\n", "\r\n"), StringComparison.Ordinal);
            Assert.Contains("ModLog.WarningThrottled(\"note-lookup\"", source, StringComparison.Ordinal);
        }
    }
}
