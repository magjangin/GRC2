using System;
using System.IO;
using System.Reflection;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>151차 감사에서 추가한 시험.</summary>
    public class BgmFadeAndArtworkCacheTests
    {
        [Fact]
        public void BgmFinishTimePolicy_CalculateFadeSamples_ClampsWhenMaxReachableAboveMargin()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 30f,
                clipSamples: 480000, // 10초 (48kHz)
                lastNoteTimeSeconds: 12f,
                startSampleOffset: 0);

            int expectedLimit = 480000 - BgmFinishTimePolicy.SafetyMarginSamples;
            Assert.Equal(expectedLimit, window.ScreenFadeEnd);
            Assert.Equal(expectedLimit, window.MusicFadeEnd);
            Assert.True(window.ClampedToAudioLength);
            Assert.True(window.LastNoteBeyondAudio);
        }

        [Fact]
        public void BgmFinishTimePolicy_CalculateFadeSamples_ClampsWhenMaxReachableBelowMargin()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 5f,
                clipSamples: 1000, // SafetyMarginSamples(12000)보다 작음
                lastNoteTimeSeconds: 1f,
                startSampleOffset: 0);

            Assert.Equal(999, window.ScreenFadeEnd);
            Assert.Equal(999, window.MusicFadeEnd);
            Assert.True(window.ClampedToAudioLength);
            Assert.True(window.LastNoteBeyondAudio);
        }

        [Fact]
        public void PlaySceneArtworkInjector_EnsureCachedArtworkImage_ExtractedAndGuarded()
        {
            var method = typeof(GRC2.Core.PlaySceneArtworkInjector).GetMethod(
                "EnsureCachedArtworkImage",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);

            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Core", "PlaySceneArtworkInjector.cs"));
            Assert.Contains("_cachedArtWorkImage != null && _cachedArtWorkImage.gameObject != null", source, StringComparison.Ordinal);
        }

        [Fact]
        public void NoteProcessorHelper_AddEndNoteToConnectNodeArray_UsesNormalizedTagInCatch()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Processors", "NoteProcessorHelper.cs"));
            Assert.DoesNotContain("[{processorName}]", source, StringComparison.Ordinal);
            Assert.Contains("[{tag}]", source, StringComparison.Ordinal);
        }
    }
}
