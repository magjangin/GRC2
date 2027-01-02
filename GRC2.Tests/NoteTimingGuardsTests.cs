using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GRC2.Converters;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Helpers;
using GRC2.Parsers;
using GRC2.Processors;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 15차 감사(v0.8.4) 파서·노트 프로세서·헬퍼·내성·성능 수정 항목을 검증합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class NoteTimingGuardsTests
    {
        static NoteTimingGuardsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void HoldNoteProcessor_MatchHoldNotes_ResetsStaleLinksOnRerun()
        {
            var start = new BmsNote { Type = NoteType.Hold, Channel = 16, Lane = 0, IsLeft = true, Tick = 1f, Duration = 99f };
            var staleEnd = new BmsNote { Type = NoteType.HoldEnd, Channel = 16, Lane = 0, IsLeft = true, Tick = 0.5f };
            start.EndNote = staleEnd;
            staleEnd.StartNote = start;

            // 재매칭 시 이전보다 앞선 낡은 끝 참조와 Duration이 초기화되어야 합니다.
            HoldNoteProcessor.MatchHoldNotes(new List<BmsNote> { start, staleEnd });

            Assert.Null(start.EndNote);
            Assert.Null(staleEnd.StartNote);
            Assert.Equal(0f, start.Duration);
        }

        [Fact]
        public void HoldNoteProcessor_ProcessHoldEndNotes_MatchesDuplicateEndKeysIndependently()
        {
            var gameAsm = Assembly.Load("Assembly-CSharp");
            var noteCreateType = gameAsm.GetType("IntiCreates.FairyNoteEditorLoader+NoteCreateData");
            Assert.NotNull(noteCreateType);
            var laneType = noteCreateType.GetField("laneLeftRightID").FieldType;
            var subLaneType = noteCreateType.GetField("subLaneID").FieldType;
            var noteTypeEnum = noteCreateType.GetField("noteTypeID").FieldType;

            object MakeNoteData(int sample)
            {
                var d = Activator.CreateInstance(noteCreateType);
                noteCreateType.GetField("perfectSample").SetValue(d, sample);
                noteCreateType.GetField("laneLeftRightID").SetValue(d, Enum.ToObject(laneType, 0)); // Left
                noteCreateType.GetField("subLaneID").SetValue(d, Enum.ToObject(subLaneType, 0)); // Lane_1
                noteCreateType.GetField("noteTypeID").SetValue(d, Enum.ToObject(noteTypeEnum, 3)); // Hold
                return d;
            }

            // 서로 다른 시작 시각(1.0초, 1.5초)이지만 끝 시각(3.0초)이 동일한 홀드 2개
            var s1 = new BmsNote { Type = NoteType.Hold, Channel = 16, Lane = 0, IsLeft = true, Time = 1.0f, Duration = 2.0f, BaseBpm = 120f };
            var s2 = new BmsNote { Type = NoteType.Hold, Channel = 16, Lane = 0, IsLeft = true, Time = 1.5f, Duration = 1.5f, BaseBpm = 120f };
            var e1 = new BmsNote { Type = NoteType.HoldEnd, Channel = 16, Lane = 0, IsLeft = true, Time = 3.0f, BaseBpm = 120f };
            var e2 = new BmsNote { Type = NoteType.HoldEnd, Channel = 16, Lane = 0, IsLeft = true, Time = 3.0f, BaseBpm = 120f };

            var listType = typeof(List<>).MakeGenericType(noteCreateType);
            var noteList = (IList)Activator.CreateInstance(listType);
            var n1 = MakeNoteData(NoteSampleTime.ToSamples(1.0f));
            var n2 = MakeNoteData(NoteSampleTime.ToSamples(1.5f));
            noteList.Add(n1);
            noteList.Add(n2);

            var method = typeof(HoldNoteProcessor).GetMethod("ProcessHoldEndNotes", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(method);
            method.Invoke(null, new object[]
            {
                noteList,
                new List<BmsNote> { e1, e2 },
                new List<BmsNote> { s1, s2, e1, e2 }
            });

            var connectField = noteCreateType.GetField("connectNodeDataArray");
            var arr1 = connectField.GetValue(n1) as Array;
            var arr2 = connectField.GetValue(n2) as Array;
            Assert.NotNull(arr1);
            Assert.NotNull(arr2);
            Assert.Single(arr1);
            Assert.Single(arr2);
        }

        [Fact]
        public void EndValidation_FlagsZeroDurationUnmatchedStartEvenIfPreviousEndMatchesStartTime()
        {
            var matchedStart = new BmsNote { Type = NoteType.Hold, Lane = 0, IsLeft = true, Time = 1.0f, Duration = 1.0f };
            var matchedEnd = new BmsNote { Type = NoteType.HoldEnd, Lane = 0, IsLeft = true, Time = 2.0f };
            var unmatchedZeroStart = new BmsNote { Type = NoteType.Hold, Lane = 0, IsLeft = true, Time = 2.0f, Duration = 0f };

            var starts = new List<BmsNote> { matchedStart, unmatchedZeroStart };
            var ends = new List<BmsNote> { matchedEnd };

            Assert.False(BmsSummaryPrinter.AllStartNotesHaveEnd(starts, ends));
            var missing = BmsNoteConverter.FindMissingEndNotes(starts, ends);
            Assert.Single(missing);
            Assert.Same(unmatchedZeroStart, missing[0]);
        }

        [Fact]
        public void BmsParser_Channel08UndefinedIndex_DoesNotResetPriorBpm()
        {
            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#BPM01 240",
                "#00108:01",    // 마디 1 시작부터 240 BPM (1마디=1초)
                "#00208:FF",    // 미정의 인덱스 FF -> 무시하고 240 유지
                "#00316:0100"   // 마디 3 시작: 0~1(2초) + 1~3(2초) = 4.0초
            });

            var notes = BmsParser.ParseBmsText(bms);
            Assert.Single(notes);
            Assert.Equal(4.0f, notes[0].Time, precision: 3);
        }

        [Fact]
        public void BmsParser_SupportsColonBpm_IndentedLines_Utf16HeaderAndManyWavLines()
        {
            // 1) 콜론 BPM + 들여쓰기 줄
            string bms = "  #BPM: 150\n  #00116:0100\n";
            var notes = BmsParser.ParseBmsText(bms);
            Assert.Single(notes);
            Assert.Equal(1.6f, notes[0].Time, precision: 4);

            // 2) 250줄 이상 #WAV 뒤의 #TITLE/#ARTIST 추출
            var sb = new StringBuilder();
            for (int i = 0; i < 250; i++)
                sb.AppendLine($"#WAV{i:X2} sound_{i}.wav");
            sb.AppendLine("#TITLE Late Title");
            sb.AppendLine("#ARTIST Late Artist");
            sb.AppendLine("#00116:0100");
            var lateMeta = BmsParser.ExtractHeaderMetadata(sb.ToString());
            Assert.Equal("Late Title", lateMeta.Title);
            Assert.Equal("Late Artist", lateMeta.Artist);

            // 3) 32KB 초과 UTF-16 LE 파일 헤더 추출
            string tempFile = Path.Combine(Path.GetTempPath(), "grc2_utf16_" + Guid.NewGuid().ToString("N") + ".bms");
            try
            {
                var utf16Sb = new StringBuilder();
                utf16Sb.AppendLine("#TITLE UTF16 제목");
                utf16Sb.AppendLine("#ARTIST UTF16 작곡가");
                for (int i = 0; i < 1200; i++)
                    utf16Sb.AppendLine($"#WAV{(i % 255) + 1:X2} sample_long_file_name_padding_{i}.wav");
                File.WriteAllText(tempFile, utf16Sb.ToString(), Encoding.Unicode);

                var utf16Meta = BmsParser.ExtractHeaderMetadataFromFile(tempFile);
                Assert.Equal("UTF16 제목", utf16Meta.Title);
                Assert.Equal("UTF16 작곡가", utf16Meta.Artist);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Fact]
        public void BpmTimeline_NaNWithoutChanges_ReturnsZeroMatchingCalculateTime()
        {
            var timeline = new BpmTimeline(0.5f, Array.Empty<BpmChange>());
            Assert.Equal(0f, timeline.ToSeconds(float.NaN));
            Assert.Equal(BmsParser.CalculateTime(float.NaN, 0.5f, new List<BpmChange>()), timeline.ToSeconds(float.NaN));
        }

        [Fact]
        public void SongInfoParser_PreservesDoubleSlashInValue_AndNormalizesNfdKeysAndCharacter()
        {
            string nfdKey = "제목".Normalize(NormalizationForm.FormD);
            string nfdCharKey = "캐릭터".Normalize(NormalizationForm.FormD);
            string nfdCharVal = "르호".Normalize(NormalizationForm.FormD);
            string txt = string.Join("\n", new[]
            {
                "// pure comment line",
                $"{nfdKey} : Chronomia // Lime",
                $"{nfdCharKey} : {nfdCharVal}",
                "artist : A//B"
            });

            var info = SongInfoParser.ParseText(txt);
            Assert.Equal("Chronomia // Lime", info.Title);
            Assert.Equal("A//B", info.Artist);
            Assert.Equal("르호", info.Character);
            Assert.Equal(NormalizationForm.FormC, info.Character.Normalize(NormalizationForm.FormC) == info.Character ? NormalizationForm.FormC : NormalizationForm.FormD);
        }

        [Fact]
        public void FallbackFontCandidates_SkipsUnpairedSurrogatesAndHandlesNulls()
        {
            Assert.Empty(FallbackFontCandidates.CollectNonAsciiCodePoints(null));

            string highOnly = "\uD83D" + "abc";
            string lowOnly = "\uDE00" + "한";
            string validPair = "\uD83D\uDE00";
            var cps = FallbackFontCandidates.CollectNonAsciiCodePoints(new[] { highOnly, lowOnly, validPair });

            Assert.Equal(2, cps.Count);
            Assert.Contains((int)'한', cps);
            Assert.Contains(char.ConvertToUtf32('\uD83D', '\uDE00'), cps);
        }

        [Fact]
        public void BgaSyncPolicy_HandlesNaN_AndWaitsSettleWindowWhenVideoNotPlaying()
        {
            var nanDecision = BgaSyncPolicy.Decide(double.NaN, 1.0, 1.0, 10.0, true, 5.0, true);
            Assert.Equal(BgaSyncAction.Hold, nanDecision.Action);
            Assert.False(float.IsNaN(nanDecision.PlaybackSpeed));

            // 탐색 직후(secondsSinceSeek < SeekSettleSeconds)에는 videoPlaying == false여도 재탐색하지 않고 대기해야 합니다.
            var settling = BgaSyncPolicy.Decide(5.2, 5.1, 5.1, 10.0, videoPlaying: false, secondsSinceSeek: 0.2, canSetSpeed: true);
            Assert.Equal(BgaSyncAction.None, settling.Action);
        }

        [Fact]
        public void MarqueeTimeline_SanitizesNonFiniteInputs()
        {
            var timeline = new MarqueeTimeline(startDelay: -1f, endHold: float.NaN, speed: 0f);
            Assert.True(timeline.StartDelay >= 0f);
            Assert.True(timeline.EndHold >= 0f);
            Assert.True(timeline.Speed > 0f);

            timeline.Reset(float.PositiveInfinity);
            Assert.Equal(0f, timeline.Distance);
        }

        [Fact]
        public void NoteSampleTime_ToSamples_ClampsNaNAndOverflow()
        {
            Assert.Equal(0, NoteSampleTime.ToSamples(float.NaN));
            Assert.Equal(0, NoteSampleTime.ToSamples(-10f));
            Assert.Equal(int.MaxValue, NoteSampleTime.ToSamples(1e9f));
            Assert.Equal(int.MaxValue, NoteSampleTime.ToSamples(float.PositiveInfinity));
        }

        [Fact]
        public void CustomMusicIdAllocator_HandlesNullInputsIntMaxValueAndIniComments()
        {
            var nullResult = CustomMusicIdAllocator.Allocate(null, null, 54, 100, null);
            Assert.Empty(nullResult.Assigned);

            var maxResult = CustomMusicIdAllocator.Allocate(new[] { "a", "b" }, null, int.MaxValue, int.MaxValue, _ => false);
            Assert.Single(maxResult.Assigned);
            Assert.Equal(int.MaxValue, maxResult.Assigned["a"]);
            Assert.Single(maxResult.Skipped);

            var iniLines = new[] { "[Keep]", "k=1", "[Remove] # comment", "x=2", "[AlsoKeep] ; semi", "y=3" };
            var preserved = CustomMusicIdAllocator.StripIniSection(iniLines, null, out bool removedEmpty);
            Assert.False(removedEmpty);
            Assert.Equal(iniLines.Length, preserved.Count);

            var stripped = CustomMusicIdAllocator.StripIniSection(iniLines, "Remove", out bool removedTarget);
            Assert.True(removedTarget);
            Assert.DoesNotContain("x=2", stripped);
            Assert.Contains("[AlsoKeep] ; semi", stripped);
            Assert.Contains("y=3", stripped);
        }

        private sealed class DummyFieldOwner
        {
            public int Value = 7;
        }

        [Fact]
        public void LazyFieldRef_GuardsNullInstanceAndMissingFieldWithoutThrowingOnIsAvailable()
        {
            var validRef = new LazyFieldRef<DummyFieldOwner, int>("Value");
            Assert.Throws<ArgumentNullException>(() => { _ = validRef[null]; });

            var missingRef = new LazyFieldRef<DummyFieldOwner, int>("NoSuchField");
            Assert.False(missingRef.IsAvailable);
            Assert.Throws<MissingFieldException>(() => { _ = missingRef[new DummyFieldOwner()]; });
        }

        [HarmonyPatchAll]
        private static class PatchAllProbe { }

        private static class TargetMethodProbe
        {
            [HarmonyTargetMethod]
            private static MethodBase Target() => null;
        }

        [Fact]
        public void HarmonyPatchClasses_RecognizesExtendedAttributes()
        {
            Assert.True(HarmonyPatchClasses.IsPatchClass(typeof(PatchAllProbe)));
            Assert.True(HarmonyPatchClasses.IsPatchClass(typeof(TargetMethodProbe)));
        }

        [Fact]
        public void AlbumManager_ScanAlbums_PreservesMusicIdMappingOnSameRootRescan()
        {
            string tempHwa = Path.Combine(Path.GetTempPath(), "grc2_rescan_id_" + Guid.NewGuid().ToString("N"));
            string songDir = Path.Combine(tempHwa, "song_alpha");
            Directory.CreateDirectory(songDir);
            bool? prevVerbose = ModLog.VerboseOverride;

            try
            {
                ModLog.VerboseOverride = false;
                File.WriteAllText(Path.Combine(songDir, "chart.bms"), "#TITLE Alpha\n#00116:0100\n", new UTF8Encoding(false));

                AlbumManager.ScanAlbums(tempHwa);
                var musicIdType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
                object id54 = Enum.ToObject(musicIdType, 54);

                var album = AlbumManager.GetAllAlbums()["song_alpha"];
                typeof(AlbumManager).GetMethod("RegisterMusicIDToAlbum", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new[] { id54, album });

                // 같은 hwa 루트 재스캔 후에도 54번 ID 매핑이 사라지지 않아야 합니다.
                AlbumManager.ScanAlbums(tempHwa);
                bool stillUsable = (bool)typeof(AlbumManager).GetMethod("IsCustomChartMusicID", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new[] { id54 });
                Assert.True(stillUsable);
            }
            finally
            {
                MusicScrollViewHooks.ResetForTest();
                AlbumManager.ResetForTest();
                ModLog.VerboseOverride = prevVerbose;
                if (Directory.Exists(tempHwa)) Directory.Delete(tempHwa, true);
            }
        }
    }
}
