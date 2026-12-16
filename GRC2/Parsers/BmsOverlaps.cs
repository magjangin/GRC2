using System.Collections.Generic;

namespace GRC2.Parsers
{
    /// <summary>
    /// 같은 칸(좌우·레인)의 같은 시각에 겹친 노트 정리(2026-12-12, 108차 감사, 알려진_문제 E10).
    ///
    /// 원본 게임은 누를 때마다 가장 이른 노트 하나만 판정합니다(<c>cFairyModeNotesManager.getNearestJudgeNote</c>). 같은 채널 줄이 두 번 적혀
    /// 노트가 둘이 되면 화면에는 하나로 보이는데 한 번 쳐서는 하나가 남아 풀콤보가 끊깁니다. 표준 BMS 재생기처럼 뒤에 적힌 노트만 남깁니다.
    ///
    /// 입력이 다른 노트(버튼으로 치는 일반·홀드, 플릭, 스틱으로 도는 페어리)는 같은 자리에 있어도 각각 칠 수 있으므로 겹침으로 보지 않습니다.
    /// </summary>
    internal static class BmsOverlaps
    {
        /// <summary>
        /// Tick 순으로 안정 정렬된 <paramref name="notes"/>에서 겹친 노트를 뺍니다(같은 Tick 안에서는 파일 순서이므로 마지막이 "뒤에 적힌 것").
        /// 롱노트 채널에서 온 노트는 정렬 전에 맨 뒤에 붙으므로 일반 노트와 겹치면 홀드가 남습니다.
        /// </summary>
        /// <param name="first">겹친 첫 노트(빠진 것). 없으면 null.</param>
        /// <returns>뺀 노트 수.</returns>
        internal static int Remove(List<BmsNote> notes, out BmsNote first)
        {
            first = null;
            if (notes == null || notes.Count == 0)
                return 0;

            int removed = 0;
            float tick = 0f;
            int seen = 0;   // 지금 Tick에서 이미 나온 (칸, 입력 종류) 비트. 칸 6개 x 종류 5개 = 30비트.

            for (int i = notes.Count - 1; i >= 0; i--)
            {
                var note = notes[i];
                if (note == null || note.Lane < 0 || note.Lane > 2)
                    continue;
                if (seen == 0 || note.Tick != tick)
                {
                    tick = note.Tick;
                    seen = 0;
                }

                int bit = 1 << ((note.Lane + (note.IsLeft ? 0 : 3)) * 5 + InputKind(note.Type));
                if ((seen & bit) != 0)
                {
                    notes[i] = null;
                    first = note;
                    removed++;
                }
                seen |= bit;
            }

            if (removed > 0)
            {
                int write = 0;
                for (int read = 0; read < notes.Count; read++)
                {
                    var item = notes[read];
                    if (item != null)
                        notes[write++] = item;
                }
                if (write < notes.Count)
                    notes.RemoveRange(write, notes.Count - write);
            }
            return removed;
        }

        private static int InputKind(NoteType type)
        {
            switch (type)
            {
                case NoteType.Flick: return 1;
                case NoteType.Fairy: return 2;
                case NoteType.HoldEnd: return 3;
                case NoteType.FairyEnd: return 4;
                default: return 0;   // 일반·홀드 시작은 같은 버튼으로 칩니다
            }
        }
    }
}
