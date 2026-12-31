using GRC2.Helpers;
using GRC2.Core;
using IntiCreates;
using MelonLoader;
using System;
using UnityEngine;

namespace GRC2.Harmony
{
    /// <summary>
    /// 비동기로 준비된 커스텀 아트워크를 현재 곡 선택 UI에 반영합니다.
    /// </summary>
    public static class ArtworkUpdater
    {
        private static readonly LazyFieldRef<cMusicSelectSceneUIUpdater, cMusicSelectArtWorkManager> ArtworkManagerRef =
            new LazyFieldRef<cMusicSelectSceneUIUpdater, cMusicSelectArtWorkManager>("mArtWorkAndMusicDetail");

        private static readonly LazyFieldRef<cMusicSelectArtWorkManager, cMusicSelectArtWork> ArtWorkRef =
            new LazyFieldRef<cMusicSelectArtWorkManager, cMusicSelectArtWork>("mArtWork");

        public static void UpdateArtwork(
            cMusicSelectSceneUIUpdater instance)
        {
            try
            {
                if (instance == null ||
                    instance.gameObject == null ||
                    !CustomAssetManager.IsCustomChartSelected())
                {
                    return;
                }

                string imagePath = AlbumManager.GetCurrentImageFile();
                if (string.IsNullOrEmpty(imagePath))
                {
                    CustomAssetManager.ClearRequestedArtwork();
                    return;
                }

                if (CustomAssetManager.TryGetCustomArtwork(
                    imagePath,
                    out Sprite cachedSprite))
                {
                    ApplyArtwork(instance, cachedSprite);
                    return;
                }

                string requestedPath = PathHelper.GetFullPathOrNull(imagePath);
                if (string.IsNullOrEmpty(requestedPath))
                {
                    return;
                }

                CustomAssetManager.RequestCustomArtwork(
                    requestedPath,
                    sprite =>
                    {
                        // 요청하는 사이에 씬이 바뀌어 instance가 파괴됐다면 적용하지 않습니다.
                        // 그대로 두면 아래 FindArtworkInstance가 다른 씬의 아트워크를 찾아 엉뚱한 곳에 그립니다.
                        if (instance == null ||
                            instance.gameObject == null ||
                            !CustomAssetManager.IsCustomChartSelected() ||
                            !CustomAssetManager.IsCurrentAlbumArtwork(requestedPath))
                        {
                            return;
                        }

                        try
                        {
                            ApplyArtwork(instance, sprite);
                        }
                        catch (Exception ex)
                        {
                            ModLog.Warning($"[ArtworkUpdater] 비동기 아트워크 적용 오류: {ex.Message}", ex);
                        }
                    });
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[ArtworkUpdater] 아트워크 갱신 오류: {ex.Message}", ex);
            }
        }

        private static void ApplyArtwork(
            cMusicSelectSceneUIUpdater sceneUpdater,
            Sprite sprite)
        {
            if (!CustomAssetManager.IsSpriteAlive(sprite))
            {
                return;
            }

            try
            {
                cMusicSelectArtWork artwork = FindArtworkInstance(sceneUpdater);
                if (artwork == null || artwork.gameObject == null)
                {
                    return;
                }

                artwork.requestSetArtworkSprite(sprite, true);
            }
            catch (Exception ex)
            {
                ModLog.Warning(
                    $"[ArtworkUpdater] 아트워크 UI 반영 실패: {ex.Message}", ex);
            }
        }

        private static cMusicSelectArtWork FindArtworkInstance(
            cMusicSelectSceneUIUpdater sceneUpdater)
        {
            // 필드가 사라진 업데이트에서는 예외 대신 아래 씬 검색으로 넘어갑니다(예전에는 예외라 대체 경로까지 못 갔음).
            cMusicSelectArtWorkManager artworkManager = sceneUpdater != null && ArtworkManagerRef.IsAvailable ? ArtworkManagerRef[sceneUpdater] : null;
            if (artworkManager != null && ArtWorkRef.IsAvailable)
            {
                cMusicSelectArtWork artwork = ArtWorkRef[artworkManager];
                if (artwork != null && artwork.gameObject != null)
                {
                    return artwork;
                }
            }

            // 아직 UI 계층이 연결되지 않은 경우에만 씬에서 직접 찾습니다.
            return UnityEngine.Object.FindObjectOfType<cMusicSelectArtWork>();
        }
    }
}
