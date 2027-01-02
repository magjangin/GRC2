using System;
using System.IO;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 158차 감사(풀코스 1~5회차): FontFallback 생성 실패 시 TMP_FontAsset 누수 방지,
    /// BgaInjector 파괴된 VideoPlayer.gameObject 조기 스킵, CustomAssetManager 비동기 로드 실패 파일명 로깅,
    /// GameMethodResolver.Apply target null 방어, CustomSeriesFilterPatch RemoveAll 제자리 압축 전환.
    /// </summary>
    public class FontAndVideoCleanupTests
    {
        private static string ReadSource(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        [Fact]
        public void FontFallback_CreateDynamicFontAsset_DestroysAssetOnCatch()
        {
            string source = ReadSource("GRC2", "Core", "FontFallback.cs");
            int start = source.IndexOf("private static TMP_FontAsset CreateDynamicFontAsset(", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int end = source.IndexOf("private static bool TryAttachToGlobalFallback(", start, StringComparison.Ordinal);
            Assert.True(end > start);

            string body = source.Substring(start, end - start);
            Assert.Contains("TMP_FontAsset asset = null;", body, StringComparison.Ordinal);
            int catchIndex = body.IndexOf("catch (Exception ex)", StringComparison.Ordinal);
            Assert.True(catchIndex > 0);
            string catchBody = body.Substring(catchIndex);
            Assert.Contains("if (asset != null)", catchBody, StringComparison.Ordinal);
            Assert.Contains("UnityEngine.Object.Destroy(asset);", catchBody, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("private static void PrepareVideoPlayers", "private static IEnumerator WaitForPlayersPreparedCoroutine")]
        [InlineData("private static void StartPreparedVideoPlayers", "private static VideoPlayer[] CollectPlayingVideoPlayers")]
        public void BgaInjector_VideoPlayerLoops_SkipDestroyedGameObjectEarly(string startMarker, string endMarker)
        {
            string source = ReadSource("GRC2", "Injectors", "BgaInjector.cs");
            int start = source.IndexOf(startMarker, StringComparison.Ordinal);
            Assert.True(start >= 0);
            int end = source.IndexOf(endMarker, start, StringComparison.Ordinal);
            Assert.True(end > start);

            string body = source.Substring(start, end - start);
            Assert.Contains("if (vp == null || vp.gameObject == null)", body, StringComparison.Ordinal);
        }

        [Fact]
        public void CustomAssetManager_LoadArtworkCoroutine_IncludesFileNameInWarning()
        {
            string source = ReadSource("GRC2", "Core", "CustomAssetManager.cs");
            Assert.Contains("비동기 아트워크 로드 실패 ({Path.GetFileName(imagePath)}): {request.error}", source, StringComparison.Ordinal);
        }

        [Fact]
        public void GameMethodResolver_Apply_GuardsNullTarget()
        {
            string source = ReadSource("GRC2", "Helpers", "GameMethodResolver.cs");
            Assert.Contains("if (target != null && target.declaringType != null && target.methodName != null && target.argumentTypes == null)", source, StringComparison.Ordinal);
        }

        [Fact]
        public void CustomSeriesFilterPatch_DoFilterMusicList_UsesInPlaceCompactionInsteadOfRemoveAll()
        {
            string source = ReadSource("GRC2", "Harmony", "CustomSeriesFilterPatch.cs");
            Assert.DoesNotContain("cells.RemoveAll(", source, StringComparison.Ordinal);
            Assert.Contains("cells.RemoveRange(writeIdx, removed);", source, StringComparison.Ordinal);
        }
    }
}
