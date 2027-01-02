using System;
using System.Collections.Generic;

namespace GRC2.Parsers
{
    /// <summary>
    /// 표준 BMS <c>#LNOBJ xx</c>를 레인 채널의 홀드로 바꿉니다(2026-12-06, 34차 감사, 알려진_문제 E9).
    ///
    /// LNOBJ 방식은 롱노트 채널(E8) 대신 레인 채널 안에서 롱노트를 표시합니다. 헤더에 <c>#LNOBJ ZZ</c>를 두면 레인 채널의 <c>ZZ</c> 칸이
    /// 같은 채널의 바로 앞 노트를 롱노트 시작으로 만들고 자신은 끝이 됩니다. 예전에는 이 값이 노트 종류 표에 없어 E6 경고와 함께
    /// 일반 노트로 들어가, 홀드 하나가 일반 노트 두 개가 됐습니다.
    ///
    /// 이 게임에서 홀드 시작이 될 수 있는 앞 노트는 일반 노트(01이나 종류 표에 없는 값)와 홀드 시작(02)뿐입니다. 앞 노트가 플릭·페어리·끝 노트이거나
    /// 같은 채널에 앞 노트가 없으면 그 끝 칸은 버리고 경고합니다(끝 없는 홀드·시작 없는 끝은 곡 주입 전체를 취소시키므로 억지로 만들지 않음).
    /// LNOBJ 값이 노트 종류 표의 값(01~0A, 11~1B)이면 기존 의미와 겹치므로 쓰지 않고 경고합니다.
    /// </summary>
    public static class BmsLnObj
    {
        private static readonly char[] SpaceOrTab = { ' ', '\t', '\u3000', '\u00A0' };

        /// <summary>
        /// <c>#LNOBJ xx</c> 헤더의 값을 모두 읽습니다(레인 값과 같은 식, <see cref="BmsNoteDataParser.ParseNoteValues"/>).
        /// 노트 종류 표의 값이면 <paramref name="rejectedTokens"/>에 넣고 쓰지 않습니다.
        /// </summary>
        public static HashSet<int> DetectValues(IEnumerable<string> lines, out List<string> rejectedTokens)
        {
            var values = new HashSet<int>();
            rejectedTokens = new List<string>();
            if (lines == null)
                return values;

            foreach (var line in lines)
            {
                if (!TryReadToken(line, out string token))
                    continue;

                var parsed = BmsNoteDataParser.ParseNoteValues(token, token.Length);
                if (parsed.Count != 1 || parsed[0] <= 0)
                    continue;

                if (BmsNoteDataParser.IsMappedNoteValue(parsed[0]))
                    rejectedTokens.Add(token.ToUpperInvariant());
                else
                    values.Add(parsed[0]);
            }

            return values;
        }

        /// <summary><c>#LNOBJ</c> 줄이면 값 글자(1~3자)를 돌려줍니다. 이름과 값 사이는 빈칸·탭·콜론을 받습니다.</summary>
        private static bool TryReadToken(string line, out string token)
        {
            const string name = "#LNOBJ";
            token = null;
            if (string.IsNullOrEmpty(line))
                return false;

            int start = 0;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
                start++;
            if (line.Length - start <= name.Length ||
                string.Compare(line, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                return false;
            char next = line[start + name.Length];
            if (!char.IsWhiteSpace(next) && next != ':')
                return false;

            token = line.Substring(start + name.Length + 1).Trim().TrimStart(':').Trim();
            int space = token.IndexOfAny(SpaceOrTab);
            if (space >= 0)
                token = token.Substring(0, space);
            return token.Length >= 1 && token.Length <= 3;
        }

        /// <summary>레인 채널에서 LNOBJ 끝 칸을 표시하고, 정렬된 노트 목록에서 앞 노트와 짝짓습니다.</summary>
        public sealed class Marker
        {
            private readonly HashSet<int> _values;
            // BmsNote는 Equals를 재정의하지 않으므로 참조로 구분합니다.
            private readonly HashSet<BmsNote> _ends = new HashSet<BmsNote>();

            public Marker(HashSet<int> values)
            {
                _values = values ?? new HashSet<int>();
            }

            /// <summary>읽은 LNOBJ 값이 하나라도 있는지.</summary>
            public bool IsEnabled => _values.Count > 0;

            /// <summary>표시한 끝 칸 수.</summary>
            public int EndCount => _ends.Count;

            public bool IsEndValue(int value) => _values.Contains(value);

            internal void AddEnd(BmsNote note)
            {
                if (note != null)
                    _ends.Add(note);
            }

            /// <summary>
            /// Tick 순으로 안정 정렬된 <paramref name="notes"/>에서 끝 칸마다 같은 채널의 바로 앞 노트를 홀드 시작으로 바꿉니다.
            /// 바꿀 수 없는 끝 칸은 목록에서 뺍니다. 짝짓기(<see cref="HoldNoteProcessor"/>)보다 먼저 불러야 합니다.
            /// </summary>
            public void Apply(List<BmsNote> notes, out int converted, out int dropped)
            {
                converted = 0;
                dropped = 0;
                if (notes == null || _ends.Count == 0)
                    return;

                var lastByChannel = new Dictionary<int, BmsNote>();
                HashSet<BmsNote> toRemove = null;

                foreach (var note in notes)
                {
                    if (note == null)
                        continue;

                    if (_ends.Contains(note))
                    {
                        lastByChannel.TryGetValue(note.Channel, out var previous);
                        if (CanConvertPreviousToHold(previous))
                        {
                            previous.Type = NoteType.Hold;
                            previous.Direction = null;
                            converted++;
                        }
                        else
                        {
                            if (toRemove == null)
                                toRemove = new HashSet<BmsNote>();
                            toRemove.Add(note);
                            dropped++;
                        }
                    }

                    // 끝 칸 다음의 끝 칸은 시작이 없습니다(앞 노트가 끝 칸이 되므로 위 조건에서 걸러짐).
                    lastByChannel[note.Channel] = note;
                }

                if (toRemove != null)
                    RemoveDroppedNotes(notes, toRemove);
            }

            private bool CanConvertPreviousToHold(BmsNote previous)
            {
                return previous != null &&
                       !_ends.Contains(previous) &&
                       (previous.Type == NoteType.Touch || previous.Type == NoteType.Hold);
            }

            private static void RemoveDroppedNotes(List<BmsNote> notes, HashSet<BmsNote> toRemove)
            {
                int write = 0;
                for (int i = 0; i < notes.Count; i++)
                {
                    var item = notes[i];
                    if (item == null || !toRemove.Contains(item))
                        notes[write++] = item;
                }
                if (write < notes.Count)
                    notes.RemoveRange(write, notes.Count - write);
            }
        }
    }
}
