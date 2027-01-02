using System;
using System.IO;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 157차 감사: Harmony 패치 아트워크 텍스처 생존 가드(ResultSceneUpdaterPatch·GameFlowHooks)
    /// 및 CreditTextPatch 게터 TryGetValue 방어.
    /// </summary>
    public class HookCoroutineIsolationTests
    {
        [Fact]
        public void ResultSceneUpdaterPatch_WaitAndApplyArtwork_ChecksTextureAfterWait()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Harmony", "ResultSceneUpdaterPatch.cs"));
            int waitEnd = source.IndexOf("timeout -= Time.unscaledDeltaTime;", StringComparison.Ordinal);
            Assert.True(waitEnd >= 0);
            int applyIndex = source.IndexOf("image.sprite = customSprite;", waitEnd, StringComparison.Ordinal);
            Assert.True(applyIndex > waitEnd);

            string segment = source.Substring(waitEnd, applyIndex - waitEnd);
            Assert.Contains("customSprite.texture == null", segment, StringComparison.Ordinal);
        }

        [Fact]
        public void GameFlowHooks_PreMusicStartWindowOpenedPostfix_ChecksSpriteTexture()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Harmony", "GameFlowHooks.cs"));
            int start = source.IndexOf("public static void PreMusicStartWindowOpenedPostfix(", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int end = source.IndexOf("[HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), \"backToPreScreen\")]", start, StringComparison.Ordinal);
            Assert.True(end > start);

            string method = source.Substring(start, end - start);
            Assert.Contains("sprite.texture != null", method, StringComparison.Ordinal);
            Assert.Contains("loadedSprite.texture == null", method, StringComparison.Ordinal);
        }

        [Fact]
        public void CreditTextPatch_CreditGetterPatch_UsesTryGetValueAndNullGuard()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string source = File.ReadAllText(Path.Combine(root, "GRC2", "Harmony", "CreditTextPatch.cs"));
            Assert.Contains("__originalMethod == null || !CreditByGetter.TryGetValue(", source, StringComparison.Ordinal);
            Assert.DoesNotContain("CreditByGetter[__originalMethod.Name]", source, StringComparison.Ordinal);
        }
    }
}
