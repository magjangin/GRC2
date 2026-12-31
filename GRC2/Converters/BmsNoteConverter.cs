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
    public static partial class BmsNoteConverter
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

                // 0초 더미 노트 필터링 및 최종 방어선 검증
                if (!FinalizeAndValidateNoteList(noteList))
                    return null; // 주입 금지

                // 원본 로더의 후처리(정렬, 동시 노트 연결, 근접 플래그, isLast)를 옮깁니다(H15).
                ApplyLoaderPostProcessingSafe(noteList);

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

        private static bool FinalizeAndValidateNoteList(List<NoteCreateData> noteList)
        {
            FilterZeroTimeNotes(noteList);

            // 최종 방어선: 게임에 넘길 수 없는 노트가 남아 있으면 주입 자체를 취소합니다.
            if (CheckIncompleteConnectedNotes(noteList))
                return false;

            // 끝이 시작보다 이른 홀드·페어리도 넘기지 않습니다(55차 감사, R31). 짝짓기가 막지만 마지막으로 한 번 더 봅니다.
            if (CheckReversedConnectedNotes(noteList))
                return false;

            return true;
        }

        private static void ApplyLoaderPostProcessingSafe(List<NoteCreateData> noteList)
        {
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

            if (endNotes == null || endNotes.Count == 0)
            {
                for (int i = 0; i < startNotes.Count; i++)
                {
                    if (startNotes[i] != null)
                        missingEnds.Add(startNotes[i]);
                }
                return missingEnds;
            }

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
    }
}
