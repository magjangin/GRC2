using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 58차 감사(2026-12-09, v0.9.37): BGM 읽기·주입(<c>BgmLoader</c>·<c>BgmInjector</c>)과 종료 감시(R34).
    /// 다시 읽어도 같은 실패는 바로 포기하고(같은 파일 최대 10번 디코딩 방지), 넣은 클립을 게임이 돌려주지 않으면 호환성 보고서에 남깁니다.
    /// </summary>
    public class AuditRound58Tests
    {
        static AuditRound58Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string Source(string file) =>
            File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", file));

        private static FieldInfo Field(string name) =>
            typeof(BgmInjector).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);

        [Fact]
        public void ApplyOutcome_GiveUpExhausts_InjectedMarks_RetryKeepsCount()
        {
            var attempts = Field("_bgmAttemptCount");
            var injected = Field("_bgmInjected");
            Assert.NotNull(attempts);
            Assert.NotNull(injected);
            object savedAttempts = attempts.GetValue(null);
            object savedInjected = injected.GetValue(null);
            try
            {
                attempts.SetValue(null, 1);
                injected.SetValue(null, false);

                BgmInjector.ApplyOutcome(BgmLoadOutcome.RetryLater);
                Assert.Equal(1, (int)attempts.GetValue(null));
                Assert.False(BgmInjector.IsExhausted);
                Assert.False(BgmInjector.IsInjected);

                BgmInjector.ApplyOutcome(BgmLoadOutcome.GiveUp);
                Assert.True(BgmInjector.IsExhausted);
                Assert.False(BgmInjector.IsInjected);

                attempts.SetValue(null, 1);
                BgmInjector.ApplyOutcome(BgmLoadOutcome.Injected);
                Assert.True(BgmInjector.IsInjected);
                Assert.False(BgmInjector.IsExhausted);
            }
            finally
            {
                attempts.SetValue(null, savedAttempts);
                injected.SetValue(null, savedInjected);
            }
        }

        /// <summary>파일 없음·해석 실패·빈 클립·요청 생성 실패는 포기, 시간 초과·매니저 사라짐·주입 중 예외는 다시 시도합니다.</summary>
        [Fact]
        public void BgmLoader_ClassifiesEveryExit()
        {
            string source = Source("BgmLoader.cs").Replace("\r\n", "\n");
            Assert.Equal(4, Regex.Matches(source, @"BgmLoadOutcome\.GiveUp").Count);
            Assert.Equal(2, Regex.Matches(source, @"return BgmLoadOutcome\.RetryLater;").Count);
            Assert.Contains("BGM 로딩 타임아웃 (최대 {maxWaitSeconds:F1}초)\");\n                    Report(onOutcome, BgmLoadOutcome.RetryLater);", source);
            Assert.Contains("Report(onOutcome, InjectLoadedClip(request, bgmFilePath, bgmBeatManager));", source);
            Assert.Contains("return BgmLoadOutcome.Injected;", source);
            Assert.DoesNotContain("setInjectedCallback", source);
        }

        [Fact]
        public void BgmInjector_UsesOutcome_AndEndMonitorStopsWaitingWhenExhausted()
        {
            Assert.Contains("ApplyOutcome);", Source("BgmInjector.cs"));
            Assert.Contains("!BgmInjector.IsExhausted", Source("BgmGameEndMonitor.cs"));
        }

        [Fact]
        public void SetClipMismatch_RecordsRuntimeIssueInBothBranches()
        {
            string source = Source("BgmLoader.cs");
            Assert.Contains("RecordRuntimeIssue(\"bgm-setclip-unverified\"", source);
            Assert.Contains("RecordSetClipMismatch(\"null\");", source);
            Assert.Contains("RecordSetClipMismatch(\"다른 클립\");", source);
        }

        [Fact]
        public void KnownIssues_DocumentsR34()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R34.", text);
            Assert.Contains("BgmInjector.ApplyOutcome", text);
        }

        [Fact]
        public void ShouldSkipAttempt_SkipsEmptyPathAndInjectedState()
        {
            var attempts = Field("_bgmAttemptCount");
            var injected = Field("_bgmInjected");
            object savedAttempts = attempts.GetValue(null);
            object savedInjected = injected.GetValue(null);
            try
            {
                attempts.SetValue(null, 0);
                injected.SetValue(null, false);

                Assert.True(BgmInjector.ShouldSkipAttempt(""));
                Assert.True(BgmInjector.ShouldSkipAttempt(null));
                Assert.False(BgmInjector.ShouldSkipAttempt("music.ogg"));

                injected.SetValue(null, true);
                Assert.True(BgmInjector.ShouldSkipAttempt("music.ogg"));
            }
            finally
            {
                attempts.SetValue(null, savedAttempts);
                injected.SetValue(null, savedInjected);
            }
        }
    }
}
