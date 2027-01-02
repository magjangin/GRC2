using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 174차 감사(2026-12-31, 풀코스 1~9회차):
    /// 1) PathHelper.GetLastWriteTimeUtcOrMin 공백/미존재/실파일 동작
    /// 2) PathHelper.IsMacSidecarFile 및 FallbackFontCandidates의 macOS ._* 부속 파일 제외
    /// 3) SteamBuildInfo.TryReadBuildId 및 BmsParser.ExtractHeaderMetadataFromFile 공유 읽기(FileShare.Delete 포함)
    /// 4) ModLog.RecordUpdateSignal null/일반/업데이트 신호 예외 격리
    /// 5) CustomMusicIdAllocator.Allocate 및 BmsParser.ParseBmsText 리팩토링 후 회귀 확인
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class FileTimeAndFontResolveTests
    {
        [Fact]
        public void PathHelper_GetLastWriteTimeUtcOrMin_HandlesInvalidAndExistingPaths()
        {
            Assert.Equal(DateTime.MinValue, PathHelper.GetLastWriteTimeUtcOrMin(null));
            Assert.Equal(DateTime.MinValue, PathHelper.GetLastWriteTimeUtcOrMin(""));
            string missing = Path.Combine(Path.GetTempPath(), "grc2_missing_" + Guid.NewGuid().ToString("N"));
            Assert.Equal(File.GetLastWriteTimeUtc(missing), PathHelper.GetLastWriteTimeUtcOrMin(missing));

            string tempFile = Path.GetTempFileName();
            try
            {
                DateTime writeTime = PathHelper.GetLastWriteTimeUtcOrMin(tempFile);
                Assert.Equal(DateTimeKind.Utc, writeTime.Kind);
                Assert.Equal(File.GetLastWriteTimeUtc(tempFile), writeTime);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("._Sunflower.ttf", true)]
        [InlineData("fonts/._NotoSans.otf", true)]
        [InlineData("fonts\\._chart.bms", true)]
        [InlineData("Sunflower.ttf", false)]
        [InlineData("my._font.ttf", false)]
        public void PathHelper_IsMacSidecarFile_DetectsOnlyAppleDoublePrefix(string path, bool expected)
        {
            Assert.Equal(expected, PathHelper.IsMacSidecarFile(path));
        }

        [Fact]
        public void FallbackFontCandidates_Resolve_SkipsMacSidecarFontFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "grc2_fonts_" + Guid.NewGuid().ToString("N"));
            string fontsDir = Path.Combine(tempDir, "fonts");
            Directory.CreateDirectory(fontsDir);
            try
            {
                string sidecar = Path.Combine(fontsDir, "._a_fake.ttf");
                string realB = Path.Combine(fontsDir, "b_real.ttf");
                string realA = Path.Combine(fontsDir, "A_real.otf");
                File.WriteAllBytes(sidecar, new byte[] { 0x00 });
                File.WriteAllBytes(realB, new byte[] { 0x00 });
                File.WriteAllBytes(realA, new byte[] { 0x00 });

                var resolved = FallbackFontCandidates.Resolve(
                    userFontFolder: fontsDir,
                    bundledFontPaths: null,
                    systemFontFolder: null,
                    listFiles: dir => Directory.GetFiles(dir),
                    fileExists: File.Exists);

                Assert.Equal(2, resolved.Count);
                Assert.Equal(Path.GetFullPath(realA), resolved[0]);
                Assert.Equal(Path.GetFullPath(realB), resolved[1]);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void SteamBuildInfo_TryReadBuildId_ReadsAcfOpenedWithWriteAndDeleteShare()
        {
            string root = Path.Combine(Path.GetTempPath(), "grc2_steam_" + Guid.NewGuid().ToString("N"));
            string gameDir = Path.Combine(root, "common", "GUNVOLT RECORDS Cychronicle");
            Directory.CreateDirectory(gameDir);
            string acf = Path.Combine(root, "appmanifest_2585040.acf");
            try
            {
                File.WriteAllText(acf, "\"AppState\"\n{\n    \"buildid\"        \"13530823\"\n}\n", Encoding.UTF8);
                using (var held = new FileStream(acf, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
                {
                    Assert.Equal("13530823", SteamBuildInfo.ReadInstalledBuildId(gameDir));
                }
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [Fact]
        public void BmsParser_ExtractHeaderMetadataFromFile_ReadsFileOpenedWithWriteAndDeleteShare()
        {
            string tempBms = Path.Combine(Path.GetTempPath(), "grc2_shared_" + Guid.NewGuid().ToString("N") + ".bms");
            try
            {
                File.WriteAllText(tempBms, "#TITLE Shared Chart\n#ARTIST Hwa\n", Encoding.UTF8);
                using (var held = new FileStream(tempBms, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
                {
                    var (title, artist) = BmsParser.ExtractHeaderMetadataFromFile(tempBms);
                    Assert.Equal("Shared Chart", title);
                    Assert.Equal("Hwa", artist);
                }
            }
            finally
            {
                if (File.Exists(tempBms))
                    File.Delete(tempBms);
            }
        }

        [Fact]
        public void ModLog_RecordUpdateSignal_DoesNotThrowForNullOrExceptions()
        {
            Assert.Null(Record.Exception(() => ModLog.RecordUpdateSignal("[Test]", null)));
            Assert.Null(Record.Exception(() => ModLog.RecordUpdateSignal("[Test]", new InvalidOperationException("normal"))));
            Assert.Null(Record.Exception(() => ModLog.RecordUpdateSignal("[Test]", new MissingFieldException("Type", "Field"))));
        }

        [Fact]
        public void CustomMusicIdAllocator_Allocate_PreservesValidFiltersReservedAndDeduplicates()
        {
            var existing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "keep", 60 },
                { "reserved", 61 },
                { "oob", 500 },
                { "zdup", 60 },
                { "   ", 62 }
            };

            var res = CustomMusicIdAllocator.Allocate(
                new[] { "b", "A", "a", "keep", "c" },
                existing,
                startInclusive: 60,
                endInclusive: 63,
                isReserved: id => id == 61);

            Assert.True(res.Changed);
            Assert.Equal(60, res.Assigned["keep"]);
            Assert.Equal(62, res.Assigned["A"]);
            Assert.Equal(63, res.Assigned["b"]);
            Assert.Single(res.Skipped);
            Assert.Equal("c", res.Skipped[0]);
        }

        [Fact]
        public void BmsParser_ParseBmsText_WithMeasureLengthMultiplier_ComputesExpectedTiming()
        {
            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#00002:0.5",
                "#00111:01"
            });

            var notes = BmsParser.ParseBmsText(bms, "measure-test");
            Assert.Single(notes);
            // 마디 0 길이 0.5 -> 마디 1 시작 틱 0.5 -> 0.5 * 240 / 120 = 1.0초
            Assert.Equal(1.0f, notes[0].Time, 4);
        }
    }
}
