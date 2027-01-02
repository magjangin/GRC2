using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using GRC2.Processors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 175차 감사(2026-12-31, 풀코스 2차 1~7회차):
    /// 1) PathHelper.TrimTrailingSeparators 루트 경로 보존 및 경계 처리
    /// 2) AlbumManager의 macOS AppleDouble(._*) 하위 폴더 제외
    /// 3) CustomMusicIdRegistry.CleanupLegacyPreferencesSection 공유 읽기 및 비-UTF-8 보호
    /// 4) NoteProcessorHelper.FindBaseBpm 비유한·비양수 방어
    /// 5) GameCompatibility.FindBrokenFieldContracts 빈 필드명 방어
    /// 6) BmsParser·BmsLongNoteChannels·BmsLnObj·BmsNoteDataParser 리팩토링 및 최적화 회귀 확인
    /// 7) HoldNoteProcessor·FairyNoteProcessor 분리 후 짝짓기 회귀 확인
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class MusicIdCleanupAndChannelsTests : IDisposable
    {
        private readonly string _tempDir;

        public MusicIdCleanupAndChannelsTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "grc2-r175-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try { AlbumManager.ResetForTest(); } catch { }
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch { }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", "")]
        [InlineData(@"C:\hwa\song", @"C:\hwa\song")]
        [InlineData(@"C:\hwa\song\", @"C:\hwa\song")]
        [InlineData(@"C:\hwa\song\/\", @"C:\hwa\song")]
        [InlineData(@"C:\", @"C:\")]
        [InlineData(@"C:///", @"C:/")]
        [InlineData("C:", "C:")]
        [InlineData("/", "/")]
        [InlineData("///", "/")]
        [InlineData(@"\\server\share\", @"\\server\share")]
        public void PathHelper_TrimTrailingSeparators_PreservesRootsAndTrimsFolders(string input, string expected)
        {
            Assert.Equal(expected, PathHelper.TrimTrailingSeparators(input));
        }

        [Fact]
        public void AlbumManager_IgnoresMacSidecarSubfolders_InScanAndNestedDetection()
        {
            string hwa = Path.Combine(_tempDir, "hwa");
            string sidecarAlbum = Path.Combine(hwa, "._fake_album");
            string emptyWithSidecarNested = Path.Combine(hwa, "empty_album");
            string nestedSidecar = Path.Combine(emptyWithSidecarNested, "._inner");
            Directory.CreateDirectory(sidecarAlbum);
            Directory.CreateDirectory(nestedSidecar);
            File.WriteAllText(Path.Combine(sidecarAlbum, "chart.bms"), "#BPM 120\n#00111:01\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(nestedSidecar, "chart.bms"), "#BPM 120\n#00111:01\n", Encoding.UTF8);

            Assert.Null(AlbumManager.FindNestedSongFolder(emptyWithSidecarNested));

            var perFolder = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            AlbumManager.ComputeFolderSignature(hwa, perFolder);
            Assert.False(perFolder.ContainsKey("._fake_album"));

            AlbumManager.ScanAlbums(hwa, perFolder);
            Assert.Empty(AlbumManager.GetAllAlbums());
        }

        [Fact]
        public void CustomMusicIdRegistry_CleanupLegacyPreferencesSection_ReadsSharedAndStripsUtf8()
        {
            string cfgPath = Path.Combine(_tempDir, "MelonPreferences.cfg");
            string original = "[OtherMod]\nEnabled = true\n\n[GRC2_MusicID]\nsong = 60\n";
            File.WriteAllText(cfgPath, original, new UTF8Encoding(false));

            using (var held = new FileStream(cfgPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                CustomMusicIdRegistry.CleanupLegacyPreferencesSection(cfgPath);
            }

            string updated = File.ReadAllText(cfgPath, Encoding.UTF8);
            Assert.Contains("[OtherMod]", updated);
            Assert.DoesNotContain("[GRC2_MusicID]", updated);
        }

        [Fact]
        public void CustomMusicIdRegistry_CleanupLegacyPreferencesSection_LeavesNonUtf8Untouched()
        {
            string cfgPath = Path.Combine(_tempDir, "MelonPreferences_cp949.cfg");
            // 유효한 CP949 바이트("가나다")를 포함한 가짜 비-UTF-8 설정 파일
            byte[] cp949Bytes = Encoding.ASCII.GetBytes("[OtherMod]\nName = ");
            byte[] korean = { 0xB0, 0xA1, 0xB3, 0xAA, 0xB4, 0xD9 };
            byte[] tail = Encoding.ASCII.GetBytes("\n\n[GRC2_MusicID]\nsong = 60\n");
            byte[] all = new byte[cp949Bytes.Length + korean.Length + tail.Length];
            Buffer.BlockCopy(cp949Bytes, 0, all, 0, cp949Bytes.Length);
            Buffer.BlockCopy(korean, 0, all, cp949Bytes.Length, korean.Length);
            Buffer.BlockCopy(tail, 0, all, cp949Bytes.Length + korean.Length, tail.Length);
            File.WriteAllBytes(cfgPath, all);

            CustomMusicIdRegistry.CleanupLegacyPreferencesSection(cfgPath);

            Assert.Equal(all, File.ReadAllBytes(cfgPath));
        }

        [Fact]
        public void NoteProcessorHelper_FindBaseBpm_SkipsInvalidValuesAndFallsBack()
        {
            Assert.Equal(NoteProcessorHelper.DefaultBpm, NoteProcessorHelper.FindBaseBpm(null));
            Assert.Equal(NoteProcessorHelper.DefaultBpm, NoteProcessorHelper.FindBaseBpm(new List<BmsNote>()));

            var notes = new List<BmsNote>
            {
                null,
                new BmsNote { BaseBpm = 0f },
                new BmsNote { BaseBpm = -100f },
                new BmsNote { BaseBpm = float.NaN },
                new BmsNote { BaseBpm = float.PositiveInfinity },
                new BmsNote { BaseBpm = 180f },
                new BmsNote { BaseBpm = 240f },
            };
            Assert.Equal(180f, NoteProcessorHelper.FindBaseBpm(notes));
        }

        [Fact]
        public void GameCompatibility_FindBrokenFieldContracts_ReportsEmptyFieldName()
        {
            var contracts = new[]
            {
                new GameCompatibility.FieldContract(typeof(string), "", typeof(int))
            };
            var broken = GameCompatibility.FindBrokenFieldContracts(contracts);
            Assert.Single(broken);
            Assert.Contains("필드 이름 없음", broken[0]);
        }

        [Fact]
        public void BmsParser_DetectIndexWidth_IgnoresDisplayBpmHeadersWithThreeDigitDefs()
        {
            string[] lines =
            {
                "#BPMMAX 200",
                "#BPMMIN 100",
                "#BPM001 180",
            };
            Assert.Equal(3, BmsParser.DetectIndexWidth(lines, "#BPM"));
        }

        [Fact]
        public void BmsParser_ParseBmsText_SkipsNonPlayableChannelsAndParsesLongAndLnObj()
        {
            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#LNTYPE 1",
                "#LNOBJ ZZ",
                "#00001:01020304",
                "#00004:01",
                "#00006:01",
                "#00111:0100ZZ00",
                "#00152:0101",
            });

            var notes = BmsParser.ParseBmsText(bms, "audit175");
            // 채널 11: 01(Hold) + ZZ(HoldEnd) = 2, 채널 52(->12): 01(Hold) + 01(HoldEnd) = 2
            Assert.Equal(4, notes.Count);
            Assert.Equal(2, notes.FindAll(n => n.Type == NoteType.Hold && n.EndNote != null).Count);
            Assert.Equal(2, notes.FindAll(n => n.Type == NoteType.HoldEnd && n.StartNote != null).Count);
        }

        [Fact]
        public void BmsNoteDataParser_HandlesEmptyAndInvalidWidthInputs()
        {
            var ignored = new BmsNoteDataParser.IgnoredChannelNotes();
            ignored.AddLine(21, "", 2);
            ignored.AddLine(21, "   ", 2);
            ignored.AddLine(21, "01", 0);
            Assert.Equal(0, ignored.Count);

            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 11, "", 2));
            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 11, "01", 0));
            Assert.Empty(BmsNoteDataParser.ParseNoteData(1, 99, "01", 2));
        }

        [Fact]
        public void BmsParser_ExtractHeaderMetadataFromFile_HandlesOver32KbUtf8AndUtf16()
        {
            string utf8Path = Path.Combine(_tempDir, "large_utf8.bms");
            var sb = new StringBuilder();
            sb.Append("#TITLE 한글제목\n#ARTIST 아티스트\n");
            for (int i = 0; i < 2000; i++)
                sb.Append("#WAV01 sound_").Append(i).Append(".wav\n");
            File.WriteAllText(utf8Path, sb.ToString(), new UTF8Encoding(false));

            var (t8, a8) = BmsParser.ExtractHeaderMetadataFromFile(utf8Path);
            Assert.Equal("한글제목", t8);
            Assert.Equal("아티스트", a8);

            string utf16Path = Path.Combine(_tempDir, "large_utf16.bms");
            File.WriteAllText(utf16Path, sb.ToString(), new UnicodeEncoding(false, true));

            var (t16, a16) = BmsParser.ExtractHeaderMetadataFromFile(utf16Path);
            Assert.Equal("한글제목", t16);
            Assert.Equal("아티스트", a16);
        }

        [Fact]
        public void HoldAndFairyProcessors_PreserveMatchingAfterRefactor()
        {
            var holdStart = new BmsNote { Channel = 11, Lane = 1, IsLeft = true, Tick = 1.0f, Type = NoteType.Hold, BaseBpm = 120f };
            var holdEnd = new BmsNote { Channel = 11, Lane = 1, IsLeft = true, Tick = 2.0f, Type = NoteType.HoldEnd, BaseBpm = 120f };
            var holdList = new List<BmsNote> { holdEnd, holdStart };
            HoldNoteProcessor.MatchHoldNotes(holdList);
            Assert.Same(holdEnd, holdStart.EndNote);
            Assert.Same(holdStart, holdEnd.StartNote);
            Assert.Equal(1.0f, holdStart.Duration, 4);

            var fairyStart = new BmsNote { Channel = 14, Lane = 0, IsLeft = false, Tick = 1.0f, Time = 2.0f, Type = NoteType.Fairy, BaseBpm = 120f };
            var fairyEnd = new BmsNote { Channel = 14, Lane = 0, IsLeft = false, Tick = 2.0f, Time = 4.0f, Type = NoteType.FairyEnd, BaseBpm = 120f };
            var fairyList = new List<BmsNote> { fairyStart, fairyEnd };
            FairyNoteProcessor.ReconcileFairyNotes(fairyList);
            Assert.Same(fairyEnd, fairyStart.EndNote);
            Assert.Same(fairyStart, fairyEnd.StartNote);
            Assert.Equal(2.0f, fairyStart.Duration, 4);
        }
    }
}
