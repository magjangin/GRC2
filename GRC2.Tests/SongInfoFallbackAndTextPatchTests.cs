using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GRC2.Converters;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 13차 감사(v0.8.2) 수정·최적화·업데이트 내성 항목을 검증합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class SongInfoFallbackAndTextPatchTests
    {
        static SongInfoFallbackAndTextPatchTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void AlbumManager_FallbackSongInfo_UsesBmsHeaderWhenInfoTxtMissing()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "grc2_fallback_bms_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string bmsPath = Path.Combine(tempDir, "chart.bms");
                File.WriteAllText(bmsPath, "#TITLE BMS Header Song\n#ARTIST BMS Composer\n#00111:0100\n", new UTF8Encoding(false));

                var album = AlbumManager.ScanAlbumFolder(tempDir);
                Assert.NotNull(album);
                Assert.NotNull(album.SongInfo);
                Assert.Equal("BMS Header Song", album.SongInfo.Title);
                Assert.Equal("BMS Composer", album.SongInfo.Artist);
                Assert.True(album.SongInfo.HasExplicitTitle);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void AlbumManager_FallbackSongInfo_UsesBmsTitleWhenInfoTxtOmitsTitle()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "grc2_fallback_notitle_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(Path.Combine(tempDir, "info.txt"), "artist: Custom Artist\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(tempDir, "chart.bms"), "#TITLE From BMS\n#ARTIST Ignored Artist\n#00111:0100\n", new UTF8Encoding(false));

                var album = AlbumManager.ScanAlbumFolder(tempDir);
                Assert.NotNull(album);
                Assert.Equal("From BMS", album.SongInfo.Title);
                Assert.Equal("Custom Artist", album.SongInfo.Artist);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void AlbumManager_FallbackSongInfo_UsesFolderNameWhenNoTitleInInfoOrBms()
        {
            string folderName = "MyFolderFallback_" + Guid.NewGuid().ToString("N");
            string tempDir = Path.Combine(Path.GetTempPath(), folderName);
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(Path.Combine(tempDir, "info.txt"), "", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(tempDir, "chart.bms"), "#BPM 140\n#00111:0100\n", new UTF8Encoding(false));

                var album = AlbumManager.ScanAlbumFolder(tempDir);
                Assert.NotNull(album);
                Assert.Equal(folderName, album.SongInfo.Title);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void AlbumManager_FallbackSongInfo_PreservesExplicitDefaultCustomChartTitle()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "grc2_explicit_default_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(Path.Combine(tempDir, "info.txt"), "title: custom chart\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(tempDir, "chart.bms"), "#TITLE Should Not Override\n#00111:0100\n", new UTF8Encoding(false));

                var album = AlbumManager.ScanAlbumFolder(tempDir);
                Assert.NotNull(album);
                Assert.Equal("custom chart", album.SongInfo.Title);
                Assert.True(album.SongInfo.HasExplicitTitle);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void TextPatch_PartialReplacement_QueriesTemplateMappingAndAvoidsDoubleReplacement()
        {
            bool? prevVerbose = ModLog.VerboseOverride;
            bool prevSelected = CustomAssetManager.IsCustomChartSelected();
            ModLog.VerboseOverride = false;
            try
            {
                var musicIdType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
                Assert.NotNull(musicIdType);
                object customId = Enum.ToObject(musicIdType, 77);
                object templateId = Enum.ToObject(musicIdType, 0);
                const string originalTitle = "Template Star";
                const string customTitle = "Template Star [Remix]";

                var album = new AlbumInfo
                {
                    AlbumName = "test_album",
                    SongInfo = new SongInfo { Title = customTitle }
                };
                typeof(AlbumManager).GetMethod("RegisterMusicIDToAlbum", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new[] { customId, album });
                typeof(AlbumManager).GetMethod("SelectAlbumByMusicID", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new[] { customId });
                typeof(MusicScrollViewHooks).GetMethod("RememberTemplateSong", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new[] { customId, templateId, originalTitle });

                CustomAssetManager.SetCustomChartSelected(true);
                TextPatch.OnSceneLoaded(GameSceneNames.FairyMode);
                TextPatch.EnableTextReplacement(true);

                // 1) 전체 일치 치환
                string exact = originalTitle;
                TextPatch.SetTextPrefix(ref exact);
                Assert.Equal(customTitle, exact);

                // 2) 부분 치환: 커스텀 MusicID가 아닌 템플릿 매핑에서 원제목을 조회해야 함
                string partial = $"Now Playing: {originalTitle} (Hard)";
                TextPatch.SetTextPrefix(ref partial);
                Assert.Equal($"Now Playing: {customTitle} (Hard)", partial);

                // 3) 이미 커스텀 제목으로 바뀐 문구에 다시 들어와도 이중 치환되지 않아야 함
                string alreadyReplaced = partial;
                TextPatch.SetTextPrefix(ref alreadyReplaced);
                Assert.Equal($"Now Playing: {customTitle} (Hard)", alreadyReplaced);

                // 4) 커스텀 제목과 정확히 같은 문자열은 그대로 유지되어야 함
                string sameAsCustom = customTitle;
                TextPatch.SetTextPrefix(ref sameAsCustom);
                Assert.Equal(customTitle, sameAsCustom);
            }
            finally
            {
                CustomAssetManager.SetCustomChartSelected(prevSelected);
                TextPatch.EnableTextReplacement(false);
                TextPatch.OnSceneLoaded(string.Empty);
                MusicScrollViewHooks.ResetForTest();
                AlbumManager.ResetForTest();
                ModLog.VerboseOverride = prevVerbose;
            }
        }

        [Fact]
        public void StartEndValidation_OnLookupHandlesBucketBoundariesAndMissingNotes()
        {
            var starts = new List<BmsNote>
            {
                // 버킷 경계(0.999 vs 1.004 -> 차이 0.005 < 0.01, 버킷 99 vs 100)
                new BmsNote { Type = NoteType.Hold, Lane = 1, IsLeft = true, Time = 0.0f, Duration = 0.999f },
                // 정확히 같은 버킷
                new BmsNote { Type = NoteType.Hold, Lane = 2, IsLeft = false, Time = 1.0f, Duration = 1.500f },
                // 끝 시간 차이 0.015 (>= 0.01) -> 누락
                new BmsNote { Type = NoteType.Hold, Lane = 3, IsLeft = true, Time = 2.0f, Duration = 1.000f },
                // 레인/좌우 불일치 -> 누락
                new BmsNote { Type = NoteType.Hold, Lane = 1, IsLeft = false, Time = 4.0f, Duration = 1.000f }
            };

            var ends = new List<BmsNote>
            {
                new BmsNote { Type = NoteType.HoldEnd, Lane = 1, IsLeft = true, Time = 1.004f },
                new BmsNote { Type = NoteType.HoldEnd, Lane = 2, IsLeft = false, Time = 2.500f },
                new BmsNote { Type = NoteType.HoldEnd, Lane = 3, IsLeft = true, Time = 3.015f },
                new BmsNote { Type = NoteType.HoldEnd, Lane = 1, IsLeft = true, Time = 5.000f }
            };

            var missing = BmsNoteConverter.FindMissingEndNotes(starts, ends);
            Assert.Equal(2, missing.Count);
            Assert.Same(starts[2], missing[0]);
            Assert.Same(starts[3], missing[1]);

            Assert.False(BmsSummaryPrinter.AllStartNotesHaveEnd(starts, ends));
            Assert.True(BmsSummaryPrinter.AllStartNotesHaveEnd(starts.Take(2).ToList(), ends));
        }

        [Fact]
        public void StartEndValidation_LargeScaleMatchesFastInLinearTime()
        {
            const int count = 5000;
            var starts = new List<BmsNote>(count);
            var ends = new List<BmsNote>(count);
            for (int i = 0; i < count; i++)
            {
                float t = i * 0.05f;
                starts.Add(new BmsNote { Type = NoteType.Hold, Lane = (i % 3) + 1, IsLeft = (i % 2) == 0, Time = t, Duration = 0.025f });
                ends.Add(new BmsNote { Type = NoteType.HoldEnd, Lane = (i % 3) + 1, IsLeft = (i % 2) == 0, Time = t + 0.025f });
            }

            Assert.Empty(BmsNoteConverter.FindMissingEndNotes(starts, ends));
            Assert.True(BmsSummaryPrinter.AllStartNotesHaveEnd(starts, ends));
        }

        [Fact]
        public void ApplyLoaderPostProcessing_BinarySearchProximityFlagsMatchBoundaries()
        {
            var noteType = GameCompatibility.FieldContracts.First(c => c.Owner.Name == "NoteCreateData").Owner;
            var laneEnum = noteType.GetField("laneLeftRightID").FieldType;
            var typeEnum = noteType.GetField("noteTypeID").FieldType;

            object MakeNote(int sample, string lane, string typeName, object connectEnd = null)
            {
                var n = Activator.CreateInstance(noteType);
                noteType.GetField("perfectSample").SetValue(n, sample);
                noteType.GetField("laneLeftRightID").SetValue(n, Enum.Parse(laneEnum, lane));
                noteType.GetField("noteTypeID").SetValue(n, Enum.Parse(typeEnum, typeName));
                if (connectEnd != null)
                {
                    var arr = Array.CreateInstance(noteType, 1);
                    arr.SetValue(connectEnd, 0);
                    noteType.GetField("connectNodeDataArray").SetValue(n, arr);
                }
                return n;
            }

            // 페어리 끝 샘플: 100000, 200000 (뒤섞인 순서로 배치)
            var fairy2 = MakeNote(180000, "Right", "Fairy", MakeNote(200000, "Right", "Hold"));
            var fairy1 = MakeNote(80000, "Left", "Fairy", MakeNote(100000, "Left", "Hold"));

            var flickBefore = MakeNote(99999, "Left", "Flick");      // diff = -1 -> false
            var flickAtZero = MakeNote(100000, "Left", "Flick");     // diff = 0 -> true
            var flickAtEdge = MakeNote(203000, "Right", "Flick");    // diff = 3000 -> true
            var flickTooFar = MakeNote(203001, "Right", "Flick");    // diff = 3001 -> false

            var listType = typeof(List<>).MakeGenericType(noteType);
            var list = (IList)Activator.CreateInstance(listType);
            list.Add(fairy2);
            list.Add(flickTooFar);
            list.Add(flickAtEdge);
            list.Add(flickAtZero);
            list.Add(flickBefore);
            list.Add(fairy1);

            var applyMethod = typeof(BmsNoteConverter).GetMethod(
                "ApplyLoaderPostProcessing",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.NotNull(applyMethod);
            applyMethod.Invoke(null, new object[] { list });

            bool GetFlag(object n) => (bool)noteType.GetField("isNearByFrontSlideEnd4Flick").GetValue(n);
            Assert.False(GetFlag(flickBefore));
            Assert.True(GetFlag(flickAtZero));
            Assert.True(GetFlag(flickAtEdge));
            Assert.False(GetFlag(flickTooFar));
        }
    }
}
