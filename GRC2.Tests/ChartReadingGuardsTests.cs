using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GRC2.Converters;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Injectors;
using GRC2.Parsers;
using GRC2.Processors;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 12차 감사(v0.8.1) 수정·최적화·업데이트 내성 항목을 검증합니다.
    /// </summary>
    public class ChartReadingGuardsTests
    {
        static ChartReadingGuardsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BmsParser_ExtractHeaderMetadataFromFile_ReadsLargeFileHeaderOnly()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "grc2_header_test_" + Guid.NewGuid().ToString("N") + ".bms");
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("#TITLE 한글 제목 테스트");
                sb.AppendLine("#ARTIST 테스트 아티스트");
                sb.AppendLine("#BPM 140");
                sb.AppendLine("*---------------------- MAIN DATA FIELD");
                // 32KB를 훌쩍 넘는 대용량 본문을 뒤에 붙입니다(P40).
                for (int i = 1; i <= 1500; i++)
                {
                    sb.Append('#').Append(i.ToString("D3")).Append("11:01010101010101010101010101010101\n");
                }
                File.WriteAllText(tempFile, sb.ToString(), new UTF8Encoding(false));

                var (title, artist) = BmsParser.ExtractHeaderMetadataFromFile(tempFile);
                Assert.Equal("한글 제목 테스트", title);
                Assert.Equal("테스트 아티스트", artist);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        [Fact]
        public void BmsParser_CollectMeasureLengths_IgnoresInfinityAndOverflow()
        {
            var lines = new[]
            {
                "#00102:0.75",
                "#00202:Infinity",
                "#00302:1e40",
                "#00402:-0.5",
                "#00502:NaN"
            };

            var lengths = BmsParser.CollectMeasureLengths(lines);
            Assert.Single(lengths);
            Assert.Equal(0.75f, lengths[1]);
        }

        [Fact]
        public void BmsNoteDataParser_ParseHexData_InvalidCharInRemainderReturnsZero()
        {
            // valueWidth=3일 때 정상 토큰 "001" 뒤 불완전 토큰 "1Z"는 비16진 문자가 있으므로 0이어야 합니다.
            var values = BmsNoteDataParser.ParseHexData("0011Z", 3);
            Assert.Equal(2, values.Count);
            Assert.Equal(1, values[0]);
            Assert.Equal(0, values[1]);
        }

        [Fact]
        public void NoteProcessorHelper_CalculateTimeTolerance_HandlesNaNAndInfinity()
        {
            float defaultTol = NoteProcessorHelper.CalculateTimeTolerance(NoteProcessorHelper.DefaultBpm);
            Assert.Equal(defaultTol, NoteProcessorHelper.CalculateTimeTolerance(float.NaN));
            Assert.Equal(defaultTol, NoteProcessorHelper.CalculateTimeTolerance(float.PositiveInfinity));
            Assert.Equal(defaultTol, NoteProcessorHelper.CalculateTimeTolerance(float.NegativeInfinity));
        }

        [Fact]
        public void FairyNoteProcessor_SameTickFairyAndFairyEnd_DoesNotDropValidStart()
        {
            var notes = new List<BmsNote>
            {
                new BmsNote { Type = NoteType.Fairy, Lane = 1, IsLeft = true, Tick = 1.0f, Time = 2.0f, BaseBpm = 120f },
                new BmsNote { Type = NoteType.FairyEnd, Lane = 1, IsLeft = true, Tick = 1.0f, Time = 2.0f, BaseBpm = 120f },
                new BmsNote { Type = NoteType.FairyEnd, Lane = 1, IsLeft = true, Tick = 2.0f, Time = 4.0f, BaseBpm = 120f },
            };

            var primaryMatch = typeof(FairyNoteProcessor).GetMethod(
                "RunPrimaryFairyMatch",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(primaryMatch);
            primaryMatch.Invoke(null, new object[] { notes });

            // 같은 Tick의 FairyEnd 때문에 유효한 Fairy 시작 노트가 큐에서 버려지지 않고 Tick 2.0 끝 노트와 연결되어야 합니다.
            Assert.Same(notes[2], notes[0].EndNote);
            Assert.Same(notes[0], notes[2].StartNote);
        }

        [Fact]
        public void BmsNoteConverter_ApplyLoaderPostProcessing_BucketOptimizationMatchesAllRules()
        {
            var noteType = GameCompatibility.FieldContracts.First(c => c.Owner.Name == "NoteCreateData").Owner;
            var laneEnum = noteType.GetField("laneLeftRightID").FieldType;
            var typeEnum = noteType.GetField("noteTypeID").FieldType;
            Assert.NotNull(noteType);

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

            var holdEndLeft = MakeNote(96000, "Left", "Hold");
            var holdLeft = MakeNote(48000, "Left", "Hold", holdEndLeft);
            var tapRightAtStart = MakeNote(48000, "Right", "Touch");
            var tapRightAtEnd = MakeNote(96000, "Right", "Touch");
            var fairyEnd = MakeNote(140000, "Left", "Hold");
            var fairy = MakeNote(120000, "Left", "Fairy", fairyEnd);
            var flickAfterFairy = MakeNote(141000, "Right", "Flick");

            var listType = typeof(List<>).MakeGenericType(noteType);
            var list = (IList)Activator.CreateInstance(listType);
            list.Add(flickAfterFairy);
            list.Add(tapRightAtEnd);
            list.Add(holdLeft);
            list.Add(null);
            list.Add(fairy);
            list.Add(tapRightAtStart);

            var applyMethod = typeof(BmsNoteConverter).GetMethod(
                "ApplyLoaderPostProcessing",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.NotNull(applyMethod);
            applyMethod.Invoke(null, new object[] { list });

            Assert.Equal(5, list.Count);
            Assert.True((bool)noteType.GetField("isLast").GetValue(list[list.Count - 1]));
            Assert.Same(tapRightAtStart, noteType.GetField("simultaneouslyNote").GetValue(holdLeft));
            Assert.Same(holdLeft, noteType.GetField("simultaneouslyNote").GetValue(tapRightAtStart));
            Assert.Same(tapRightAtEnd, noteType.GetField("simultaneouslyNote").GetValue(holdEndLeft));
            Assert.Same(holdEndLeft, noteType.GetField("simultaneouslyNote").GetValue(tapRightAtEnd));
            Assert.True((bool)noteType.GetField("isSimultaneouslyNoteConnectNote").GetValue(tapRightAtEnd));
            Assert.True((bool)noteType.GetField("isNearByFrontSlideEnd4Flick").GetValue(flickAfterFairy));
        }

        [Fact]
        public void BgaSyncPolicy_WrapDrift_HandlesExtremeAndNonFiniteValues()
        {
            Assert.True(double.IsNaN(BgaSyncPolicy.WrapDrift(double.NaN, 10.0)));
            Assert.True(double.IsPositiveInfinity(BgaSyncPolicy.WrapDrift(double.PositiveInfinity, 10.0)));
            // 아주 큰 drift와 극소 videoLength에서도 O(1)로 즉시 계산되어야 합니다.
            double wrapped = BgaSyncPolicy.WrapDrift(1e9, 10.0);
            Assert.InRange(wrapped, -5.0, 5.0);
            Assert.Equal(-0.2, BgaSyncPolicy.WrapDrift(9.8, 10.0), 6);
            Assert.Equal(0.2, BgaSyncPolicy.WrapDrift(-9.8, 10.0), 6);
        }

        [Fact]
        public void MarqueeTimeline_Advance_IgnoresNaNAndInfinity()
        {
            var timeline = new MarqueeTimeline(startDelay: 1f, endHold: 1f, speed: 50f);
            timeline.Reset(100f);
            timeline.Advance(1.5f);
            float before = timeline.Offset;
            Assert.True(before > 0f);

            Assert.Equal(before, timeline.Advance(float.NaN));
            Assert.Equal(before, timeline.Advance(float.PositiveInfinity));
            Assert.Equal(before, timeline.Advance(float.NegativeInfinity));
        }

        [Fact]
        public void ModLog_NullKey_DoesNotThrow()
        {
            Assert.True(ModLog.ShouldLogThrottled(null, out int count));
            Assert.Equal(1, count);
            Assert.True(ModLog.ShouldLogOnChange(null, "msg"));
        }

        private static class MethodLevelPatchDummy
        {
            [HarmonyPatch(typeof(object), "ToString")]
            private static void Postfix() { }
        }

        [Fact]
        public void HarmonyPatchClasses_HandlesNullAndMethodLevelHarmonyPatch()
        {
            Assert.False(HarmonyPatchClasses.IsPatchClass(null));
            Assert.True(HarmonyPatchClasses.IsPatchClass(typeof(MethodLevelPatchDummy)));
        }

        [Fact]
        public void BgmLoader_GetAudioType_HandlesNullAndEmpty()
        {
            var method = typeof(BgmLoader).GetMethod("GetAudioType", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(method);
            Assert.Equal("UNKNOWN", method.Invoke(null, new object[] { null }).ToString());
            Assert.Equal("UNKNOWN", method.Invoke(null, new object[] { "" }).ToString());
            Assert.Equal("OGGVORBIS", method.Invoke(null, new object[] { "music.OGG" }).ToString());
        }

        [Fact]
        public void GameCompatibility_Round12Contracts_RegisteredAndValid()
        {
            var fieldNames = GameCompatibility.FieldContracts
                .Where(c => c.Owner.Name == "NoteCreateData")
                .Select(c => c.Name)
                .ToHashSet();

            Assert.Contains("noteSize", fieldNames);
            Assert.Contains("slideEndFlickDirection", fieldNames);
            Assert.Contains("isSimultaneouslyNoteConnectNote", fieldNames);
            Assert.Contains("isSameTimingWithFlick", fieldNames);
            Assert.Contains("isNearByFrontFlick4TapOrHold", fieldNames);
            Assert.Contains("isNearByFrontSlideEnd4Flick", fieldNames);

            var constDescs = GameCompatibility.ConstantContracts.Select(c => c.Description).ToHashSet();
            Assert.Contains("State.Active", constDescs);
            Assert.Contains("SorceTitleID.OTHER", constDescs);
        }
    }
}
