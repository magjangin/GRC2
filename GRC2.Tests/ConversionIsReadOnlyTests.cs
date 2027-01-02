using System.Collections.Generic;
using GRC2.Converters;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>29차 감사(2026-12-06, v0.9.8): 변환을 읽기 전용으로(H5 마지막 항목), 변환 지문에 턴 방향 포함.</summary>
    public class ConversionIsReadOnlyTests
    {
        static ConversionIsReadOnlyTests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static List<BmsNote> UnpairedFairyChart(out BmsNote start, out BmsNote end)
        {
            // 파싱 단계(짝 맞추기)를 거치지 않은 목록: 변환이 대체 짝을 찾아야 합니다. 끝 1B = 오른쪽 턴, 시작 자체 방향은 왼쪽.
            start = new BmsNote { Type = NoteType.Fairy, Lane = 0, IsLeft = true, Time = 1f, Tick = 0.5f, Direction = NoteDirection.Left, BaseBpm = 120f };
            end = new BmsNote { Type = NoteType.FairyEnd, Lane = 0, IsLeft = true, Time = 2f, Tick = 1f, Direction = NoteDirection.Right, BaseBpm = 120f };
            var touch = new BmsNote { Type = NoteType.Touch, Lane = 1, IsLeft = false, Time = 3f, Tick = 1.5f, BaseBpm = 120f };
            return new List<BmsNote> { start, end, touch };
        }

        /// <summary>
        /// 변환은 캐시된 목록을 바꾸지 않습니다. 예전에는 대체 짝을 BmsNote에 써 넣어(LinkFairyPair) 두 번째 변환부터 입력이 달라졌고,
        /// 첫 변환은 시작의 턴 방향이 기본(왼쪽), 두 번째부터 끝 노트 방향(오른쪽)이었습니다.
        /// </summary>
        [Fact]
        public void FallbackFairyPair_DoesNotMutateCachedNotes()
        {
            var notes = UnpairedFairyChart(out var start, out var end);

            var summary = ChartConversionProbe.RunNotes(notes);

            Assert.True(summary.Converted);
            Assert.Empty(summary.Violations);
            Assert.Equal(1, summary.ConnectedCount);
            Assert.Null(start.EndNote);
            Assert.Null(end.StartNote);
            Assert.Equal(0f, start.Duration);
        }

        /// <summary>같은 목록을 두 번 변환해도 결과가 같고(H1: 플레이당 createAllNote가 여러 번), 첫 변환부터 끝 노트의 턴 방향을 씁니다.</summary>
        [Fact]
        public void FallbackFairyPair_IsRepeatable_AndUsesEndTurnFromFirstConversion()
        {
            var notes = UnpairedFairyChart(out _, out _);

            var first = ChartConversionProbe.RunNotes(notes);
            var second = ChartConversionProbe.RunNotes(notes);

            Assert.Equal("Right", first.FairyTurns);
            Assert.Equal(first.Fingerprint, second.Fingerprint);
            Assert.Equal(first.FairyTurns, second.FairyTurns);
        }

        /// <summary>대체 짝은 한 변환 안에서 시작 하나를 한 번만 씁니다(예전에는 EndNote를 써 넣어 막던 것을 따로 기억).</summary>
        [Fact]
        public void FallbackFairyPair_UsesEachStartOnce()
        {
            var start = new BmsNote { Type = NoteType.Fairy, Lane = 0, IsLeft = true, Time = 1f, Tick = 0.5f, Direction = NoteDirection.Left, BaseBpm = 120f };
            var end1 = new BmsNote { Type = NoteType.FairyEnd, Lane = 0, IsLeft = true, Time = 2f, Tick = 1f, Direction = NoteDirection.Right, BaseBpm = 120f };
            var end2 = new BmsNote { Type = NoteType.FairyEnd, Lane = 0, IsLeft = true, Time = 2.5f, Tick = 1.25f, Direction = NoteDirection.Left, BaseBpm = 120f };

            var summary = ChartConversionProbe.RunNotes(new List<BmsNote> { start, end1, end2 });

            Assert.True(summary.Converted);
            Assert.Equal(1, summary.ConnectedCount);
            Assert.Equal("Right", summary.FairyTurns);
            Assert.Null(start.EndNote);
        }

        /// <summary>파싱을 거친 차트는 파싱 때 짝이 맞춰져 결과가 예전과 같습니다(턴 방향 = 끝 노트).</summary>
        [Fact]
        public void ParsedFairyChart_TurnFollowsEndNote()
        {
            var summary = ChartConversionProbe.Run(string.Join("\n",
                "#BPM 120",
                "#00116:00110000", // 마디 1.25: 페어리 시작(11 = 왼쪽)
                "#00216:1B"));     // 마디 2: 페어리 끝(1B = 오른쪽 턴)

            Assert.True(summary.Converted);
            Assert.Empty(summary.Violations);
            Assert.Equal("Right", summary.FairyTurns);
        }
    }
}
