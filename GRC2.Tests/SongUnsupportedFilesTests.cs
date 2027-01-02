using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 129차 감사(2026-12-12, v0.9.108): 모드가 읽지 않는 형식(.bmson 차트, .flac BGM, .webm 영상, .bmp 그림 등)만 넣은 곡은
    /// 아무 말 없이 템플릿 곡의 차트·BGM·영상·그림이 나왔습니다(알려진_문제 G7). 이제 모드 로그와 <c>check_songs.ps1</c>이 무엇을 어떻게 바꾸라고 알립니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // AlbumManager 정적 상태를 바꿈
    public class SongUnsupportedFilesTests
    {
        private static string NewRoot() => Path.Combine(Path.GetTempPath(), "grc2-129-" + Guid.NewGuid().ToString("N"));

        private static string Folder(string root, string name, params string[] files)
        {
            string folder = Path.Combine(root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in files)
                File.WriteAllText(Path.Combine(folder, file), file.EndsWith(".bms", StringComparison.Ordinal) ? "#BPM 150\n#00111:01\n" : "x");
            return folder;
        }

        [Fact]
        public void Describe_OnlyKindsWithoutReadableFile_SortedByName()
        {
            string root = NewRoot();
            try
            {
                var album = AlbumManager.ScanAlbumFolder(Folder(root, "곡", "hwa2.bms", "song.bmson", "music.flac", "video.webm", "jacket.bmp", "Cover.GIF"));
                Assert.Equal(new[]
                {
                    "아트워크 Cover.GIF(.png나 .jpg로 저장하세요)",
                    "BGM music.flac(48kHz .ogg로 변환하세요)",
                    "BGA video.webm(H.264 .mp4로 변환하세요)"
                }, AlbumManager.DescribeUnsupportedFiles(album));   // 차트는 hwa2.bms가 있어 알리지 않음, 아트워크는 종류마다 첫 파일 하나
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        /// <summary>BGM은 모드가 실제로 고르는 파일이 있는지로 봅니다: 키음 wav만 있으면 BGM이 없는 것과 같습니다(C3).</summary>
        [Theory]
        [InlineData(new[] { "hwa2.bms", "music.ogg", "music.flac" }, false)]
        [InlineData(new[] { "hwa2.bms", "bgm.wav", "music.flac" }, false)]
        [InlineData(new[] { "hwa2.bms", "kick.wav", "snare.wav", "music.flac" }, true)]
        public void Bgm_WarnsOnlyWhenNothingIsChosen(string[] files, bool warns)
        {
            string root = NewRoot();
            try
            {
                var album = AlbumManager.ScanAlbumFolder(Folder(root, "곡", files));
                Assert.Equal(warns, AlbumManager.DescribeUnsupportedFiles(album).Any(d => d.StartsWith("BGM music.flac", StringComparison.Ordinal)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        /// <summary>읽지 않는 형식만 있는 폴더는 곡이 아니지만 이유를 알립니다. 폴더가 그대로면 다시 알리지 않습니다.</summary>
        [Fact]
        public void Scan_WarnsForUnsupportedOnlyFolder_Once()
        {
            string root = NewRoot();
            Folder(root, "변환 안 한 곡", "song.bmson", "music.flac");
            Folder(root, "정상 곡", "hwa2.bms", "music.ogg");
            try
            {
                void Scan()
                {
                    var signatures = new Dictionary<string, ulong>();
                    AlbumManager.ComputeFolderSignature(root, signatures);
                    AlbumManager.ScanAlbums(root, signatures);
                }

                Scan();
                Assert.Equal(new[] { "변환 안 한 곡: BGM music.flac(48kHz .ogg로 변환하세요), 차트 song.bmson(BMS(.bms/.bme/.bml)로 변환하세요)" },
                    AlbumManager.LastUnsupportedWarnings.ToArray());
                Assert.Single(AlbumManager.GetAllAlbums());

                Scan();
                Assert.Empty(AlbumManager.LastUnsupportedWarnings);
            }
            finally
            {
                AlbumManager.ScanAlbums(Path.Combine(root, "없는 폴더"));
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void CheckSongs_ReportsUnsupportedFormats()
        {
            string game = NewRoot();
            string hwa = Path.Combine(game, "hwa");
            Folder(hwa, "flac 곡", "hwa2.bms", "music.flac");
            Folder(hwa, "bmson 곡", "song.bmson");
            Folder(hwa, "정상 곡", "hwa2.bms", "music.ogg");
            try
            {
                string script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1");
                string Quote(string s) => "'" + s.Replace("'", "''") + "'";
                var result = CompatibilityReportFileTests.RunScript(script, $"-GamePath {Quote(game)} -ModDll {Quote(Path.Combine(game, "없음.dll"))}");
                Assert.Equal(1, result.ExitCode);
                Assert.Contains("[문제] bmson 곡: 모드가 읽지 않는 형식만 있어 곡 목록에 나오지 않습니다", result.Output);
                Assert.Contains("- 차트 song.bmson(BMS(.bms/.bme/.bml)로 변환하세요) (G7)", result.Output);
                Assert.Contains("[문제] flac 곡:", result.Output);
                Assert.Contains("- BGM music.flac(48kHz .ogg로 변환하세요) - 모드가 읽지 않는 형식이라 템플릿 곡의 것이 대신 나옵니다(G7)", result.Output);
                Assert.Contains("곡 3개, 문제 2건", result.Output);
            }
            finally
            {
                Directory.Delete(game, true);
            }
        }
    }
}
