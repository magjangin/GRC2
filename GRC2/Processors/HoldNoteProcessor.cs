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

    public static class HoldNoteProcessor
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

            // 같은 레인에서 02(시작)와 19(끝)을 매칭
            // 노트 채널만 필터링 (11, 12, 14, 15, 16, 18)
            var holdStarts = new List<BmsNote>();
            var holdEndsByLane = new Dictionary<(int Lane, bool IsLeft), List<BmsNote>>();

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

            if (holdStarts.Count == 0 || holdEndsByLane.Count == 0)
                return;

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
                SafeLogWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵: Time={matched.BmsNote.Time:F3}, Lane={matched.BmsNote.Lane}");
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
                SafeLogWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵: Time={holdStart.BmsNote.Time:F3}, Lane={holdStart.BmsNote.Lane}");
                return HoldAttachResult.Skip;
            }

            var timeDiff = Math.Abs(holdStart.BmsNote.Time + holdStart.BmsNote.Duration - holdEnd.Time);
            if (timeDiff >= timeTolerance)
            {
                SafeLogWarning($"[HoldNoteProcessor] 홀드 끝 노트 시간 불일치: Expected={holdStart.BmsNote.Time + holdStart.BmsNote.Duration:F3}, Actual={holdEnd.Time:F3}, Diff={timeDiff:F3}");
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

            HoldEndKey bestMatchKey = default;
            bool hasBestMatchKey = false;
            BmsNote bestMatchedBmsNote = null;
            int bestLaneEntryIndex = -1;
            float bestTimeDiff = float.MaxValue;

            for (int i = laneNotes.Count - 1; i >= 0; i--)
            {
                var (key, _, bmsNote) = laneNotes[i];
                if (!holdStartMap.TryGetValue(key, out var keyList) || keyList.Count == 0 ||
                    FindStartEntryIndex(keyList, bmsNote) < 0)
                {
                    laneNotes.RemoveAt(i);
                    continue;
                }

                var expectedEndTime = bmsNote.Time + bmsNote.Duration;
                var timeDiff = Math.Abs(expectedEndTime - holdEnd.Time);
                if (timeDiff < timeTolerance && timeDiff < bestTimeDiff)
                {
                    bestMatchKey = key;
                    hasBestMatchKey = true;
                    bestMatchedBmsNote = bmsNote;
                    bestLaneEntryIndex = i;
                    bestTimeDiff = timeDiff;
                }
            }

            if (bestMatchedBmsNote == null || !hasBestMatchKey || !holdStartMap.TryGetValue(bestMatchKey, out var bestList) || bestList.Count == 0)
                return HoldAttachResult.NotMatched;

            var idx = FindStartEntryIndex(bestList, bestMatchedBmsNote);
            if (idx < 0)
                return HoldAttachResult.NotMatched;

            var pair = bestList[idx];
            NoteCreateData finalNote = pair.Note;
            bestList.RemoveAt(idx);
            if (bestList.Count == 0)
            {
                holdStartMap.Remove(bestMatchKey);
                completedEndKeys.Add(bestMatchKey);
            }
            if (bestLaneEntryIndex >= 0 && bestLaneEntryIndex < laneNotes.Count &&
                ReferenceEquals(laneNotes[bestLaneEntryIndex].BmsNote, bestMatchedBmsNote))
            {
                laneNotes.RemoveAt(bestLaneEntryIndex);
            }
            if (finalNote == null)
            {
                SafeLogWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵(범위검색): Time={bestMatchedBmsNote.Time:F3}, Lane={bestMatchedBmsNote.Lane}");
                return HoldAttachResult.Skip;
            }

            AttachEndNote(finalNote, holdEnd);
            if (!holdStartMap.ContainsKey(fallbackSearchKey))
                completedEndKeys.Add(fallbackSearchKey);
            ModLog.Verbose($"[HoldNoteProcessor] ✓ 홀드 끝 노트 매칭 성공 (범위 검색): Time={holdEnd.Time:F3}, StartTime={bestMatchedBmsNote.Time:F3}, Duration={bestMatchedBmsNote.Duration:F3}, Diff={bestTimeDiff:F3}");
            return HoldAttachResult.Matched;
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

        public static void ProcessHoldEndNotes(
            List<NoteCreateData> noteList,
            List<BmsNote> holdEndNotes,
            List<BmsNote> allBmsNotes)
        {
            if (noteList == null || holdEndNotes == null || allBmsNotes == null)
                return;

            ModLog.Verbose($"[HoldNoteProcessor] 홀드 끝 노트 처리 시작: {holdEndNotes.Count}개");
            ModLog.Verbose($"[HoldNoteProcessor] noteList 개수: {noteList.Count}개");

            var noteListBySample = BuildNoteListBySample(noteList);
            var holdStartMap = BuildHoldStartMap(
                noteListBySample,
                allBmsNotes,
                out int matchedCount,
                out int unmatchedCount);

            int totalStartCount = CountHoldStarts(holdStartMap);
            ModLog.Verbose($"[HoldNoteProcessor] 홀드 시작 노트 맵 생성 완료: {totalStartCount}개 (키 {holdStartMap.Count}개, noteList 매칭: {matchedCount}개, 매칭 실패: {unmatchedCount}개)");

            float baseBpm = NoteProcessorHelper.DefaultBpm;
            for (int i = 0; i < holdEndNotes.Count; i++)
            {
                if (holdEndNotes[i] != null && holdEndNotes[i].BaseBpm > 0f)
                {
                    baseBpm = holdEndNotes[i].BaseBpm;
                    break;
                }
            }
            float timeTolerance = NoteProcessorHelper.CalculateTimeTolerance(baseBpm);
            ModLog.Verbose($"[HoldNoteProcessor] BPM: {baseBpm}, 시간 오차 허용 범위: {timeTolerance:F4}초");

            var holdStartByLane = BuildHoldStartByLane(holdStartMap);
            var completedEndKeys = new HashSet<HoldEndKey>();
            int successCount = 0;
            int failCount = 0;

            foreach (var holdEnd in holdEndNotes)
            {
                if (holdEnd == null)
                    continue;

                HoldAttachResult attachResult = AttachHoldEnd(
                    holdEnd,
                    holdStartMap,
                    holdStartByLane,
                    completedEndKeys,
                    timeTolerance);

                if (attachResult == HoldAttachResult.Skip)
                    continue;

                if (attachResult == HoldAttachResult.NotMatched)
                {
                    failCount++;
                    LogHoldEndMatchFailure(holdEnd, allBmsNotes, holdStartMap);
                }
                else
                {
                    successCount++;
                }
            }

            SafeLogMsg($"[HoldNoteProcessor] 홀드 끝 노트 매칭 완료: 성공={successCount}개, 실패={failCount}개");
            LogRemainingHoldStarts(holdStartMap);
        }

        private static void LogHoldEndMatchFailure(BmsNote holdEnd, List<BmsNote> allBmsNotes, Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap)
        {
            SafeLogWarning($"[HoldNoteProcessor] 홀드 끝 노트 매칭 실패: Lane={holdEnd.Lane}, IsLeft={holdEnd.IsLeft}, Time={holdEnd.Time:F3}");

            var matchingStarts = new List<BmsNote>();
            for (int i = 0; i < allBmsNotes.Count; i++)
            {
                var n = allBmsNotes[i];
                if (n != null &&
                    n.Type == NoteType.Hold &&
                    n.Lane == holdEnd.Lane &&
                    n.IsLeft == holdEnd.IsLeft &&
                    n.Duration > 0)
                {
                    matchingStarts.Add(n);
                }
            }

            SafeLogWarning($"[HoldNoteProcessor] allBmsNotes에서 찾은 홀드 시작 노트: {matchingStarts.Count}개");
            foreach (var start in matchingStarts)
            {
                var expectedEndTime = start.Time + start.Duration;
                var timeDiff = Math.Abs(expectedEndTime - holdEnd.Time);
                SafeLogWarning($"[HoldNoteProcessor]   - Time={start.Time:F3}, Duration={start.Duration:F3}, ExpectedEnd={expectedEndTime:F3}, Diff={timeDiff:F3}");
            }

            SafeLogWarning($"[HoldNoteProcessor] holdStartMap에 있는 홀드 시작 노트:");
            bool foundInMap = false;
            foreach (var kvp in holdStartMap)
            {
                foreach (var (noteObj, bmsNote) in kvp.Value)
                {
                    if (bmsNote.Lane == holdEnd.Lane && bmsNote.IsLeft == holdEnd.IsLeft)
                    {
                        foundInMap = true;
                        var expectedEndTime = bmsNote.Time + bmsNote.Duration;
                        var timeDiff = Math.Abs(expectedEndTime - holdEnd.Time);
                        SafeLogWarning($"[HoldNoteProcessor]   - Time={bmsNote.Time:F3}, Duration={bmsNote.Duration:F3}, ExpectedEnd={expectedEndTime:F3}, Diff={timeDiff:F3}");
                    }
                }
            }
            if (!foundInMap)
                SafeLogWarning("[HoldNoteProcessor]   (해당 레인의 홀드 시작 노트가 holdStartMap에 없습니다)");
        }

        private static int CountHoldStarts(Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap)
        {
            if (holdStartMap == null || holdStartMap.Count == 0) return 0;
            int count = 0;
            foreach (var list in holdStartMap.Values)
            {
                if (list != null) count += list.Count;
            }
            return count;
        }

        private static void LogRemainingHoldStarts(Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap)
        {
            var remainingStartCount = CountHoldStarts(holdStartMap);
            if (remainingStartCount <= 0)
                return;

            SafeLogError($"[HoldNoteProcessor] ⚠️ 경고: 홀드 끝 노트가 매칭되지 않은 홀드 시작 노트 {remainingStartCount}개가 있습니다.");
            SafeLogError($"[HoldNoteProcessor] 이는 BmsNoteConverter에서 이미 체크되었지만, 매칭 과정에서 문제가 발생했을 수 있습니다.");
            foreach (var list in holdStartMap.Values)
            {
                foreach (var (noteObj, holdStartBms) in list)
                {
                    SafeLogError($"[HoldNoteProcessor]   홀드 시작: Time={holdStartBms.Time:F3}초, Lane={holdStartBms.Lane}, IsLeft={holdStartBms.IsLeft}, Duration={holdStartBms.Duration:F3}초");
                }
            }
        }

        private static Dictionary<int, List<NoteCreateData>> BuildNoteListBySample(List<NoteCreateData> noteList)
        {
            var noteListBySample = new Dictionary<int, List<NoteCreateData>>();

            for (int i = 0; i < noteList.Count; i++)
            {
                var noteObj = noteList[i];
                if (noteObj == null || !IsHoldNoteCreateData(noteObj))
                    continue;

                int sampleValue = noteObj.perfectSample;
                if (!noteListBySample.TryGetValue(sampleValue, out var list))
                {
                    list = new List<NoteCreateData>(1);
                    noteListBySample[sampleValue] = list;
                }
                list.Add(noteObj);
            }

            ModLog.Verbose($"[HoldNoteProcessor] noteList 인덱싱 완료: {noteListBySample.Count}개 샘플 값");
            return noteListBySample;
        }

        private static Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> BuildHoldStartMap(
            Dictionary<int, List<NoteCreateData>> noteListBySample,
            List<BmsNote> allBmsNotes,
            out int matchedCount,
            out int unmatchedCount)
        {
            var holdStartMap = new Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>>(
                allBmsNotes != null ? Math.Min(allBmsNotes.Count, 256) : 0);
            matchedCount = 0;
            unmatchedCount = 0;

            if (allBmsNotes == null) return holdStartMap;

            var claimedStartNotes = new HashSet<NoteCreateData>();
            for (int i = 0; i < allBmsNotes.Count; i++)
            {
                var holdStartBms = allBmsNotes[i];
                if (holdStartBms == null || holdStartBms.Type != NoteType.Hold || holdStartBms.Duration <= 0)
                    continue;

                NoteCreateData matchedNote = FindMatchingHoldStartNote(noteListBySample, holdStartBms, claimedStartNotes);
                if (matchedNote == null)
                {
                    unmatchedCount++;
                    SafeLogWarning($"[HoldNoteProcessor] noteList에 없는 홀드 시작 스킵: Time={holdStartBms.Time:F3}, Lane={holdStartBms.Lane}");
                    continue;
                }

                matchedCount++;
                var endSample = ToSampleIndex(holdStartBms.Time + holdStartBms.Duration);
                var key = BuildEndKey(holdStartBms.Lane, holdStartBms.IsLeft, endSample);
                AddHoldStart(holdStartMap, key, matchedNote, holdStartBms);
            }

            return holdStartMap;
        }

        private static NoteCreateData FindMatchingHoldStartNote(
            Dictionary<int, List<NoteCreateData>> noteListBySample,
            BmsNote holdStartBms,
            HashSet<NoteCreateData> claimedStartNotes)
        {
            var expectedPerfectSample = ToSampleIndex(holdStartBms.Time);

            for (int i = 0; i < HoldStartSampleSearchOffsets.Length; i++)
            {
                int searchSample = expectedPerfectSample + HoldStartSampleSearchOffsets[i];
                if (!noteListBySample.TryGetValue(searchSample, out var candidates))
                    continue;

                for (int c = 0; c < candidates.Count; c++)
                {
                    var noteObj = candidates[c];
                    if (!IsHoldNoteCreateData(noteObj) || claimedStartNotes.Contains(noteObj))
                        continue;

                    if (MatchesHoldLane(noteObj, holdStartBms))
                    {
                        claimedStartNotes.Add(noteObj);
                        return noteObj;
                    }
                }
            }

            return null;
        }

        private static bool IsHoldNoteCreateData(NoteCreateData noteObj)
        {
            return noteObj.noteTypeID == NoteTypeId.Hold || noteObj.noteTypeID == NoteTypeId.Hold_Middle;
        }

        private static bool MatchesHoldLane(NoteCreateData noteObj, BmsNote holdStartBms)
        {
            return noteObj.laneLeftRightID == EnumValueHelper.GetLaneLeftRight(holdStartBms.IsLeft) &&
                noteObj.subLaneID == EnumValueHelper.GetSubLaneType(holdStartBms.Lane);
        }

        private static Dictionary<(int Lane, bool IsLeft), List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)>> BuildHoldStartByLane(
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap)
        {
            var holdStartByLane = new Dictionary<(int Lane, bool IsLeft), List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)>>();
            foreach (var kvp in holdStartMap)
            {
                foreach (var (noteObj, bmsNote) in kvp.Value)
                {
                    var laneKey = (bmsNote.Lane, bmsNote.IsLeft);
                    if (!holdStartByLane.TryGetValue(laneKey, out var laneList))
                    {
                        laneList = new List<(HoldEndKey, NoteCreateData, BmsNote)>();
                        holdStartByLane[laneKey] = laneList;
                    }
                    laneList.Add((kvp.Key, noteObj, bmsNote));
                }
            }

            return holdStartByLane;
        }

        private static void AddHoldStart(Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap, HoldEndKey key, NoteCreateData noteObj, BmsNote bmsNote)
        {
            if (!holdStartMap.TryGetValue(key, out var list))
            {
                list = new List<(NoteCreateData, BmsNote)>(1);
                holdStartMap[key] = list;
            }
            list.Add((noteObj, bmsNote));
        }

        private static void SafeLogMsg(string message)
        {
            try { MelonLogger.Msg(message); }
            catch { }
        }

        private static void SafeLogWarning(string message)
        {
            try { MelonLogger.Warning(message); }
            catch { }
        }

        private static void SafeLogError(string message)
        {
            try { MelonLogger.Error(message); }
            catch { }
        }
    }
}
