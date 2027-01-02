using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GRC2.Core;
using GRC2.Helpers;
using HarmonyLib;
using IntiCreates;
using MelonLoader;
using UnityEngine;

namespace GRC2.Injectors
{
    /// <summary>
    /// 게임 종료 시간 조정을 담당하는 클래스
    /// </summary>
    internal static class BgmFinishTimeManager
    {
        internal static readonly LazyFieldRef<cFairyModeNotesManager, FairyNoteEditorLoader.NoteCreateData[]> NoteArrayRef =
            new LazyFieldRef<cFairyModeNotesManager, FairyNoteEditorLoader.NoteCreateData[]>("mFairyNoteCreateDataArray");

        private static float _targetFinishTime = 0f;
        private static float _bgmLength = 0f;
        private static int _clipSamples = 0;
        private static float _lastNoteTime = 0f;

        public static float GetTargetFinishTime()
        {
            return _targetFinishTime;
        }

        public static void GetFinishDetails(out float bgmLength, out int clipSamples, out float lastNoteTime)
        {
            bgmLength = _bgmLength;
            clipSamples = _clipSamples;
            lastNoteTime = _lastNoteTime;
        }

        public static void Reset()
        {
            _targetFinishTime = 0f;
            _bgmLength = 0f;
            _clipSamples = 0;
            _lastNoteTime = 0f;
        }

        public static void SetFinishTime(float newBgmLength, int clipSamples = 0)
        {
            try
            {
                if (float.IsNaN(newBgmLength) || float.IsInfinity(newBgmLength) || newBgmLength < 0f)
                {
                    newBgmLength = 0f;
                }

                float lastNoteTime = GetLastNoteTime();

                // 종료 시간은 BGM 길이와 마지막 노트 시간 중 더 큰 값 사용
                float finishTime = Math.Max(newBgmLength, lastNoteTime);
                _bgmLength = newBgmLength;
                _clipSamples = clipSamples;
                _lastNoteTime = lastNoteTime;
                _targetFinishTime = finishTime;

                MelonLogger.Msg($"[BgmFinishTimeManager] 게임 종료 시간 설정: {finishTime:F3}초 (BGM: {newBgmLength:F3}초, 마지막 노트: {lastNoteTime:F3}초)");
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgmFinishTimeManager] 게임 종료 시간 설정 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 노트 배열에서 마지막 노트 시간을 계산합니다.
        /// </summary>
        internal static float GetLastNoteTime()
        {
            var notesManager = UnityEngine.Object.FindObjectOfType<cFairyModeNotesManager>();
            if (notesManager == null || notesManager.gameObject == null)
            {
                return 0f;
            }

            if (!NoteArrayRef.IsAvailable)
            {
                return 0f;
            }

            var noteArray = NoteArrayRef[notesManager];
            if (noteArray == null || noteArray.Length == 0)
            {
                return 0f;
            }

            int lastNoteSample = 0;
            foreach (var note in noteArray)
            {
                if (note == null)
                    continue;

                lastNoteSample = Math.Max(lastNoteSample, note.perfectSample);

                // 홀드·페어리의 끝 노트는 connectNodeDataArray에 있습니다. 여기를 빼면 끝 노트가 BGM보다 늦을 때 잘립니다(B3).
                var connectNodes = note.connectNodeDataArray;
                if (connectNodes == null)
                    continue;

                foreach (var connectNode in connectNodes)
                {
                    if (connectNode != null)
                        lastNoteSample = Math.Max(lastNoteSample, connectNode.perfectSample);
                }
            }

            return NoteSampleTime.ToSeconds(lastNoteSample);
        }
    }

    /// <summary>
    /// 커스텀 BGM 길이가 준비된 뒤 원본 게임 종료 코루틴을 실행합니다.
    /// 원본 코루틴의 페이드, 점수 보정, 클리어 연출과 씬 전환은 그대로 유지됩니다.
    ///
    /// coMonitorGameEnd는 코루틴 본문 첫 줄에서 mRythmGameMusicData의 페이드 샘플을
    /// 지역 변수로 캡처하므로, 원본 IEnumerator의 첫 MoveNext() 전에 ApplyTargetTime을
    /// 호출해야 커스텀 종료 시간이 반영됩니다.
    /// </summary>
    internal static class BgmGameEndMonitor
    {
        private const float TimingWaitTimeout = 15f;

        private static readonly LazyFieldRef<cRythmGameManager, FairyNoteEditorLoader.MusicData> MusicDataRef =
            new LazyFieldRef<cRythmGameManager, FairyNoteEditorLoader.MusicData>("mRythmGameMusicData");

        /// <summary>
        /// 새 플레이 씬 진입 시 이전 곡의 종료 시간을 초기화합니다.
        /// </summary>
        public static void AdjustMusicDataOnSceneLoad()
        {
            try
            {
                BgmFinishTimeManager.Reset();
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("bgm-end-reset", $"[BgmGameEndMonitor] 종료 시간 초기화 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 전체 노트 수를 셀 때만 페이드 끝 샘플을 마지막 노트까지 늘렸다가 되돌립니다(2026-12-06, 30차 감사, 알려진_문제 B2).
        /// 원본 순서: <c>initializeScoreAndKudos</c>(→ <c>countAllJudgeNum</c>)가 먼저, 모드의 종료 시각 보정(<c>coMonitorGameEnd</c>)이 나중입니다.
        /// 그래서 템플릿 곡의 페이드 끝 뒤 노트가 총수에서 빠져, 올퍼펙트 점수 보정이 곡 도중에 일어나거나 점수·쿠도스 배점이 틀어질 수 있었습니다.
        /// 원본에서 이 값을 읽는 곳은 노트 총수 계산과 종료 감시뿐이고, 종료 감시는 모드가 따로 덮어쓰므로 계산이 끝나면 원래 값으로 둡니다.
        /// MusicData는 플레이마다 JSON에서 새로 읽는 개별 객체라 원곡에 번지지 않습니다.
        /// </summary>
        [HarmonyPatch(typeof(cFairyModeNotesManager), "countAllJudgeNum")]
        private static class CountAllJudgeNumPatch
        {
            private const int NoChange = int.MinValue;

            [HarmonyPrefix]
            private static void Prefix(cFairyModeNotesManager __instance, out int __state)
            {
                __state = NoChange;
                try
                {
                    if (__instance == null ||
                        __instance.gameObject == null ||
                        !BgmBgaInjector.IsPlayScene() ||
                        !CustomAssetManager.ShouldInjectCustomContent() ||
                        !BgmFinishTimeManager.NoteArrayRef.IsAvailable)
                    {
                        return;
                    }

                    var musicData = __instance.getNoteMusicData();
                    var notes = BgmFinishTimeManager.NoteArrayRef[__instance];
                    if (musicData == null || notes == null || notes.Length == 0)
                        return;

                    var samples = CollectNoteSamples(notes);

                    int original = musicData.musicFadeOutEndSample;
                    int required = BgmFinishTimePolicy.FadeEndCoveringAllNotes(original, samples, out int excluded);
                    if (required == original)
                        return;

                    musicData.musicFadeOutEndSample = required;
                    __state = original;
                    MelonLogger.Msg(
                        $"[BgmGameEndMonitor] 전체 노트 수 계산: 템플릿 곡의 페이드 끝({NoteSampleTime.ToSeconds(original):F3}초) 뒤 노트 {excluded}개도 세도록 계산 동안만 늘립니다.");
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("judge-count-fade", $"[BgmGameEndMonitor] 전체 노트 수 보정 실패(원본 계산 그대로): {ex.Message}", ex);
                }
            }

            private static List<int> CollectNoteSamples(FairyNoteEditorLoader.NoteCreateData[] notes)
            {
                var samples = new List<int>(notes.Length);
                for (int i = 0; i < notes.Length; i++)
                {
                    if (notes[i] != null)
                        samples.Add(notes[i].perfectSample);
                }
                return samples;
            }

            [HarmonyFinalizer]
            private static void Finalizer(cFairyModeNotesManager __instance, int __state)
            {
                if (__state == NoChange || __instance == null || __instance.gameObject == null)
                    return;

                try
                {
                    var musicData = __instance.getNoteMusicData();
                    if (musicData != null)
                        musicData.musicFadeOutEndSample = __state;
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("judge-count-fade-restore", $"[BgmGameEndMonitor] 페이드 끝 샘플 원복 실패: {ex.Message}", ex);
                }
            }
        }

        [HarmonyPatch(typeof(cRythmGameManager), "coMonitorGameEnd")]
        private static class CoMonitorGameEndPatch
        {
            [HarmonyPostfix]
            private static void Postfix(cRythmGameManager __instance, ref IEnumerator __result)
            {
                MonitorGameEndPostfix(__instance, ref __result);
            }
        }

        /// <summary>
        /// IEnumerator 팩터리의 반환값을 감싸되 원본 자체는 건너뛰지 않습니다.
        /// </summary>
        private static void MonitorGameEndPostfix(cRythmGameManager __instance, ref IEnumerator __result)
        {
            try
            {
                if (__instance == null ||
                    __result == null ||
                    !CustomAssetManager.ShouldInjectCustomContent() ||
                    !HasCurrentBgmFile())
                {
                    return;
                }

                __result = WaitForTimingAndRunOriginal(__instance, __result);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[BgmGameEndMonitor]", "coMonitorGameEnd 후킹 오류");
            }
        }

        /// <summary>
        /// BGM 파일이 없는 곡은 종료 시각이 정해지지 않습니다. 그 상태에서 감싸면 기다릴 이유가 없는 15초를 헛되이 기다리므로 감싸지 않습니다.
        /// </summary>
        private static bool HasCurrentBgmFile()
        {
            string bgmFile = AlbumManager.GetCurrentBgmFile();
            return !string.IsNullOrEmpty(bgmFile) && File.Exists(bgmFile);
        }

        private static float SafeGetTargetFinishTime()
        {
            try
            {
                return BgmFinishTimeManager.GetTargetFinishTime();
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("bgm-end-read", $"[BgmGameEndMonitor] 종료 시간 조회 오류: {ex.Message}", ex);
                return 0f;
            }
        }

        private static IEnumerator WaitForTimingAndRunOriginal(cRythmGameManager manager, IEnumerator original)
        {
            float remaining = TimingWaitTimeout;
            while (remaining > 0f &&
                   CustomAssetManager.ShouldInjectCustomContent() &&
                   !BgmInjector.IsExhausted &&
                   SafeGetTargetFinishTime() <= 0f)
            {
                float delta = Time.unscaledDeltaTime;
                remaining -= delta > 0f ? delta : 0.02f;
                yield return null;
            }

            float targetTime = SafeGetTargetFinishTime();
            if (targetTime > 0f && CustomAssetManager.ShouldInjectCustomContent())
            {
                ApplyTargetTime(manager, targetTime);
                MelonLogger.Msg(
                    $"[BgmGameEndMonitor] 원본 종료 코루틴에 커스텀 종료 시간 적용: {targetTime:F3}초");
            }
            else
            {
                MelonLogger.Warning(
                    "[BgmGameEndMonitor] 커스텀 BGM 종료 시간이 준비되지 않아 원본 차트 시간을 사용합니다.");
            }

            try
            {
                while (original.MoveNext())
                    yield return original.Current;
            }
            finally
            {
                (original as IDisposable)?.Dispose();
            }
        }

        private static void ApplyTargetTime(cRythmGameManager manager, float targetTime)
        {
            if (manager == null || !MusicDataRef.IsAvailable)
                return;

            try
            {
                var musicData = MusicDataRef[manager];
                if (musicData == null)
                    return;

                BgmFinishTimeManager.GetFinishDetails(out float bgmLength, out int clipSamples, out float lastNoteTime);
                if (bgmLength <= 0f)
                    bgmLength = targetTime;
                if (lastNoteTime <= 0f)
                    lastNoteTime = BgmFinishTimeManager.GetLastNoteTime();

                var notesManager = UnityEngine.Object.FindObjectOfType<cFairyModeNotesManager>();
                int startSampleOffset = notesManager != null
                    ? notesManager.getRhythmGameStartSample()
                    : musicData.offset;

                var window = BgmFinishTimePolicy.CalculateFadeSamples(
                    bgmLength,
                    clipSamples,
                    lastNoteTime,
                    startSampleOffset);

                if (window.LastNoteBeyondAudio)
                {
                    // 노트가 오디오보다 늦게 끝나 마지막 노트 일부가 판정되지 못합니다. 차트나 BGM 길이를 고쳐야 하는 실제 문제입니다.
                    MelonLogger.Warning(
                        $"[BgmGameEndMonitor] 마지막 노트({lastNoteTime:F3}초)가 오디오 종료 도달 한계를 넘어 페이드 종료 샘플을 오디오 길이 안쪽({NoteSampleTime.ToSeconds(window.ScreenFadeEnd):F3}초)으로 보정했습니다. BGM 끝 뒤의 노트는 판정되지 않을 수 있습니다.");
                }
                else if (window.ClampedToAudioLength)
                {
                    // BGM 길이만으로 오디오 끝 0.25초 안쪽으로 맞춘 평상시 경우입니다(P41: 예전에는 매 곡 노트 탓 경고).
                    ModLog.Verbose($"[BgmGameEndMonitor] 종료 샘플을 오디오 끝 안쪽({NoteSampleTime.ToSeconds(window.ScreenFadeEnd):F3}초)으로 맞췄습니다(마지막 노트 {lastNoteTime:F3}초).");
                }

                musicData.musicFadeOutStartSample = window.MusicFadeStart;
                musicData.musicFadeOutEndSample = window.MusicFadeEnd;
                musicData.screenFadeOutStartSample = window.ScreenFadeStart;
                musicData.screenFadeOutEndSample = window.ScreenFadeEnd;
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[BgmGameEndMonitor] 종료 샘플 적용 실패: {ex.Message}", ex);
            }
        }
    }
}
