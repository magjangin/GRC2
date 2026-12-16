using System;
using System.Collections.Generic;
using GRC2.Core;
using HarmonyLib;
using IntiCreates;
using IntiCreates.RythmGame.FairyMode;

namespace GRC2.Harmony
{
    /// <summary>
    /// cNotecWorkBase.getNoteSpeed()는 virtual이 아닌 단일 정의라서 Touch/Flick/Hold/Hold_Middle/
    /// Slide/SlideGuide 노트 워크 전부가 이 메서드 하나만 호출합니다. 여기서 반환값에 배율만
    /// 곱하므로, 노트 위치(mCurrentPos)만 바뀌고 판정 시간(perfectSample)에는 영향이 없습니다.
    ///
    /// 같은 노트에 대해 매 프레임 같은 배율이 나와야 시각적으로 튀지 않으므로, 노트/레인별 배율을
    /// 캐시합니다. 캐시는 createAllNote가 새로 호출될 때(곡 시작)마다 비웁니다.
    /// </summary>
    public static class NoteSpeedChaosPatch
    {
        private static readonly Random Rng = new Random();

        // NoteCreateData는 참조 타입이고 노트 하나당 인스턴스 하나이므로, 기본 참조 동등성으로 충분합니다.
        private static readonly Dictionary<FairyNoteEditorLoader.NoteCreateData, float> NoteMultipliers =
            new Dictionary<FairyNoteEditorLoader.NoteCreateData, float>();

        // 노트마다 매 프레임 조회되므로 열거형 튜플 대신 정수 키를 씁니다. Mono(.NET Framework)에서 열거형 튜플의
        // 기본 비교자는 GetHashCode/Equals에서 박싱할 수 있습니다(알려진_문제 P5).
        private static readonly Dictionary<long, float> LaneMultipliers = new Dictionary<long, float>();

        [HarmonyPatch(typeof(cNotecWorkBase), "getNoteSpeed")]
        private static class GetNoteSpeedPatch
        {
            [HarmonyPostfix]
            private static void Postfix(cNotecWorkBase __instance, ref float __result)
            {
                try
                {
                    if (!CustomKeySettings.NoteSpeedChaos || __instance == null)
                        return;

                    var createData = __instance.getCreateParam()?.createData;
                    if (createData == null)
                        return;

                    float multiplier = CustomKeySettings.NoteSpeedChaosPerLane
                        ? GetLaneMultiplier(createData.laneLeftRightID, createData.subLaneID)
                        : GetNoteMultiplier(createData);

                    __result *= multiplier;
                }
                catch (Exception ex)
                {
                    Helpers.ModLog.WarningThrottled("note-speed-chaos", $"[NoteSpeedChaosPatch] 속도 배율 적용 오류: {ex.Message}", ex);
                }
            }
        }

        /// <summary>곡이 새로 시작될 때(createAllNote) 레인/노트 배율 캐시를 비워 다시 무작위화합니다.</summary>
        [HarmonyPatch(typeof(cFairyModeNotesManager), "createAllNote")]
        private static class ResetOnNewSongPatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                try
                {
                    ClearSceneCache();
                }
                catch (Exception ex)
                {
                    Helpers.ModLog.WarningThrottled("note-speed-chaos-reset", $"[NoteSpeedChaosPatch] 캐시 초기화 오류: {ex.Message}", ex);
                }
            }
        }

        /// <summary>플레이 씬 이탈 또는 새 곡 시작 시 파괴된 NoteCreateData 참조를 비웁니다.</summary>
        public static void ClearSceneCache()
        {
            // 기능이 꺼진 뒤에도 이전 곡의 NoteCreateData 참조가 남지 않게 항상 비웁니다.
            if (NoteMultipliers.Count > 0)
                NoteMultipliers.Clear();
            if (LaneMultipliers.Count > 0)
                LaneMultipliers.Clear();
        }

        private static float GetLaneMultiplier(NoteLaneLeftRight lane, NoteSubLaneType subLane)
        {
            long key = ((long)(int)lane << 32) | (uint)(int)subLane;
            if (!LaneMultipliers.TryGetValue(key, out var multiplier))
            {
                multiplier = RandomInRange();
                LaneMultipliers[key] = multiplier;
            }

            return multiplier;
        }

        private static float GetNoteMultiplier(FairyNoteEditorLoader.NoteCreateData createData)
        {
            if (!NoteMultipliers.TryGetValue(createData, out var multiplier))
            {
                multiplier = RandomInRange();
                NoteMultipliers[createData] = multiplier;
            }

            return multiplier;
        }

        private static float RandomInRange()
        {
            return ComputeMultiplier(Rng.NextDouble(), CustomKeySettings.NoteSpeedChaosMin, CustomKeySettings.NoteSpeedChaosMax);
        }

        internal static float ComputeMultiplier(double unitRandom, float min, float max)
        {
            if (double.IsNaN(unitRandom) || double.IsInfinity(unitRandom)) unitRandom = 0.5;
            else if (unitRandom < 0.0) unitRandom = 0.0;
            else if (unitRandom > 1.0) unitRandom = 1.0;

            if (float.IsNaN(min) || float.IsInfinity(min)) min = 1f;
            if (float.IsNaN(max) || float.IsInfinity(max)) max = 1f;
            if (max < min)
                (min, max) = (max, min);

            return min + (float)unitRandom * (max - min);
        }
    }
}
