using System;
using System.Collections.Generic;
using GRC2.Builders;
using GRC2.Helpers;
using GRC2.Parsers;
using IntiCreates;
using IntiCreates.RythmGame;
using IntiCreates.RythmGame.FairyMode;
using MelonLoader;

namespace GRC2.Processors
{
    using NoteCreateData = FairyNoteEditorLoader.NoteCreateData;

    public static class FairyNoteProcessor
    {
        private const int StartLookupSampleSlack = 8;
        private const float PreferredMatchWindowSeconds = 4.0f;
        private const float MinFairyDurationSeconds = 0.005f;

        private static readonly Comparison<BmsNote> ComparePrimaryMatch = (a, b) =>
        {
            int tickCmp = a.Tick.CompareTo(b.Tick);
            if (tickCmp != 0)
                return tickCmp;
            int aRank = a.Type == NoteType.Fairy ? 0 : 1;
            int bRank = b.Type == NoteType.Fairy ? 0 : 1;
            return aRank.CompareTo(bRank);
        };

        private static readonly Comparison<BmsNote> CompareByTimeThenTick = (a, b) =>
        {
            int timeCmp = a.Time.CompareTo(b.Time);
            return timeCmp != 0 ? timeCmp : a.Tick.CompareTo(b.Tick);
        };

        public static void MatchFairyNotes(List<BmsNote> notes)
        {
            if (notes == null || notes.Count == 0) return;

            ResetFairyLinks(notes);
            RunPrimaryFairyMatch(notes);
            LogFairyMatchSummary(notes, "1차 FIFO");
        }

        public static void ReconcileFairyNotes(List<BmsNote> notes)
        {
            if (notes == null || notes.Count == 0) return;

            var fairyNotes = CollectFairyNotes(notes, out float bpm);
            if (fairyNotes.Count == 0) return;

            float timeTolerance = NoteProcessorHelper.CalculateTimeTolerance(bpm);
            int invalidated = ClearInvalidFairyLinks(fairyNotes, timeTolerance);
            int recovered = 0;
            int forced = 0;

            var groups = GroupUnmatchedFairyNotes(fairyNotes);
            foreach (var group in groups.Values)
            {
                ReconcileFairyGroup(group.Starts, group.UnmatchedEnds, timeTolerance, out int groupRecovered, out int groupForced);
                recovered += groupRecovered;
                forced += groupForced;
            }

            SafeLogMsg($"[FairyNoteProcessor] 2차 보정 완료: invalidated={invalidated}개, recovered={recovered}개, forced={forced}개, tolerance={timeTolerance:F4}s");
            LogFairyMatchSummary(notes, "2차 보정");
        }

        private static List<BmsNote> CollectFairyNotes(List<BmsNote> notes, out float bpm)
        {
            var fairyNotes = new List<BmsNote>();
            bpm = NoteProcessorHelper.DefaultBpm;
            bool foundBpm = false;

            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                if (n != null && (n.Type == NoteType.Fairy || n.Type == NoteType.FairyEnd))
                {
                    fairyNotes.Add(n);
                    if (!foundBpm && n.BaseBpm > 0f)
                    {
                        bpm = n.BaseBpm;
                        foundBpm = true;
                    }
                }
            }
            return fairyNotes;
        }

        private static Dictionary<(int Lane, bool IsLeft), (List<BmsNote> Starts, List<BmsNote> UnmatchedEnds)> GroupUnmatchedFairyNotes(
            List<BmsNote> fairyNotes)
        {
            var groups = new Dictionary<(int Lane, bool IsLeft), (List<BmsNote> Starts, List<BmsNote> UnmatchedEnds)>();
            for (int i = 0; i < fairyNotes.Count; i++)
            {
                var n = fairyNotes[i];
                var key = (n.Lane, n.IsLeft);
                if (!groups.TryGetValue(key, out var group))
                {
                    group = (new List<BmsNote>(), new List<BmsNote>());
                    groups[key] = group;
                }

                if (n.Type == NoteType.Fairy && n.EndNote == null)
                    group.Starts.Add(n);
                else if (n.Type == NoteType.FairyEnd && n.StartNote == null)
                    group.UnmatchedEnds.Add(n);
            }
            return groups;
        }

        private static void ReconcileFairyGroup(
            List<BmsNote> starts,
            List<BmsNote> unmatchedEnds,
            float timeTolerance,
            out int recovered,
            out int forced)
        {
            recovered = 0;
            forced = 0;
            if (starts.Count == 0 || unmatchedEnds.Count == 0)
                return;

            StableSort.SortInPlace(starts, CompareByTimeThenTick);
            StableSort.SortInPlace(unmatchedEnds, CompareByTimeThenTick);

            var usedEnds = new bool[unmatchedEnds.Count];
            for (int i = 0; i < starts.Count; i++)
            {
                var start = starts[i];
                int endIdx = FindBestEndCandidateIndex(start, unmatchedEnds, usedEnds, timeTolerance, PreferredMatchWindowSeconds, preferWindow: true);
                if (endIdx < 0)
                    endIdx = FindBestEndCandidateIndex(start, unmatchedEnds, usedEnds, timeTolerance, float.MaxValue, preferWindow: false);

                if (endIdx < 0) continue;

                var end = unmatchedEnds[endIdx];
                bool usedForcedMatch = !IsWithinPreferredWindow(start, end, timeTolerance, PreferredMatchWindowSeconds);
                LinkFairyPair(start, end, useTimeDuration: true);
                usedEnds[endIdx] = true;

                if (usedForcedMatch) forced++;
                else recovered++;
            }
        }
        private static void ResetFairyLinks(IEnumerable<BmsNote> notes)
        {
            foreach (var note in notes)
            {
                if (note == null) continue;
                if (note.Type != NoteType.Fairy && note.Type != NoteType.FairyEnd) continue;

                note.StartNote = null;
                note.EndNote = null;
                if (note.Type == NoteType.Fairy)
                {
                    note.Duration = 0f;
                }
            }
        }

        private static void RunPrimaryFairyMatch(List<BmsNote> notes)
        {
            var items = new List<BmsNote>();
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                if (n != null && (n.Type == NoteType.Fairy || n.Type == NoteType.FairyEnd))
                    items.Add(n);
            }
            if (items.Count == 0) return;

            StableSort.SortInPlace(items, ComparePrimaryMatch);

            var queuesByLane = new Dictionary<(int Lane, bool IsLeft), Queue<BmsNote>>();
            for (int i = 0; i < items.Count; i++)
            {
                var note = items[i];
                var key = (note.Lane, note.IsLeft);
                if (!queuesByLane.TryGetValue(key, out var openStarts))
                {
                    openStarts = new Queue<BmsNote>();
                    queuesByLane[key] = openStarts;
                }

                if (note.Type == NoteType.Fairy)
                {
                    openStarts.Enqueue(note);
                    continue;
                }

                if (openStarts.Count == 0) continue;

                // 같은 Tick에 Fairy와 FairyEnd가 공존할 때 유효한 시작 노트를 Dequeue로 버리지 않도록 Peek으로 먼저 확인합니다.
                if (note.Tick <= openStarts.Peek().Tick) continue;

                var start = openStarts.Dequeue();
                LinkFairyPair(start, note, useTimeDuration: false);
            }
        }

        private static int ClearInvalidFairyLinks(List<BmsNote> fairyNotes, float timeTolerance)
        {
            int invalidated = 0;

            for (int i = 0; i < fairyNotes.Count; i++)
            {
                var start = fairyNotes[i];
                if (start == null || start.Type != NoteType.Fairy || start.EndNote == null)
                    continue;

                var end = start.EndNote;
                if (end == null || end.Type != NoteType.FairyEnd)
                {
                    UnlinkFairyPair(start, end);
                    invalidated++;
                    continue;
                }

                if (end.StartNote != start || start.Lane != end.Lane || start.IsLeft != end.IsLeft)
                {
                    UnlinkFairyPair(start, end);
                    invalidated++;
                    continue;
                }

                float timeDelta = end.Time - start.Time;
                if (float.IsNaN(timeDelta) || float.IsInfinity(timeDelta) || timeDelta < -timeTolerance || EndsBeforeStart(start, end))
                {
                    UnlinkFairyPair(start, end);
                    invalidated++;
                    continue;
                }

                start.Duration = Math.Max(MinFairyDurationSeconds, timeDelta);
            }

            return invalidated;
        }

        private static int FindBestEndCandidateIndex(BmsNote start, List<BmsNote> unmatchedEnds, bool[] usedEnds, float timeTolerance, float windowSeconds, bool preferWindow)
        {
            if (start == null || unmatchedEnds == null || unmatchedEnds.Count == 0) return -1;

            int bestIdx = -1;
            BmsNote bestEnd = null;
            int bestNegOrder = int.MaxValue;
            float bestAbsDelta = float.MaxValue;
            float bestTick = float.MaxValue;

            for (int i = 0; i < unmatchedEnds.Count; i++)
            {
                if (usedEnds[i]) continue;
                var end = unmatchedEnds[i];
                if (end == null || end.StartNote != null || end.Lane != start.Lane || end.IsLeft != start.IsLeft)
                    continue;

                float delta = end.Time - start.Time;
                if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < -timeTolerance || EndsBeforeStart(start, end))
                    continue;
                if (preferWindow && delta > windowSeconds)
                    continue;

                int negOrder = delta < 0f ? 1 : 0;
                float absDelta = Math.Abs(delta);
                bool isBetter = bestEnd == null
                    || negOrder < bestNegOrder
                    || (negOrder == bestNegOrder && absDelta < bestAbsDelta)
                    || (negOrder == bestNegOrder && absDelta == bestAbsDelta && end.Tick < bestTick);

                if (isBetter)
                {
                    bestIdx = i;
                    bestEnd = end;
                    bestNegOrder = negOrder;
                    bestAbsDelta = absDelta;
                    bestTick = end.Tick;
                }
            }

            return bestIdx;
        }

        private static bool IsWithinPreferredWindow(BmsNote start, BmsNote end, float timeTolerance, float preferredWindow)
        {
            if (start == null || end == null) return false;
            float delta = end.Time - start.Time;
            if (float.IsNaN(delta) || float.IsInfinity(delta)) return false;
            return delta >= -timeTolerance && delta <= preferredWindow;
        }

        private static void LinkFairyPair(BmsNote start, BmsNote end, bool useTimeDuration)
        {
            if (start == null || end == null) return;

            start.EndNote = end;
            end.StartNote = start;

            if (useTimeDuration)
            {
                start.Duration = Math.Max(MinFairyDurationSeconds, end.Time - start.Time);
                return;
            }

            start.Duration = end.Tick - start.Tick;
        }

        private static void UnlinkFairyPair(BmsNote start, BmsNote end)
        {
            if (start != null)
            {
                start.EndNote = null;
                if (start.Type == NoteType.Fairy)
                {
                    start.Duration = 0f;
                }
            }

            if (end != null)
            {
                end.StartNote = null;
            }
        }

        private static void LogFairyMatchSummary(IEnumerable<BmsNote> notes, string stage)
        {
            int startCount = 0;
            int endCount = 0;
            int matchedStarts = 0;
            int matchedEnds = 0;

            foreach (var n in notes)
            {
                if (n == null) continue;
                if (n.Type == NoteType.Fairy)
                {
                    startCount++;
                    if (n.EndNote != null) matchedStarts++;
                }
                else if (n.Type == NoteType.FairyEnd)
                {
                    endCount++;
                    if (n.StartNote != null) matchedEnds++;
                }
            }

            if (startCount == 0 && endCount == 0) return;

            int unmatchedStarts = startCount - matchedStarts;
            int unmatchedEnds = endCount - matchedEnds;

            SafeLogMsg($"[FairyNoteProcessor] {stage} 요약: start={startCount}개, end={endCount}개, matchedStart={matchedStarts}개, matchedEnd={matchedEnds}개, unmatchedStart={unmatchedStarts}개, unmatchedEnd={unmatchedEnds}개");
        }

        private static void SafeLogMsg(string message)
        {
            try { MelonLogger.Msg(message); }
            catch { }
        }

        private sealed class FairyStartLookupEntry
        {
            public NoteCreateData NoteObject { get; set; }
            public BmsNote BmsNote { get; set; }
            public int Sample { get; set; }
        }

        private sealed class FairyStartLookup
        {
            public readonly Dictionary<(int Lane, bool IsLeft), List<FairyStartLookupEntry>> ByLane =
                new Dictionary<(int Lane, bool IsLeft), List<FairyStartLookupEntry>>();
            public readonly Dictionary<BmsNote, NoteCreateData> ByBmsNote =
                new Dictionary<BmsNote, NoteCreateData>();
        }

        private static FairyStartLookup BuildFairyStartLookup(
            List<NoteCreateData> noteList,
            List<BmsNote> allBmsNotes)
        {
            var lookup = new FairyStartLookup();

            foreach (var noteObj in noteList)
            {
                if (noteObj == null || noteObj.noteTypeID != NoteTypeId.Fairy) continue;

                var bmsNote = NoteCreateDataBuilder.GetBmsNoteFromNoteCreateData(noteObj, allBmsNotes);
                if (bmsNote == null || bmsNote.Type != NoteType.Fairy) continue;

                if (!lookup.ByBmsNote.ContainsKey(bmsNote))
                    lookup.ByBmsNote[bmsNote] = noteObj;

                var key = (bmsNote.Lane, bmsNote.IsLeft);
                if (!lookup.ByLane.TryGetValue(key, out var entries))
                {
                    entries = new List<FairyStartLookupEntry>();
                    lookup.ByLane[key] = entries;
                }

                entries.Add(new FairyStartLookupEntry
                {
                    NoteObject = noteObj,
                    BmsNote = bmsNote,
                    Sample = ToSampleIndex(bmsNote.Time)
                });
            }

            return lookup;
        }

        public static void ProcessFairyEndNotes(
            List<NoteCreateData> noteList,
            List<BmsNote> fairyEndNotes,
            List<BmsNote> allBmsNotes)
        {
            if (noteList == null || fairyEndNotes == null || fairyEndNotes.Count == 0 || allBmsNotes == null) return;

            ModLog.Verbose($"[FairyNoteProcessor] 페어리 끝 노트 처리 시작: {fairyEndNotes.Count}개");
            ModLog.Verbose($"[FairyNoteProcessor] noteList 개수: {noteList.Count}개");

            float bpm = NoteProcessorHelper.DefaultBpm;
            for (int i = 0; i < fairyEndNotes.Count; i++)
            {
                if (fairyEndNotes[i] != null && fairyEndNotes[i].BaseBpm > 0f)
                {
                    bpm = fairyEndNotes[i].BaseBpm;
                    break;
                }
            }
            float timeTolerance = NoteProcessorHelper.CalculateTimeTolerance(bpm);

            var startNoteMap = BuildFairyStartLookup(noteList, allBmsNotes);

            // 변환은 읽기 전용입니다(2026-12-06, 29차 감사, H5). allBmsNotes는 SceneDetector의 BMS 캐시 목록 그 자체라,
            // 예전처럼 대체 짝을 LinkFairyPair로 써 넣으면 같은 곡을 다시 변환할 때 입력이 달라졌습니다(첫 변환과 두 번째 변환의 턴 방향·검증 대상이 다름).
            // 이번 변환 안에서 대체 짝으로 쓴 시작 노트만 따로 기억합니다.
            HashSet<BmsNote> fallbackStarts = null;

            int success = 0;
            int fail = 0;

            foreach (var fairyEnd in fairyEndNotes)
            {
                if (fairyEnd == null)
                    continue;
                try
                {
                    var startBms = fairyEnd.StartNote;
                    bool usedFallback = false;
                    if (startBms == null || startBms.Duration <= 0f)
                    {
                        startBms = FindFallbackStartForEnd(fairyEnd, allBmsNotes, timeTolerance, fallbackStarts);
                        if (startBms != null)
                        {
                            if (fallbackStarts == null)
                                fallbackStarts = new HashSet<BmsNote>();
                            fallbackStarts.Add(startBms);
                            usedFallback = true;
                        }
                    }

                    if (startBms == null)
                    {
                        fail++;
                        continue;
                    }

                    NoteCreateData startNoteObj = FindStartNoteObject(startBms, startNoteMap, timeTolerance);

                    if (startNoteObj == null)
                    {
                        fail++;
                        MelonLogger.Warning($"[FairyNoteProcessor] 시작 노트 역매핑 실패: Time={startBms.Time:F3}, Lane={startBms.Lane}, IsLeft={startBms.IsLeft}");
                        continue;
                    }

                    // 파싱 때 짝지어진 시작은 NoteCreateData를 만들 때 이미 끝 노트의 턴 방향을 받았습니다. 대체 짝만 여기서 줍니다.
                    if (usedFallback)
                        NoteFieldInitializer.ApplyFairyEndTurn(startNoteObj, fairyEnd);

                    NoteProcessorHelper.AddEndNoteToConnectNodeArray(
                        startNoteObj,
                        fairyEnd,
                        endDirection: NoteDirectionIndex.CENTER_TOP,
                        processorName: "FairyNoteProcessor");

                    success++;
                }
                catch (Exception ex)
                {
                    fail++;
                    Helpers.ErrorLogger.LogWarning(ex, "[FairyNoteProcessor]", "ProcessFairyEndNotes 처리 중 오류");
                }
            }

            MelonLogger.Msg($"[FairyNoteProcessor] 페어리 끝 노트 처리 완료: 성공={success}개, 실패={fail}개");
        }

        private static NoteCreateData FindStartNoteObject(
            BmsNote startBms,
            FairyStartLookup startNoteMap,
            float timeTolerance)
        {
            if (startBms == null || startNoteMap == null) return null;

            if (startNoteMap.ByBmsNote.TryGetValue(startBms, out var exactNote))
                return exactNote;

            var key = (startBms.Lane, startBms.IsLeft);
            if (!startNoteMap.ByLane.TryGetValue(key, out var entries) || entries.Count == 0) return null;

            int targetSample = ToSampleIndex(startBms.Time);
            int maxDelta = Math.Max(StartLookupSampleSlack, ToSampleIndex(timeTolerance));

            // 성능 최적화: Where/OrderBy/ThenBy LINQ 체인 할당 제거, 단일 패스 탐색 (P29)
            NoteCreateData bestNote = null;
            int bestSampleDelta = int.MaxValue;
            float bestDurationDelta = float.MaxValue;

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                int sampleDelta = Math.Abs(entry.Sample - targetSample);
                if (sampleDelta > maxDelta)
                    continue;

                float durationDelta = Math.Abs(entry.BmsNote.Duration - startBms.Duration);
                bool isBetter = bestNote == null
                    || sampleDelta < bestSampleDelta
                    || (sampleDelta == bestSampleDelta && durationDelta < bestDurationDelta);

                if (isBetter)
                {
                    bestNote = entry.NoteObject;
                    bestSampleDelta = sampleDelta;
                    bestDurationDelta = durationDelta;
                }
            }

            return bestNote;
        }

        /// <summary>
        /// 짝 없는 페어리 끝의 대체 시작을 찾습니다. 이미 짝이 있거나(EndNote) 이번 변환에서 대체 짝으로 쓴 시작(<paramref name="usedStarts"/>)은 건너뜁니다.
        /// </summary>
        private static BmsNote FindFallbackStartForEnd(BmsNote fairyEnd, List<BmsNote> allBmsNotes, float timeTolerance, HashSet<BmsNote> usedStarts)
        {
            if (fairyEnd == null || allBmsNotes == null) return null;

            BmsNote best = null;
            float bestAbsDelta = float.MaxValue;
            for (int i = 0; i < allBmsNotes.Count; i++)
            {
                var note = allBmsNotes[i];
                if (note == null ||
                    note.Type != NoteType.Fairy ||
                    note.Lane != fairyEnd.Lane ||
                    note.IsLeft != fairyEnd.IsLeft ||
                    note.EndNote != null ||
                    (usedStarts != null && usedStarts.Contains(note)) ||
                    fairyEnd.Time < note.Time - timeTolerance ||
                    EndsBeforeStart(note, fairyEnd))
                {
                    continue;
                }

                float absDelta = Math.Abs(fairyEnd.Time - note.Time);
                if (best == null ||
                    absDelta < bestAbsDelta ||
                    (absDelta == bestAbsDelta && note.Tick < best.Tick))
                {
                    best = note;
                    bestAbsDelta = absDelta;
                }
            }

            return best;
        }

        /// <summary>
        /// 끝 노트가 게임 시각(perfectSample)으로 시작보다 이른지 봅니다(2026-12-09, 55차 감사, R31).
        /// 짝짓기는 시간 오차(<see cref="NoteProcessorHelper.CalculateTimeTolerance"/>, 최소 0.02초)만큼 이른 끝도 받아들였습니다.
        /// 같은 레인에 끝(1A/1B)이 시작(11~18)보다 1/192마디쯤 앞에 놓인 차트에서는 그 끝이 뒤의 시작과 짝이 되어,
        /// 게임에 끝 샘플이 시작 샘플보다 작은 페어리가 넘어갔습니다(퍼즈 테스트 F6가 찾음). 같은 샘플은 허용합니다.
        /// </summary>
        internal static bool EndsBeforeStart(BmsNote start, BmsNote end)
        {
            if (start == null || end == null) return false;
            return ToSampleIndex(end.Time) < ToSampleIndex(start.Time);
        }

        private static int ToSampleIndex(float timeSeconds)
        {
            return NoteSampleTime.ToSamples(timeSeconds);
        }
    }
}
