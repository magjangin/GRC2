using System;
using System.Collections.Generic;
using System.Linq;
using GRC2.Builders;
using GRC2.Helpers;
using GRC2.Parsers;
using IntiCreates;
using IntiCreates.RythmGame;
using MelonLoader;

namespace GRC2.Processors
{
    using NoteCreateData = FairyNoteEditorLoader.NoteCreateData;

    public static class FairyNoteProcessor
    {
        private const int StartLookupSampleSlack = 8;
        private const float PreferredMatchWindowSeconds = 4.0f;
        private const float MinFairyDurationSeconds = 0.005f;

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

            var fairyNotes = notes
                .Where(n => n != null && (n.Type == NoteType.Fairy || n.Type == NoteType.FairyEnd))
                .ToList();
            if (fairyNotes.Count == 0) return;

            float bpm = fairyNotes.FirstOrDefault(n => n.BaseBpm > 0f)?.BaseBpm ?? NoteProcessorHelper.DefaultBpm;
            float timeTolerance = NoteProcessorHelper.CalculateTimeTolerance(bpm);

            int invalidated = ClearInvalidFairyLinks(fairyNotes, timeTolerance);
            int recovered = 0;
            int forced = 0;

            foreach (var group in fairyNotes.GroupBy(n => (n.Lane, n.IsLeft)))
            {
                var starts = group
                    .Where(n => n.Type == NoteType.Fairy)
                    .OrderBy(n => n.Time)
                    .ThenBy(n => n.Tick)
                    .ToList();
                var ends = group
                    .Where(n => n.Type == NoteType.FairyEnd)
                    .OrderBy(n => n.Time)
                    .ThenBy(n => n.Tick)
                    .ToList();

                var unmatchedEnds = ends.Where(n => n.StartNote == null).ToList();
                if (unmatchedEnds.Count == 0) continue;

                var usedEnds = new bool[unmatchedEnds.Count];
                foreach (var start in starts.Where(n => n.EndNote == null))
                {
                    int endIdx = FindBestEndCandidateIndex(start, unmatchedEnds, usedEnds, timeTolerance, PreferredMatchWindowSeconds, preferWindow: true);
                    if (endIdx < 0)
                        endIdx = FindBestEndCandidateIndex(start, unmatchedEnds, usedEnds, timeTolerance, float.MaxValue, preferWindow: false);

                    if (endIdx < 0) continue;

                    var end = unmatchedEnds[endIdx];
                    bool usedForcedMatch = !IsWithinPreferredWindow(start, end, timeTolerance, PreferredMatchWindowSeconds);
                    LinkFairyPair(start, end, useTimeDuration: true, timeTolerance);
                    usedEnds[endIdx] = true;

                    if (usedForcedMatch) forced++;
                    else recovered++;
                }
            }

            SafeLogMsg($"[FairyNoteProcessor] 2차 보정 완료: invalidated={invalidated}개, recovered={recovered}개, forced={forced}개, tolerance={timeTolerance:F4}s");
            LogFairyMatchSummary(notes, "2차 보정");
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
            var items = notes
                .Where(n => n != null && (n.Type == NoteType.Fairy || n.Type == NoteType.FairyEnd))
                .OrderBy(n => n.Tick)
                .ThenByDescending(n => n.Type == NoteType.Fairy)
                .ToList();

            foreach (var group in items.GroupBy(n => (n.Lane, n.IsLeft)))
            {
                var openStarts = new Queue<BmsNote>();

                foreach (var note in group)
                {
                    if (note.Type == NoteType.Fairy)
                    {
                        openStarts.Enqueue(note);
                        continue;
                    }

                    if (openStarts.Count == 0) continue;

                    // 같은 Tick에 Fairy와 FairyEnd가 공존할 때 유효한 시작 노트를 Dequeue로 버리지 않도록 Peek으로 먼저 확인합니다.
                    if (note.Tick <= openStarts.Peek().Tick) continue;

                    var start = openStarts.Dequeue();
                    LinkFairyPair(start, note, useTimeDuration: false, timeTolerance: 0f);
                }
            }
        }

        private static int ClearInvalidFairyLinks(IEnumerable<BmsNote> fairyNotes, float timeTolerance)
        {
            int invalidated = 0;

            foreach (var start in fairyNotes.Where(n => n.Type == NoteType.Fairy && n.EndNote != null).ToList())
            {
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
                if (timeDelta < -timeTolerance)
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
                if (delta < -timeTolerance)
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
            return delta >= -timeTolerance && delta <= preferredWindow;
        }

        private static void LinkFairyPair(BmsNote start, BmsNote end, bool useTimeDuration, float timeTolerance)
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
                if (noteObj == null) continue;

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
            if (noteList == null || fairyEndNotes == null || allBmsNotes == null) return;

            ModLog.Verbose($"[FairyNoteProcessor] 페어리 끝 노트 처리 시작: {fairyEndNotes.Count}개");
            ModLog.Verbose($"[FairyNoteProcessor] noteList 개수: {noteList.Count}개");

            float bpm = fairyEndNotes.FirstOrDefault(n => n?.BaseBpm > 0f)?.BaseBpm ?? NoteProcessorHelper.DefaultBpm;
            float timeTolerance = NoteProcessorHelper.CalculateTimeTolerance(bpm);

            var startNoteMap = BuildFairyStartLookup(noteList, allBmsNotes);

            int success = 0;
            int fail = 0;

            foreach (var fairyEnd in fairyEndNotes)
            {
                try
                {
                    var startBms = fairyEnd?.StartNote;
                    if (startBms == null || startBms.Duration <= 0f)
                    {
                        startBms = FindFallbackStartForEnd(fairyEnd, allBmsNotes, timeTolerance);
                        if (startBms != null)
                        {
                            LinkFairyPair(startBms, fairyEnd, useTimeDuration: true, timeTolerance);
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

                    NoteProcessorHelper.AddEndNoteToConnectNodeArray(
                        startNoteObj,
                        fairyEnd,
                        endDirection: NoteDirectionIndex.CENTER_TOP,
                        processorName: "FairyNoteProcessor",
                        copyTurnDirection: true);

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

        private static BmsNote FindFallbackStartForEnd(BmsNote fairyEnd, List<BmsNote> allBmsNotes, float timeTolerance)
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
                    fairyEnd.Time < note.Time - timeTolerance)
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

        private static int ToSampleIndex(float timeSeconds)
        {
            return NoteSampleTime.ToSamples(timeSeconds);
        }
    }
}
