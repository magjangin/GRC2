using System;
using System.Collections;
using System.IO;
using MelonLoader;
using GRC2.Helpers;
using UnityEngine;
using GRC2.Core;

namespace GRC2.Injectors
{
    public static class BgmBgaInjector
    {
        private static string _bgaFilePath;
        private static string _bgmFilePath;
        private static object _injectionCoroutine;
        private static int _injectionGeneration = 0;
        private static bool _isPlayScene = false;

        public static void StartInjection(bool isPlayScene = false)
        {
            // 플레이 씬이면 무조건 true로 설정 (다른 씬에서 false로 덮어씌워지는 것 방지)
            if (isPlayScene)
            {
                _isPlayScene = true;
                ModLog.Verbose($"[BgmBgaInjector] StartInjection 호출: 플레이 씬 감지, _isPlayScene=true로 설정");
            }
            else if (!_isPlayScene)
            {
                // 이미 플레이 씬 상태가 아니므로 _isPlayScene은 그대로 false입니다.
                ModLog.Verbose($"[BgmBgaInjector] StartInjection 호출: 일반 씬, _isPlayScene=false");
            }
            else
            {
                // 이미 플레이 씬이면 false로 덮어쓰지 않음
                ModLog.Verbose($"[BgmBgaInjector] StartInjection 호출: 플레이 씬 상태 유지 (_isPlayScene=true)");
            }
            
            // 재시작 시 이전 코루틴이 이미 끝났더라도 주입 상태와 아트워크 캐시를 반드시 리셋합니다.
            ModLog.Verbose("[BgmBgaInjector] 기존 주입 상태 및 아트워크 캐시 리셋 후 코루틴 시작");
            StopInjection();
            Core.PlaySceneArtworkInjector.ResetCache();

            // MelonCoroutines를 사용하여 코루틴 시작
            int generation = ++_injectionGeneration;
            _injectionCoroutine = MelonCoroutines.Start(InjectBgmBgaCoroutine(generation));
        }

        private static void ResetInjectionState()
        {
            _bgaFilePath = null;
            _bgmFilePath = null;
            BgaInjector.Reset();
            BgmInjector.Reset();
            ModLog.Verbose("[BgmBgaInjector] 주입 상태 리셋 완료");
        }

        public static void StopInjection()
        {
            _injectionGeneration++;
            if (_injectionCoroutine != null)
            {
                MelonCoroutines.Stop(_injectionCoroutine);
                _injectionCoroutine = null;
            }

            ResetInjectionState();
        }

        public static void ResetPlaySceneState()
        {
            _isPlayScene = false;
            ModLog.Verbose("[BgmBgaInjector] 플레이 씬 상태 리셋: _isPlayScene=false");
        }

        public static bool IsPlayScene()
        {
            return _isPlayScene;
        }

        private static IEnumerator InjectBgmBgaCoroutine(int generation)
        {
            try
            {
                // WaitForSeconds는 재사용해도 안전합니다. 루프마다 새로 만들면 모드가 도는 내내 2초마다 힙 할당이 생깁니다.
                var checkInterval = new WaitForSeconds(2f); // 2초마다 체크
                while (true)
                {
                    yield return checkInterval;
                    if (generation != _injectionGeneration)
                        yield break;

                    // 커스텀 차트가 선택되지 않았거나, 주입 금지 씬(SoundPlayerScene/MoviePlayer_MovieSelect)이면 주입 건너뛰기
                    if (!CustomAssetManager.ShouldInjectCustomContent())
                    {
                        continue;
                    }

                    // 현재 선택된 앨범의 파일 경로를 매번 그대로 따라갑니다(앨범 변경 대응).
                    // 현재 앨범에 해당 파일이 없으면 null이 되어 그 주입은 건너뜁니다. 예전에는 비어 있으면
                    // 갱신하지 않아 직전 앨범(또는 hwa 루트)의 BGA/BGM이 다른 곡에 들어갔습니다.
                    var currentBgaFile = Core.AlbumManager.GetCurrentBgaFile();
                    var currentBgmFile = Core.AlbumManager.GetCurrentBgmFile();

                    if (!string.Equals(currentBgaFile, _bgaFilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        _bgaFilePath = currentBgaFile;
                        MelonLogger.Msg(_bgaFilePath != null
                            ? $"[BgmBgaInjector] BGA 파일 경로 업데이트: {Path.GetFileName(_bgaFilePath)}"
                            : "[BgmBgaInjector] 현재 앨범에 BGA 파일이 없어 원본 BGA를 그대로 씁니다.");
                    }

                    if (!string.Equals(currentBgmFile, _bgmFilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        _bgmFilePath = currentBgmFile;
                        MelonLogger.Msg(_bgmFilePath != null
                            ? $"[BgmBgaInjector] BGM 파일 경로 업데이트: {Path.GetFileName(_bgmFilePath)}"
                            : "[BgmBgaInjector] 현재 앨범에 BGM 파일이 없어 원본 BGM을 그대로 씁니다.");
                    }

                    // BGM을 BGA 준비 대기보다 먼저 주입합니다. BGA 디코더 준비를 먼저 기다리면
                    // 대용량 영상에서 BGM 로딩·종료 시간 설정이 15초 타임아웃에 걸릴 수 있습니다.
                    if (!BgmInjector.IsInjected && !BgmInjector.IsExhausted && !string.IsNullOrEmpty(_bgmFilePath) && _isPlayScene)
                    {
                        MelonLogger.Msg("[BgmBgaInjector] BGM 주입 시도 시작");
                        yield return BgmInjector.TryInjectBgmCoroutine(_bgmFilePath);
                        if (generation != _injectionGeneration)
                            yield break;
                        if (BgmInjector.IsInjected)
                        {
                            MelonLogger.Msg("[BgmBgaInjector] BGM 주입 완료");
                        }
                    }

                    // BGA는 플레이 씬에서만 시도
                    if (!BgaInjector.IsInjected && !BgaInjector.IsExhausted && !string.IsNullOrEmpty(_bgaFilePath) && _isPlayScene)
                    {
                        yield return BgaInjector.TryInjectBgaCoroutine(_bgaFilePath);
                        if (generation != _injectionGeneration)
                            yield break;
                        if (BgaInjector.IsInjected)
                        {
                            MelonLogger.Msg("[BgmBgaInjector] BGA 주입 완료");
                        }
                    }

                    // 할 일이 남지 않으면 종료. 파일이 없거나 최대 시도 횟수를 소진한 쪽도 끝난 것으로 봅니다.
                    // (예전에는 BGA 파일이 없거나 BGM이 10회 실패한 곡에서 영원히 재시도·로그를 찍었습니다.)
                    bool bgaDone = BgaInjector.IsInjected || BgaInjector.IsExhausted || string.IsNullOrEmpty(_bgaFilePath) || !_isPlayScene;
                    bool bgmDone = BgmInjector.IsInjected || BgmInjector.IsExhausted || string.IsNullOrEmpty(_bgmFilePath) || !_isPlayScene;
                    if (bgaDone && bgmDone)
                    {
                        break;
                    }
                }
            }
            finally
            {
                if (generation == _injectionGeneration)
                    _injectionCoroutine = null;
            }
        }
    }
}
