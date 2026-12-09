using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 53차 감사(2026-12-09, v0.9.32): 게임 업데이트의 신호가 로그에만 남던 곳을 보고서 <c>[실행 중]</c> 절에도 남깁니다(R30).
    /// 훅 안에서 잡힌 사라진 멤버 예외, 이름으로만 찾는 아트워크 이미지·VideoPlayer·BGM 매니저를 못 찾은 경우입니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound53Tests : IDisposable
    {
        private readonly string _temp;

        static AuditRound53Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound53Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r53-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
            GameCompatibility.ResetRuntimeIssuesForTest();
        }

        public void Dispose()
        {
            GameCompatibility.ResetRuntimeIssuesForTest();
            try { Directory.Delete(_temp, true); } catch { }
        }

        private string Folder => Path.Combine(_temp, "UserData", "GRC2");

        private string AdoptAndGetPath()
        {
            string written = null;
            GameCompatibility.AdoptReport(new CompatReport(), r =>
            {
                Assert.True(CompatReport.TryWrite(Folder, r.Format(), out string path, out string error), error);
                written = path;
                return path;
            });
            return written;
        }

        [Fact]
        public void FindUpdateSignal_WalksWrappedExceptions()
        {
            var missingField = new MissingFieldException("cFoo", "mBar");
            Assert.Same(missingField, GameCompatibility.FindUpdateSignal(missingField));
            Assert.Same(missingField, GameCompatibility.FindUpdateSignal(new TargetInvocationException(missingField)));
            Assert.Same(missingField, GameCompatibility.FindUpdateSignal(new TypeInitializationException("X", new InvalidOperationException("w", missingField))));

            var typeLoad = new TypeLoadException("cGone");
            Assert.Same(typeLoad, GameCompatibility.FindUpdateSignal(new Exception("outer", typeLoad)));

            Assert.IsType<MissingMethodException>(GameCompatibility.FindUpdateSignal(new MissingMethodException("cFoo", "bar")));
            Assert.Null(GameCompatibility.FindUpdateSignal(new NullReferenceException()));
            Assert.Null(GameCompatibility.FindUpdateSignal(null));
        }

        [Fact]
        public void ErrorLogger_RecordsUpdateSignalOnce_AndIgnoresOrdinaryErrors()
        {
            string path = AdoptAndGetPath();

            ErrorLogger.LogException(new NullReferenceException("평범한 오류"), "[Hook]", "처리");
            ErrorLogger.LogWarning(new MissingMethodException("cMusicSelectSceneUIUpdater", "noticeChangedMusic"), "[MusicScrollViewHooks]", "곡 변경");
            ErrorLogger.LogWarning(new MissingMethodException("cMusicSelectSceneUIUpdater", "noticeChangedMusic"), "[MusicScrollViewHooks]", "곡 변경");
            ErrorLogger.LogException(new Exception("wrap", new MissingFieldException("cRythmGameManager", "mPauseMenuWork")), "[SceneDetector]");

            string text = File.ReadAllText(path, Encoding.UTF8);
            // 다른 테스트 클래스가 병렬로 실행 중 경고를 더할 수 있어 개수 대신 줄 단위로 봅니다(44차와 같은 방식).
            Assert.Equal(1, text.Split('\n').Count(l => l.Contains("[MusicScrollViewHooks]에서 MissingMethodException")));
            Assert.Contains("[SceneDetector]에서 MissingFieldException", text);
            Assert.DoesNotContain("평범한 오류", text);
        }

        [Fact]
        public void RecordExceptionIfUpdateSignal_NeverThrows()
        {
            GameCompatibility.RecordExceptionIfUpdateSignal(null, null);
            GameCompatibility.RecordExceptionIfUpdateSignal(null, new TypeLoadException());
            Assert.True(GameCompatibility.RuntimeIssueKeyCount >= 1);
        }

        /// <summary>이름으로만 찾는 대상을 못 찾은 세 경로가 보고서에 남깁니다(44차 테스트의 목록에 더함).</summary>
        [Theory]
        [InlineData("Core/PlaySceneArtworkInjector.cs", "RecordRuntimeIssue(\"artwork-image-missing\"")]
        [InlineData("Injectors/BgaInjector.cs", "RecordRuntimeIssue(\"bga-video-player-missing\"")]
        [InlineData("Injectors/BgmInjector.cs", "RecordRuntimeIssue(\"bgm-beat-manager-missing\"")]
        [InlineData("Helpers/ErrorLogger.cs", "RecordExceptionIfUpdateSignal(context, ex)")]
        public void NameLookupFailures_RecordRuntimeIssues(string relativePath, string expected)
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", relativePath));
            Assert.Contains(expected, source);
        }

        /// <summary>BGM 매니저는 찾았지만 파일을 못 읽은 경우는 호환성 문제가 아니라 보고서에 넣지 않습니다.</summary>
        [Fact]
        public void BgmInjector_OnlyRecordsWhenManagerMissing()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", "BgmInjector.cs"));
            int guard = source.IndexOf("if (_bgmBeatManagerInstance == null)\r\n", source.IndexOf("_bgmLogShown = true;", StringComparison.Ordinal), StringComparison.Ordinal);
            if (guard < 0)
                guard = source.IndexOf("if (_bgmBeatManagerInstance == null)\n", source.IndexOf("_bgmLogShown = true;", StringComparison.Ordinal), StringComparison.Ordinal);
            int record = source.IndexOf("bgm-beat-manager-missing", StringComparison.Ordinal);
            int fileBranch = source.IndexOf("BGM 파일을 읽지 못했습니다", StringComparison.Ordinal);

            Assert.True(guard >= 0 && guard < record && record < fileBranch, "매니저가 없을 때만 기록해야 합니다.");
        }

        [Fact]
        public void KnownIssues_DocumentsR30()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R30.", text);
            Assert.Contains("RecordExceptionIfUpdateSignal", text);
        }
    }
}
