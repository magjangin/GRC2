using System;
using System.IO;
using System.Reflection;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 154차 감사(풀코스 3회차): 아트워크 동기 경로 텍스처 누수·코루틴 시작 실패 시 대기 큐 고착 방지,
    /// BGA 재생 시작 catch의 파괴된 gameObject null 방어, 대기 루프 프레임 멈춤 시 로그 폭주 방지.
    /// </summary>
    public class ArtworkLoadFailuresTests
    {
        private static string ReadSource(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        [Fact]
        public void CustomAssetManager_LoadCustomArtwork_ChecksNullSpriteBeforeTransferringOwnership()
        {
            string source = ReadSource("GRC2", "Core", "CustomAssetManager.cs");
            int createIndex = source.IndexOf("Sprite sprite = CreateArtworkSprite(normalizedPath, texture);", StringComparison.Ordinal);
            Assert.True(createIndex >= 0);

            int nullCheckIndex = source.IndexOf("if (sprite == null)", createIndex, StringComparison.Ordinal);
            int transferIndex = source.IndexOf("ownershipTransferred = true;", createIndex, StringComparison.Ordinal);
            Assert.True(nullCheckIndex > createIndex && nullCheckIndex < transferIndex,
                "CreateArtworkSprite가 null을 돌려줄 때 ownershipTransferred가 먼저 true가 되면 텍스처가 해제되지 않습니다.");
        }

        [Fact]
        public void CustomAssetManager_RequestCustomArtwork_RemovesPendingOnCoroutineStartFailure()
        {
            string source = ReadSource("GRC2", "Core", "CustomAssetManager.cs");
            int pendingIndex = source.IndexOf("PendingArtworkCallbacks[normalizedPath] = callbacks;", StringComparison.Ordinal);
            Assert.True(pendingIndex >= 0);

            int removeIndex = source.IndexOf("PendingArtworkCallbacks.Remove(normalizedPath);", pendingIndex, StringComparison.Ordinal);
            int methodEnd = source.IndexOf("public static bool TryGetCustomArtwork", pendingIndex, StringComparison.Ordinal);
            Assert.True(removeIndex > pendingIndex && removeIndex < methodEnd,
                "MelonCoroutines.Start가 예외를 던지면 PendingArtworkCallbacks에서 해당 경로를 제거해야 합니다.");
        }

        [Fact]
        public void BgaInjector_StartPreparedVideoPlayers_GuardsGameObjectInCatch()
        {
            string source = ReadSource("GRC2", "Injectors", "BgaInjector.cs");
            int startIndex = source.IndexOf("private static void StartPreparedVideoPlayers", StringComparison.Ordinal);
            Assert.True(startIndex >= 0);
            int endIndex = source.IndexOf("private static VideoPlayer[] CollectPlayingVideoPlayers", startIndex, StringComparison.Ordinal);
            Assert.True(endIndex > startIndex);

            string body = source.Substring(startIndex, endIndex - startIndex);
            Assert.Contains("vp != null && vp.gameObject != null", body, StringComparison.Ordinal);
            Assert.DoesNotContain("vp != null ? vp.gameObject.name", body, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("BgaInjector.cs", "nextLogAt = now + 1f;")]
        [InlineData("BgmLoader.cs", "nextLogAt = now + LogIntervalSeconds;")]
        public void WaitLoops_ResetNextLogFromCurrentTime(string file, string expected)
        {
            string source = ReadSource("GRC2", "Injectors", file);
            Assert.Contains(expected, source, StringComparison.Ordinal);
            Assert.DoesNotContain("nextLogAt +=", source, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(@"H:\songs\normal\bga.mp4", "file://H:/songs/normal/bga.mp4")]
        [InlineData(@"H:\songs\100%#1\bga.mp4", @"H:\songs\100%#1\bga.mp4")]
        public void BgaInjector_BuildBgaFileUrl_HandlesNormalAndSpecialPaths(string input, string expectedSubstring)
        {
            MethodInfo method = typeof(BgaInjector).GetMethod("BuildBgaFileUrl", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            string result = (string)method.Invoke(null, new object[] { input });
            Assert.Contains(expectedSubstring, result, StringComparison.OrdinalIgnoreCase);
        }
    }
}
