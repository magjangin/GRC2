using System;
using System.IO;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 166차 감사(2026-12-26, 풀코스 10회차):
    /// 1) 3자리 BPM 인덱스 모드에서 #BPMMAX/#BPMMIN 표시 헤더를 인덱스로 오인하지 않음
    /// 2) TextFileDecoder UTF-32 LE/BE BOM 지원 및 SongInfoParser 오탐 경고 제거
    /// 3) BmsParser.ExtractHeaderMetadataFromFile 32KB 초과 UTF-32 LE/BE 안전 절단
    /// 4) AlbumManager.SelectAlbum 끝 구분자 정규화로 캐시 적중
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class TextDecodingAndMetadataTests
    {
        [Fact]
        public void BmsParser_ThreeDigitMode_IgnoresBpmMaxAndBpmMin()
        {
            int maxIndex = BmsNoteDataParser.ParseBase36Index("MAX");
            int minIndex = BmsNoteDataParser.ParseBase36Index("MIN");
            string maxToken = BmsNoteDataParser.FormatBase36(maxIndex, 3);
            string minToken = BmsNoteDataParser.FormatBase36(minIndex, 3);

            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#BPM001 240",
                "#BPMMAX 300",
                "#BPMMIN 60",
                "#00108:" + maxToken + "000" + minToken + "000",
                "#00211:01",
            });

            var notes = BmsParser.ParseBmsText(bms);
            Assert.Single(notes);
            // #BPMMAX/#BPMMIN이 무시되면 BPM은 120 그대로이므로 마디 2 시작은 2 * 240 / 120 = 4.0초입니다.
            Assert.Equal(4.0f, notes[0].Time, 4);
        }

        [Fact]
        public void TextFileDecoder_Utf32LeAndBeBom_DecodesCleanlyAsUtf32()
        {
            const string sample = "TITLE: 테스트 곡\nARTIST: 화영왕";

            byte[] leBytes = Combine(new UTF32Encoding(false, true).GetPreamble(), new UTF32Encoding(false, false).GetBytes(sample));
            byte[] beBytes = Combine(new UTF32Encoding(true, true).GetPreamble(), new UTF32Encoding(true, false).GetBytes(sample));

            Assert.Equal(sample, TextFileDecoder.DecodeWithName(leBytes, out string leName));
            Assert.Equal(TextFileDecoder.Utf32Name, leName);
            Assert.True(TextFileDecoder.IsReadable(leName));

            Assert.Equal(sample, TextFileDecoder.DecodeWithName(beBytes, out string beName));
            Assert.Equal(TextFileDecoder.Utf32Name, beName);
            Assert.True(TextFileDecoder.IsReadable(beName));
        }

        [Fact]
        public void TextFileDecoder_Decode_Utf32IsValidUnicode()
        {
            const string sample = "#TITLE UTF32 곡";
            byte[] beBytes = Combine(new UTF32Encoding(true, true).GetPreamble(), new UTF32Encoding(true, false).GetBytes(sample));

            string decoded = TextFileDecoder.Decode(beBytes, out bool isValid);
            Assert.True(isValid);
            Assert.Equal(sample, decoded);
        }

        [Fact]
        public void BmsParser_ExtractHeaderMetadataFromFile_Utf32LeOver32Kb_ReadsTitleAndArtist()
        {
            VerifyUtf32HeaderExtraction(bigEndian: false);
        }

        [Fact]
        public void BmsParser_ExtractHeaderMetadataFromFile_Utf32BeOver32Kb_ReadsTitleAndArtist()
        {
            VerifyUtf32HeaderExtraction(bigEndian: true);
        }

        [Fact]
        public void SongInfoParser_Utf32File_ParsesCorrectly()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "grc2_audit166_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                const string text = "title: UTF32 노래\nartist: 테스터\nexpert = 12\n";
                var utf32Be = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
                File.WriteAllText(tempFile, text, utf32Be);

                SongInfo info = SongInfoParser.ParseTxtFile(tempFile);
                Assert.Equal("UTF32 노래", info.Title);
                Assert.Equal("테스터", info.Artist);
                Assert.Equal(12, info.DifficultyNumbers["expert"]);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        [Fact]
        public void AlbumManager_SelectAlbum_TrailingSeparator_ReusesCachedAlbum()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "grc2_audit166_hwa_" + Guid.NewGuid().ToString("N"));
            string songDir = Path.Combine(tempRoot, "sample");
            Directory.CreateDirectory(songDir);
            File.WriteAllText(Path.Combine(songDir, "info.txt"), "title: Cached Song\n", new UTF8Encoding(false));

            try
            {
                AlbumManager.ResetForTest();
                AlbumManager.ScanAlbums(tempRoot);
                var first = AlbumManager.GetAllAlbums()["sample"];
                int versionAfterScan = AlbumManager.AlbumsVersion;

                Assert.True(AlbumManager.SelectAlbum(songDir + Path.DirectorySeparatorChar));
                Assert.Same(first, AlbumManager.GetCurrentAlbum());
                Assert.Equal(versionAfterScan, AlbumManager.AlbumsVersion);
            }
            finally
            {
                AlbumManager.ResetForTest();
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }
        }

        private static void VerifyUtf32HeaderExtraction(bool bigEndian)
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "grc2_audit166_" + Guid.NewGuid().ToString("N") + ".bms");
            try
            {
                var sb = new StringBuilder();
                sb.Append("#TITLE UTF32 제목\n");
                sb.Append("#ARTIST UTF32 아티스트\n");
                for (int i = 0; i < 400; i++)
                    sb.Append("// padding line for utf32 header truncation boundary check\n");

                var encoding = new UTF32Encoding(bigEndian, byteOrderMark: true);
                byte[] bytes = Combine(encoding.GetPreamble(), encoding.GetBytes(sb.ToString()));
                Assert.True(bytes.Length > 32 * 1024);
                File.WriteAllBytes(tempFile, bytes);

                var (title, artist) = BmsParser.ExtractHeaderMetadataFromFile(tempFile);
                Assert.Equal("UTF32 제목", title);
                Assert.Equal("UTF32 아티스트", artist);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        private static byte[] Combine(byte[] first, byte[] second)
        {
            byte[] combined = new byte[first.Length + second.Length];
            Buffer.BlockCopy(first, 0, combined, 0, first.Length);
            Buffer.BlockCopy(second, 0, combined, first.Length, second.Length);
            return combined;
        }
    }
}
