using System.Collections.Generic;
using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 140차 감사(2026-12-16, v0.10.9): CustomMusicIdRegistry 범위 가드 및 아트워크 텍스처 생존 가드 검증.
    /// </summary>
    public class CustomMusicIdRangeTests
    {
        [Fact]
        public void CustomMusicIdRegistry_EnsureSaveSlots_IgnoresOutOfRangeIdsSafely()
        {
            Assert.Null(Record.Exception(() => CustomMusicIdRegistry.EnsureSaveSlots(-1)));
            Assert.Null(Record.Exception(() => CustomMusicIdRegistry.EnsureSaveSlots(CustomMusicIdRegistry.End + 1)));
        }

        [Fact]
        public void CustomMusicIdRegistry_DescribeSkipped_FormatsZeroAndOverflowCounts()
        {
            string zero = CustomMusicIdRegistry.DescribeSkipped(54, 7999, new List<string>());
            Assert.Contains("0곡", zero);

            var many = new List<string>();
            for (int i = 0; i < 12; i++)
                many.Add("song" + i);
            string overflow = CustomMusicIdRegistry.DescribeSkipped(54, 7999, many);
            Assert.Contains("12곡", overflow);
            Assert.Contains("…", overflow);
        }

        [Fact]
        public void PlaySceneArtworkInjector_ChecksSpriteTextureLivenessBeforeAssigning()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "PlaySceneArtworkInjector.cs"));
            Assert.Contains("customSprite == null || customSprite.texture == null", source);
        }

        [Fact]
        public void CustomAssetManager_TryGetCustomArtwork_ChecksSpriteTextureLiveness()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "CustomAssetManager.cs"));
            Assert.Contains("sprite == null || sprite.texture == null || IsArtworkCacheStale(normalizedPath)", source);
        }
    }
}
