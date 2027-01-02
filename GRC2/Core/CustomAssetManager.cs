using GRC2.Helpers;
using MelonLoader;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace GRC2.Core
{
    /// <summary>
    /// 커스텀 아트워크를 캐시하고 선택 상태를 관리합니다.
    /// </summary>
    public static class CustomAssetManager
    {
        private const int MaxCachedArtwork = 12;
        private const float ArtworkSelectionDebounceSeconds = 0.08f;
        private const float ArtworkPixelsPerUnit = 51.2f;

        internal static bool IsSpriteAlive(Sprite sprite) => sprite != null && sprite.texture != null;

        private static readonly Dictionary<string, Sprite> ArtworkCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> ArtworkCacheWriteTimeUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly RecentKeys ArtworkCacheOrder =
            new RecentKeys(MaxCachedArtwork, StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<Action<Sprite>>> PendingArtworkCallbacks =
            new Dictionary<string, List<Action<Sprite>>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>해석하지 못한 이미지와 그때의 수정 시각(60차 감사, R36). 파일이 바뀔 때까지 다시 읽지 않습니다.</summary>
        private static readonly Dictionary<string, DateTime> FailedArtworkWriteTimeUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static Sprite customArtworkSprite;
        private static bool isCustomChartSelected;
        private static string requestedArtworkPath;

        /// <summary>
        /// 즉시 아트워크가 필요한 씬 전환용 동기 경로입니다.
        /// 곡 선택 화면에서는 RequestCustomArtwork를 사용합니다.
        /// </summary>
        public static void LoadCustomArtwork(string imagePath)
        {
            string normalizedPath = PathHelper.GetExistingFullPathOrNull(imagePath);
            if (normalizedPath == null)
            {
                return;
            }

            requestedArtworkPath = normalizedPath;
            if (TryGetCustomArtwork(normalizedPath, out Sprite cachedSprite))
            {
                SelectArtwork(cachedSprite);
                return;
            }

            if (IsKnownBadArtwork(normalizedPath))
                return;

            Texture2D texture = null;
            bool ownershipTransferred = false;
            try
            {
                byte[] imageData = Helpers.TextFileDecoder.ReadAllBytesShared(normalizedPath);
                texture = new Texture2D(2, 2);
                // CPU 측 비압축 픽셀 버퍼를 즉시 해제해 RAM 점유를 줄입니다(비동기 경로와 동일).
                if (!texture.LoadImage(imageData, true))
                {
                    // 예전에는 로그 없이 돌아가 같은 이미지를 고를 때마다 다시 읽었습니다(R36).
                    MarkArtworkFailed(normalizedPath, "이미지를 해석하지 못했습니다(PNG/JPG인지, 파일이 깨지지 않았는지 확인)");
                    return;
                }

                Sprite sprite = CreateArtworkSprite(normalizedPath, texture);
                if (sprite == null)
                {
                    MarkArtworkFailed(normalizedPath, "스프라이트를 생성하지 못했습니다");
                    return;
                }

                ownershipTransferred = true;
                CacheArtwork(normalizedPath, sprite);
                SelectArtwork(sprite);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[CustomAssetManager] 아트워크 로드 실패: {ex.Message}", ex);
            }
            finally
            {
                if (!ownershipTransferred && texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }
        }

        /// <summary>
        /// 파일 읽기와 이미지 디코딩을 UnityWebRequest의 작업 경로로 넘깁니다.
        /// 같은 이미지에 대한 중복 요청은 하나로 합칩니다.
        /// </summary>
        public static void RequestCustomArtwork(
            string imagePath,
            Action<Sprite> onLoaded = null)
        {
            string normalizedPath = PathHelper.GetExistingFullPathOrNull(imagePath);
            if (normalizedPath == null)
            {
                return;
            }

            requestedArtworkPath = normalizedPath;
            if (TryGetCustomArtwork(normalizedPath, out Sprite cachedSprite))
            {
                SelectArtwork(cachedSprite);
                InvokeArtworkCallback(onLoaded, cachedSprite);
                return;
            }

            // 깨진 이미지가 있는 곡을 오갈 때마다 디스크 읽기·디코딩·경고를 되풀이하지 않습니다(R36).
            if (IsKnownBadArtwork(normalizedPath))
                return;

            if (PendingArtworkCallbacks.TryGetValue(
                normalizedPath,
                out List<Action<Sprite>> callbacks))
            {
                AddCallbackIfNotNull(callbacks, onLoaded);
                return;
            }

            callbacks = new List<Action<Sprite>>();
            AddCallbackIfNotNull(callbacks, onLoaded);

            PendingArtworkCallbacks[normalizedPath] = callbacks;
            try
            {
                MelonCoroutines.Start(LoadArtworkCoroutine(normalizedPath));
            }
            catch (Exception ex)
            {
                PendingArtworkCallbacks.Remove(normalizedPath);
                ModLog.Warning($"[CustomAssetManager] 비동기 아트워크 코루틴 시작 실패 ({Path.GetFileName(normalizedPath)}): {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 캐시에 있으면 바로, 없으면 다 읽은 뒤 <paramref name="apply"/>를 부릅니다. 읽는 사이에 화면이나 곡이 바뀌었으면
        /// (<paramref name="stillWanted"/>가 false이거나 다른 앨범이 골라졌으면) 엉뚱한 곳에 그리지 않도록 버립니다.
        /// </summary>
        public static void ApplyOrRequestArtwork(string imagePath, Func<bool> stillWanted, Action<Sprite> apply)
        {
            if (TryGetCustomArtwork(imagePath, out Sprite cachedSprite))
            {
                apply(cachedSprite);
                return;
            }

            string requestedPath = PathHelper.GetFullPathOrNull(imagePath);
            if (string.IsNullOrEmpty(requestedPath))
                return;

            RequestCustomArtwork(requestedPath, sprite =>
            {
                if (IsSpriteAlive(sprite) && stillWanted() && IsCurrentAlbumArtwork(requestedPath))
                    apply(sprite);
            });
        }

        public static bool TryGetCustomArtwork(string imagePath, out Sprite sprite)
        {
            sprite = null;
            string normalizedPath = PathHelper.GetFullPathOrNull(imagePath);
            if (normalizedPath == null || !ArtworkCache.TryGetValue(normalizedPath, out sprite))
            {
                sprite = null;
                return false;
            }

            if (sprite == null || sprite.texture == null || IsArtworkCacheStale(normalizedPath))
            {
                EvictCachedArtwork(normalizedPath);
                sprite = null;
                return false;
            }

            ArtworkCacheOrder.Touch(normalizedPath);
            return true;
        }

        private static bool IsArtworkCacheStale(string normalizedPath)
        {
            return !ArtworkCacheWriteTimeUtc.TryGetValue(normalizedPath, out var cachedAt) ||
                   cachedAt != PathHelper.GetLastWriteTimeUtcOrMin(normalizedPath);
        }

        private static void EvictCachedArtwork(string normalizedPath)
        {
            ArtworkCacheOrder.Remove(normalizedPath);
            if (ArtworkCache.TryGetValue(normalizedPath, out Sprite staleSprite))
            {
                ArtworkCache.Remove(normalizedPath);
                ArtworkCacheWriteTimeUtc.Remove(normalizedPath);
                ReplaceCurrentSpriteIfSame(staleSprite, null);
                if (staleSprite != null)
                    DestroySpriteAndTexture(staleSprite);
            }
            else
            {
                ArtworkCacheWriteTimeUtc.Remove(normalizedPath);
            }
        }

        private static bool IsActiveArtworkRequest(string imagePath)
        {
            return isCustomChartSelected &&
                   string.Equals(requestedArtworkPath, imagePath, StringComparison.OrdinalIgnoreCase);
        }

        public static void ClearRequestedArtwork()
        {
            requestedArtworkPath = null;
            customArtworkSprite = null;
        }

        private static IEnumerator LoadArtworkCoroutine(string imagePath)
        {
            Sprite loadedSprite = null;

            try
            {
                // 연속 스크롤 중 지나간 앨범 이미지는 디스크에서 읽지 않습니다.
                yield return new WaitForSecondsRealtime(ArtworkSelectionDebounceSeconds);
                if (!IsActiveArtworkRequest(imagePath))
                {
                    yield break;
                }

                // 대기 중 동기 경로 등에서 이미 유효한 캐시가 채워졌으면 디스크 읽기를 건너뜁니다.
                if (!TryGetCustomArtwork(imagePath, out loadedSprite))
                {
                    UnityWebRequest request = null;
                    try
                    {
                        request = UnityWebRequestTexture.GetTexture(PathHelper.ToFileUri(imagePath), true);
                    }
                    catch (Exception ex)
                    {
                        WebRequests.Dispose(request);
                        ModLog.Warning(
                            $"[CustomAssetManager] 비동기 아트워크 요청 생성 실패 ({Path.GetFileName(imagePath)}): {ex.Message}", ex);
                        yield break;
                    }

                    using (request)
                    {
                        yield return request.SendWebRequest();

                        if (!IsActiveArtworkRequest(imagePath))
                        {
                            yield break;
                        }

                        HandleArtworkRequestResult(request, imagePath, out loadedSprite);
                    }
                }

                if (loadedSprite != null && IsActiveArtworkRequest(imagePath))
                {
                    SelectArtwork(loadedSprite);
                }
            }
            finally
            {
                CompleteArtworkRequest(imagePath, loadedSprite);
            }
        }

        private static void HandleArtworkRequestResult(UnityWebRequest request, string imagePath, out Sprite loadedSprite)
        {
            loadedSprite = null;
            try
            {
                if (request.result == UnityWebRequest.Result.Success)
                {
                    if (!TryGetCustomArtwork(imagePath, out loadedSprite))
                        TryCreateAndCacheArtwork(request, imagePath, out loadedSprite);
                }
                else if (request.result == UnityWebRequest.Result.DataProcessingError)
                {
                    // 해석 실패는 다시 읽어도 같습니다. 파일 없음·잠김(ConnectionError)은 일시적일 수 있어 기억하지 않습니다.
                    MarkArtworkFailed(imagePath, $"이미지를 해석하지 못했습니다({request.error})");
                }
                else
                {
                    MelonLogger.Warning(
                        $"[CustomAssetManager] 비동기 아트워크 로드 실패 ({Path.GetFileName(imagePath)}): {request.error}");
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning(
                    $"[CustomAssetManager] 비동기 아트워크 디코딩 실패 ({Path.GetFileName(imagePath)}): {ex.Message}", ex);
                MarkArtworkFailed(imagePath, null);
            }
        }

        private static void TryCreateAndCacheArtwork(UnityWebRequest request, string imagePath, out Sprite loadedSprite)
        {
            loadedSprite = null;
            Texture2D texture = DownloadHandlerTexture.GetContent(request);
            if (texture == null || texture.width <= 0 || texture.height <= 0)
            {
                if (texture != null)
                    UnityEngine.Object.Destroy(texture);
                MarkArtworkFailed(imagePath, "이미지를 해석하지 못했습니다(빈 텍스처)");
                return;
            }

            loadedSprite = CreateArtworkSprite(imagePath, texture);
            if (loadedSprite != null)
            {
                CacheArtwork(imagePath, loadedSprite);
            }
            else
            {
                UnityEngine.Object.Destroy(texture);
                MarkArtworkFailed(imagePath, "스프라이트를 생성하지 못했습니다");
            }
        }

        private static Sprite CreateArtworkSprite(string imagePath, Texture2D texture)
        {
            if (texture == null || texture.width <= 0 || texture.height <= 0)
                return null;

            string assetName = Path.GetFileNameWithoutExtension(imagePath);
            texture.name = assetName;
            // 씬 전환의 Resources.UnloadUnusedAssets에 LRU 캐시 텍스처·스프라이트가 내려가지 않게 유지합니다.
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                ArtworkPixelsPerUnit);
            if (sprite == null)
                return null;

            sprite.name = assetName;
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }

        private static void CacheArtwork(string path, Sprite sprite)
        {
            if (sprite == null)
            {
                return;
            }

            if (ArtworkCache.TryGetValue(path, out Sprite oldSprite) && oldSprite != null && oldSprite != sprite)
            {
                ReplaceCurrentSpriteIfSame(oldSprite, sprite);
                DestroySpriteAndTexture(oldSprite, sprite.texture);
            }

            ArtworkCache[path] = sprite;
            ArtworkCacheWriteTimeUtc[path] = PathHelper.GetLastWriteTimeUtcOrMin(path);
            FailedArtworkWriteTimeUtc.Remove(path);
            EvictOverflowArtwork(path);
        }

        private static void EvictOverflowArtwork(string path)
        {
            string evicted = ArtworkCacheOrder.Touch(path);
            if (evicted != null)
            {
                EvictCachedArtwork(evicted);
                ModLog.Verbose($"[CustomAssetManager] 아트워크 캐시 상한 {MaxCachedArtwork}장 - 오래된 이미지 해제: {Path.GetFileName(evicted)}");
            }
        }

        private static void AddCallbackIfNotNull(List<Action<Sprite>> callbacks, Action<Sprite> onLoaded)
        {
            if (onLoaded != null)
                callbacks.Add(onLoaded);
        }

        private static void ReplaceCurrentSpriteIfSame(Sprite previous, Sprite replacement)
        {
            if (customArtworkSprite == previous)
                customArtworkSprite = replacement;
        }

        private static void DestroySpriteAndTexture(Sprite sprite, Texture2D keepTexture = null)
        {
            Texture2D texture = sprite.texture;
            UnityEngine.Object.Destroy(sprite);
            if (texture != null && texture != keepTexture)
                UnityEngine.Object.Destroy(texture);
        }

        private static void SelectArtwork(Sprite sprite)
        {
            customArtworkSprite = sprite;
        }

        /// <summary>
        /// 해석하지 못한 이미지인지 봅니다. 그때와 수정 시각이 같으면 true, 파일을 고쳤으면(시각이 바뀜) 기록을 지우고 false입니다
        /// (2026-12-09, 60차 감사, R36). 수정 시각을 읽지 못하면 기억하지 않은 것으로 봅니다.
        /// </summary>
        internal static bool IsKnownBadArtwork(string normalizedPath)
        {
            if (string.IsNullOrEmpty(normalizedPath) ||
                !FailedArtworkWriteTimeUtc.TryGetValue(normalizedPath, out DateTime failedAt))
                return false;

            DateTime now = PathHelper.GetLastWriteTimeUtcOrMin(normalizedPath);
            if (failedAt != DateTime.MinValue && failedAt == now)
                return true;

            FailedArtworkWriteTimeUtc.Remove(normalizedPath);
            return false;
        }

        /// <summary>해석하지 못한 이미지를 기억하고, 처음 한 번만 경고합니다(<paramref name="reason"/>가 null이면 경고는 부르는 쪽이 이미 남김).</summary>
        internal static void MarkArtworkFailed(string normalizedPath, string reason)
        {
            if (string.IsNullOrEmpty(normalizedPath))
                return;

            DateTime writeTime = PathHelper.GetLastWriteTimeUtcOrMin(normalizedPath);
            bool isNew = !FailedArtworkWriteTimeUtc.TryGetValue(normalizedPath, out DateTime previous) || previous != writeTime;
            FailedArtworkWriteTimeUtc[normalizedPath] = writeTime;
            if (isNew && reason != null)
                MelonLogger.Warning($"[CustomAssetManager] {reason}: {Path.GetFileName(normalizedPath)} - 파일을 고칠 때까지 다시 읽지 않습니다.");
        }

        private static void CompleteArtworkRequest(string path, Sprite sprite)
        {
            if (!PendingArtworkCallbacks.TryGetValue(
                path,
                out List<Action<Sprite>> callbacks))
            {
                return;
            }

            PendingArtworkCallbacks.Remove(path);
            if (sprite == null)
            {
                return;
            }

            for (int i = 0; i < callbacks.Count; i++)
                InvokeArtworkCallback(callbacks[i], sprite);
        }

        /// <summary>
        /// 아트워크 완료 콜백 하나를 부르고, 콜백의 예외는 로그로만 남깁니다. 예전에는 비동기 완료 경로만 감싸고 캐시 적중 경로는
        /// 그대로 불러, 같은 콜백이 캐시에 있을 때만 예외를 부르는 쪽(곡 선택 훅)으로 흘렸습니다(152차 감사).
        /// </summary>
        internal static void InvokeArtworkCallback(Action<Sprite> callback, Sprite sprite)
        {
            if (callback == null)
                return;

            try
            {
                callback(sprite);
            }
            catch (Exception ex)
            {
                ModLog.Warning(
                    $"[CustomAssetManager] 아트워크 완료 콜백 실패: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 현재 선택된 앨범의 아트워크를 반환합니다.
        /// 캐시 히트 시 선택 참조를 갱신하고, 이미지가 없으면 null로 비워 이전 곡 아트워크 누수를 막습니다.
        /// 디바운스 완료 전 빠르게 플레이에 진입했을 때는 동기 로드로 즉시 확보합니다.
        /// </summary>
        public static Sprite GetCurrentAlbumArtwork()
        {
            string imageFile = AlbumManager.GetCurrentImageFile();
            string normalizedPath = PathHelper.GetExistingFullPathOrNull(imageFile);
            if (normalizedPath == null)
            {
                customArtworkSprite = null;
                return null;
            }

            if (TryGetCustomArtwork(normalizedPath, out Sprite cached))
            {
                SelectArtwork(cached);
                return cached;
            }

            customArtworkSprite = null;
            LoadCustomArtwork(normalizedPath);
            return customArtworkSprite;
        }

        public static void SetCustomChartSelected(bool selected)
        {
            isCustomChartSelected = selected;
            if (!selected)
                ClearRequestedArtwork();
        }
        public static bool IsCustomChartSelected() => isCustomChartSelected;

        public static bool IsSceneWhereInjectionDisallowed()
        {
            try
            {
                // 이름은 씬 핸들이 바뀔 때만 다시 읽습니다(매 프레임 불리는 경로라 문자열 할당을 피함, P11).
                string name = ActiveSceneName.Current;
                return GameSceneNames.IsInjectionDisallowed(name);
            }
            catch (Exception ex)
            {
                ModLog.RecordUpdateSignal("[CustomAssetManager]", ex);
                return false;
            }
        }

        public static bool ShouldInjectCustomContent()
        {
            return !IsSceneWhereInjectionDisallowed() && IsCustomChartSelected();
        }

        /// <summary>
        /// 비동기 아트워크 콜백 시점에 현재 선택된 앨범의 이미지가 여전히 요청한 경로인지 확인합니다.
        /// </summary>
        public static bool IsCurrentAlbumArtwork(string requestedFullPath)
        {
            string currentPath = AlbumManager.GetCurrentImageFile();
            if (string.IsNullOrWhiteSpace(currentPath) || string.IsNullOrWhiteSpace(requestedFullPath))
                return false;

            string currentFullPath = PathHelper.GetFullPathOrNull(currentPath);
            return currentFullPath != null &&
                string.Equals(currentFullPath, requestedFullPath, StringComparison.OrdinalIgnoreCase);
        }
    }
}
