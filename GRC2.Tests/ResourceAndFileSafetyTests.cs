using System;
using System.IO;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 48차 감사(2026-12-07, v0.9.27): 리소스·파일 I/O·캐시·메모리 안전성 및 경계 조건 점검·개선.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class ResourceAndFileSafetyTests
    {
        static ResourceAndFileSafetyTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BundledFonts_Extract_LeavesNoTempFilesAndIsIdempotent()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "GRC2_Audit48_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var first = BundledFonts.Extract(tempDir);
                Assert.NotEmpty(first);
                foreach (string fontPath in first)
                    Assert.True(File.Exists(fontPath));

                string fontsDir = Path.GetDirectoryName(first[0]);
                Assert.Empty(Directory.GetFiles(fontsDir, "*.tmp"));

                // 두 번째 호출도 동일 경로를 돌려주고 임시 파일을 남기지 않습니다.
                var second = BundledFonts.Extract(tempDir);
                Assert.Equal(first, second);
                Assert.Empty(Directory.GetFiles(fontsDir, "*.tmp"));
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void CustomKeySettings_Initialize_NullOrWhitespace_DoesNotThrow()
        {
            Assert.Null(Record.Exception(() => CustomKeySettings.Initialize(null)));
            Assert.Null(Record.Exception(() => CustomKeySettings.Initialize("")));
            Assert.Null(Record.Exception(() => CustomKeySettings.Initialize("   ")));
        }

        [Fact]
        public void PathHelper_ResolveUserDataFolder_WhitespaceGameFolder_DoesNotCombineWhitespace()
        {
            string resolved = PathHelper.ResolveUserDataFolder("   ");
            if (resolved != null)
            {
                Assert.False(resolved.StartsWith(" ", StringComparison.Ordinal),
                    "공백 gameFolder가 UserData 경로로 결합되면 안 됩니다: " + resolved);
            }
        }

        [Fact]
        public void PathHelper_GetExistingFullPathOrNull_InvalidAndMissingPaths_ReturnNull()
        {
            Assert.Null(PathHelper.GetExistingFullPathOrNull(null));
            Assert.Null(PathHelper.GetExistingFullPathOrNull("   "));
            Assert.Null(PathHelper.GetExistingFullPathOrNull("Z:\\nonexistent_grc2_path_12345\\missing.png"));
            Assert.Null(PathHelper.GetFullPathOrNull("bad\0path.png"));
        }

        [Fact]
        public void BgmLoader_CalcTimeoutSeconds_ClampsBoundaryValues()
        {
            Assert.Equal(10f, BgmLoader.CalcTimeoutSeconds(0));
            Assert.Equal(10f, BgmLoader.CalcTimeoutSeconds(-1024));
            Assert.Equal(60f, BgmLoader.CalcTimeoutSeconds(long.MaxValue));
        }

        [Fact]
        public void RecentKeys_BoundaryCapacityAndNullKeys_HandledSafely()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RecentKeys(0, StringComparer.OrdinalIgnoreCase));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RecentKeys(-5, StringComparer.OrdinalIgnoreCase));

            var cache = new RecentKeys(1, StringComparer.OrdinalIgnoreCase);
            Assert.Null(cache.Touch(null));
            Assert.False(cache.Remove(null));

            Assert.Null(cache.Touch("a"));
            Assert.Equal("a", cache.Touch("b"));
            Assert.Equal(1, cache.Count);
            Assert.True(cache.Remove("B"));
            Assert.Equal(0, cache.Count);
        }
    }
}
