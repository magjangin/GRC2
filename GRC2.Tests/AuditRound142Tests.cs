using System.IO;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 142차 감사(2026-12-16, v0.10.11): BgaInjector 파일 존재·생존 가드 및 BgmBgaInjector 세대·경로 비교 정리.
    /// </summary>
    public class AuditRound142Tests
    {
        [Fact]
        public void BgaInjector_BuildBgaFileUrl_EncodesSpecialCharacters()
        {
            string normal = BgaInjector.BuildBgaFileUrl(@"C:\hwa\song\movie.mp4");
            Assert.Equal("file://C:/hwa/song/movie.mp4", normal);

            string special = BgaInjector.BuildBgaFileUrl(@"C:\hwa\song#1%20\movie.mp4");
            Assert.Contains("%23", special);
            Assert.Contains("%25", special);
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
    }
}
