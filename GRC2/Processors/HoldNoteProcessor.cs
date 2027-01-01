using System;
using System.Collections.Generic;
using GRC2.Builders;
using GRC2.Parsers;
using GRC2.Helpers;
using IntiCreates;
using IntiCreates.RythmGame;
using IntiCreates.RythmGame.FairyMode;
using MelonLoader;

namespace GRC2.Processors
{
    using NoteCreateData = FairyNoteEditorLoader.NoteCreateData;
    using HoldEndKey = ValueTuple<int, bool, int>;

    public static partial class HoldNoteProcessor
    {
        private static readonly int[] HoldStartSampleSearchOffsets = { 0, -1, 1, -2, 2 };
        private static readonly Comparison<BmsNote> CompareByTick = (a, b) => a.Tick.CompareTo(b.Tick);

        private static int ToSampleIndex(float timeSeconds)
        {
            return NoteSampleTime.ToSamples(timeSeconds);
        }

        private static HoldEndKey BuildEndKey(int lane, bool isLeft, int endSample)
        {
            return (lane, isLeft, endSample);
        }
        /// <summary>
        /// 홀드 노트 시작(02)과 끝(19)을 매칭하고 Duration을 계산합니다.
        /// </summary>
        public static void MatchHoldNotes(List<BmsNote> notes)
        {
            if (notes == null || notes.Count == 0)
                return;

            ResetHoldLinks(notes);
            CollectHoldEntries(notes, out var holdStarts, out var holdEndsByLane);
            if (holdStarts.Count == 0 || holdEndsByLane.Count == 0)
                return;

            PairSortedHolds(holdStarts, holdEndsByLane);
        }

        private static void ResetHoldLinks(List<BmsNote> notes)
        {
            // 재호출 시 낡은 링크가 남지 않도록 먼저 초기화합니다.
            foreach (var note in notes)
            {
                if (note == null) continue;
                if (note.Type == NoteType.Hold || note.Type == NoteType.HoldEnd)
                {
                    note.StartNote = null;
                    note.EndNote = null;
                    if (note.Type == NoteType.Hold)
                        note.Duration = 0f;
                }
            }
        }

        private static void CollectHoldEntries(
            List<BmsNote> notes,
            out List<BmsNote> holdStarts,
            out Dictionary<(int Lane, bool IsLeft), List<BmsNote>> holdEndsByLane)
        {
            // 같은 레인에서 02(시작)와 19(끝)을 매칭
            // 노트 채널만 필터링 (11, 12, 14, 15, 16, 18)
            holdStarts = new List<BmsNote>();
            holdEndsByLane = new Dictionary<(int Lane, bool IsLeft), List<BmsNote>>();

            foreach (var note in notes)
            {
                if (note == null || !BmsNoteDataParser.ChannelToLaneMap.ContainsKey(note.Channel))
                    continue;

                if (note.Type == NoteType.Hold)
                {
                    holdStarts.Add(note);
                }
                else if (note.Type == NoteType.HoldEnd)
                {
                    var key = (note.Lane, note.IsLeft);
                    if (!holdEndsByLane.TryGetValue(key, out var laneEnds))
                    {
                        laneEnds = new List<BmsNote>();
                        holdEndsByLane[key] = laneEnds;
                    }
                    laneEnds.Add(note);
                }
            }
        }

        private static void PairSortedHolds(
            List<BmsNote> holdStarts,
            Dictionary<(int Lane, bool IsLeft), List<BmsNote>> holdEndsByLane)
        {
            foreach (var laneEnds in holdEndsByLane.Values)
                StableSort.SortInPlace(laneEnds, CompareByTick);

            StableSort.SortInPlace(holdStarts, CompareByTick);

            // 끝 노트 하나는 시작 노트 하나에만 짝지어야 합니다. 같은 끝을 두 홀드가 나눠 쓰면 두 홀드가 겹칩니다(E3).
            // 시작·끝 모두 Tick 오름차순이므로 레인별 커서를 전진시키면 O(H log H)에 짝을 찾습니다.
            var nextEndIndexByLane = new Dictionary<(int Lane, bool IsLeft), int>();
            foreach (var start in holdStarts)
            {
                var key = (start.Lane, start.IsLeft);
                if (!holdEndsByLane.TryGetValue(key, out var laneEnds))
                    continue;

                nextEndIndexByLane.TryGetValue(key, out int idx);
                while (idx < laneEnds.Count && laneEnds[idx].Tick <= start.Tick)
                    idx++;

                if (idx >= laneEnds.Count)
                {
                    nextEndIndexByLane[key] = idx;
                    continue;
                }

                var end = laneEnds[idx];
                nextEndIndexByLane[key] = idx + 1;

                // Duration 계산 (Tick 단위로 저장, 나중에 Time으로 변환됨)
                start.Duration = end.Tick - start.Tick;
                start.EndNote = end;
                end.StartNote = start;
            }
        }

        private static HoldAttachResult AttachHoldEnd(
            BmsNote holdEnd,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            Dictionary<(int Lane, bool IsLeft), List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)>> holdStartByLane,
            HashSet<HoldEndKey> completedEndKeys,
            float timeTolerance)
        {
            if (holdEnd == null)
                return HoldAttachResult.Skip;

            if (holdEnd.StartNote != null)
            {
                return AttachExplicitStartReference(holdEnd, holdStartMap, completedEndKeys);
            }

            var fallbackSearchKey = BuildEndKey(holdEnd.Lane, holdEnd.IsLeft, ToSampleIndex(holdEnd.Time));
            if (completedEndKeys.Contains(fallbackSearchKey))
                return HoldAttachResult.Matched;

            ModLog.Verbose($"[HoldNoteProcessor] 홀드 끝 노트 매칭 시도: Lane={holdEnd.Lane}, IsLeft={holdEnd.IsLeft}, Time={holdEnd.Time:F3}, SearchKey={fallbackSearchKey}");

            HoldAttachResult attachResult = TryAttachExactFallback(holdEnd, fallbackSearchKey, holdStartMap, completedEndKeys, timeTolerance);
            if (attachResult == HoldAttachResult.NotMatched)
            {
                attachResult = TryAttachNearestFallback(holdEnd, fallbackSearchKey, holdStartMap, holdStartByLane, completedEndKeys, timeTolerance);
            }

            return attachResult;
        }

        private static HoldAttachResult AttachExplicitStartReference(
            BmsNote holdEnd,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            HashSet<HoldEndKey> completedEndKeys)
        {
            var holdStartBms = holdEnd.StartNote;
            var endSample = ToSampleIndex(holdStartBms.Time + holdStartBms.Duration);
            var mapKey = BuildEndKey(holdStartBms.Lane, holdStartBms.IsLeft, endSample);

            if (!holdStartMap.TryGetValue(mapKey, out var list) || list.Count == 0)
                return HoldAttachResult.NotMatched;

            int matchIdx = FindStartEntryIndex(list, holdStartBms);
            if (matchIdx < 0)
                return HoldAttachResult.NotMatched;

            var matched = list[matchIdx];
            list.RemoveAt(matchIdx);
            if (list.Count == 0)
            {
                holdStartMap.Remove(mapKey);
                completedEndKeys.Add(mapKey);
            }
            if (matched.Note == null)
            {
                ModLog.SafeWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵: Time={matched.BmsNote.Time:F3}, Lane={matched.BmsNote.Lane}");
                return HoldAttachResult.Skip;
            }

            AttachEndNote(matched.Note, holdEnd);
            return HoldAttachResult.Matched;
        }

        private static int FindStartEntryIndex(
            List<(NoteCreateData Note, BmsNote BmsNote)> list,
            BmsNote target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i].BmsNote, target))
                    return i;
            }
            return -1;
        }

        private static HoldAttachResult TryAttachExactFallback(
            BmsNote holdEnd,
            HoldEndKey fallbackSearchKey,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            HashSet<HoldEndKey> completedEndKeys,
            float timeTolerance)
        {
            if (!holdStartMap.TryGetValue(fallbackSearchKey, out var fallbackList) || fallbackList.Count == 0)
            {
                ModLog.Verbose($"[HoldNoteProcessor] 홀드 끝 노트 키 매칭 실패: SearchKey={fallbackSearchKey} (holdStartMap에 없음)");
                return HoldAttachResult.NotMatched;
            }

            var holdStart = fallbackList[0];
            if (holdStart.Note == null)
            {
                fallbackList.RemoveAt(0);
                if (fallbackList.Count == 0)
                    holdStartMap.Remove(fallbackSearchKey);
                ModLog.SafeWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵: Time={holdStart.BmsNote.Time:F3}, Lane={holdStart.BmsNote.Lane}");
                return HoldAttachResult.Skip;
            }

            var timeDiff = Math.Abs(holdStart.BmsNote.Time + holdStart.BmsNote.Duration - holdEnd.Time);
            if (timeDiff >= timeTolerance)
            {
                ModLog.SafeWarning($"[HoldNoteProcessor] 홀드 끝 노트 시간 불일치: Expected={holdStart.BmsNote.Time + holdStart.BmsNote.Duration:F3}, Actual={holdEnd.Time:F3}, Diff={timeDiff:F3}");
                return HoldAttachResult.NotMatched;
            }

            fallbackList.RemoveAt(0);
            if (fallbackList.Count == 0)
            {
                holdStartMap.Remove(fallbackSearchKey);
                completedEndKeys.Add(fallbackSearchKey);
            }

            AttachEndNote(holdStart.Note, holdEnd);
            ModLog.Verbose($"[HoldNoteProcessor] ✓ 홀드 끝 노트 매칭 성공: Time={holdEnd.Time:F3}, StartTime={holdStart.BmsNote.Time:F3}, Duration={holdStart.BmsNote.Duration:F3}");
            return HoldAttachResult.Matched;
        }

        private static HoldAttachResult TryAttachNearestFallback(
            BmsNote holdEnd,
            HoldEndKey fallbackSearchKey,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            Dictionary<(int Lane, bool IsLeft), List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)>> holdStartByLane,
            HashSet<HoldEndKey> completedEndKeys,
            float timeTolerance)
        {
            var laneKey = (holdEnd.Lane, holdEnd.IsLeft);
            if (!holdStartByLane.TryGetValue(laneKey, out var laneNotes))
                return HoldAttachResult.NotMatched;

            int bestLaneEntryIndex = FindNearestStart(laneNotes, holdStartMap, holdEnd.Time, timeTolerance, out float bestTimeDiff);
            if (bestLaneEntryIndex < 0)
                return HoldAttachResult.NotMatched;

            var (bestMatchKey, _, bestMatchedBmsNote) = laneNotes[bestLaneEntryIndex];
            var bestList = holdStartMap[bestMatchKey];
            int idx = FindStartEntryIndex(bestList, bestMatchedBmsNote);

            var pair = bestList[idx];
            NoteCreateData finalNote = pair.Note;
            bestList.RemoveAt(idx);
            if (bestList.Count == 0)
            {
                holdStartMap.Remove(bestMatchKey);
                completedEndKeys.Add(bestMatchKey);
            }
            laneNotes.RemoveAt(bestLaneEntryIndex);
            if (finalNote == null)
            {
                ModLog.SafeWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵(범위검색): Time={bestMatchedBmsNote.Time:F3}, Lane={bestMatchedBmsNote.Lane}");
                return HoldAttachResult.Skip;
            }

            AttachEndNote(finalNote, holdEnd);
            if (!holdStartMap.ContainsKey(fallbackSearchKey))
                completedEndKeys.Add(fallbackSearchKey);
            ModLog.Verbose($"[HoldNoteProcessor] ✓ 홀드 끝 노트 매칭 성공 (범위 검색): Time={holdEnd.Time:F3}, StartTime={bestMatchedBmsNote.Time:F3}, Duration={bestMatchedBmsNote.Duration:F3}, Diff={bestTimeDiff:F3}");
            return HoldAttachResult.Matched;
        }

        /// <summary>
        /// 같은 레인에서 끝 시각이 <paramref name="endTime"/>에 가장 가까운 시작의 번호(허용 오차 밖이면 -1). 이미 짝을 찾은 시작은 목록에서 지웁니다.
        /// </summary>
        private static int FindNearestStart(
            List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)> laneNotes,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            float endTime,
            float timeTolerance,
            out float bestTimeDiff)
        {
            int best = -1;
            bestTimeDiff = float.MaxValue;
            for (int i = laneNotes.Count - 1; i >= 0; i--)
            {
                var (key, _, bmsNote) = laneNotes[i];
                if (!holdStartMap.TryGetValue(key, out var keyList) || keyList.Count == 0 ||
                    FindStartEntryIndex(keyList, bmsNote) < 0)
                {
                    laneNotes.RemoveAt(i);
                    if (best >= 0)
                        best--; // 앞 항목을 지웠으므로 번호를 당깁니다.
                    continue;
                }

                float timeDiff = Math.Abs(bmsNote.Time + bmsNote.Duration - endTime);
                if (timeDiff < timeTolerance && timeDiff < bestTimeDiff)
                {
                    best = i;
                    bestTimeDiff = timeDiff;
                }
            }
            return best;
        }

        private static void AttachEndNote(NoteCreateData startNoteObj, BmsNote holdEnd)
        {
            NoteProcessorHelper.AddEndNoteToConnectNodeArray(
                startNoteObj,
                holdEnd,
                endDirection: NoteDirectionIndex.CENTER_MIDDLE,
                processorName: "HoldNoteProcessor");
        }

        private enum HoldAttachResult
        {
            NotMatched,
            Matched,
            Skip
        }
    }
}
