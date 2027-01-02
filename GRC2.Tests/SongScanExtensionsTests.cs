using System;
using System.IO;
using System.Reflection;
using GRC2.Core;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 102차 감사(2026-12-12, v0.9.81): 곡 폴더 스캔의 확장자 판정이 파일마다 소문자 복사본을 만들던 것을 대소문자 무시 비교로 바꿨습니다.
    /// 대문자·섞인 확장자도 예전과 같은 목록으로 나뉘어야 합니다(Windows 탐색기는 확장자 대소문자를 그대로 둠).
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class SongScanExtensionsTests : IDisposable
    {
        private readonly string _dir;

        public SongScanExtensionsTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "grc2-r102-" + Guid.NewGuid().ToString("N"), "Song");
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            AlbumManager.ResetForTest();
            try { Directory.Delete(Path.GetDirectoryName(_dir), recursive: true); } catch { }
        }

        [Fact]
        public void ScanAlbumFolder_MixedCaseExtensions_AreClassifiedLikeLowerCase()
        {
            File.WriteAllText(Path.Combine(_dir, "HWA2.BMS"), "#TITLE Upper\n#00111:01\n");
            File.WriteAllText(Path.Combine(_dir, "extra.Bme"), "#TITLE Other\n");
            File.WriteAllBytes(Path.Combine(_dir, "Cover.PNG"), new byte[4]);
            File.WriteAllBytes(Path.Combine(_dir, "back.JpEg"), new byte[4]);
            File.WriteAllBytes(Path.Combine(_dir, "Movie.MP4"), new byte[4]);
            File.WriteAllBytes(Path.Combine(_dir, "Music.OGG"), new byte[4]);
            File.WriteAllBytes(Path.Combine(_dir, "kick.WAV"), new byte[4]);
            File.WriteAllText(Path.Combine(_dir, "Info.TXT"), "title=대문자 확장자\n");
            File.WriteAllText(Path.Combine(_dir, "readme.md"), "무시");

            var album = AlbumManager.ScanAlbumFolder(_dir);

            Assert.NotNull(album);
            Assert.Equal(new[] { Path.Combine(_dir, "extra.Bme"), Path.Combine(_dir, "HWA2.BMS") }, album.BmsFiles);
            Assert.Equal(new[] { Path.Combine(_dir, "back.JpEg"), Path.Combine(_dir, "Cover.PNG") }, album.ImageFiles);
            Assert.Equal(new[] { Path.Combine(_dir, "Movie.MP4") }, album.BgaFiles);
            Assert.Equal(new[] { Path.Combine(_dir, "kick.WAV"), Path.Combine(_dir, "Music.OGG") }, album.BgmFiles);
            Assert.Equal(Path.Combine(_dir, "Info.TXT"), album.TxtFile);
            Assert.Equal("대문자 확장자", album.SongInfo.Title);
        }

        [Theory]
        [InlineData("a.mp3", "MPEG")]
        [InlineData("A.MP3", "MPEG")]
        [InlineData("k.Wav", "WAV")]
        [InlineData("m.oGg", "OGGVORBIS")]
        [InlineData("m.flac", "UNKNOWN")]
        [InlineData("noext", "UNKNOWN")]
        public void BgmLoader_GetAudioType_IgnoresExtensionCase(string path, string expected)
        {
            var method = typeof(BgmLoader).GetMethod("GetAudioType", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(method);
            Assert.Equal(expected, method.Invoke(null, new object[] { path }).ToString());
        }
    }
}
