using System.Collections.Generic;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 137차 감사(2026-12-16, v0.10.6): AlbumManager.SortByFileName null 방어 및 DescribeUnsupportedFiles 미등록 확장자 방어.
    /// </summary>
    public class SongFolderNullGuardsTests
    {
        [Fact]
        public void SortByFileName_NullOrSingleOrNullFirst_DoesNotThrow()
        {
            Assert.Null(Record.Exception(() => AlbumManager.SortByFileName(null)));
            Assert.Null(Record.Exception(() => AlbumManager.SortByFileName(new List<string>())));
            Assert.Null(Record.Exception(() => AlbumManager.SortByFileName(new List<string> { @"C:\hwa\song\a.bms" })));
            Assert.Null(Record.Exception(() => AlbumManager.SortByFileName(new List<string> { null, @"C:\hwa\song\a.bms" })));
        }

        [Fact]
        public void DescribeUnsupportedFiles_UnknownExtensionOrNull_DoesNotThrow()
        {
            var info = new AlbumInfo
            {
                AlbumFolderPath = @"C:\hwa\song",
                UnsupportedFiles = new List<string>
                {
                    @"C:\hwa\song\readme.unknown",
                    @"C:\hwa\song\music.flac"
                }
            };

            var described = AlbumManager.DescribeUnsupportedFiles(info);
            Assert.Single(described);
            Assert.Contains("music.flac", described[0]);
        }

        [Fact]
        public void DescribeUnsupportedFiles_NullAlbumInfo_ReturnsEmpty()
        {
            Assert.Empty(AlbumManager.DescribeUnsupportedFiles(null));
        }

        [Fact]
        public void IsBetterInfoFile_PrefersInfoTxtOverEarlierAlphabeticalTxt()
        {
            Assert.True(AlbumManager.IsBetterInfoFile(@"C:\hwa\song\info.txt", @"C:\hwa\song\aaa.txt"));
            Assert.False(AlbumManager.IsBetterInfoFile(@"C:\hwa\song\aaa.txt", @"C:\hwa\song\info.txt"));
        }
    }
}
