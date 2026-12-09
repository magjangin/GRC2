using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Harmony;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 56차 감사(2026-12-09, v0.9.35): 스팀·DLC 우회(<c>SteamApiHijacker</c>)를 게임 디컴파일본 <c>cDlcDirector</c>와 대조했습니다(R32).
    /// DLC 폴더 고르기를 순수 함수로 떼어 실행마다 같은 폴더를 고르게 하고, DLC를 하나도 등록하지 못하면 호환성 보고서에 남깁니다.
    /// </summary>
    public class AuditRound56Tests
    {
        static AuditRound56Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string[] Indices(params string[] dirs) =>
            SteamApiHijacker.SelectDlcFolders(dirs).Select(p => p.Key + "=" + Path.GetFileName(p.Value)).ToArray();

        [Fact]
        public void SelectDlcFolders_KeepsOnlyPlainNumbers_InIndexOrder()
        {
            var result = Indices(@"C:\g\DataAddon\3", @"C:\g\DataAddon\1", @"C:\g\DataAddon\readme", @"C:\g\DataAddon\-2",
                @"C:\g\DataAddon\+4", @"C:\g\DataAddon\ 5", @"C:\g\DataAddon\6.0", @"C:\g\DataAddon\99999999999", @"C:\g\DataAddon\10");
            Assert.Equal(new[] { "1=1", "3=3", "10=10" }, result);
        }

        [Fact]
        public void SelectDlcFolders_SameIndex_PrefersGameNameRegardlessOfOrder()
        {
            Assert.Equal(new[] { "7=7" }, Indices(@"C:\g\DataAddon\007", @"C:\g\DataAddon\7", @"C:\g\DataAddon\07"));
            Assert.Equal(new[] { "7=7" }, Indices(@"C:\g\DataAddon\7", @"C:\g\DataAddon\07", @"C:\g\DataAddon\007"));
            // 게임 이름이 없으면 서수 순으로 앞선 이름(입력 순서와 무관).
            Assert.Equal(new[] { "7=007" }, Indices(@"C:\g\DataAddon\07", @"C:\g\DataAddon\007"));
            Assert.Equal(new[] { "7=007" }, Indices(@"C:\g\DataAddon\007", @"C:\g\DataAddon\07"));
        }

        [Fact]
        public void SelectDlcFolders_NullEmptyAndTrailingSeparators()
        {
            Assert.Empty(SteamApiHijacker.SelectDlcFolders(null));
            Assert.Empty(SteamApiHijacker.SelectDlcFolders(new string[] { null, "", @"C:\g\DataAddon\" }));
            Assert.Equal(new[] { "2" }, SteamApiHijacker.SelectDlcFolders(new[] { @"C:\g\DataAddon\2\" }).Select(p => p.Key.ToString()).ToArray());
        }

        /// <summary>
        /// 실제 게임 사본의 DataAddon 폴더가 모두 게임이 아는 DLC 번호(<c>cDlcDirector.msAppIdList</c>의 1번부터)인지 봅니다.
        /// 게임 업데이트로 DLC가 늘거나 목록 필드가 사라지면 여기서 알 수 있습니다. 사본이 없으면 건너뜁니다.
        /// </summary>
        [Fact]
        public void RealDataAddon_FoldersMatchGameDlcAppIdList()
        {
            string dataAddon = Path.Combine(TestAssemblyResolver.GamePath, "DataAddon");
            if (!Directory.Exists(dataAddon))
                return;

            var gameAsm = Assembly.Load("Assembly-CSharp");
            var director = gameAsm.GetType("IntiCreates.cDlcDirector");
            Assert.NotNull(director);
            var listField = director.GetField("msAppIdList", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.True(listField != null, "cDlcDirector.msAppIdList가 없습니다(게임 업데이트로 DLC 목록 구조가 바뀜). DLC 우회(SteamApiHijacker)를 다시 확인하세요.");
            int known = ((Array)listField.GetValue(null)).Length;

            var folders = SteamApiHijacker.SelectDlcFolders(Directory.GetDirectories(dataAddon));
            Assert.NotEmpty(folders);
            foreach (var folder in folders)
                Assert.True(folder.Key >= 1 && folder.Key < known, $"DLC 폴더 {folder.Key}는 게임 DLC 목록(1~{known - 1}) 밖입니다.");
        }

        [Fact]
        public void InitializePostfix_RecordsWhenNoDlcRegistered()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Harmony", "SteamApiHijacker.cs"));
            Assert.Contains("RecordRuntimeIssue(\"dlc-dataaddon-missing\"", source);
            Assert.Contains("RecordRuntimeIssue(\"dlc-none-registered\"", source);
            Assert.Contains("SelectDlcFolders(Directory.GetDirectories(dataAddonPath))", source);
        }

        /// <summary>54차 규칙(<c>ex.Message</c>)의 짝: 예외를 문자열로 통째로 넣는 <c>{ex}</c> 로그도 예외 객체를 넘겨야 보고서에 남습니다.</summary>
        [Fact]
        public void CatchLogs_InterpolatingWholeException_PassExceptionObject()
        {
            string root = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2");
            string[] folders = { "Harmony", "Injectors", "Core" };
            var whole = new Regex(@"\{ex\}|\bex\.ToString\(\)");
            var offenders = folders
                .SelectMany(f => Directory.GetFiles(Path.Combine(root, f), "*.cs", SearchOption.AllDirectories))
                .SelectMany(p =>
                {
                    var lines = File.ReadAllLines(p);
                    return Enumerable.Range(0, lines.Length)
                        .Where(i => whole.IsMatch(lines[i]) &&
                                    !lines[i].Contains("ModLog.Verbose(") &&
                                    !Regex.IsMatch(lines[i], @",\s*ex\)\s*;"))
                        .Select(i => Path.GetFileName(p) + ":" + (i + 1) + " " + lines[i].Trim());
                })
                .ToList();

            Assert.True(offenders.Count == 0, "예외 객체를 넘기지 않는 로그:\n" + string.Join("\n", offenders));
        }

        [Fact]
        public void KnownIssues_DocumentsR32()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R32.", text);
            Assert.Contains("SteamApiHijacker.SelectDlcFolders", text);
        }
    }
}
