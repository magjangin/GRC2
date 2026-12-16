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
        public static void ProcessHoldEndNotes(
            List<NoteCreateData> noteList,
            List<BmsNote> holdEndNotes,
            List<BmsNote> allBmsNotes)
        {
            if (noteList == null || holdEndNotes == null || allBmsNotes == null)
                return;

            if (holdEndNotes.Count == 0 && !HasAnyHoldStart(allBmsNotes))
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

        private static bool HasAnyHoldStart(List<BmsNote> allBmsNotes)
        {
            for (int i = 0; i < allBmsNotes.Count; i++)
            {
                var n = allBmsNotes[i];
                if (n != null && n.Type == NoteType.Hold)
                    return true;
            }
            return false;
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
