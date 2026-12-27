using System;
using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 맥에서 USB·네트워크 폴더로 옮긴 곡에는 파일마다 부속 파일(<c>._이름</c>)이 붙습니다(2026-12-27). 확장자가 진짜와 같고 이름순 맨 앞이라
    /// 모드가 그것을 채보·음원·자켓으로 골라 노트 없는 곡이 됐습니다.
    /// </summary>
    public class MacSidecarFileTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "grc2_sidecar_" + Guid.NewGuid().ToString("N"));

        public MacSidecarFileTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void ScanAlbumFolder_IgnoresSidecarFiles()
        {
            foreach (string name in new[] { "hwa2.bms", "cover.png", "song.ogg", "video.mp4", "곡.txt" })
            {
                File.WriteAllText(Path.Combine(_folder, name), name == "곡.txt" ? "곡 제목 : 진짜" : "#TITLE x");
                File.WriteAllBytes(Path.Combine(_folder, "._" + name), new byte[4096]);
            }

            foreach (string[] known in new[] { null, Array.ConvertAll(Directory.GetFiles(_folder), Path.GetFileName) })
            {
                var album = AlbumManager.ScanAlbumFolder(_folder, known);
                Assert.Equal("hwa2.bms", Path.GetFileName(Assert.Single(album.BmsFiles)));
                Assert.Equal("cover.png", Path.GetFileName(Assert.Single(album.ImageFiles)));
                Assert.Equal("song.ogg", Path.GetFileName(Assert.Single(album.BgmFiles)));
                Assert.Equal("video.mp4", Path.GetFileName(Assert.Single(album.BgaFiles)));
                Assert.Equal("곡.txt", Path.GetFileName(album.TxtFile));
                Assert.Equal("진짜", album.SongInfo.Title);
            }
        }

        [Fact]
        public void FolderWithOnlySidecarFiles_IsNotASong()
        {
            File.WriteAllBytes(Path.Combine(_folder, "._hwa2.bms"), new byte[4096]);
            Assert.Null(AlbumManager.ScanAlbumFolder(_folder, null));
        }
    }
}
