using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 165차 감사(2026-12-26, v0.15.1): CustomBgmPlayer 요청 생성 catch 블록 Dispose 예외 격리 및
    /// BmsParser.CalculateTime 비정상 Freq 방어(BpmTimeline과의 기준 일치)를 검증합니다.
    /// </summary>
    public class BgmRequestCleanupTests
    {
        [Fact]
        public void CustomBgmPlayer_RequestDisposeInCatch_IsWrappedInTryCatch()
        {
            string path = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Harmony", "CustomBgmPlayer.cs");
            string source = File.ReadAllText(path);

            int catchIdx = source.IndexOf("프리뷰 요청 생성 실패", StringComparison.Ordinal);
            Assert.True(catchIdx > 0, "CustomBgmPlayer.cs에서 요청 생성 실패 로그를 찾지 못했습니다.");

            int start = Math.Max(0, catchIdx - 200);
            string snippet = source.Substring(start, catchIdx - start);
            Assert.Contains("WebRequests.Dispose(request);", snippet);

            // 도우미 자체가 예외를 삼켜야 호출부의 로그와 정리가 끝까지 갑니다.
            string helper = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Helpers", "WebRequests.cs"));
            Assert.Matches(@"try \{ request\?\.Dispose\(\); \}\s*catch", helper);
            Assert.Matches(@"try \{ request\?\.Abort\(\); \}\s*catch", helper);
        }

        [Fact]
        public void CalculateTime_InvalidFreqEvents_MatchesBpmTimeline()
        {
            float baseFreq = 0.5f; // 120 BPM
            var changes = new List<BpmChange>
            {
                new BpmChange { Tick = 1f, Bpm = 240f, Freq = 0.25f },
                new BpmChange { Tick = 2f, Bpm = 0f, Freq = 0f },
                new BpmChange { Tick = 2.5f, Bpm = -60f, Freq = -1f },
                new BpmChange { Tick = 3f, Bpm = float.NaN, Freq = float.NaN },
                new BpmChange { Tick = 3.5f, Bpm = float.PositiveInfinity, Freq = float.PositiveInfinity }
            };

            var timeline = new BpmTimeline(baseFreq, changes);
            Assert.Equal(timeline.ToSeconds(4f), BmsParser.CalculateTime(4f, baseFreq, changes));
            Assert.Equal(5.0f, BmsParser.CalculateTime(4f, baseFreq, changes), 5);
        }

        [Fact]
        public void CalculateTime_InvalidBaseFreq_MatchesBpmTimeline()
        {
            var changes = new List<BpmChange>();
            var timeline = new BpmTimeline(float.NaN, changes);
            Assert.Equal(timeline.ToSeconds(1f), BmsParser.CalculateTime(1f, float.NaN, changes));
            Assert.Equal(timeline.ToSeconds(1f), BmsParser.CalculateTime(1f, -0.5f, changes));
            Assert.Equal(timeline.ToSeconds(1f), BmsParser.CalculateTime(1f, float.PositiveInfinity, changes));
        }
    }
}
