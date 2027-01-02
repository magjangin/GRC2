using System.IO;
using GRC2.Harmony;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 144차 감사(2026-12-16, v0.10.13): NoteSway·NoteSpeedChaos 비유한 수치 방어 및 MusicScrollViewHooks 제자리 압축.
    /// </summary>
    public class NoteSwayAndSpeedChaosTests
    {
        [Fact]
        public void NoteSwayPatch_ComputeSwayOffset_RejectsNonFiniteParameters()
        {
            Assert.Equal(0f, NoteSwayPatch.ComputeSwayOffset(0.5f, float.NaN, 1f, true, 0.4f));
            Assert.Equal(0f, NoteSwayPatch.ComputeSwayOffset(0.5f, float.PositiveInfinity, 1f, true, 0.4f));
            Assert.Equal(0f, NoteSwayPatch.ComputeSwayOffset(0.5f, 20f, float.NaN, true, 0.4f));
            Assert.Equal(0f, NoteSwayPatch.ComputeSwayOffset(0.5f, 20f, float.NegativeInfinity, true, 0.4f));

            float withNaNDamping = NoteSwayPatch.ComputeSwayOffset(0.25f, 20f, 1f, true, float.NaN);
            Assert.False(float.IsNaN(withNaNDamping));
            Assert.False(float.IsInfinity(withNaNDamping));
        }

        [Fact]
        public void NoteSpeedChaosPatch_ComputeMultiplier_SanitizesInvalidUnitRandom()
        {
            Assert.Equal(1.2f, NoteSpeedChaosPatch.ComputeMultiplier(double.NaN, 0.6f, 1.8f), 4);
            Assert.Equal(1.2f, NoteSpeedChaosPatch.ComputeMultiplier(double.PositiveInfinity, 0.6f, 1.8f), 4);
            Assert.Equal(0.6f, NoteSpeedChaosPatch.ComputeMultiplier(-1.0, 0.6f, 1.8f), 4);
            Assert.Equal(1.8f, NoteSpeedChaosPatch.ComputeMultiplier(5.0, 0.6f, 1.8f), 4);
        }

        [Fact]
        public void MusicScrollViewHooks_InjectCustomMusic_UsesInPlaceCompactionInsteadOfRemoveAll()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Harmony", "MusicScrollViewHooks.cs"));
            Assert.DoesNotContain("cellList.RemoveAll(", source);
            Assert.Contains("cellList.RemoveRange(writeIdx", source);
        }

        [Fact]
        public void TextPatch_ReplaceOriginalTitleSafely_SkipsWhenOriginalAlreadyContainedInCustomTitle()
        {
            Assert.Equal("Song (Remix)", TextPatch.ReplaceOriginalTitleSafely("Song (Remix)", "Song", "Song (Remix)"));
            Assert.Equal("Custom", TextPatch.ReplaceOriginalTitleSafely("Orig", "Orig", "Custom"));
        }
    }
}
