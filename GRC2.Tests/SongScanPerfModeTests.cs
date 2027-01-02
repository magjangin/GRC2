using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 122차 감사(2026-12-12, v0.9.101): 곡이 많을 때 시작·스캔 시간이 곡 수에 비례하는지 재는 방법(<c>GRC2_PERF_SONGS</c>)을 넣었습니다(알려진_문제 P47).
    /// 측정용 곡이 실제 곡처럼 읽히는지(제목·아티스트·캐릭터·난이도, 파일 네 종류) 봅니다. 그래야 측정이 빈 폴더를 재지 않습니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // AlbumManager 정적 상태를 바꿈: 병렬로 돌면 서로의 등록을 지움(125차)
    public class SongScanPerfModeTests
    {
        [Fact]
        public void RealisticSongs_ScanLikeRealSongs()
        {
            string root = SongSortSpeedTests.MakeRealisticSongs(12);
            try
            {
                Assert.Equal(12 * 4, Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length);

                AlbumManager.ScanAlbums(root);
                var albums = AlbumManager.GetAllAlbums();
                Assert.Equal(12, albums.Count);
                var first = albums.Values.Single(a => a.AlbumName == "곡 000");
                Assert.Equal("곡 0", first.SongInfo.Title);
                Assert.Single(first.BmsFiles);
                Assert.Single(first.BgmFiles);
                Assert.Single(first.ImageFiles);
            }
            finally
            {
                AlbumManager.ScanAlbums(Path.Combine(root, "없는 폴더"));
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void PerfDocs_DescribeSongCountMode()
        {
            string doc = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "docs", "handover", "build-and-release.md"));
            Assert.Contains("GRC2_PERF_SONGS", doc);
        }
    }
}
