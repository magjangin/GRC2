using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 37차 감사(2026-12-07, v0.9.16): hwa가 바뀌면 바뀐 곡 폴더만 다시 읽기(P42).
    /// AlbumManager 정적 상태를 바꾸므로 다른 앨범 테스트와 같은 비병렬 컬렉션에 둡니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound37Tests : IDisposable
    {
        private readonly string _hwa;

        static AuditRound37Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound37Tests()
        {
            _hwa = Path.Combine(Path.GetTempPath(), "grc2-r37-" + Guid.NewGuid().ToString("N"));
            WriteSong("song a", "A");
            WriteSong("song b", "B");
            File.WriteAllText(Path.Combine(_hwa, "readme.txt"), "root");
        }

        public void Dispose()
        {
            try { Directory.Delete(_hwa, recursive: true); } catch { }
        }

        private void WriteSong(string folder, string title)
        {
            string dir = Path.Combine(_hwa, folder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "hwa2.bms"), "#TITLE " + title + "\n#BPM 120\n#00111:01\n");
        }

        private void Touch(string folder)
        {
            string bms = Path.Combine(_hwa, folder, "hwa2.bms");
            File.AppendAllText(bms, "#00211:01\n");
            File.SetLastWriteTimeUtc(bms, DateTime.UtcNow.AddMinutes(5));
        }

        private Dictionary<string, ulong> Signatures(out ulong global)
        {
            var perFolder = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            global = AlbumManager.ComputeFolderSignature(_hwa, perFolder);
            return perFolder;
        }

        [Fact]
        public void PerFolderSignatures_AreKeyedByAlbumKey_AndSkipFontsFolder()
        {
            Directory.CreateDirectory(Path.Combine(_hwa, "fonts"));
            File.WriteAllText(Path.Combine(_hwa, "fonts", "LICENSE.txt"), "x");

            var perFolder = Signatures(out ulong global);

            Assert.Equal(new[] { ":root", "song a", "song b" }, Sorted(perFolder.Keys));
            Assert.Equal(AlbumManager.ComputeFolderSignature(_hwa), global);
            Assert.NotEqual(0UL, global);
        }

        [Fact]
        public void EditingOneFolder_ChangesOnlyThatFolderSignature()
        {
            var before = Signatures(out ulong globalBefore);
            Touch("song b");
            var after = Signatures(out ulong globalAfter);

            Assert.NotEqual(globalBefore, globalAfter);
            Assert.Equal(before[":root"], after[":root"]);
            Assert.Equal(before["song a"], after["song a"]);
            Assert.NotEqual(before["song b"], after["song b"]);
        }

        /// <summary>바뀌지 않은 폴더는 이전 스캔 결과(같은 AlbumInfo)를 쓰고, 바뀐 폴더만 다시 읽습니다.</summary>
        [Fact]
        public void ScanAlbums_RescansOnlyChangedFolders()
        {
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            Assert.Equal((3, 0), AlbumManager.LastScanCounts);
            var a1 = AlbumManager.GetAllAlbums()["song a"];
            var b1 = AlbumManager.GetAllAlbums()["song b"];

            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            Assert.Equal((0, 3), AlbumManager.LastScanCounts);
            Assert.Same(a1, AlbumManager.GetAllAlbums()["song a"]);

            Touch("song b");
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));

            Assert.Equal((1, 2), AlbumManager.LastScanCounts);
            Assert.Same(a1, AlbumManager.GetAllAlbums()["song a"]);
            Assert.NotSame(b1, AlbumManager.GetAllAlbums()["song b"]);
            Assert.True(AlbumManager.WasReusedInLastScan(Path.Combine(_hwa, "song a")));
            Assert.True(AlbumManager.WasReusedInLastScan(Path.Combine(_hwa, "song a") + Path.DirectorySeparatorChar));
            Assert.False(AlbumManager.WasReusedInLastScan(Path.Combine(_hwa, "song b")));
        }

        /// <summary>지문 없이 부르는 예전 방식은 늘 모두 다시 읽습니다. 사라진 폴더의 결과는 버려, 같은 이름으로 다시 생기면 새로 읽습니다.</summary>
        [Fact]
        public void ScanAlbums_WithoutSignatures_RescansAll_AndForgetsRemovedFolders()
        {
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            AlbumManager.ScanAlbums(_hwa);
            Assert.Equal((3, 0), AlbumManager.LastScanCounts);

            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            Directory.Delete(Path.Combine(_hwa, "song b"), recursive: true);
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            Assert.False(AlbumManager.GetAllAlbums().ContainsKey("song b"));

            WriteSong("song b", "B");
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            Assert.True(AlbumManager.GetAllAlbums().ContainsKey("song b"));
            Assert.False(AlbumManager.WasReusedInLastScan(Path.Combine(_hwa, "song b")));
        }

        /// <summary>다시 쓴 앨범도 이름·BMS 목록이 새로 읽은 것과 같습니다.</summary>
        [Fact]
        public void ReusedAlbum_MatchesFreshScan()
        {
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            AlbumManager.ScanAlbums(_hwa, Signatures(out _));
            var reused = AlbumManager.GetAllAlbums()["song a"];
            var fresh = AlbumManager.ScanAlbumFolder(Path.Combine(_hwa, "song a"));

            Assert.Equal(fresh.AlbumName, reused.AlbumName);
            Assert.Equal(fresh.BmsFiles, reused.BmsFiles);
            Assert.Equal(fresh.SongInfo?.Title, reused.SongInfo?.Title);
        }

        [Fact]
        public void KnownIssues_DocumentsIncrementalRescan()
        {
            string doc = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));

            Assert.Contains("P42", doc);
        }

        private static string[] Sorted(IEnumerable<string> keys)
        {
            var list = new List<string>(keys);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }
    }
}
