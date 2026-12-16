using GRC2.Core;
using GRC2.Helpers;
using HarmonyLib;
using IntiCreates;
using UnityEngine;

namespace GRC2.Harmony
{
    /// <summary>
    /// cNotecWorkBase.simulate가 매 프레임 계산하는 mCurrentPos는 노트의 세로(레인 진행) 위치만
    /// 나타내며, 판정(cFairyModeNotesManager.getNearestJudgeNote/judgeTapAndHoldStartNote 등)은
    /// laneLeftRightID/subLaneID(고정 레인 인덱스)와 perfectSample(시각)만 비교할 뿐 화면 좌표를
    /// 전혀 보지 않습니다. 따라서 렌더링된 transform.localPosition.x에만 오프셋을 더하는 이 패치는
    /// 판정 정확도에 영향을 주지 않는 순수 시각 효과입니다.
    ///
    /// simulate를 오버라이드하면서 base.simulate를 호출하지 않는 슬라이드/페어리 노트
    /// (cFairySlideNoteWork/cFairySlideNoteGuideWork/cOptionLanePreviewNoteWork)와, 터치된 이후의
    /// 홀드 노트(cFairyHoldNoteWork)는 이 패치가 적용되지 않습니다. 이 노트들은 이미 고유한
    /// 커서 추종/곡선 이동 로직을 갖고 있어 "직선으로 내려오는 노트"라는 전제가 맞지 않습니다.
    /// </summary>
    public static class NoteSwayPatch
    {
        [HarmonyPatch(typeof(cNotecWorkBase), "simulate")]
        private static class SimulatePatch
        {
            [HarmonyPostfix]
            private static void Postfix(cNotecWorkBase __instance, int currentSample)
            {
                ApplySway(__instance, currentSample);
            }
        }

        private static void ApplySway(cNotecWorkBase __instance, int currentSample)
        {
            try
            {
                if (!CustomKeySettings.NoteSway || __instance == null)
                    return;

                var createParam = __instance.getCreateParam();
                if (createParam?.createData == null)
                    return;

                var transform = __instance.transform;
                if (transform == null)
                    return;

                float secondsUntilHit = NoteSampleTime.ToSeconds(createParam.createData.perfectSample - currentSample);
                float offset = ComputeSwayOffset(
                    secondsUntilHit,
                    CustomKeySettings.NoteSwayAmplitude,
                    CustomKeySettings.NoteSwaySpeed,
                    CustomKeySettings.NoteSwayDamping,
                    CustomKeySettings.NoteSwayDampingTime);

                var pos = transform.localPosition;
                pos.x += offset * 0.01f; // 픽셀 근사치를 로컬 좌표 단위로 환산 (해상도/카메라 배율에 따라 오차 있음)
                transform.localPosition = pos;
            }
            catch (System.Exception ex)
            {
                ModLog.WarningThrottled("note-sway", $"[NoteSwayPatch] 노트 흔들림 적용 오류: {ex.Message}", ex);
            }
        }

        internal static float ComputeSwayOffset(
            float secondsUntilHit,
            float amplitude,
            float speed,
            bool enableDamping,
            float dampingTimeSeconds)
        {
            if (float.IsNaN(secondsUntilHit) || float.IsInfinity(secondsUntilHit) ||
                float.IsNaN(amplitude) || float.IsInfinity(amplitude) ||
                float.IsNaN(speed) || float.IsInfinity(speed))
                return 0f;

            float damping = 1f;
            if (enableDamping)
            {
                float dampingTime = !float.IsNaN(dampingTimeSeconds) && !float.IsInfinity(dampingTimeSeconds) && dampingTimeSeconds > 0.0001f
                    ? dampingTimeSeconds
                    : 0.0001f;
                float ratio = secondsUntilHit / dampingTime;
                damping = ratio <= 0f ? 0f : (ratio >= 1f ? 1f : ratio);
            }

            return amplitude * damping * (float)System.Math.Sin(2.0 * System.Math.PI * speed * secondsUntilHit);
        }
    }
}
