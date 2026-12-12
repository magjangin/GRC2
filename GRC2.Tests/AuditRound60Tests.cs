using System;
using System.IO;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 60차 감사(2026-12-09, v0.9.39): 커스텀 아트워크 읽기(<c>CustomAssetManager</c>)(R36).
    /// 해석하지 못한 이미지는 파일을 고칠 때까지 다시 읽지 않아, 깨진 이미지가 있는 곡을 오갈 때마다 디스크 읽기·디코딩·경고가 되풀이되지 않습니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // 전역 기록(깨진 아트워크·훅 실패)을 바꿈: 병렬로 돌면 다른 테스트의 개수 단언과 겹침(130차)
    public class AuditRound60Tests : IDisposable
    {
        private readonly string _temp;

        static AuditRound60Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound60Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r60-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); } catch { }
        }

        private string MakeImage(string name)
        {
            string path = Path.Combine(_temp, name);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 9, 1, 2, 3, DateTimeKind.Utc));
            return path;
        }

        [Fact]
        public void FailedArtwork_IsSkippedUntilFileChanges()
        {
            string path = MakeImage("broken.png");
            Assert.False(CustomAssetManager.IsKnownBadArtwork(path));

            CustomAssetManager.MarkArtworkFailed(path, "테스트");
            Assert.True(CustomAssetManager.IsKnownBadArtwork(path));
            Assert.True(CustomAssetManager.IsKnownBadArtwork(path.ToUpperInvariant()));   // 경로는 대소문자 무시

            File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 9, 1, 2, 4, DateTimeKind.Utc));
            Assert.False(CustomAssetManager.IsKnownBadArtwork(path));
            Assert.False(CustomAssetManager.IsKnownBadArtwork(path));   // 기록이 지워져 그대로 false
        }

        [Fact]
        public void FailedArtwork_DeletedFile_ClearsFailureRecord()
        {
            string path = MakeImage("deleted.png");
            CustomAssetManager.MarkArtworkFailed(path, "테스트");
            Assert.True(CustomAssetManager.IsKnownBadArtwork(path));

            File.Delete(path);
            Assert.False(CustomAssetManager.IsKnownBadArtwork(path));
        }

        [Fact]
        public void FailedArtwork_NullOrEmptyPath_IsIgnored()
        {
            CustomAssetManager.MarkArtworkFailed(null, "x");
            CustomAssetManager.MarkArtworkFailed("", "x");
            Assert.False(CustomAssetManager.IsKnownBadArtwork(null));
            Assert.False(CustomAssetManager.IsKnownBadArtwork(""));
        }

        [Fact]
        public void EveryLoadPath_ChecksAndMarksFailures()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "CustomAssetManager.cs"));
            Assert.Equal(2, Regex.Matches(source, @"if \(IsKnownBadArtwork\(normalizedPath\)\)").Count);   // 동기·비동기 진입점
            Assert.Contains("request.result == UnityWebRequest.Result.DataProcessingError", source);
            Assert.True(Regex.Matches(source, @"MarkArtworkFailed\(").Count >= 5, "동기 해석 실패·빈 텍스처·해석 오류·디코딩 예외에서 기억해야 합니다.");
            Assert.Contains("FailedArtworkWriteTimeUtc.Remove(path);", source);   // 읽기에 성공하면 기록을 지움
        }

        [Fact]
        public void KnownIssues_DocumentsR36()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R36.", text);
            Assert.Contains("CustomAssetManager.IsKnownBadArtwork", text);
        }
    }
}
