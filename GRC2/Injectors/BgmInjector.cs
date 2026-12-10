using System;
using System.Collections;
using IntiCreates;
using MelonLoader;
using GRC2.Helpers;

namespace GRC2.Injectors
{
    /// <summary>
    /// BGM 주입 메인 클래스 - 코루틴 및 상태 관리
    /// </summary>
    internal static class BgmInjector
    {
        private const int MaxAttemptCount = 10;

        private static bool _bgmInjected = false;
        private static int _bgmAttemptCount = 0;
        private static bool _bgmLogShown = false;
        private static cBGMBeatManager _bgmBeatManagerInstance = null;

        public static bool IsInjected => _bgmInjected;
        public static bool IsExhausted => _bgmAttemptCount >= MaxAttemptCount;

        public static void Reset()
        {
            _bgmInjected = false;
            _bgmAttemptCount = 0;
            _bgmLogShown = false;
            _bgmBeatManagerInstance = null;
            BgmLoader.Reset();
        }

        internal static bool ShouldSkipAttempt(string bgmFilePath)
        {
            return _bgmInjected || string.IsNullOrEmpty(bgmFilePath) || _bgmAttemptCount >= MaxAttemptCount;
        }

        public static IEnumerator TryInjectBgmCoroutine(string bgmFilePath)
        {
            if (ShouldSkipAttempt(bgmFilePath))
                yield break;

            _bgmAttemptCount++;
            MelonLogger.Msg($"[BgmInjector] BGM 주입 시도 횟수: {_bgmAttemptCount}/{MaxAttemptCount}");

            // ⚡ 성능 최적화: 캐시된 인스턴스 확인 (이미 발견되었으면 재검색 생략)
            if (_bgmBeatManagerInstance == null || _bgmBeatManagerInstance.gameObject == null)
            {
                _bgmBeatManagerInstance = null;
                FindBeatManager();
            }

            // cBGMBeatManager 메서드로 BGM 주입 시도 (이미 주입되지 않은 경우만)
            if (!_bgmInjected && _bgmBeatManagerInstance != null)
            {
                yield return BgmLoader.LoadAndInjectAudioClip(
                    bgmFilePath,
                    _bgmBeatManagerInstance,
                    ApplyOutcome);
            }

            if (!_bgmInjected && _bgmAttemptCount >= MaxAttemptCount && !_bgmLogShown)
            {
                _bgmLogShown = true;
                if (_bgmBeatManagerInstance == null)
                {
                    // 매니저 자체가 없으면 파일 문제가 아니라 게임 구조가 바뀐 신호라 보고서에도 남깁니다(53차 감사, R30).
                    const string message = "[BgmInjector] BGM 주입 시도 횟수 초과 - cBGMBeatManager를 찾지 못했습니다(게임 업데이트로 BGM 매니저가 바뀌었는지 확인).";
                    MelonLogger.Warning(message);
                    Core.GameCompatibility.RecordRuntimeIssue("bgm-beat-manager-missing", message);
                }
                else
                {
                    MelonLogger.Warning("[BgmInjector] BGM 주입 시도 횟수 초과 - BGM 파일을 읽지 못했습니다(파일 형식·경로를 tools\\check_songs.ps1로 확인).");
                }
            }
        }

        /// <summary>
        /// 한 번 읽기의 결과를 상태에 반영합니다. 다시 읽어도 같은 실패(<see cref="BgmLoadOutcome.GiveUp"/>)면 남은 시도를 모두 써 버려
        /// 같은 파일을 최대 10번 다시 읽고 디코딩하지 않게 합니다(2026-12-09, 58차 감사, R34). 종료 감시(<c>BgmGameEndMonitor</c>)도 <see cref="IsExhausted"/>를 보고
        /// 15초를 다 기다리지 않고 원본 종료 시각으로 넘어갑니다.
        /// </summary>
        internal static void ApplyOutcome(BgmLoadOutcome outcome)
        {
            switch (outcome)
            {
                case BgmLoadOutcome.Injected:
                    _bgmInjected = true;
                    break;
                case BgmLoadOutcome.GiveUp:
                    if (_bgmAttemptCount < MaxAttemptCount)
                        _bgmAttemptCount = MaxAttemptCount;
                    break;
            }
        }

        private static void FindBeatManager()
        {
            try
            {
                if (BgmSearcher.TryFindBeatManager(out var beatManager))
                {
                    _bgmBeatManagerInstance = beatManager;
                    MelonLogger.Msg("[BgmInjector] cBGMBeatManager 인스턴스 발견");
                    BgmSearcher.LogOriginalAudioInfo(_bgmBeatManagerInstance, "BgmInjector");
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[BgmInjector] FindBeatManager", "FindObjectOfType(cBGMBeatManager) 실패");
            }
        }
    }
}
