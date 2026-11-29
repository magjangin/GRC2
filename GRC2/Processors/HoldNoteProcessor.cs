using System;
using System.Collections.Generic;
using System.Linq;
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
                StableSort.SortInPlace(laneEnds, (a, b) => a.Tick.CompareTo(b.Tick));

            StableSort.SortInPlace(holdStarts, (a, b) => a.Tick.CompareTo(b.Tick));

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
            Dictionary<HoldEndKey, NoteCreateData> processedHoldStartsByEndKey,
            float timeTolerance)
        {
            if (holdEnd.StartNote != null)
            {
                AttachExplicitStartReference(holdEnd, holdStartMap, processedHoldStartsByEndKey);
                return HoldAttachResult.Matched;
            }

            var fallbackSearchKey = BuildEndKey(holdEnd.Lane, holdEnd.IsLeft, ToSampleIndex(holdEnd.Time));
            if (processedHoldStartsByEndKey.TryGetValue(fallbackSearchKey, out _))
                return HoldAttachResult.Matched;

            ModLog.Verbose($"[HoldNoteProcessor] 홀드 끝 노트 매칭 시도: Lane={holdEnd.Lane}, IsLeft={holdEnd.IsLeft}, Time={holdEnd.Time:F3}, SearchKey={fallbackSearchKey}");

            HoldAttachResult attachResult = TryAttachExactFallback(holdEnd, fallbackSearchKey, holdStartMap, processedHoldStartsByEndKey, timeTolerance);
            if (attachResult == HoldAttachResult.NotMatched)
            {
                attachResult = TryAttachNearestFallback(holdEnd, fallbackSearchKey, holdStartMap, holdStartByLane, processedHoldStartsByEndKey, timeTolerance);
            }

            return attachResult;
        }

        private static void AttachExplicitStartReference(
            BmsNote holdEnd,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            Dictionary<HoldEndKey, NoteCreateData> processedHoldStartsByEndKey)
        {
            var holdStartBms = holdEnd.StartNote;
            var endSample = ToSampleIndex(holdStartBms.Time + holdStartBms.Duration);
            var mapKey = BuildEndKey(holdStartBms.Lane, holdStartBms.IsLeft, endSample);

            if (holdStartMap.TryGetValue(mapKey, out var list))
            {
                foreach (var (startNoteObj, bmsNote) in list)
                {
                    if (startNoteObj == null)
                    {
                        MelonLogger.Warning($"[HoldNoteProcessor] noteList에 없는 홀드 시작(고아 로직 없음) 스킵: Time={bmsNote.Time:F3}, Lane={bmsNote.Lane}");
                        continue;
                    }
                    AttachEndNote(startNoteObj, holdEnd);
                }
                holdStartMap.Remove(mapKey);
            }

            processedHoldStartsByEndKey[mapKey] = null;
        }

        private static HoldAttachResult TryAttachExactFallback(
            BmsNote holdEnd,
            HoldEndKey fallbackSearchKey,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            Dictionary<HoldEndKey, NoteCreateData> processedHoldStartsByEndKey,
            float timeTolerance)
        {
            if (!holdStartMap.TryGetValue(fallbackSearchKey, out var fallbackList) || fallbackList.Count == 0)
            {
                ModLog.Verbose($"[HoldNoteProcessor] 홀드 끝 노트 키 매칭 실패: SearchKey={fallbackSearchKey} (holdStartMap에 없음)");
                return HoldAttachResult.NotMatched;
            }

            var holdStart = fallbackList[0];
            fallbackList.RemoveAt(0);
            if (fallbackList.Count == 0) holdStartMap.Remove(fallbackSearchKey);
            if (holdStart.Note == null)
            {
                MelonLogger.Warning($"[HoldNoteProcessor] noteList에 없는 홀드 시작(고아 로직 없음) 스킵: Time={holdStart.BmsNote.Time:F3}, Lane={holdStart.BmsNote.Lane}");
                AddHoldStartAtFront(holdStartMap, fallbackSearchKey, null, holdStart.BmsNote);
                return HoldAttachResult.Skip;
            }

            var timeDiff = Math.Abs(holdStart.BmsNote.Time + holdStart.BmsNote.Duration - holdEnd.Time);
            if (timeDiff >= timeTolerance)
            {
                MelonLogger.Warning($"[HoldNoteProcessor] 홀드 끝 노트 시간 불일치: Expected={holdStart.BmsNote.Time + holdStart.BmsNote.Duration:F3}, Actual={holdEnd.Time:F3}, Diff={timeDiff:F3}");
                AddHoldStartAtFront(holdStartMap, fallbackSearchKey, holdStart.Note, holdStart.BmsNote);
                return HoldAttachResult.NotMatched;
            }

            AttachEndNote(holdStart.Note, holdEnd);
            processedHoldStartsByEndKey[fallbackSearchKey] = holdStart.Note;
            ModLog.Verbose($"[HoldNoteProcessor] ✓ 홀드 끝 노트 매칭 성공: Time={holdEnd.Time:F3}, StartTime={holdStart.BmsNote.Time:F3}, Duration={holdStart.BmsNote.Duration:F3}");
            return HoldAttachResult.Matched;
        }

        private static HoldAttachResult TryAttachNearestFallback(
            BmsNote holdEnd,
            HoldEndKey fallbackSearchKey,
            Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap,
            Dictionary<(int Lane, bool IsLeft), List<(HoldEndKey Key, NoteCreateData Note, BmsNote BmsNote)>> holdStartByLane,
            Dictionary<HoldEndKey, NoteCreateData> processedHoldStartsByEndKey,
            float timeTolerance)
        {
            var laneKey = (holdEnd.Lane, holdEnd.IsLeft);
            if (!holdStartByLane.TryGetValue(laneKey, out var laneNotes))
                return HoldAttachResult.NotMatched;

            HoldEndKey bestMatchKey = default;
            bool hasBestMatchKey = false;
            (NoteCreateData Note, BmsNote BmsNote)? bestMatch = null;
            float bestTimeDiff = float.MaxValue;

            foreach (var (key, noteObj, bmsNote) in laneNotes)
            {
                if (!holdStartMap.TryGetValue(key, out var keyList) || keyList.Count == 0) continue;
                var expectedEndTime = bmsNote.Time + bmsNote.Duration;
                var timeDiff = Math.Abs(expectedEndTime - holdEnd.Time);
                if (timeDiff < timeTolerance && timeDiff < bestTimeDiff)
                {
                    bestMatchKey = key;
                    hasBestMatchKey = true;
                    bestMatch = (noteObj, bmsNote);
                    bestTimeDiff = timeDiff;
                }
            }

            if (!bestMatch.HasValue || !hasBestMatchKey || !holdStartMap.TryGetValue(bestMatchKey, out var bestList) || bestList.Count == 0)
                return HoldAttachResult.NotMatched;

            var (_, matchedBmsNote) = bestMatch.Value;
            var idx = bestList.FindIndex(p => p.BmsNote == matchedBmsNote);
            if (idx < 0) idx = 0;
            var pair = bestList[idx];
            bestList.RemoveAt(idx);
            if (bestList.Count == 0) holdStartMap.Remove(bestMatchKey);

            NoteCreateData finalNote = pair.Note;
            if (finalNote == null)
            {
                MelonLogger.Warning($"[HoldNoteProcessor] noteList에 없는 홀드 시작(고아 로직 없음) 스킵(범위검색): Time={matchedBmsNote.Time:F3}, Lane={matchedBmsNote.Lane}");
                AddHoldStart(holdStartMap, bestMatchKey, null, matchedBmsNote);
                return HoldAttachResult.Skip;
            }

            AttachEndNote(finalNote, holdEnd);
            processedHoldStartsByEndKey[bestMatchKey] = finalNote;
            processedHoldStartsByEndKey[fallbackSearchKey] = finalNote;
            ModLog.Verbose($"[HoldNoteProcessor] ✓ 홀드 끝 노트 매칭 성공 (범위 검색): Time={holdEnd.Time:F3}, StartTime={matchedBmsNote.Time:F3}, Duration={matchedBmsNote.Duration:F3}, Diff={bestTimeDiff:F3}");
            return HoldAttachResult.Matched;
        }

        private static void AttachEndNote(NoteCreateData startNoteObj, BmsNote holdEnd)
        {
            NoteProcessorHelper.AddEndNoteToConnectNodeArray(
                startNoteObj,
                holdEnd,
                endDirection: NoteDirectionIndex.CENTER_MIDDLE,
                processorName: "HoldNoteProcessor",
                copyTurnDirection: false);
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
            var processedHoldStartsByEndKey = new Dictionary<HoldEndKey, NoteCreateData>();
            int successCount = 0;
            int failCount = 0;

            foreach (var holdEnd in holdEndNotes)
            {
                HoldAttachResult attachResult = AttachHoldEnd(
                    holdEnd,
                    holdStartMap,
                    holdStartByLane,
                    processedHoldStartsByEndKey,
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

            MelonLogger.Msg($"[HoldNoteProcessor] 홀드 끝 노트 매칭 완료: 성공={successCount}개, 실패={failCount}개");
            LogRemainingHoldStarts(holdStartMap);
        }

        private static void LogHoldEndMatchFailure(BmsNote holdEnd, List<BmsNote> allBmsNotes, Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap)
        {
            MelonLogger.Warning($"[HoldNoteProcessor] 홀드 끝 노트 매칭 실패: Lane={holdEnd.Lane}, IsLeft={holdEnd.IsLeft}, Time={holdEnd.Time:F3}");

            var matchingStarts = allBmsNotes.Where(n =>
                n.Type == NoteType.Hold &&
                n.Lane == holdEnd.Lane &&
                n.IsLeft == holdEnd.IsLeft &&
                n.Duration > 0).ToList();

            MelonLogger.Warning($"[HoldNoteProcessor] allBmsNotes에서 찾은 홀드 시작 노트: {matchingStarts.Count}개");
            foreach (var start in matchingStarts)
            {
                var expectedEndTime = start.Time + start.Duration;
                var timeDiff = Math.Abs(expectedEndTime - holdEnd.Time);
                MelonLogger.Warning($"[HoldNoteProcessor]   - Time={start.Time:F3}, Duration={start.Duration:F3}, ExpectedEnd={expectedEndTime:F3}, Diff={timeDiff:F3}");
            }

            MelonLogger.Warning($"[HoldNoteProcessor] holdStartMap에 있는 홀드 시작 노트:");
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
                        MelonLogger.Warning($"[HoldNoteProcessor]   - Time={bmsNote.Time:F3}, Duration={bmsNote.Duration:F3}, ExpectedEnd={expectedEndTime:F3}, Diff={timeDiff:F3}");
                    }
                }
            }
            if (!foundInMap)
                MelonLogger.Warning("[HoldNoteProcessor]   (해당 레인의 홀드 시작 노트가 holdStartMap에 없습니다)");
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

            MelonLogger.Error($"[HoldNoteProcessor] ⚠️ 경고: 홀드 끝 노트가 매칭되지 않은 홀드 시작 노트 {remainingStartCount}개가 있습니다.");
            MelonLogger.Error($"[HoldNoteProcessor] 이는 BmsNoteConverter에서 이미 체크되었지만, 매칭 과정에서 문제가 발생했을 수 있습니다.");
            foreach (var list in holdStartMap.Values)
            {
                foreach (var (noteObj, holdStartBms) in list)
                {
                    MelonLogger.Error($"[HoldNoteProcessor]   홀드 시작: Time={holdStartBms.Time:F3}초, Lane={holdStartBms.Lane}, IsLeft={holdStartBms.IsLeft}, Duration={holdStartBms.Duration:F3}초");
                }
            }
        }

        private static Dictionary<int, List<NoteCreateData>> BuildNoteListBySample(List<NoteCreateData> noteList)
        {
            var noteListBySample = new Dictionary<int, List<NoteCreateData>>();

            for (int i = 0; i < noteList.Count; i++)
            {
                var noteObj = noteList[i];
                if (noteObj == null)
                    continue;

                int sampleValue = noteObj.perfectSample;
                if (!noteListBySample.TryGetValue(sampleValue, out var list))
                {
                    list = new List<NoteCreateData>();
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
            var holdStartMap = new Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>>();
            matchedCount = 0;
            unmatchedCount = 0;

            if (allBmsNotes == null) return holdStartMap;

            for (int i = 0; i < allBmsNotes.Count; i++)
            {
                var holdStartBms = allBmsNotes[i];
                if (holdStartBms == null || holdStartBms.Type != NoteType.Hold || holdStartBms.Duration <= 0)
                    continue;

                var endSample = ToSampleIndex(holdStartBms.Time + holdStartBms.Duration);
                var key = BuildEndKey(holdStartBms.Lane, holdStartBms.IsLeft, endSample);
                NoteCreateData matchedNote = FindMatchingHoldStartNote(noteListBySample, holdStartBms);

                if (matchedNote != null)
                    matchedCount++;
                else
                    unmatchedCount++;

                AddHoldStart(holdStartMap, key, matchedNote, holdStartBms);
            }

            return holdStartMap;
        }

        private static NoteCreateData FindMatchingHoldStartNote(
            Dictionary<int, List<NoteCreateData>> noteListBySample,
            BmsNote holdStartBms)
        {
            var expectedPerfectSample = ToSampleIndex(holdStartBms.Time);

            for (int offset = -2; offset <= 2; offset++)
            {
                int searchSample = expectedPerfectSample + offset;
                if (!noteListBySample.TryGetValue(searchSample, out var candidates))
                    continue;

                foreach (var noteObj in candidates)
                {
                    if (!IsHoldNoteCreateData(noteObj))
                        continue;

                    if (MatchesHoldLane(noteObj, holdStartBms))
                        return noteObj;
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
                    if (!holdStartByLane.ContainsKey(laneKey))
                        holdStartByLane[laneKey] = new List<(HoldEndKey, NoteCreateData, BmsNote)>();
                    holdStartByLane[laneKey].Add((kvp.Key, noteObj, bmsNote));
                }
            }

            return holdStartByLane;
        }

        private static void AddHoldStart(Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap, HoldEndKey key, NoteCreateData noteObj, BmsNote bmsNote)
        {
            if (!holdStartMap.ContainsKey(key))
                holdStartMap[key] = new List<(NoteCreateData, BmsNote)>();
            holdStartMap[key].Add((noteObj, bmsNote));
        }

        private static void AddHoldStartAtFront(Dictionary<HoldEndKey, List<(NoteCreateData Note, BmsNote BmsNote)>> holdStartMap, HoldEndKey key, NoteCreateData noteObj, BmsNote bmsNote)
        {
            if (!holdStartMap.ContainsKey(key))
                holdStartMap[key] = new List<(NoteCreateData, BmsNote)>();
            holdStartMap[key].Insert(0, (noteObj, bmsNote));
        }
    }
}
