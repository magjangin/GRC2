using System.Collections.Generic;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 132차 감사(2026-12-16, v0.10.1): BpmTimeline 비유한·비양수 Freq 방어 및 BmsParser.Timeline 할당 정리.
    /// </summary>
    public class BpmTimelineInvalidFreqTests
    {
        [Fact]
        public void BpmTimeline_IgnoresInvalidFreqChanges_AndKeepsFastPath()
        {
            float baseFreq = 60f / 120f;
            var invalidChanges = new List<BpmChange>
            {
                new BpmChange { Tick = 1f, Bpm = 0f, Freq = 0f },
                new BpmChange { Tick = 2f, Bpm = -60f, Freq = -1f },
                new BpmChange { Tick = 3f, Bpm = float.NaN, Freq = float.NaN },
                new BpmChange { Tick = 4f, Bpm = float.PositiveInfinity, Freq = float.PositiveInfinity }
            };

            var timeline = new BpmTimeline(baseFreq, invalidChanges);
            Assert.False(timeline.HasVariableBpm);
            Assert.Equal(4.0f, timeline.ToSeconds(2f), 5);
            Assert.Equal(baseFreq, timeline.FreqAt(10f), 5);
        }

        [Fact]
        public void BpmTimeline_InvalidBaseFreq_FallsBackToSafeDefault()
        {
            var timeline = new BpmTimeline(float.NaN, null);
            Assert.False(timeline.HasVariableBpm);
            Assert.Equal(2.0f, timeline.ToSeconds(1f), 5);
            Assert.Equal(0.5f, timeline.FreqAt(0f), 5);
        }

        [Fact]
        public void BpmTimeline_InvalidFreqMixedWithValidChange_DoesNotPoisonSubsequentTimes()
        {
            float baseFreq = 0.5f; // 120 BPM
            var changes = new List<BpmChange>
            {
                new BpmChange { Tick = 1f, Bpm = 240f, Freq = 0.25f },
                new BpmChange { Tick = 2f, Bpm = float.NaN, Freq = float.NaN }
            };

            var timeline = new BpmTimeline(baseFreq, changes);
            Assert.True(timeline.HasVariableBpm);
            // 0~1: 2s, 1~3: 2 * 4 * 0.25 = 2s -> total 4s (NaN 이벤트 무시)
            Assert.Equal(4.0f, timeline.ToSeconds(3f), 5);
            Assert.Equal(0.25f, timeline.FreqAt(3f), 5);
        }

        [Fact]
        public void BpmTimeline_FreqAt_InfinityTicks_ReturnsBoundaryFreq()
        {
            var changes = new List<BpmChange>
            {
                new BpmChange { Tick = 1f, Bpm = 240f, Freq = 0.25f }
            };
            var timeline = new BpmTimeline(0.5f, changes);

            Assert.Equal(0.5f, timeline.FreqAt(float.NegativeInfinity), 5);
            Assert.Equal(0.25f, timeline.FreqAt(float.PositiveInfinity), 5);
        }

        [Fact]
        public void BmsParser_LongNoteChannel_StillParsesHoldPairAfterTrimDeduplication()
        {
            string bms = "#BPM 120\n#LNTYPE 1\n#00151:0101\n";
            var notes = BmsParser.ParseBmsText(bms, "ln-dedup.bms");
            Assert.Equal(2, notes.Count);
            Assert.Contains(notes, n => n.Type == NoteType.Hold);
            Assert.Contains(notes, n => n.Type == NoteType.HoldEnd);
        }
    }
}
