using System;
using System.Collections;
using MelonLoader;
using GRC2.Helpers;
using UnityEngine;

namespace GRC2.Core
{
    /// <summary>
    /// 플레이 씬에서 커스텀 아트워크 주입을 담당하는 클래스
    /// </summary>
    public static class PlaySceneArtworkInjector
    {
        private const float PlaySceneApplyDelaySeconds = 0.05f;
        // ArtWork Image 캐시 (성능 최적화)
        private static UnityEngine.UI.Image _cachedArtWorkImage = null;
        private static int _lastSceneHash = 0;
        private static object _artworkInjectionCoroutine = null; // 아트워크 주입 코루틴 참조
        private static int _injectionGeneration = 0;

        /// <summary>
        /// 아트워크 주입 코루틴 시작 (중복 방지)
        /// </summary>
        public static void StartArtworkInjection()
        {
            // 재시작 시 캐시 무효화 (씬이 다시 로드되면 GameObject가 새로 생성되므로)
            ResetCache();

            // 먼저 한 번 즉시 적용해 봅니다(대기 없이). 게임이 나중에 스프라이트를 덮어쓸 수 있으므로
            // 즉시 적용의 성공 여부와 상관없이 아래 코루틴이 항상 한 번 더 확인합니다.
            ApplyArtworkImmediately();

            // 이미 실행 중인 코루틴이 있으면 중지
            StopActiveCoroutine();

            int generation = ++_injectionGeneration;
            try
            {
                _artworkInjectionCoroutine = MelonLoader.MelonCoroutines.Start(InjectArtworkInPlaySceneCoroutine(generation));
            }
            catch (Exception ex)
            {
                _artworkInjectionCoroutine = null;
                Helpers.ErrorLogger.LogWarning(ex, "[PlaySceneArtworkInjector]", "아트워크 주입 코루틴 시작 실패");
            }
        }

        public static void StopInjection()
        {
            _injectionGeneration++;
            StopActiveCoroutine();

            ResetCache();
        }

        private static void StopActiveCoroutine()
        {
            if (_artworkInjectionCoroutine == null)
                return;

            var coroutine = _artworkInjectionCoroutine;
            _artworkInjectionCoroutine = null;
            try
            {
                MelonLoader.MelonCoroutines.Stop(coroutine);
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogWarning(ex, "[PlaySceneArtworkInjector]", "아트워크 주입 코루틴 중지 실패");
            }
        }

        /// <summary>
        /// 아트워크 캐시 리셋 (재시작 시 호출)
        /// </summary>
        public static void ResetCache()
        {
            _cachedArtWorkImage = null;
            _lastSceneHash = 0;
            ModLog.Verbose("[PlaySceneArtworkInjector] 아트워크 캐시 리셋 완료");
        }

        /// <summary>
        /// 아트워크를 대기 없이 한 번 적용해 봅니다. 대상 Image를 아직 못 찾았거나 비활성이면 아무것도 하지 않습니다.
        /// </summary>
        private static void ApplyArtworkImmediately()
        {
            try
            {
                if (!CustomAssetManager.ShouldInjectCustomContent())
                    return;

                Sprite customSprite = CustomAssetManager.GetCurrentAlbumArtwork();
                if (customSprite == null || customSprite.texture == null)
                {
                    return;
                }

                EnsureCachedArtworkImage();
                if (_cachedArtWorkImage == null ||
                    _cachedArtWorkImage.gameObject == null ||
                    !_cachedArtWorkImage.gameObject.activeInHierarchy ||
                    !_cachedArtWorkImage.enabled)
                {
                    return;
                }

                // 캐시된 Image에 스프라이트 설정
                _cachedArtWorkImage.sprite = customSprite;
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogWarning(ex, "[PlaySceneArtworkInjector]", "즉시 적용 중 오류");
            }
        }

        private static void EnsureCachedArtworkImage()
        {
            int currentSceneHash = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode();
            if (_cachedArtWorkImage == null || _cachedArtWorkImage.gameObject == null || _lastSceneHash != currentSceneHash)
            {
                _cachedArtWorkImage = ArtworkImageFinder.FindArtworkImage();
                _lastSceneHash = _cachedArtWorkImage != null ? currentSceneHash : 0;
            }
        }

        /// <summary>
        /// 플레이 씬에서 커스텀 아트워크 주입 코루틴 (최적화 버전)
        /// </summary>
        private static IEnumerator InjectArtworkInPlaySceneCoroutine(int generation)
        {
            try
            {
                yield return new WaitForSecondsRealtime(PlaySceneApplyDelaySeconds);

                if (generation != _injectionGeneration ||
                    !Injectors.BgmBgaInjector.IsPlayScene() ||
                    !CustomAssetManager.ShouldInjectCustomContent())
                {
                    yield break;
                }

                try
                {
                    Sprite customSprite = CustomAssetManager.GetCurrentAlbumArtwork();
                    if (!CustomAssetManager.IsSpriteAlive(customSprite))
                    {
                        yield break;
                    }

                    EnsureCachedArtworkImage();

                    // 캐시된 Image에 스프라이트 설정
                    if (_cachedArtWorkImage != null && _cachedArtWorkImage.gameObject != null)
                    {
                        _cachedArtWorkImage.sprite = customSprite;
                        var tex = customSprite.texture;
                        string sizeText = tex != null ? $"{tex.width}x{tex.height}" : "unknown";
                        MelonLogger.Msg($"[PlaySceneArtworkInjector] ✅ 플레이 씬에 커스텀 아트워크 주입 완료 (크기: {sizeText})");
                    }
                    else
                    {
                        // 이 오브젝트는 게임 타입이 아니라 이름("ArtWork")으로만 찾으므로 호환성 점검에 걸리지 않습니다.
                        // 예전에는 못 찾으면 아무 로그도 없어 게임 UI 이름이 바뀌어도 알 수 없었습니다. 씬마다 한 번만 남깁니다(R3).
                        string scene = ActiveSceneName.Current;
                        string message = $"[PlaySceneArtworkInjector] {scene}에서 '{ArtworkImageFinder.DefaultArtworkObjectName}' 이미지를 찾지 못해 아트워크를 바꾸지 않았습니다(게임 UI 이름 변경 의심).";
                        ModLog.InfoOnChange("artwork-image-missing:" + scene, message);
                        // 이름으로만 찾는 대상이라 시작 점검이 모릅니다. 보고서에도 남겨 업데이트 당일 바로 보이게 합니다(53차 감사, R30).
                        GameCompatibility.RecordRuntimeIssue("artwork-image-missing", message);
                    }
                }
                catch (Exception ex)
                {
                    Helpers.ErrorLogger.LogException(ex, "[PlaySceneArtworkInjector]", "플레이 씬 아트워크 주입 중 오류");
                }
            }
            finally
            {
                // 새 코루틴이 이미 시작된 경우에는 자기 참조일 때만 해제합니다.
                if (generation == _injectionGeneration)
                    _artworkInjectionCoroutine = null;
            }
        }
    }
}
