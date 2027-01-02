using System;
using System.IO;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 159차 감사(풀코스 1~5회차): UnityWebRequest용 file:// URI 생성 시 new Uri(...).AbsoluteUri가
    /// 경로 안의 %41 같은 조각을 이스케이프로 풀어 버려 없는 파일을 요청하던 버그 수정(PathHelper.ToFileUri).
    /// </summary>
    public class FileUriBuildingTests
    {
        [Theory]
        [InlineData("", "")]
        [InlineData(@"H:\hwa\a%41b\music.ogg", "file:///H:/hwa/a%2541b/music.ogg")]
        [InlineData(@"H:\hwa\test #1\song?a=1.png", "file:///H:/hwa/test%20%231/song%3Fa%3D1.png")]
        [InlineData(@"H:\hwa\곡 이름\music.wav", "file:///H:/hwa/%EA%B3%A1%20%EC%9D%B4%EB%A6%84/music.wav")]
        [InlineData(@"\\server\share\a%41b\cover.jpg", "file://server/share/a%2541b/cover.jpg")]
        [InlineData(@"C:/folder/file.mp3", "file:///C:/folder/file.mp3")]
        public void PathHelper_ToFileUri_PreservesPercentSequencesAndEncodesSpecialChars(string input, string expected)
        {
            Assert.Equal(expected, PathHelper.ToFileUri(input));
        }

        [Fact]
        public void UnityWebRequestLoaders_UsePathHelperToFileUriInsteadOfAbsoluteUri()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string[] relativePaths =
            {
                Path.Combine("GRC2", "Core", "CustomAssetManager.cs"),
                Path.Combine("GRC2", "Harmony", "CustomBgmPlayer.cs"),
                Path.Combine("GRC2", "Injectors", "BgmLoader.cs"),
            };

            foreach (string rel in relativePaths)
            {
                string source = File.ReadAllText(Path.Combine(root, rel));
                Assert.DoesNotContain(".AbsoluteUri", source, StringComparison.Ordinal);
                Assert.Contains("PathHelper.ToFileUri(", source, StringComparison.Ordinal);
            }
        }
    }
}
