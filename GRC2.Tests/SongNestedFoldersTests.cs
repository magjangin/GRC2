using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 128차 감사(2026-12-12, v0.9.107): zip을 풀 때 폴더가 한 겹 더 생겨 <c>hwa\곡\곡\hwa2.bms</c>가 되면 모드와 <c>check_songs.ps1</c>이
    /// 그 곡을 아무 말 없이 건너뛰던 것(알려진_문제 G6). 이제 둘 다 "안쪽 폴더의 파일을 한 단계 올려 주세요"라고 알립니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // AlbumManager 정적 상태를 바꿈
    public class SongNestedFoldersTests
    {
        private static string NewRoot() => Path.Combine(Path.GetTempPath(), "grc2-128-" + Guid.NewGuid().ToString("N"));

        private static void Song(string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "hwa2.bms"), "#BPM 150\n#00111:01\n");
            File.WriteAllText(Path.Combine(folder, "info.txt"), "제목: 안쪽 곡\n");
        }

        [Fact]
        public void FindNestedSongFolder_FindsFirstFolderWithSongFiles()
        {
            string root = NewRoot();
            try
            {
                string outer = Path.Combine(root, "곡");
                Directory.CreateDirectory(Path.Combine(outer, "A 빈 폴더"));
                File.WriteAllText(Path.Combine(outer, "A 빈 폴더", "readme.md"), "곡 파일 아님");
                Song(Path.Combine(outer, "B 곡"));
                Song(Path.Combine(outer, "C 곡"));

                Assert.Equal("B 곡", AlbumManager.FindNestedSongFolder(outer));
                Assert.Null(AlbumManager.FindNestedSongFolder(Path.Combine(outer, "A 빈 폴더")));
                Assert.Null(AlbumManager.FindNestedSongFolder(Path.Combine(root, "없는 폴더")));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        /// <summary>게임처럼 지문과 함께 스캔하면 처음 한 번만 알리고, 폴더가 그대로면 다시 알리지 않습니다. 고치면 곡이 됩니다.</summary>
        [Fact]
        public void Scan_WarnsOnce_ThenSongAppearsAfterFix()
        {
            string root = NewRoot();
            string outer = Path.Combine(root, "zip 곡");
            Song(Path.Combine(outer, "zip 곡"));
            Song(Path.Combine(root, "정상 곡"));
            try
            {
                void Scan()
                {
                    var signatures = new Dictionary<string, ulong>();
                    AlbumManager.ComputeFolderSignature(root, signatures);
                    AlbumManager.ScanAlbums(root, signatures);
                }

                Scan();
                Assert.Equal(new[] { "zip 곡" + Path.DirectorySeparatorChar + "zip 곡" }, AlbumManager.LastNestedSongFolders.ToArray());
                Assert.Single(AlbumManager.GetAllAlbums());

                Scan();
                Assert.Empty(AlbumManager.LastNestedSongFolders);   // 바뀌지 않았으니 같은 경고를 되풀이하지 않음

                foreach (string file in Directory.GetFiles(Path.Combine(outer, "zip 곡")))
                    File.Move(file, Path.Combine(outer, Path.GetFileName(file)));
                Scan();
                Assert.Empty(AlbumManager.LastNestedSongFolders);
                Assert.Equal(2, AlbumManager.GetAllAlbums().Count);
            }
            finally
            {
                AlbumManager.ScanAlbums(Path.Combine(root, "없는 폴더"));
                Directory.Delete(root, true);
            }
        }

        /// <summary>hwa 폴더 자신(루트 곡)은 비어 있는 것이 보통이라 하위 폴더를 이유로 경고하지 않습니다.</summary>
        [Fact]
        public void EmptyRoot_IsNotWarned()
        {
            string root = NewRoot();
            Song(Path.Combine(root, "정상 곡"));
            try
            {
                AlbumManager.ScanAlbums(root);
                Assert.Empty(AlbumManager.LastNestedSongFolders);
            }
            finally
            {
                AlbumManager.ScanAlbums(Path.Combine(root, "없는 폴더"));
                Directory.Delete(root, true);
            }
        }

        /// <summary>check_songs.ps1도 같은 곡을 [문제]로 알립니다(게임 없이, 모드 DLL 없이).</summary>
        [Fact]
        public void CheckSongs_ReportsNestedFolder()
        {
            string game = NewRoot();
            string hwa = Path.Combine(game, "hwa");
            Song(Path.Combine(hwa, "zip 곡", "zip 곡"));
            Song(Path.Combine(hwa, "정상 곡"));
            try
            {
                string script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1");
                string Quote(string s) => "'" + s.Replace("'", "''") + "'";
                var result = CompatibilityReportFileTests.RunScript(script, $"-GamePath {Quote(game)} -ModDll {Quote(Path.Combine(game, "없음.dll"))}");
                Assert.Equal(1, result.ExitCode);
                Assert.Contains("[문제] zip 곡: 곡 파일이 없고 그 안의 'zip 곡' 폴더에 있어", result.Output);
                Assert.Contains("곡 2개, 문제 1건", result.Output);
            }
            finally
            {
                Directory.Delete(game, true);
            }
        }
    }
}
