using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>11차 감사(2026-11-29, v0.8.0): 정렬 안정성(P34).</summary>
    public class NoteSortStabilityTests
    {
        static NoteSortStabilityTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>
        /// 같은 Tick의 노트(왼쪽·오른쪽 동시 노트)는 파일에 적힌 순서를 지켜야 합니다. P30의 <c>List.Sort</c>는 불안정 정렬이라
        /// 노트가 16개를 넘으면 같은 Tick끼리 순서를 뒤섞었습니다.
        /// </summary>
        [Fact]
        public void BmsParser_KeepsFileOrderForNotesOnTheSameTick()
        {
            var text = new StringBuilder();
            text.AppendLine("#BPM 120");
            // 마디를 거꾸로 적어 정렬이 실제로 일어나게 합니다. 각 마디에서 16(왼쪽)을 14(오른쪽)보다 먼저 적습니다.
            for (int measure = 30; measure >= 1; measure--)
            {
                text.AppendLine($"#{measure:000}16:01010101");
                text.AppendLine($"#{measure:000}14:01010101");
            }

            var notes = BmsParser.ParseBmsText(text.ToString());

            Assert.Equal(30 * 8, notes.Count);
            for (int i = 1; i < notes.Count; i++)
                Assert.True(notes[i - 1].Tick <= notes[i].Tick, $"{i}번째에서 Tick 순서가 깨졌습니다.");

            for (int i = 0; i < notes.Count; i += 2)
            {
                Assert.Equal(notes[i].Tick, notes[i + 1].Tick);
                Assert.Equal(16, notes[i].Channel);
                Assert.Equal(14, notes[i + 1].Channel);
            }
        }

        /// <summary>변환 순서는 캐시 목록을 바꾸지 않고, 이미 시간순이면 같은 목록을 그대로 씁니다(할당 0).</summary>
        [Fact]
        public void OrderForConversion_DoesNotTouchCachedListAndKeepsTieOrder()
        {
            var sorted = Enumerable.Range(0, 100).Select(i => new BmsNote { Time = i / 2, Channel = i }).ToList();
            Assert.Same(sorted, GRC2.Converters.BmsNoteConverter.OrderForConversion(sorted));

            // 거꾸로 된 목록: 결과는 시간순이고 같은 시간끼리는 원래 순서, 입력은 그대로여야 합니다.
            var reversed = Enumerable.Range(0, 100).Select(i => new BmsNote { Time = (99 - i) / 2, Channel = i }).ToList();
            var before = reversed.Select(n => n.Channel).ToArray();

            var ordered = GRC2.Converters.BmsNoteConverter.OrderForConversion(reversed);

            Assert.Equal(before, reversed.Select(n => n.Channel).ToArray());
            Assert.NotSame(reversed, ordered);
            for (int i = 1; i < ordered.Count; i++)
            {
                Assert.True(ordered[i - 1].Time <= ordered[i].Time);
                if (ordered[i - 1].Time == ordered[i].Time)
                    Assert.True(ordered[i - 1].Channel < ordered[i].Channel, "같은 시각 노트의 원래 순서가 바뀌었습니다.");
            }
        }

        [Fact]
        public void StableSort_SortsLargeListsStablyAndLeavesSortedListsAlone()
        {
            var rng = new Random(1234);
            var items = Enumerable.Range(0, 500).Select(i => (Key: rng.Next(10), Index: i)).ToList();
            var expected = items.OrderBy(x => x.Key).ToList(); // LINQ OrderBy는 안정 정렬

            Helpers.StableSort.SortInPlace(items, (a, b) => a.Key.CompareTo(b.Key));
            Assert.Equal(expected, items);

            var alreadySorted = new List<int> { 1, 1, 2, 3 };
            var view = Helpers.StableSort.SortedView(alreadySorted, (a, b) => a.CompareTo(b));
            Assert.Same(alreadySorted, view);
            Assert.True(Helpers.StableSort.IsSorted(alreadySorted, (a, b) => a.CompareTo(b)));
            Assert.Empty(Helpers.StableSort.SortedView<int>(null, (a, b) => a.CompareTo(b)));
        }
    }
}
