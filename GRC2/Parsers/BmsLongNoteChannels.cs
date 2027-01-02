using System;
using System.Collections.Generic;
using System.Globalization;
using GRC2.Helpers;

namespace GRC2.Parsers
{
    /// <summary>
    /// 표준 BMS 롱노트 채널(<c>#LNTYPE 1</c>, 1P 51·52·54·55·56·58)을 게임 홀드로 바꿉니다(2026-12-06, 33차 감사, 알려진_문제 E8).
    ///
    /// iBMSC·BMSE 같은 에디터의 롱노트 모드로 홀드를 그리면 노트가 레인 채널(11~18) 대신 롱노트 채널(레인 채널 + 40)에 들어갑니다.
    /// 예전에는 이 채널을 읽지 않아 홀드가 통째로 사라졌습니다(32차부터는 경고만, E7). LNTYPE 1은 같은 채널에서 0이 아닌 칸이 시간순으로
    /// 둘씩 짝(시작·끝)을 이루므로, 짝마다 같은 레인의 홀드 시작(02)·끝(19)을 만듭니다. 칸 값은 키음이라 종류를 정하지 않지만,
    /// 시작이 페어리 값(11~18)이고 끝이 페어리 끝 값(1A·1B)이면 페어리로 만듭니다(이 게임의 노트 종류 표를 그대로 찍은 경우).
    /// 짝이 없는 마지막 시작은 끝 없는 홀드가 되면 곡 전체 주입이 취소되므로 일반 노트로 둡니다.
    /// 2P 롱노트 채널(61~69)과 레인이 없는 53·57·59는 바꾸지 않습니다(E7 경고 대상). <c>#LNTYPE 2</c>(MGQ)는 칸이 이어지는 동안
    /// 길이가 늘어나는 방식이라 짝짓기가 달라 바꾸지 않고 버리며 경고합니다.
    /// </summary>
    public static class BmsLongNoteChannels
    {
        /// <summary>롱노트 채널 = 레인 채널 + 40(51 → 11).</summary>
        public const int ChannelOffset = 40;

        /// <summary>게임 레인이 있는 롱노트 채널인지(51·52·54·55·56·58).</summary>
        public static bool IsLaneLongNoteChannel(int channel)
        {
            return channel > ChannelOffset && BmsNoteDataParser.ChannelToLaneMap.ContainsKey(channel - ChannelOffset);
        }

        /// <summary>
        /// <c>#LNTYPE n</c> 값을 읽습니다. 없으면 표준 기본값 1입니다. 숫자가 아니면 1로 봅니다.
        /// </summary>
        public static int DetectLnType(IEnumerable<string> lines)
        {
            if (lines == null)
                return 1;

            foreach (var line in lines)
            {
                if (TryReadLnType(line, out int lnType))
                    return lnType;
            }

            return 1;
        }

        internal static bool TryReadLnType(string line, out int lnType)
        {
            lnType = 1;
            if (string.IsNullOrEmpty(line))
                return false;

            int start = 0;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
                start++;
            if (line.Length - start < 8 || line[start] != '#')
                return false;
            if (string.Compare(line, start, "#LNTYPE", 0, 7, StringComparison.OrdinalIgnoreCase) != 0)
                return false;
            char next = line[start + 7];
            if (!char.IsWhiteSpace(next) && next != ':')
                return false;

            var value = line.Substring(start + 8).Trim().TrimStart(':').Trim();
            lnType = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed > 0 ? parsed : 1;
            return true;
        }

        /// <summary>롱노트 채널 칸을 모아 짝지은 뒤 게임 노트로 바꿉니다.</summary>
        public sealed class Collector
        {
            private struct Cell
            {
                public float Tick;
                public int Value;
            }

            private static readonly Comparison<Cell> CompareCellByTick = (a, b) => a.Tick.CompareTo(b.Tick);

            private readonly Dictionary<int, List<Cell>> _cellsByLaneChannel = new Dictionary<int, List<Cell>>();

            /// <summary>모은 칸 수(0이 아닌 칸).</summary>
            public int CellCount { get; private set; }

            /// <summary>
            /// 마디 줄 하나를 더합니다. tick 계산은 레인 채널(<see cref="BmsNoteDataParser.ParseNoteData"/>)과 같은 식입니다.
            /// </summary>
            public void AddLine(int longNoteChannel, string data, int valueWidth, float measureStartTick, float measureLengthMultiplier)
            {
                if (!IsLaneLongNoteChannel(longNoteChannel))
                    return;

                var values = BmsNoteDataParser.ParseNoteValues(data, valueWidth);
                if (values.Count == 0)
                    return;

                int laneChannel = longNoteChannel - ChannelOffset;
                if (!_cellsByLaneChannel.TryGetValue(laneChannel, out var cells))
                {
                    cells = new List<Cell>();
                    _cellsByLaneChannel[laneChannel] = cells;
                }

                for (int i = 0; i < values.Count; i++)
                {
                    if (values[i] == 0)
                        continue;
                    float position = (float)i / values.Count;
                    cells.Add(new Cell { Tick = measureStartTick + position * measureLengthMultiplier, Value = values[i] });
                    CellCount++;
                }
            }

            /// <summary>
            /// 채널마다 시간순으로 둘씩 짝지어 시작·끝 노트를 만듭니다. 짝이 없는 마지막 칸은 일반 노트가 되고 <paramref name="unpairedStarts"/>로 셉니다.
            /// </summary>
            public List<BmsNote> BuildNotes(float baseBpm, out int pairs, out int unpairedStarts)
            {
                var notes = new List<BmsNote>(CellCount);
                pairs = 0;
                unpairedStarts = 0;

                foreach (var pair in _cellsByLaneChannel)
                {
                    BuildLaneNotes(pair.Key, pair.Value, baseBpm, notes, out int lanePairs, out int laneUnpaired);
                    pairs += lanePairs;
                    unpairedStarts += laneUnpaired;
                }

                return notes;
            }

            private static void BuildLaneNotes(
                int laneChannel,
                List<Cell> cells,
                float baseBpm,
                List<BmsNote> notes,
                out int pairs,
                out int unpairedStarts)
            {
                pairs = 0;
                unpairedStarts = 0;

                // 마디 줄이 파일에서 뒤섞여 있어도 시간순으로 짝짓습니다. 같은 tick은 파일 순서(안정 정렬).
                StableSort.SortInPlace(cells, CompareCellByTick);
                var (lane, isLeft) = BmsNoteDataParser.ChannelToLaneMap[laneChannel];

                int i = 0;
                for (; i + 1 < cells.Count; i += 2)
                {
                    AddLongNotePair(notes, laneChannel, lane, isLeft, cells[i], cells[i + 1], baseBpm);
                    pairs++;
                }

                if (i < cells.Count)
                {
                    notes.Add(CreateNote(laneChannel, lane, isLeft, cells[i].Tick, NoteType.Touch, null, baseBpm));
                    unpairedStarts++;
                }
            }

            private static void AddLongNotePair(
                List<BmsNote> notes,
                int laneChannel,
                int lane,
                bool isLeft,
                Cell start,
                Cell end,
                float baseBpm)
            {
                bool fairy = IsFairyStart(start.Value) && IsFairyEnd(end.Value);
                NoteDirection? startDirection = null;
                NoteDirection? endDirection = null;
                NoteType startType = NoteType.Hold;
                NoteType endType = NoteType.HoldEnd;
                if (fairy)
                {
                    startType = BmsNoteDataParser.GetNoteType(start.Value, out startDirection);
                    endType = BmsNoteDataParser.GetNoteType(end.Value, out endDirection);
                }

                notes.Add(CreateNote(laneChannel, lane, isLeft, start.Tick, startType, startDirection, baseBpm));
                notes.Add(CreateNote(laneChannel, lane, isLeft, end.Tick, endType, endDirection, baseBpm));
            }

            private static bool IsFairyStart(int value) => value >= 0x11 && value <= 0x18;

            private static bool IsFairyEnd(int value) => value == 0x1A || value == 0x1B;

            private static BmsNote CreateNote(int channel, int lane, bool isLeft, float tick, NoteType type, NoteDirection? direction, float baseBpm)
            {
                return new BmsNote
                {
                    Channel = channel,
                    Tick = tick,
                    Lane = lane,
                    IsLeft = isLeft,
                    Type = type,
                    Direction = direction,
                    BaseBpm = baseBpm
                };
            }
        }
    }
}
