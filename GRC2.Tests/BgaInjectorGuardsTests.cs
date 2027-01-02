using System.IO;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 142차 감사(2026-12-16, v0.10.11): BgaInjector 파일 존재·생존 가드 및 BgmBgaInjector 세대·경로 비교 정리.
    /// </summary>
    public class BgaInjectorGuardsTests
    {
        [Fact]
        public void BgaInjector_BuildBgaFileUrl_EncodesSpecialCharacters()
        {
            string normal = BgaInjector.BuildBgaFileUrl(@"C:\hwa\song\movie.mp4");
            Assert.Equal("file://C:/hwa/song/movie.mp4", normal);

            // v0.11.3: 특수문자 경로는 퍼센트 인코딩 URI 대신 원본 절대 경로(Unity 2020.3 WMF가 %XX를 풀지 않음).
            string special = BgaInjector.BuildBgaFileUrl(@"C:\hwa\song#1%20\movie.mp4");
            Assert.Equal(@"C:\hwa\song#1%20\movie.mp4", special);
            Assert.DoesNotContain("%23", special);
            Assert.DoesNotContain("%25", special);
            Assert.DoesNotContain("file:", special);
        }

        [Fact]
        public void BgaInjector_ChecksFileExistsAndGameObjectLiveness()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", "BgaInjector.cs"));
            Assert.Contains("if (!fileInfo.Exists)", source);
            Assert.Contains("vp != null && vp.gameObject != null", source);
        }

        [Fact]
        public void BgmBgaInjector_ResetsPathsAndChecksGenerationAcrossYields()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", "BgmBgaInjector.cs"));
            Assert.Contains("_bgaFilePath = null;", source);
            Assert.Contains("_bgmFilePath = null;", source);
            Assert.Contains("if (generation != _injectionGeneration)", source);
        }

        [Fact]
        public void BgmLoader_CalcTimeoutSeconds_RespectsBaseAndMaxBounds()
        {
            Assert.Equal(10f, BgmLoader.CalcTimeoutSeconds(0), 3);
            Assert.Equal(10f, BgmLoader.CalcTimeoutSeconds(-100), 3);
            Assert.Equal(60f, BgmLoader.CalcTimeoutSeconds(10L * 1024 * 1024 * 1024), 3);
        }

        [Fact]
        public void BgaInjector_CalcPrepareTimeoutSeconds_RespectsBaseScalingAndMaxBounds()
        {
            Assert.Equal(5f, BgaInjector.CalcPrepareTimeoutSeconds(0), 3);
            Assert.Equal(5f, BgaInjector.CalcPrepareTimeoutSeconds(-1), 3);
            Assert.Equal(6f, BgaInjector.CalcPrepareTimeoutSeconds(100L * 1024 * 1024), 3);
            Assert.Equal(60f, BgaInjector.CalcPrepareTimeoutSeconds(10L * 1024 * 1024 * 1024), 3);
        }

        [Fact]
        public void BgmLoader_IsValidAudioMetrics_RejectsZeroNegativeAndNonFinite()
        {
            Assert.True(BgmLoader.IsValidAudioMetrics(48000, 1.0f));
            Assert.False(BgmLoader.IsValidAudioMetrics(0, 1.0f));
            Assert.False(BgmLoader.IsValidAudioMetrics(-1, 1.0f));
            Assert.False(BgmLoader.IsValidAudioMetrics(48000, 0f));
            Assert.False(BgmLoader.IsValidAudioMetrics(48000, -1f));
            Assert.False(BgmLoader.IsValidAudioMetrics(48000, float.NaN));
            Assert.False(BgmLoader.IsValidAudioMetrics(48000, float.PositiveInfinity));
        }
    }
}
