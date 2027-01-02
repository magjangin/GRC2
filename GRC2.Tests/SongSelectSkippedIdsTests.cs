using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 61차 감사(2026-12-09, v0.9.40): 곡 선택 흐름(<c>MusicScrollViewHooks</c>·<c>GameFlowHooks</c>)과 커스텀 MusicID(R37).
    /// 로그에만 있던 두 신호 — MusicID가 모자라 곡을 건너뜀, 시작 확인 팝업의 템플릿 곡 없음 — 를 호환성 보고서에 남깁니다.
    /// </summary>
    public class SongSelectSkippedIdsTests
    {
        static SongSelectSkippedIdsTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string Source(params string[] parts) =>
            File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), Path.Combine(parts)));

        [Fact]
        public void DescribeSkipped_ListsUpToTenNames()
        {
            Assert.Equal("[MusicID] 커스텀 MusicID(54~7999)가 모자라 0곡을 건너뜁니다", CustomMusicIdRegistry.DescribeSkipped(54, 7999, null));
            Assert.Equal("[MusicID] 커스텀 MusicID(54~60)가 모자라 2곡을 건너뜁니다: b, c", CustomMusicIdRegistry.DescribeSkipped(54, 60, new[] { "b", "c" }));

            var many = Enumerable.Range(1, 12).Select(i => "a" + i).ToArray();
            string text = CustomMusicIdRegistry.DescribeSkipped(54, 60, many);
            Assert.Contains("12곡", text);
            Assert.Contains("a10 …", text);
            Assert.DoesNotContain("a11", text);
        }

        [Fact]
        public void SkippedIdsAndMissingPopupTemplate_AreRecorded()
        {
            string registry = Source("GRC2", "Core", "CustomMusicIdRegistry.cs");
            Assert.Contains("RecordRuntimeIssue(\"custom-musicid-exhausted\", \"[호환성] \" + message)", registry);

            string flow = Source("GRC2", "Harmony", "GameFlowHooks.cs");
            int warn = flow.IndexOf("원본 기준 곡을 찾지 못했습니다", System.StringComparison.Ordinal);
            int record = flow.IndexOf("RecordRuntimeIssue(\"popup-template-missing\"", System.StringComparison.Ordinal);
            Assert.True(warn > 0 && record > warn, "템플릿 곡을 못 찾은 분기에서 기록해야 합니다.");
        }

        [Fact]
        public void KnownIssues_DocumentsR37()
        {
            string text = TestSourceHelper.ReadKnownIssues();
            Assert.Contains("### R37.", text);
            Assert.Contains("CustomMusicIdRegistry.DescribeSkipped", text);
        }
    }
}
