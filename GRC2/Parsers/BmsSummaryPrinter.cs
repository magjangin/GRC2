using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 파싱 결과 요약 출력
    /// </summary>
    public static class BmsSummaryPrinter
    {
        internal sealed class NoteSummaryCounts
        {
            public int TotalNotes;
            public int TouchNotes;
            public int HoldNotes;
            public int HoldEndNotes;
            public int FlickNotes;
            public int FairyNotes;
            public int FairyEndNotes;
            public readonly List<BmsNote> HoldStarts = new List<BmsNote>();
            public readonly List<BmsNote> HoldEnds = new List<BmsNote>();
            public readonly List<BmsNote> FairyStarts = new List<BmsNote>();
            public readonly List<BmsNote> FairyEnds = new List<BmsNote>();
        }

        internal static NoteSummaryCounts CountNotes(List<BmsNote> notes)
        {
            var counts = new NoteSummaryCounts { TotalNotes = notes?.Count ?? 0 };
            if (notes == null)
                return counts;

            foreach (var note in notes)
            {
                if (note == null) continue;
                switch (note.Type)
                {
                    case NoteType.Touch: counts.TouchNotes++; break;
                    case NoteType.Hold: counts.HoldNotes++; counts.HoldStarts.Add(note); break;
                    case NoteType.HoldEnd: counts.HoldEndNotes++; counts.HoldEnds.Add(note); break;
                    case NoteType.Flick: counts.FlickNotes++; break;
                    case NoteType.Fairy: counts.FairyNotes++; counts.FairyStarts.Add(note); break;
                    case NoteType.FairyEnd: counts.FairyEndNotes++; counts.FairyEnds.Add(note); break;
                }
            }

            return counts;
        }

        /// <summary>
        /// 파싱 결과 요약 출력
        /// </summary>
        public static void PrintParseSummary(List<BmsNote> notes, string filePath)
        {
            if (notes == null)
                return;

            try
            {
                string songTitle = ResolveSongTitle(filePath);
                var counts = CountNotes(notes);
                bool allHoldNotesHaveEnd = AllStartNotesHaveEnd(counts.HoldStarts, counts.HoldEnds);
                bool allFairyNotesHaveEnd = AllStartNotesHaveEnd(counts.FairyStarts, counts.FairyEnds);

                MelonLogger.Msg("");
                MelonLogger.Msg("=== BMS 파일 파싱 결과 ===");
                MelonLogger.Msg("");

                MelonLogger.Msg($"[{songTitle}] {SafeFileName(filePath)}:");
                MelonLogger.Msg($"  - 총 노트: {counts.TotalNotes}개");
                MelonLogger.Msg($"  - 일반 노트(01): {counts.TouchNotes}개");
                MelonLogger.Msg($"  - 홀드 노트(02): {counts.HoldNotes}개");
                MelonLogger.Msg($"  - 플릭 노트(03-0A): {counts.FlickNotes}개");
                MelonLogger.Msg($"  - 페어리 노트(11-18): {counts.FairyNotes}개");

                LogEndNoteValidation(counts.HoldNotes, counts.HoldEndNotes, allHoldNotesHaveEnd, counts.FairyNotes, counts.FairyEndNotes, allFairyNotesHaveEnd);

                MelonLogger.Msg("");
            }
            catch (Exception ex)
            {
                Helpers.ModLog.Warning($"[BmsParser] 파싱 결과 요약 출력 중 오류: {ex.Message}", ex);
            }
        }

        private static string ResolveSongTitle(string filePath)
        {
            try
            {
                var songInfo = Core.SceneDetector.SongInfo;
                if (songInfo != null && !string.IsNullOrEmpty(songInfo.Title))
                    return songInfo.Title;
            }
            catch
            {
                return !string.IsNullOrEmpty(filePath)
                    ? SafeFileNameWithoutExtension(filePath)
                    : "custom chart";
            }

            return "custom chart";
        }

        private static string SafeFileName(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return string.Empty;
            try { return Path.GetFileName(filePath); }
            catch { return filePath; }
        }

        private static string SafeFileNameWithoutExtension(string filePath)
        {
            try { return Path.GetFileNameWithoutExtension(filePath); }
            catch { return filePath; }
        }

        internal static bool AllStartNotesHaveEnd(IReadOnlyList<BmsNote> starts, IReadOnlyList<BmsNote> ends)
        {
            if (starts == null || starts.Count == 0)
                return true;

            if (ends == null || ends.Count == 0)
            {
                for (int i = 0; i < starts.Count; i++)
                {
                    if (starts[i] != null)
                        return false;
                }
                return true;
            }

            var linkedEndSet = BuildEndNoteSet(ends);
            EndNoteTimeLookup lookup = null;
            for (int i = 0; i < starts.Count; i++)
            {
                var start = starts[i];
                if (start == null) continue;
                if (start.EndNote != null && linkedEndSet.Contains(start.EndNote))
                    continue;
                if (start.Duration <= 0f)
                    return false;
                if (lookup == null)
                    lookup = new EndNoteTimeLookup(ends);
                float expectedEnd = start.Time + start.Duration;
                if (!lookup.HasMatch(expectedEnd, start.Lane, start.IsLeft))
                    return false;
            }

            return true;
        }

        internal static HashSet<BmsNote> BuildEndNoteSet(IReadOnlyList<BmsNote> ends)
        {
            var set = new HashSet<BmsNote>();
            if (ends == null) return set;
            for (int i = 0; i < ends.Count; i++)
            {
                if (ends[i] != null)
                    set.Add(ends[i]);
            }
            return set;
        }

        private static void LogEndNoteValidation(
            int holdNotes, int holdEndNotes, bool allHoldNotesHaveEnd,
            int fairyNotes, int fairyEndNotes, bool allFairyNotesHaveEnd)
        {
            bool hasHoldNotes = holdNotes > 0;
            bool hasFairyNotes = fairyNotes > 0;
            if (!hasHoldNotes && !hasFairyNotes)
                return;

            bool allHoldValid = hasHoldNotes && allHoldNotesHaveEnd;
            bool allFairyValid = hasFairyNotes && allFairyNotesHaveEnd;

            if (hasHoldNotes && !allHoldValid)
                MelonLogger.Msg($"  - ⚠️ 홀드 노트 중 끝노트가 없는 노트가 있습니다 ({holdNotes}개 시작, {holdEndNotes}개 끝)");
            if (hasFairyNotes && !allFairyValid)
                MelonLogger.Msg($"  - ⚠️ 페어리 노트 중 끝노트가 없는 노트가 있습니다 ({fairyNotes}개 시작, {fairyEndNotes}개 끝)");

            if (allHoldValid && allFairyValid)
                MelonLogger.Msg($"  - ✓ 모든 홀드/페어리 노트에 끝노트가 있습니다");
            else if (allHoldValid && !hasFairyNotes)
                MelonLogger.Msg($"  - ✓ 모든 홀드 노트에 끝노트가 있습니다");
            else if (allFairyValid && !hasHoldNotes)
                MelonLogger.Msg($"  - ✓ 모든 페어리 노트에 끝노트가 있습니다");
        }
    }

    /// <summary>
    /// (Lane, IsLeft, 10ms 시간 버킷) 기반 O(N) 끝 노트 조회기.
    /// 시간 오차 허용 범위(0.01초)를 기준으로 인접 3개 버킷만 확인해 O(1)에 매칭합니다.
    /// </summary>
    internal sealed class EndNoteTimeLookup
    {
        private const float TimeTolerance = 0.01f;
        private const double MaxBucketedSeconds = 1e12;

        private readonly Dictionary<(int Lane, bool IsLeft, long Bucket), List<float>> _buckets;
        private readonly List<BmsNote> _unbucketed;

        public EndNoteTimeLookup(IReadOnlyList<BmsNote> endNotes)
        {
            _buckets = new Dictionary<(int Lane, bool IsLeft, long Bucket), List<float>>(endNotes != null ? endNotes.Count : 0);
            if (endNotes == null)
                return;

            for (int i = 0; i < endNotes.Count; i++)
            {
                var end = endNotes[i];
                if (end == null || float.IsNaN(end.Time) || float.IsInfinity(end.Time))
                    continue;

                if (Math.Abs((double)end.Time) > MaxBucketedSeconds)
                {
                    if (_unbucketed == null) _unbucketed = new List<BmsNote>();
                    _unbucketed.Add(end);
                    continue;
                }

                long bucket = ToBucket(end.Time);
                var key = (end.Lane, end.IsLeft, bucket);
                if (!_buckets.TryGetValue(key, out var list))
                {
                    list = new List<float>(1);
                    _buckets[key] = list;
                }
                list.Add(end.Time);
            }
        }

        public bool HasMatch(float expectedEndTime, int lane, bool isLeft)
        {
            if (float.IsNaN(expectedEndTime) || float.IsInfinity(expectedEndTime))
                return false;

            if (Math.Abs((double)expectedEndTime) <= MaxBucketedSeconds && _buckets.Count > 0)
            {
                long centerBucket = ToBucket(expectedEndTime);
                for (long b = centerBucket - 1; b <= centerBucket + 1; b++)
                {
                    if (!_buckets.TryGetValue((lane, isLeft, b), out var times))
                        continue;

                    for (int i = 0; i < times.Count; i++)
                    {
                        if (Math.Abs(times[i] - expectedEndTime) < TimeTolerance)
                            return true;
                    }
                }
            }

            if (_unbucketed != null)
            {
                for (int i = 0; i < _unbucketed.Count; i++)
                {
                    var end = _unbucketed[i];
                    if (end.Lane == lane &&
                        end.IsLeft == isLeft &&
                        Math.Abs(end.Time - expectedEndTime) < TimeTolerance)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static long ToBucket(float time)
        {
            return (long)Math.Floor((double)time / TimeTolerance);
        }
    }
}
