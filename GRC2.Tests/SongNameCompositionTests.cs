using System;
using System.IO;
using System.Text;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 127차 감사(2026-12-12, v0.9.106): macOS에서 압축한 곡 폴더 이름(자소 분리 NFD)이 제목으로 쓰이면 "ㅎㅏㄴㄱㅡㄹ"처럼 나오던 것(알려진_문제 G5).
    /// info.txt 줄과 BMS 헤더는 이미 합쳤지만(G2), info.txt·BMS 제목이 없을 때 쓰는 폴더 이름은 그대로였습니다.
    /// </summary>
    public class SongNameCompositionTests
    {
        [Theory]
        [InlineData("한글 곡")]
        [InlineData("がくふ ぱぴぷ")]
        [InlineData("Café Déjà vu")]
        public void NfdFolderName_BecomesComposedTitle(string title)
        {
            string root = Path.Combine(Path.GetTempPath(), "grc2-127-" + Guid.NewGuid().ToString("N"));
            string nfd = title.Normalize(NormalizationForm.FormD);
            Assert.NotEqual(title, nfd);
            string folder = Path.Combine(root, nfd);
            Directory.CreateDirectory(folder);
            try
            {
                // NTFS는 이름을 바꾸지 않고 그대로 둡니다(테스트가 정말 NFD 폴더를 읽는지 확인).
                Assert.Equal(nfd, Path.GetFileName(Directory.GetDirectories(root)[0]));
                File.WriteAllText(Path.Combine(folder, "hwa2.bms"), "#BPM 150\n#00111:01\n");

                var album = AlbumManager.ScanAlbumFolder(folder);

                Assert.NotNull(album);
                Assert.Equal(title, album.AlbumName);
                Assert.Equal(title, album.SongInfo.Title);
                Assert.Equal(folder, album.AlbumFolderPath);   // 경로(키)는 디스크 그대로
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        /// <summary>이미 합쳐진 이름은 그대로 둡니다.</summary>
        [Fact]
        public void ComposedFolderName_Unchanged()
        {
            string root = Path.Combine(Path.GetTempPath(), "grc2-127-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(root, "곡 이름");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "hwa2.bms"), "#BPM 150\n#00111:01\n");
                var album = AlbumManager.ScanAlbumFolder(folder);
                Assert.Equal("곡 이름", album.SongInfo.Title);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
