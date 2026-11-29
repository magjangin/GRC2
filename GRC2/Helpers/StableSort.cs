using System;
using System.Collections.Generic;

namespace GRC2.Helpers
{
    /// <summary>
    /// 같은 키인 원소의 원래 순서를 지키는 정렬(2026-11-29, 11차 감사, 알려진_문제 P34).
    ///
    /// <c>List&lt;T&gt;.Sort</c>는 내부 정렬(introsort)이라 원소가 16개를 넘으면 같은 키끼리 순서를 뒤섞습니다.
    /// 8·9차 감사(P26·P30)가 <c>OrderBy</c>(안정 정렬)를 <c>List.Sort</c>로 바꾸면서, 같은 Tick·같은 시각의 동시 노트가
    /// 파일 순서와 다르게 놓였습니다. 원본 로더도 안정 정렬(OrderBy)을 쓰고, 같은 시각 노트의 순서가 <c>isLast</c>·동시 노트 연결
    /// 결과를 정하므로(H15) 안정 정렬이어야 합니다. 차트는 거의 항상 이미 정렬돼 있으므로 먼저 확인하고, 그러면 할당 없이 끝냅니다.
    /// </summary>
    public static class StableSort
    {
        /// <summary>앞 원소가 뒤 원소보다 큰 곳이 하나도 없으면 true입니다.</summary>
        public static bool IsSorted<T>(IReadOnlyList<T> list, Comparison<T> comparison)
        {
            if (list == null || comparison == null)
                return true;

            for (int i = 1; i < list.Count; i++)
            {
                if (comparison(list[i - 1], list[i]) > 0)
                    return false;
            }
            return true;
        }

        /// <summary>제자리에서 안정 정렬합니다. 이미 정렬돼 있으면 아무것도 바꾸지 않습니다.</summary>
        public static void SortInPlace<T>(List<T> list, Comparison<T> comparison)
        {
            if (list == null || comparison == null || list.Count < 2 || IsSorted(list, comparison))
                return;

            var sorted = SortedCopy(list, comparison);
            for (int i = 0; i < sorted.Length; i++)
                list[i] = sorted[i];
        }

        /// <summary>
        /// 입력을 바꾸지 않고 안정 정렬한 결과를 돌려줍니다. 이미 정렬돼 있으면 <b>입력 목록 자체</b>를 돌려주므로(할당 0)
        /// 결과를 고치지 마세요. 캐시된 목록(예: SceneDetector의 BMS 캐시)을 정렬해야 할 때 씁니다.
        /// </summary>
        public static IReadOnlyList<T> SortedView<T>(List<T> list, Comparison<T> comparison)
        {
            if (list == null)
                return Array.Empty<T>();
            if (comparison == null || list.Count < 2 || IsSorted(list, comparison))
                return list;

            return SortedCopy(list, comparison);
        }

        /// <summary>같은 키면 원래 위치로 순서를 정하므로 전순서가 되어, 불안정한 Array.Sort로도 안정 정렬 결과가 나옵니다.</summary>
        private static T[] SortedCopy<T>(List<T> list, Comparison<T> comparison)
        {
            var items = list.ToArray();
            var order = new int[items.Length];
            for (int i = 0; i < order.Length; i++)
                order[i] = i;

            Array.Sort(order, (x, y) =>
            {
                int c = comparison(items[x], items[y]);
                return c != 0 ? c : x.CompareTo(y);
            });

            var result = new T[items.Length];
            for (int i = 0; i < order.Length; i++)
                result[i] = items[order[i]];
            return result;
        }
    }
}
