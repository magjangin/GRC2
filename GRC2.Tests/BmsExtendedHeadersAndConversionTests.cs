using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GRC2.Builders;
using GRC2.Converters;
using GRC2.Helpers;
using GRC2.Parsers;
using GRC2.Processors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 19차 감사(v0.8.8) 파서·프로세서·노트 변환기 버그 수정 및 최적화 검증.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class BmsExtendedHeadersAndConversionTests
    {
        static BmsExtendedHeadersAndConversionTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BmsParser_WavCmdAndWavVol_DoNotTriggerThreeDigitWidth()
        {
            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#WAVCMD 00 01 60",
                "#WAVVOL 100",
                "#WAV01 kick.wav",
                "#00111:01000100"
            });

            int width = BmsParser.DetectNoteDataValueWidth(bms.Split('\n'));
            Assert.Equal(2, width);

            var notes = BmsParser.ParseBmsText(bms);
            Assert.Equal(2, notes.Count);
            Assert.Equal(1.0f, notes[0].Tick, precision: 5);
            Assert.Equal(1.5f, notes[1].Tick, precision: 5);
        }

        [Fact]
        public void BmsParser_HeaderColonWhitespace_AndTinyBpm_AndBlankHeaders_AreHandledSafely()
        {
            Assert.False(BmsParser.TryParseBpm("1e-39", out _));
            Assert.False(BmsParser.TryParseBpm("2e-37", out _));

            var metaBlankThenValid = BmsParser.ExtractHeaderMetadata("#TITLE   \n#TITLE :\n#TITLE Real Title\n#ARTIST :\n#ARTIST Real Artist\n#00111:01");
            Assert.Equal("Real Title", metaBlankThenValid.Title);
            Assert.Equal("Real Artist", metaBlankThenValid.Artist);

            var metaOnlyBlank = BmsParser.ExtractHeaderMetadata("#TITLE   \n#ARTIST :\n");
            Assert.Null(metaOnlyBlank.Title);
            Assert.Null(metaOnlyBlank.Artist);

            string bms = string.Join("\n", new[]
            {
                "#BPM : 150",
                "#BPM01 : 180",
                "#00108:01",
                "#00211:01"
            });
            var notes = BmsParser.ParseBmsText(bms);
            Assert.Single(notes);
            // 마디 0(150 BPM = 1.6s) + 마디 1(180 BPM = 4/3 s) = 2.93333...s
            Assert.InRange(notes[0].Time, 2.93f, 2.94f);
        }

        [Fact]
        public void BmsParser_CrOnlyOver32KB_AndHugeMeasureLength_AndNegativeTick_AreSafe()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "grc2_cr32k_" + Guid.NewGuid().ToString("N") + ".bms");
            try
            {
                var sb = new StringBuilder();
                sb.Append("#TITLE CR32K 제목\r");
                sb.Append("#ARTIST CR32K 아티스트\r");
                for (int i = 0; i < 1200; i++)
                    sb.Append($"#WAV{(i % 255) + 1:X2} padding_sample_name_long_{i}.wav\r");
                File.WriteAllText(tempFile, sb.ToString(), new UTF8Encoding(false));

                var meta = BmsParser.ExtractHeaderMetadataFromFile(tempFile);
                Assert.Equal("CR32K 제목", meta.Title);
                Assert.Equal("CR32K 아티스트", meta.Artist);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }

            var ticks = BmsParser.BuildMeasureStartTicks(new Dictionary<int, float> { [0] = 3e38f, [1] = 3e38f }, 3);
            Assert.False(float.IsInfinity(ticks[2]));
            Assert.False(float.IsNaN(ticks[2]));

            var timeline = new BpmTimeline(0.5f, Array.Empty<BpmChange>());
            Assert.Equal(0f, timeline.ToSeconds(-1f));
            Assert.Equal(0f, BmsParser.CalculateTime(-1f, 0.5f, new List<BpmChange>()));
        }

        [Fact]
        public void SongInfoParser_BlankTemplateLines_DoNotCaptureDelimiter_AndPreservesDoubleSlashWithSeparator()
        {
            string txt = string.Join("\n", new[]
            {
                "제목 :",
                "작곡 =",
                "character ：",
                "제목 : Chronomia // Lime",
                "artist = Team Grimoire // Laur"
            });

            var info = SongInfoParser.ParseText(txt);
            Assert.Equal("Chronomia // Lime", info.Title);
            Assert.True(info.HasExplicitTitle);
            Assert.Equal("Team Grimoire // Laur", info.Artist);
            Assert.Equal("", info.Composer);
            Assert.Equal("", info.Character);

            var blankOnly = SongInfoParser.ParseText("제목 :\n작사 =\n");
            Assert.False(blankOnly.HasExplicitTitle);
            Assert.Equal("custom chart", blankOnly.Title);
            Assert.Equal("", blankOnly.Lyricist);
        }

        [Fact]
        public void BmsNoteConverter_AllowsLinkedFairyEndSlightlyBeforeFairyStart()
        {
            var start = new BmsNote
            {
                Type = NoteType.Fairy,
                Channel = 11,
                Lane = 0,
                IsLeft = true,
                Tick = 5.0f,
                Time = 10.000f,
                BaseBpm = 120f
            };
            var end = new BmsNote
            {
                Type = NoteType.FairyEnd,
                Channel = 0x1A,
                Lane = 0,
                IsLeft = true,
                Tick = 5.1f,
                Time = 9.985f, // -0.015s (허용 오차 0.05s 이내)
                BaseBpm = 120f
            };
            start.EndNote = end;
            end.StartNote = start;
            start.Duration = 0.005f;

            var missing = BmsNoteConverter.FindMissingEndNotes(new[] { start }, new[] { end });
            Assert.Empty(missing);
            Assert.True(BmsSummaryPrinter.AllStartNotesHaveEnd(new[] { start }, new[] { end }));
        }

        [Fact]
        public void BmsNoteConverter_PostProcessing_TwoOppositeHoldsSharingBothEndsAndSimultaneousTouch_PreservesSymmetry()
        {
            var gameAsm = Assembly.Load("Assembly-CSharp");
            var noteCreateType = gameAsm.GetType("IntiCreates.FairyNoteEditorLoader+NoteCreateData");
            Assert.NotNull(noteCreateType);

            var laneType = noteCreateType.GetField("laneLeftRightID").FieldType;
            var subLaneType = noteCreateType.GetField("subLaneID").FieldType;
            var noteTypeEnum = noteCreateType.GetField("noteTypeID").FieldType;

            object MakeNote(int sample, int lr, int sub, int type)
            {
                var n = Activator.CreateInstance(noteCreateType);
                noteCreateType.GetField("perfectSample").SetValue(n, sample);
                noteCreateType.GetField("laneLeftRightID").SetValue(n, Enum.ToObject(laneType, lr));
                noteCreateType.GetField("subLaneID").SetValue(n, Enum.ToObject(subLaneType, sub));
                noteCreateType.GetField("noteTypeID").SetValue(n, Enum.ToObject(noteTypeEnum, type));
                return n;
            }

            var leftHold = MakeNote(10000, 0, 0, 3);
            var leftEnd = MakeNote(20000, 0, 0, 3);
            var rightHold = MakeNote(10000, 1, 0, 3);
            var rightEnd = MakeNote(20000, 1, 0, 3);
            var rightTouch = MakeNote(10000, 1, 1, 0);

            var arrType = noteCreateType.MakeArrayType();
            var connField = noteCreateType.GetField("connectNodeDataArray");
            var simField = noteCreateType.GetField("simultaneouslyNote");

            var leftArr = Array.CreateInstance(noteCreateType, 1);
            leftArr.SetValue(leftEnd, 0);
            connField.SetValue(leftHold, leftArr);

            var rightArr = Array.CreateInstance(noteCreateType, 1);
            rightArr.SetValue(rightEnd, 0);
            connField.SetValue(rightHold, rightArr);

            var listType = typeof(List<>).MakeGenericType(noteCreateType);
            var noteList = (IList)Activator.CreateInstance(listType);
            noteList.Add(leftHold);
            noteList.Add(rightHold);
            noteList.Add(rightTouch);

            var applyMethod = typeof(BmsNoteConverter).GetMethod("ApplyLoaderPostProcessing", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(applyMethod);
            applyMethod.Invoke(null, new object[] { noteList });

            // 2차 패스(leftEnd)가 rightHold를 다시 방문해 rightTouch 덮어쓰기를 일으키지 않아야 합니다.
            Assert.Same(rightTouch, simField.GetValue(leftHold));
            Assert.Same(leftHold, simField.GetValue(rightTouch));
        }

        [Fact]
        public void HoldNoteProcessor_MissingStartInNoteList_DoesNotBlockValidHoldInSameBucket()
        {
            var gameAsm = Assembly.Load("Assembly-CSharp");
            var noteCreateType = gameAsm.GetType("IntiCreates.FairyNoteEditorLoader+NoteCreateData");
            Assert.NotNull(noteCreateType);

            var laneType = noteCreateType.GetField("laneLeftRightID").FieldType;
            var subLaneType = noteCreateType.GetField("subLaneID").FieldType;
            var noteTypeEnum = noteCreateType.GetField("noteTypeID").FieldType;

            var brokenStart = new BmsNote { Type = NoteType.Hold, Channel = 16, Lane = 0, IsLeft = true, Time = 0f, Duration = 2.0f, BaseBpm = 120f };
            var brokenEnd = new BmsNote { Type = NoteType.HoldEnd, Channel = 16, Lane = 0, IsLeft = true, Time = 2.0f, BaseBpm = 120f };

            var validStart = new BmsNote { Type = NoteType.Hold, Channel = 16, Lane = 0, IsLeft = true, Time = 1.0f, Duration = 1.0f, BaseBpm = 120f };
            var validEnd = new BmsNote { Type = NoteType.HoldEnd, Channel = 16, Lane = 0, IsLeft = true, Time = 2.0f, BaseBpm = 120f };

            var validNoteObj = Activator.CreateInstance(noteCreateType);
            noteCreateType.GetField("perfectSample").SetValue(validNoteObj, NoteSampleTime.ToSamples(1.0f));
            noteCreateType.GetField("laneLeftRightID").SetValue(validNoteObj, Enum.ToObject(laneType, 0));
            noteCreateType.GetField("subLaneID").SetValue(validNoteObj, Enum.ToObject(subLaneType, 0));
            noteCreateType.GetField("noteTypeID").SetValue(validNoteObj, Enum.ToObject(noteTypeEnum, 3));

            var listType = typeof(List<>).MakeGenericType(noteCreateType);
            var noteList = (IList)Activator.CreateInstance(listType);
            noteList.Add(validNoteObj);

            var processMethod = typeof(HoldNoteProcessor).GetMethod("ProcessHoldEndNotes", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(processMethod);
            processMethod.Invoke(null, new object[]
            {
                noteList,
                new List<BmsNote> { brokenEnd, validEnd },
                new List<BmsNote> { brokenStart, validStart, brokenEnd, validEnd }
            });

            var connArr = noteCreateType.GetField("connectNodeDataArray").GetValue(validNoteObj) as Array;
            Assert.NotNull(connArr);
            Assert.Single(connArr);
        }

        [Fact]
        public void NoteCreateDataBuilder_And_NoteFieldInitializer_SetDirectionAndTurnCorrectly()
        {
            try
            {
                var createMethod = typeof(NoteCreateDataBuilder).GetMethod("CreateNoteCreateData", BindingFlags.Public | BindingFlags.Static);
                var reverseMethod = typeof(NoteCreateDataBuilder).GetMethod("GetBmsNoteFromNoteCreateData", BindingFlags.Public | BindingFlags.Static);
                Assert.NotNull(createMethod);
                Assert.NotNull(reverseMethod);

                var bmsFairyEnd = new BmsNote
                {
                    Type = NoteType.FairyEnd,
                    Lane = 0,
                    IsLeft = false,
                    Time = 2.5f,
                    Direction = NoteDirection.Left
                };

                object created = createMethod.Invoke(null, new object[] { bmsFairyEnd });
                Assert.NotNull(created);
                int perfectSample = (int)created.GetType().GetField("perfectSample").GetValue(created);
                Assert.Equal(NoteSampleTime.ToSamples(2.5f), perfectSample);

                var resolved = (BmsNote)reverseMethod.Invoke(null, new object[] { created, new List<BmsNote> { bmsFairyEnd } });
                // FairyEnd는 ToBmsNoteType에서 Fairy로 매핑되므로 null/동일 판정은 타지 않지만 예외 없이 동작해야 합니다.
                Assert.Null(resolved);

                var touch = new BmsNote { Type = NoteType.Touch, Lane = 1, IsLeft = true, Time = 1.25f };
                object touchData = createMethod.Invoke(null, new object[] { touch });
                Assert.NotNull(touchData);
                var resolvedTouch = (BmsNote)reverseMethod.Invoke(null, new object[] { touchData, new List<BmsNote> { touch } });
                Assert.Same(touch, resolvedTouch);
            }
            finally
            {
                NoteCreateDataBuilder.ClearCache();
            }
        }
    }
}
