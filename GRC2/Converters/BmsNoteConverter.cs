using System;
using System.Collections.Generic;
using GRC2.Parsers;
using GRC2.Processors;
using IntiCreates;
using IntiCreates.RythmGame.FairyMode;
using MelonLoader;

namespace GRC2.Converters
{
    using NoteCreateData = FairyNoteEditorLoader.NoteCreateData;

    /// <summary>
    /// BMS 노트를 게임 노트로 변환하는 메인 클래스
    /// </summary>
    public static class BmsNoteConverter
    {
        /// <summary>
        /// BMS 노트를 게임의 NoteCreateData 배열로 변환합니다.
        /// </summary>
        /// <param name="bmsNotes">변환할 BMS 노트 리스트</param>
        /// <returns>NoteCreateData 배열. 변환 실패 시 null 반환</returns>
        public static NoteCreateData[] ConvertBmsNotesToNoteCreateData(List<BmsNote> bmsNotes)
        {
            // 타입 안전성: 입력 검증
            if (bmsNotes == null)
            {
                MelonLogger.Error("[BmsNoteConverter] bmsNotes가 null입니다.");
                return null;
            }

            try
            {
                MelonLogger.Msg($"[BmsNoteConverter] BMS 노트 변환 시작: {bmsNotes.Count}개");

                // 성능 최적화: 캐시 초기화
                Builders.NoteCreateDataBuilder.ClearCache();

                var noteList = new List<NoteCreateData>(bmsNotes.Count);
                var holdEndNotes = new List<BmsNote>(); // 홀드 끝 노트 저장
                var fairyEndNotes = new List<BmsNote>(); // 페어리 끝 노트 저장

                ClassifyAndConvertNotes(bmsNotes, noteList, holdEndNotes, fairyEndNotes);

                if (!ValidateStartEndPairs(bmsNotes, holdEndNotes, fairyEndNotes))
                    return null; // 주입 금지

                ProcessHoldEndNotes(noteList, holdEndNotes, bmsNotes);
                ProcessFairyEndNotes(noteList, fairyEndNotes, bmsNotes);

                // 0초 더미 노트 필터링
                FilterZeroTimeNotes(noteList);

                // 최종 방어선: 게임에 넘길 수 없는 노트가 남아 있으면 주입 자체를 취소합니다.
                if (CheckIncompleteConnectedNotes(noteList))
                    return null; // 주입 금지

                // 끝이 시작보다 이른 홀드·페어리도 넘기지 않습니다(55차 감사, R31). 짝짓기가 막지만 마지막으로 한 번 더 봅니다.
                if (CheckReversedConnectedNotes(noteList))
                    return null; // 주입 금지

                // 원본 로더의 후처리(정렬, 동시 노트 연결, 근접 플래그, isLast)를 옮깁니다(H15).
                try
                {
                    ApplyLoaderPostProcessing(noteList);
                }
                catch (Exception ex)
                {
                    Helpers.ErrorLogger.LogWarning(ex, "[BmsNoteConverter]", "로더 후처리 중 오류");
                    for (int i = noteList.Count - 1; i >= 0; i--)
                    {
                        if (noteList[i] != null)
                        {
                            noteList[i].isLast = true;
                            break;
                        }
                    }
                }

                var noteArray = noteList.ToArray();
                MelonLogger.Msg($"[BmsNoteConverter] 변환 완료: {noteArray.Length}개 노트");
                return noteArray;
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsNoteConverter]", "변환 오류");
                return null;
            }
            finally
            {
                Builders.NoteCreateDataBuilder.ClearCache();
            }
        }

        /// <summary>null은 앞으로, 나머지는 시간순입니다. 람다를 한 번만 만들도록 필드로 둡니다.</summary>
        private static readonly Comparison<BmsNote> CompareByTime = (a, b) =>
            ReferenceEquals(a, b) ? 0 : a == null ? -1 : b == null ? 1 : a.Time.CompareTo(b.Time);

        private static readonly Comparison<NoteCreateData> CompareBySample = (a, b) =>
            ReferenceEquals(a, b) ? 0 : a == null ? -1 : b == null ? 1 : a.perfectSample.CompareTo(b.perfectSample);

        /// <summary>
        /// 변환 순서(시간순)를 돌려줍니다. <paramref name="bmsNotes"/>는 SceneDetector의 BMS 캐시 목록 그 자체라 바꾸지 않습니다.
        /// P26은 이 목록을 <c>List.Sort</c>(불안정)로 제자리 정렬해, 캐시가 변환마다 다시 섞이고 같은 시각 노트의 순서가
        /// 파일 순서와 달라졌습니다(P34). 파서가 이미 Tick순(=시간순)으로 정렬해 두므로 보통은 할당 없이 입력을 그대로 씁니다.
        /// </summary>
        internal static IReadOnlyList<BmsNote> OrderForConversion(List<BmsNote> bmsNotes)
        {
            return Helpers.StableSort.SortedView(bmsNotes, CompareByTime);
        }

        private static void ClassifyAndConvertNotes(
            List<BmsNote> bmsNotes,
            List<NoteCreateData> noteList,
            List<BmsNote> holdEndNotes,
            List<BmsNote> fairyEndNotes)
        {
            // 입력(캐시)을 바꾸지 않는 안정 정렬 뒤 인덱서로 순회합니다(P26의 할당 절감은 유지, P34).
            var ordered = OrderForConversion(bmsNotes);
            for (int i = 0; i < ordered.Count; i++)
            {
                var bmsNote = ordered[i];
                if (bmsNote == null) continue;
                try
                {
                    if (bmsNote.Type == NoteType.HoldEnd)
                    {
                        holdEndNotes.Add(bmsNote);
                        continue;
                    }
                    if (bmsNote.Type == NoteType.FairyEnd)
                    {
                        fairyEndNotes.Add(bmsNote);
                        continue;
                    }

                    var noteCreateData = Builders.NoteCreateDataBuilder.CreateNoteCreateData(bmsNote);
                    if (noteCreateData != null)
                        noteList.Add(noteCreateData);
                    else
                        MelonLogger.Warning($"[BmsNoteConverter] 노트 변환 실패: Time={bmsNote.Time}, Lane={bmsNote.Lane}, Type={bmsNote.Type}");
                }
                catch (Exception ex)
                {
                    Helpers.ErrorLogger.LogException(ex, "[BmsNoteConverter]", $"노트 변환 중 오류 (Time={bmsNote?.Time}, Type={bmsNote?.Type})");
                }
            }
        }

        private static bool ValidateStartEndPairs(
            List<BmsNote> bmsNotes,
            List<BmsNote> holdEndNotes,
            List<BmsNote> fairyEndNotes)
        {
            var holdStarts = new List<BmsNote>();
            var fairyStarts = new List<BmsNote>();
            for (int i = 0; i < bmsNotes.Count; i++)
            {
                var n = bmsNotes[i];
                if (n == null) continue;
                if (n.Type == NoteType.Hold)
                    holdStarts.Add(n);
                else if (n.Type == NoteType.Fairy && n.Duration > 0)
                    fairyStarts.Add(n);
            }

            var missingHoldEnds = CheckMissingEndNotes(
                holdStarts,
                holdEndNotes,
                "홀드",
                "홀드 시작 노트(02 채널)",
                "홀드 끝 노트(19 채널)");

            if (missingHoldEnds != null)
                return false;

            // 페어리 끝 노트 체크: 매칭된 페어리 시작(Duration>0)에 대해 끝이 있는지만 검사.
            // 짝을 아예 찾지 못해 Duration이 0으로 남은 페어리는 여기서 걸러지지 않으므로,
            // CheckIncompleteConnectedNotes가 최종 산출물 기준으로 다시 확인합니다.
            var missingFairyEnds = CheckMissingEndNotes(
                fairyStarts,
                fairyEndNotes,
                "페어리",
                "페어리 시작 노트(11-18 채널)",
                "페어리 끝 노트(1A-1B 채널)");

            return missingFairyEnds == null;
        }

        private static void ProcessHoldEndNotes(List<NoteCreateData> noteList, List<BmsNote> holdEndNotes, List<BmsNote> bmsNotes)
        {
            try
            {
                HoldNoteProcessor.ProcessHoldEndNotes(noteList, holdEndNotes, bmsNotes);
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsNoteConverter]", "홀드 끝 노트 처리 중 오류");
            }
        }

        private static void ProcessFairyEndNotes(List<NoteCreateData> noteList, List<BmsNote> fairyEndNotes, List<BmsNote> bmsNotes)
        {
            try
            {
                FairyNoteProcessor.ProcessFairyEndNotes(noteList, fairyEndNotes, bmsNotes);
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsNoteConverter]", "페어리 끝 노트 처리 중 오류");
            }
        }

        private static void FilterZeroTimeNotes(List<NoteCreateData> noteList)
        {
            if (noteList == null || noteList.Count == 0) return;

            try
            {
                int removedCount = 0;
                for (int i = noteList.Count - 1; i >= 0; i--)
                {
                    if (noteList[i] == null || noteList[i].perfectSample == 0)
                    {
                        noteList.RemoveAt(i);
                        removedCount++;
                    }
                }

                if (removedCount > 0)
                    MelonLogger.Warning($"[BmsNoteConverter] 0초 더미 노트 {removedCount}개 제거됨 (남은 노트: {noteList.Count}개)");
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsNoteConverter]", "FilterZeroTimeNotes 오류");
            }
        }

        /// <summary>
        /// 게임의 cFairyModeNotesManager.createNote는 Fairy/Hold 노트에서 null 검사 없이
        /// connectNodeDataArray[0]을 읽습니다. 끝 노트가 붙지 않은 채로 배열을 넘기면
        /// createAllNote 안에서 NullReferenceException이 나고 곡 로딩이 통째로 깨집니다.
        ///
        /// 앞선 CheckMissingEndNotes는 BMS 원본 노트 기준이라
        /// (a) 짝을 못 찾아 Duration이 0으로 남은 페어리 시작,
        /// (b) 사전 검사는 통과했지만 Hold/FairyNoteProcessor의 매칭 단계에서 실패한 노트
        /// 두 경우를 놓칩니다. 여기서 실제로 게임에 넘길 배열을 기준으로 다시 확인합니다.
        /// </summary>
        /// <returns>넘길 수 없는 노트가 있으면 true (주입 금지)</returns>
        private static bool CheckIncompleteConnectedNotes(List<NoteCreateData> noteList)
        {
            if (noteList == null || noteList.Count == 0)
            {
                return false;
            }

            List<NoteCreateData> incomplete = null;
            for (int i = 0; i < noteList.Count; i++)
            {
                var note = noteList[i];
                if (note != null && RequiresConnectNode(note.noteTypeID) &&
                    (note.connectNodeDataArray == null || note.connectNodeDataArray.Length == 0 || note.connectNodeDataArray[0] == null))
                {
                    if (incomplete == null) incomplete = new List<NoteCreateData>();
                    incomplete.Add(note);
                }
            }

            if (incomplete == null || incomplete.Count == 0)
            {
                return false;
            }

            MelonLogger.Error("");
            MelonLogger.Error("═══════════════════════════════════════════════════════════════");
            MelonLogger.Error("❌❌❌ BMS 노트 주입 실패: 끝 노트가 연결되지 않은 노트가 있습니다! ❌❌❌");
            MelonLogger.Error("═══════════════════════════════════════════════════════════════");
            MelonLogger.Error($"홀드/페어리 노트 {incomplete.Count}개에 끝 노트가 연결되지 않았습니다.");
            MelonLogger.Error("이 상태로 주입하면 게임이 노트를 만드는 도중 크래시합니다.");
            MelonLogger.Error("");
            MelonLogger.Error("🔍 BMS 파일을 다시 확인해보세요!");
            MelonLogger.Error("   - 페어리 시작 노트(11-18 채널)에는 끝 노트(1A/1B 채널)가,");
            MelonLogger.Error("   - 홀드 시작 노트(02 채널)에는 끝 노트(19 채널)가 필요합니다.");
            MelonLogger.Error("");
            foreach (var note in incomplete)
            {
                MelonLogger.Error(
                    $"   {note.noteTypeID}: Time={Helpers.NoteSampleTime.ToSeconds(note.perfectSample):F3}초, " +
                    $"perfectSample={note.perfectSample}, Lane={note.laneLeftRightID}/{note.subLaneID}");
            }
            MelonLogger.Error("═══════════════════════════════════════════════════════════════");
            MelonLogger.Error("");
            return true;
        }

        /// <summary>
        /// 끝 노트(connectNodeDataArray[0])의 시각이 시작보다 이른 노트가 있는지 봅니다(2026-12-09, 55차 감사, R31).
        /// 게임은 끝 샘플이 시작 이후라고 가정하고 홀드·페어리 길이를 계산합니다. 퍼즈 테스트(F6)가 페어리 짝짓기의 시간 오차 때문에
        /// 이런 노트가 넘어가는 경우를 찾았습니다. 짝짓기(<c>FairyNoteProcessor.EndsBeforeStart</c>)에서 막았고, 여기는 마지막 방어선입니다.
        /// </summary>
        /// <returns>넘길 수 없는 노트가 있으면 true (주입 금지)</returns>
        internal static bool CheckReversedConnectedNotes(List<NoteCreateData> noteList)
        {
            if (noteList == null || noteList.Count == 0)
                return false;

            int reversed = 0;
            NoteCreateData first = null;
            for (int i = 0; i < noteList.Count; i++)
            {
                var note = noteList[i];
                var end = note != null ? FirstConnectNode(note) : null;
                if (end != null && end.perfectSample < note.perfectSample)
                {
                    reversed++;
                    if (first == null) first = note;
                }
            }

            if (reversed == 0)
                return false;

            MelonLogger.Error(
                $"[BmsNoteConverter] 끝 노트가 시작보다 이른 홀드/페어리 {reversed}개가 있어 주입을 취소합니다. " +
                $"첫 노트: {first.noteTypeID}, Time={Helpers.NoteSampleTime.ToSeconds(first.perfectSample):F3}초, " +
                $"Lane={first.laneLeftRightID}/{first.subLaneID}. BMS에서 끝 노트(19, 1A/1B 채널)가 시작 뒤에 있는지 확인하세요.");
            return true;
        }

        /// <summary>
        /// 게임이 connectNodeDataArray[0]을 반드시 읽는 노트 타입인지 판정합니다.
        /// </summary>
        private static bool RequiresConnectNode(NoteTypeId noteTypeId)
        {
            return noteTypeId == NoteTypeId.Fairy || noteTypeId == NoteTypeId.Hold;
        }

        internal static List<BmsNote> FindMissingEndNotes(
            IReadOnlyList<BmsNote> startNotes,
            IReadOnlyList<BmsNote> endNotes)
        {
            var missingEnds = new List<BmsNote>();
            if (startNotes == null || startNotes.Count == 0)
                return missingEnds;

            var linkedEndSet = BmsSummaryPrinter.BuildEndNoteSet(endNotes);
            var lookup = new EndNoteTimeLookup(endNotes);
            for (int i = 0; i < startNotes.Count; i++)
            {
                var startNote = startNotes[i];
                if (startNote == null) continue;
                if (startNote.EndNote != null && linkedEndSet.Contains(startNote.EndNote))
                    continue;
                if (startNote.Duration <= 0f)
                {
                    missingEnds.Add(startNote);
                    continue;
                }

                float expectedEndTime = startNote.Time + startNote.Duration;
                if (!lookup.HasMatch(expectedEndTime, startNote.Lane, startNote.IsLeft))
                {
                    missingEnds.Add(startNote);
                }
            }

            return missingEnds;
        }

        private static List<BmsNote> CheckMissingEndNotes(
            IReadOnlyList<BmsNote> startNotes,
            List<BmsNote> endNotes,
            string noteTypeName,
            string startNoteDescription,
            string endNoteDescription)
        {
            var missingEnds = FindMissingEndNotes(startNotes, endNotes);

            if (missingEnds.Count > 0)
            {
                MelonLogger.Error("");
                MelonLogger.Error("═══════════════════════════════════════════════════════════════");
                MelonLogger.Error($"❌❌❌ BMS 노트 주입 실패: {noteTypeName} 끝 노트가 없습니다! ❌❌❌");
                MelonLogger.Error("═══════════════════════════════════════════════════════════════");
                MelonLogger.Error($"{noteTypeName} 시작 노트 {missingEnds.Count}개에 대해 끝 노트가 BMS 파일에 없습니다!");
                MelonLogger.Error("");
                MelonLogger.Error("🔍 BMS 파일을 다시 확인해보세요!");
                MelonLogger.Error($"   - {startNoteDescription}에 대응하는");
                MelonLogger.Error($"   - {endNoteDescription}가 있는지 확인하세요.");
                MelonLogger.Error("");
                foreach (var startNote in missingEnds)
                {
                    MelonLogger.Error($"   {noteTypeName} 시작: Time={startNote.Time:F3}초, Lane={startNote.Lane}, IsLeft={startNote.IsLeft}, Duration={startNote.Duration:F3}초");
                    MelonLogger.Error($"   예상 끝 시간: {startNote.Time + startNote.Duration:F3}초");
                }
                MelonLogger.Error("═══════════════════════════════════════════════════════════════");
                MelonLogger.Error("");
                return missingEnds; // 주입 금지
            }

            return null; // 모든 끝 노트가 있음
        }

        /// <summary>
        /// 원본 로더(FairyNoteEditorLoader.loadFairyNoteDatasJsonToArray)의 후처리를 같은 순서와 조건으로 옮깁니다(H15).
        /// 1) perfectSample 순 정렬, 2) 동시 노트 연결, 3) 근접 플래그, 4) 배열 마지막 원소에 isLast.
        /// 부스트(Boost_ButForSystem)와 isCritical은 BMS로 표현할 수 없어 옮기지 않습니다.
        /// 주의: 근접 플래그(isNearByFrontFlick4TapOrHold, isNearByFrontSlideEnd4Flick)는 판정 후보 창을 바꿉니다. 게임에서 판정을 확인한 뒤 머지하세요.
        /// </summary>
        internal static void ApplyLoaderPostProcessing(List<NoteCreateData> noteList)
        {
            if (noteList == null || noteList.Count == 0)
                return;

            // 원본은 OrderBy(안정 정렬)를 씁니다. 같은 시각의 노트 순서가 같아야 isLast가 같은 노트에 붙습니다.
            // StableSort.SortInPlace는 이미 정렬돼 있으면 할당 0으로 통과합니다(P36).
            noteList.RemoveAll(n => n == null);
            if (noteList.Count == 0)
                return;
            Helpers.StableSort.SortInPlace(noteList, CompareBySample);

            CollectFlickAndFairyMetadata(noteList, out int maxFlickSample, out var flickSamples, out var sortedFairyEndSamples);
            BuildSimultaneousBuckets(noteList, out var notesBySample, out var holdsByEndSample);

            for (int i = 0; i < noteList.Count; i++)
            {
                var note4 = noteList[i];
                // 원본: flag는 이 노트를 처리하기 시작할 때 동시 노트 연결이 없었는지를 봅니다.
                bool flag = note4.simultaneouslyNote == null;
                ApplyProximityFlags(note4, maxFlickSample, flickSamples, sortedFairyEndSamples);

                // 동시 노트 연결은 perfectSample / 홀드 끝 perfectSample이 정확히 일치하는 후보만 버킷에서 조회해 O(N)으로 처리합니다(P36).
                if (flag)
                {
                    LinkSimultaneousFromBuckets(note4, noteList, notesBySample, holdsByEndSample, note4.perfectSample, skipAlreadyVisitedByStart: false);

                    if (note4.noteTypeID == NoteTypeId.Hold)
                    {
                        var end4 = FirstConnectNode(note4);
                        if (end4 != null && end4.perfectSample != note4.perfectSample)
                            LinkSimultaneousFromBuckets(note4, noteList, notesBySample, holdsByEndSample, end4.perfectSample, skipAlreadyVisitedByStart: true);
                    }
                }
            }

            // 원본은 정렬된 배열의 마지막 원소(최상위 노트)에 isLast를 붙입니다.
            noteList[noteList.Count - 1].isLast = true;
        }

        private static void BuildSimultaneousBuckets(
            List<NoteCreateData> notes,
            out Dictionary<int, List<int>> notesBySample,
            out Dictionary<int, List<int>> holdsByEndSample)
        {
            notesBySample = new Dictionary<int, List<int>>(notes.Count);
            holdsByEndSample = new Dictionary<int, List<int>>();

            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                if (!notesBySample.TryGetValue(note.perfectSample, out var list))
                {
                    list = new List<int>(2);
                    notesBySample[note.perfectSample] = list;
                }
                list.Add(i);

                if (note.noteTypeID == NoteTypeId.Hold)
                {
                    var end = FirstConnectNode(note);
                    if (end != null)
                    {
                        if (!holdsByEndSample.TryGetValue(end.perfectSample, out var endList))
                        {
                            endList = new List<int>(2);
                            holdsByEndSample[end.perfectSample] = endList;
                        }
                        endList.Add(i);
                    }
                }
            }
        }

        /// <summary>두 인덱스 오름차순 버킷을 원래 배열 순서대로 병합 순회하며 동시 노트를 연결합니다.</summary>
        private static void LinkSimultaneousFromBuckets(
            NoteCreateData note4,
            List<NoteCreateData> notes,
            Dictionary<int, List<int>> notesBySample,
            Dictionary<int, List<int>> holdsByEndSample,
            int sample,
            bool skipAlreadyVisitedByStart)
        {
            notesBySample.TryGetValue(sample, out var byStart);
            holdsByEndSample.TryGetValue(sample, out var byEnd);

            int a = 0, b = 0;
            int aCount = byStart != null ? byStart.Count : 0;
            int bCount = byEnd != null ? byEnd.Count : 0;

            while (a < aCount || b < bCount)
            {
                int idx;
                if (a < aCount && (b >= bCount || byStart[a] < byEnd[b]))
                {
                    idx = byStart[a++];
                }
                else if (b < bCount && (a >= aCount || byEnd[b] < byStart[a]))
                {
                    idx = byEnd[b++];
                }
                else
                {
                    idx = byStart[a++];
                    b++;
                }

                var note5 = notes[idx];
                if (note4.laneLeftRightID == note5.laneLeftRightID)
                    continue;

                if (skipAlreadyVisitedByStart)
                {
                    if (note5.perfectSample == note4.perfectSample)
                        continue;
                    if (note5.noteTypeID == NoteTypeId.Hold)
                    {
                        var end5 = FirstConnectNode(note5);
                        if (end5 != null && end5.perfectSample == note4.perfectSample)
                            continue;
                    }
                }

                LinkSimultaneousNotes(note4, note5);
            }
        }

        private static void CollectFlickAndFairyMetadata(
            List<NoteCreateData> notes,
            out int maxFlickSample,
            out HashSet<int> flickSamples,
            out List<int> sortedFairyEndSamples)
        {
            // 안쪽 루프가 노트마다 모든 노트를 다시 훑던 플릭·페어리 조건은 한 번만 구해 둡니다(P2).
            maxFlickSample = int.MinValue;
            flickSamples = new HashSet<int>();
            sortedFairyEndSamples = new List<int>();

            foreach (var note in notes)
            {
                if (note.noteTypeID == NoteTypeId.Flick)
                {
                    maxFlickSample = Math.Max(maxFlickSample, note.perfectSample);
                    flickSamples.Add(note.perfectSample);
                }
                else if (note.noteTypeID == NoteTypeId.Fairy)
                {
                    var fairyEnd = FirstConnectNode(note);
                    if (fairyEnd != null)
                        sortedFairyEndSamples.Add(fairyEnd.perfectSample);
                }
            }

            if (sortedFairyEndSamples.Count > 1)
                sortedFairyEndSamples.Sort();
        }

        private static void ApplyProximityFlags(
            NoteCreateData note4,
            int maxFlickSample,
            HashSet<int> flickSamples,
            List<int> sortedFairyEndSamples)
        {
            bool isTapOrHold = note4.noteTypeID == NoteTypeId.Touch || note4.noteTypeID == NoteTypeId.Hold;
            if (note4.noteTypeID == NoteTypeId.Hold && flickSamples.Contains(note4.perfectSample))
                note4.isSameTimingWithFlick = true;

            // 원본은 차이의 하한을 두지 않습니다. 뒤에 있는 플릭도 차이가 음수라 이 조건을 만족합니다. 그대로 옮깁니다.
            if (isTapOrHold && maxFlickSample != int.MinValue && note4.perfectSample - maxFlickSample <= 9600)
                note4.isNearByFrontFlick4TapOrHold = true;

            if (note4.noteTypeID != NoteTypeId.Flick || sortedFairyEndSamples.Count == 0)
                return;

            // 0 <= flickSample - fairyEndSample <= 3000  <=>  flickSample - 3000 <= fairyEndSample <= flickSample
            int minEndSample = note4.perfectSample >= int.MinValue + 3000 ? note4.perfectSample - 3000 : int.MinValue;
            int idx = sortedFairyEndSamples.BinarySearch(minEndSample);
            if (idx < 0)
                idx = ~idx;

            if (idx < sortedFairyEndSamples.Count && sortedFairyEndSamples[idx] <= note4.perfectSample)
                note4.isNearByFrontSlideEnd4Flick = true;
        }

        /// <summary>좌우 레인이 다른 두 노트가 같은 시각이면 동시 노트로 잇습니다. 원본 로더의 조건을 그대로 옮긴 것입니다.</summary>
        private static void LinkSimultaneousNotes(NoteCreateData note4, NoteCreateData note5)
        {
            if (note4.perfectSample == note5.perfectSample)
            {
                note4.simultaneouslyNote = note5;
                note5.simultaneouslyNote = note4;
            }

            var end4 = FirstConnectNode(note4);
            var end5 = FirstConnectNode(note5);

            if (note4.noteTypeID == NoteTypeId.Hold && end4 != null && end4.perfectSample == note5.perfectSample)
            {
                end4.simultaneouslyNote = note5;
                note5.simultaneouslyNote = end4;
                note5.isSimultaneouslyNoteConnectNote = true;
            }

            if (note5.noteTypeID == NoteTypeId.Hold && end5 != null && end5.perfectSample == note4.perfectSample)
            {
                note4.simultaneouslyNote = end5;
                note4.isSimultaneouslyNoteConnectNote = true;
                end5.simultaneouslyNote = note4;
            }

            if (note4.noteTypeID == NoteTypeId.Hold && note5.noteTypeID == NoteTypeId.Hold &&
                end4 != null && end5 != null && end5.perfectSample == end4.perfectSample)
            {
                end4.simultaneouslyNote = end5;
                end5.simultaneouslyNote = end4;
                end4.isSimultaneouslyNoteConnectNote = true;
                end5.isSimultaneouslyNoteConnectNote = true;
            }
        }

        /// <summary>끝 노트(connectNodeDataArray[0])를 돌려줍니다. 없으면 null입니다.</summary>
        private static NoteCreateData FirstConnectNode(NoteCreateData note)
        {
            var nodes = note.connectNodeDataArray;
            return nodes != null && nodes.Length > 0 ? nodes[0] : null;
        }
    }

    /// <summary>GRC2.Tests가 Assembly-CSharp를 직접 참조하지 않고도 H15 후처리 동작을 검증할 수 있게 하는 스모크 헬퍼입니다.</summary>
    internal static class BmsPostProcessingSmokeHelper
    {
        internal struct Result
        {
            public int[] SortedSamples;
            public bool LastNoteMarked;
            public bool FirstNoteMarkedLast;
            public bool SimultaneousLinked;
            public bool NearFlickFlagged;
        }

        internal static Result RunSamplePostProcessing()
        {
            var lateRight = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 20000,
                laneLeftRightID = NoteLaneLeftRight.Right,
                subLaneID = NoteSubLaneType.Lane_1,
                noteTypeID = NoteTypeId.Flick
            };
            var earlyLeft = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 10000,
                laneLeftRightID = NoteLaneLeftRight.Left,
                subLaneID = NoteSubLaneType.Lane_1,
                noteTypeID = NoteTypeId.Touch
            };
            var earlyRight = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 10000,
                laneLeftRightID = NoteLaneLeftRight.Right,
                subLaneID = NoteSubLaneType.Lane_2,
                noteTypeID = NoteTypeId.Touch
            };

            var list = new List<FairyNoteEditorLoader.NoteCreateData> { lateRight, earlyLeft, earlyRight };
            BmsNoteConverter.ApplyLoaderPostProcessing(list);

            var sortedSamples = new int[list.Count];
            for (int i = 0; i < list.Count; i++)
                sortedSamples[i] = list[i].perfectSample;

            return new Result
            {
                SortedSamples = sortedSamples,
                LastNoteMarked = list[2].isLast,
                FirstNoteMarkedLast = list[0].isLast,
                SimultaneousLinked = ReferenceEquals(earlyLeft.simultaneouslyNote, earlyRight) &&
                                     ReferenceEquals(earlyRight.simultaneouslyNote, earlyLeft),
                NearFlickFlagged = earlyLeft.isNearByFrontFlick4TapOrHold && earlyRight.isNearByFrontFlick4TapOrHold
            };
        }
    }
}
