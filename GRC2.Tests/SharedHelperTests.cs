using System.IO;
using GRC2.Helpers;
using GRC2.Parsers;
using GRC2.Processors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 중복을 한 곳으로 모은 헬퍼(CharacterNames, PathHelper, NoteProcessorHelper.CalculateTimeTolerance,
    /// SongInfo.DifficultyKeys)가 정리 전 각 구현과 같은 값을 내는지 확인합니다.
    /// </summary>
    public class SharedHelperTests
    {
        [Theory]
        [InlineData("르호", "Morpho")]
        [InlineData("Morpho", "Morpho")]
        [InlineData("morpho", "Morpho")]
        [InlineData("  MORPHO  ", "Morpho")]
        [InlineData("Roro", "Roro")]
        [InlineData("roro", "Roro")]
        [InlineData("룩시아", "Luxair")]
        [InlineData("Luxair", "Luxair")]
        [InlineData("luxair", "Luxair")]
        public void CharacterNames_Normalize_MapsKnownAliases(string raw, string expected)
        {
            Assert.Equal(expected, CharacterNames.Normalize(raw));
        }

        [Fact]
        public void CharacterNames_Normalize_TrimsUnknownValuesAndKeepsCase()
        {
            Assert.Equal("Gunvolt", CharacterNames.Normalize("  Gunvolt "));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void CharacterNames_Normalize_ReturnsBlankInputUnchanged(string raw)
        {
            Assert.Equal(raw, CharacterNames.Normalize(raw));
        }

        [Theory]
        [InlineData(120f, 0.05f)]
        [InlineData(240f, 0.025f)]
        [InlineData(60f, 0.10f)]
        [InlineData(1000f, 0.02f)]  // 0.006초 → 최소값 0.02초로 제한
        [InlineData(10f, 0.15f)]    // 0.6초 → 최대값 0.15초로 제한
        [InlineData(0f, 0.05f)]     // BPM이 없으면 기준 BPM(120)으로 계산
        [InlineData(-5f, 0.05f)]
        public void CalculateTimeTolerance_ScalesInverselyWithBpmAndClamps(float bpm, float expected)
        {
            Assert.Equal(expected, NoteProcessorHelper.CalculateTimeTolerance(bpm), precision: 5);
        }

        [Fact]
        public void DifficultyKeys_AreInGameDifficultyOrder()
        {
            Assert.Equal(new[] { "easy", "normal", "hard", "expert" }, SongInfo.DifficultyKeys);
        }

        [Fact]
        public void PathHelper_ReturnsNullForBlankOrInvalidPaths()
        {
            Assert.Null(PathHelper.GetFullPathOrNull(null));
            Assert.Null(PathHelper.GetFullPathOrNull("   "));
            Assert.Null(PathHelper.GetFullPathOrNull("bad\0path"));
            Assert.Null(PathHelper.GetExistingFullPathOrNull("bad\0path"));
        }

        [Fact]
        public void PathHelper_GetExistingFullPath_RequiresTheFileToExist()
        {
            string dir = Path.Combine(Path.GetTempPath(), "GRC2Tests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string missing = Path.Combine(dir, "missing.ogg");
                string present = Path.Combine(dir, "music.ogg");
                File.WriteAllBytes(present, new byte[] { 1 });

                Assert.Equal(missing, PathHelper.GetFullPathOrNull(missing)); // 없어도 절대 경로는 돌려줌
                Assert.Null(PathHelper.GetExistingFullPathOrNull(missing));
                Assert.Equal(present, PathHelper.GetExistingFullPathOrNull(present));
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        [Fact]
        public void CharacterNames_Normalize_IsCaseInsensitiveAndHandlesAliases()
        {
            Assert.Equal("Morpho", CharacterNames.Normalize("  르호 "));
            Assert.Equal("Morpho", CharacterNames.Normalize("morpho"));
            Assert.Equal("Luxair", CharacterNames.Normalize("룩시아"));
            Assert.Equal("Roro", CharacterNames.Normalize("roro"));
            Assert.Equal("CustomChar", CharacterNames.Normalize(" CustomChar "));
        }

        [Fact]
        public void BmsSummaryPrinter_AllStartNotesHaveEnd_HandlesEmptyEndsAndNullStarts()
        {
            var start = new GRC2.Parsers.BmsNote { Type = GRC2.Parsers.NoteType.Hold, Time = 1f, Duration = 1f };

            Assert.True(GRC2.Parsers.BmsSummaryPrinter.AllStartNotesHaveEnd(new GRC2.Parsers.BmsNote[] { null }, null));
            Assert.False(GRC2.Parsers.BmsSummaryPrinter.AllStartNotesHaveEnd(new[] { start }, new GRC2.Parsers.BmsNote[0]));
        }

        [Fact]
        public void BmsSummaryPrinter_AllStartNotesHaveEnd_MatchesLinkedEnds()
        {
            var end = new GRC2.Parsers.BmsNote { Type = GRC2.Parsers.NoteType.HoldEnd, Time = 2f };
            var start = new GRC2.Parsers.BmsNote { Type = GRC2.Parsers.NoteType.Hold, Time = 1f, Duration = 1f, EndNote = end };

            Assert.True(GRC2.Parsers.BmsSummaryPrinter.AllStartNotesHaveEnd(new[] { start }, new[] { end }));
        }

        [Fact]
        public void TextFileDecoder_Decode_HandlesUtf16BomAndInvalidUtf8()
        {
            byte[] utf16Bytes = System.Text.Encoding.Unicode.GetPreamble();
            byte[] textBytes = System.Text.Encoding.Unicode.GetBytes("곡 제목");
            byte[] combined = new byte[utf16Bytes.Length + textBytes.Length];
            System.Buffer.BlockCopy(utf16Bytes, 0, combined, 0, utf16Bytes.Length);
            System.Buffer.BlockCopy(textBytes, 0, combined, utf16Bytes.Length, textBytes.Length);

            string decoded = GRC2.Helpers.TextFileDecoder.Decode(combined, out bool isValidUtf8);
            Assert.True(isValidUtf8);
            Assert.Equal("곡 제목", decoded);

            byte[] invalidUtf8 = new byte[] { 0x80, 0xFF };
            GRC2.Helpers.TextFileDecoder.Decode(invalidUtf8, out bool invalidFlag);
            Assert.False(invalidFlag);
        }

        [Fact]
        public void PreviewAudioManager_TrySanitizePositiveVolume_RejectsInvalidAndClamps()
        {
            Assert.False(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(0f, out _));
            Assert.False(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(-0.5f, out _));
            Assert.False(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(float.NaN, out _));
            Assert.False(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(float.PositiveInfinity, out _));

            Assert.True(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(0.4f, out float normal));
            Assert.Equal(0.4f, normal, 5);

            Assert.True(GRC2.Harmony.PreviewAudioManager.TrySanitizePositiveVolume(2.5f, out float clamped));
            Assert.Equal(1f, clamped, 5);
        }

        [Fact]
        public void RecordBlockPatch_HasRecordSlotLengths_ChecksAllFourArrays()
        {
            Assert.True(GRC2.Harmony.RecordBlockPatch.HasRecordSlotLengths(0, 2, 2, 2, 1));
            Assert.False(GRC2.Harmony.RecordBlockPatch.HasRecordSlotLengths(-1, 2, 2, 2, 1));
            Assert.False(GRC2.Harmony.RecordBlockPatch.HasRecordSlotLengths(1, 2, 2, 2, 1));
            Assert.False(GRC2.Harmony.RecordBlockPatch.HasRecordSlotLengths(0, 0, 2, 2, 2));
        }

        [Fact]
        public void NoteSpeedChaosPatch_ComputeMultiplier_SwapsInvertedBoundsAndGuardsNaN()
        {
            Assert.Equal(1.5f, GRC2.Harmony.NoteSpeedChaosPatch.ComputeMultiplier(0.5, 2.0f, 1.0f), 5);
            Assert.Equal(1.0f, GRC2.Harmony.NoteSpeedChaosPatch.ComputeMultiplier(0.5, float.NaN, float.PositiveInfinity), 5);
        }

        [Fact]
        public void NoteSwayPatch_ComputeSwayOffset_DampsAtHitAndGuardsNaN()
        {
            Assert.Equal(0f, GRC2.Harmony.NoteSwayPatch.ComputeSwayOffset(0f, 50f, 2f, true, 0.5f), 5);
            Assert.Equal(0f, GRC2.Harmony.NoteSwayPatch.ComputeSwayOffset(float.NaN, 50f, 2f, true, 0.5f), 5);
        }

        [Fact]
        public void ResultSceneUpdaterPatch_RestoreTemplateMusicId_IgnoresNullParam()
        {
            var method = typeof(GRC2.Harmony.ResultSceneUpdaterPatch).GetMethod(
                "RestoreTemplateMusicId",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assert.NotNull(method);
            var ex = Record.Exception(() => method.Invoke(null, new object[] { null, null }));
            Assert.Null(ex);
        }

        [Fact]
        public void GameHud_AreValidJudgeRanges_RejectsNonFiniteAndUnordered()
        {
            Assert.True(GRC2.Core.GameHud.AreValidJudgeRanges(33f, 66f, 99f, 132f));
            Assert.False(GRC2.Core.GameHud.AreValidJudgeRanges(float.NaN, 66f, 99f, 132f));
            Assert.False(GRC2.Core.GameHud.AreValidJudgeRanges(33f, 66f, 99f, float.PositiveInfinity));
            Assert.False(GRC2.Core.GameHud.AreValidJudgeRanges(33f, 30f, 99f, 132f));
            Assert.False(GRC2.Core.GameHud.AreValidJudgeRanges(0f, 66f, 99f, 132f));
        }

        [Fact]
        public void ErrorLogger_BuildExceptionMessage_FormatsContextAndInnerException()
        {
            var inner = new System.InvalidOperationException("inner");
            var outer = new System.Exception("outer", inner);

            string msg = GRC2.Helpers.ErrorLogger.BuildExceptionMessage(outer, "[Ctx]", "detail", "경고: ");
            Assert.Equal("[Ctx] detail: 경고: outer (내부 예외: inner)", msg);
        }

        [Fact]
        public void PathHelper_ResolveUserDataFolder_ReturnsNullForInvalidChars()
        {
            Assert.Null(GRC2.Helpers.PathHelper.ResolveUserDataFolder("bad\0path"));
        }

        [Fact]
        public void SteamLanguage_FromCulture_MapsKnownAndFallbackCultures()
        {
            Assert.Equal("english", GRC2.Helpers.SteamLanguage.FromCulture(null));
            Assert.Equal("koreana", GRC2.Helpers.SteamLanguage.FromCulture(new System.Globalization.CultureInfo("ko-KR")));
            Assert.Equal("tchinese", GRC2.Helpers.SteamLanguage.FromCulture(new System.Globalization.CultureInfo("zh-TW")));
            Assert.Equal("schinese", GRC2.Helpers.SteamLanguage.FromCulture(new System.Globalization.CultureInfo("zh-CN")));
            Assert.Equal("english", GRC2.Helpers.SteamLanguage.FromCulture(new System.Globalization.CultureInfo("pl-PL")));
        }
    }
}
