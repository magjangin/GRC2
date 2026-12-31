using System;
using System.Collections;
using System.IO;
using MelonLoader;
using UnityEngine;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using HarmonyLib;
using IntiCreates;
using TMPro;

namespace GRC2.Harmony
{
    /// <summary>
    /// cRythmGameResultSceneUpdater.initializePreFade를 직접 후킹해서 아트워크/곡 제목을 주입합니다.
    /// 씬 로드 이벤트 이후 GameObject 경로를 탐색하며 재시도 폴링하던 기존 ResultSceneInjector 방식과 달리,
    /// 게임이 실제로 필드를 세팅하는 시점(__instance)에 직접 접근하므로 타이밍 경쟁이 없습니다.
    /// </summary>
    public static class ResultSceneUpdaterPatch
    {
        private const float ArtworkFadeWaitTimeoutSeconds = 10f;

        private static soRythmGameMusicDataMap.MusicID? _activeTemplateMusicId;

        [HarmonyPatch(typeof(cRythmGameResultSceneUpdater), "initializePreFade")]
        private static class InitializePreFadePatch
        {
            [HarmonyPrefix]
            private static void Prefix(
                cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
                out soRythmGameMusicDataMap.MusicID? __state)
            {
                InitializePreFadePrefix(sceneInitParam, out __state);
            }

            [HarmonyPostfix]
            private static void Postfix(
                cRythmGameResultSceneUpdater __instance,
                cRythmGameResultSceneManageObject.InitializeParam sceneInitParam)
            {
                InitializePreFadePostfix(__instance, sceneInitParam);
            }

            [HarmonyFinalizer]
            private static void Finalizer(
                cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
                soRythmGameMusicDataMap.MusicID? __state)
            {
                InitializePreFadeFinalizer(sceneInitParam, __state);
            }
        }

        private static readonly LazyFieldRef<cRythmGameResultSceneUpdater, cUIMusicLVLoopImage> MusicLvUiRef =
            new LazyFieldRef<cRythmGameResultSceneUpdater, cUIMusicLVLoopImage>("mMusicLVUI");

        private static readonly LazyFieldRef<cRythmGameResultSceneUpdater, TextMeshProUGUI> MusicNameTextRef =
            new LazyFieldRef<cRythmGameResultSceneUpdater, TextMeshProUGUI>("mMusicNameText");

        private static readonly LazyFieldRef<cRythmGameResultSceneUpdater, UnityEngine.UI.Image> ArtworkImageRef =
            new LazyFieldRef<cRythmGameResultSceneUpdater, UnityEngine.UI.Image>("mArtWorkImage");

        /// <summary>
        /// 원본 initializePreFade는 시작 직전 문지기(coOpenPreMusicStartWindow)가 원본 곡
        /// 정보 조회용으로 임시로 빌린 템플릿 곡 ID(sceneInitParam.musicData.id)를 그대로
        /// 세이브 인덱스로 써서 하이스코어/클리어뱃지를 비교·갱신하고 setDirty()까지
        /// 호출합니다. 여기서 실제 커스텀 곡 ID로 되돌리지 않으면 커스텀 차트의 플레이
        /// 결과가 엉뚱한 실제 곡의 저장 슬롯을 덮어씁니다.
        /// </summary>
        public static void InitializePreFadePrefix(
            cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
            out soRythmGameMusicDataMap.MusicID? __state)
        {
            __state = null;
            _activeTemplateMusicId = null;
            try
            {
                if (sceneInitParam == null || !CustomAssetManager.IsCustomChartSelected())
                    return;

                soRythmGameMusicDataMap.MusicID? customMusicId = AlbumManager.GetCurrentMusicID();
                if (customMusicId == null)
                    return;

                // 결과 화면 Retry 시 mSceneInitializeParam.musicData를 그대로 FairyModeScene으로
                // 넘기므로, 세이브 갱신이 끝난 뒤 Finalizer에서 템플릿 원본 ID로 되돌릴 수 있게 기억해 둡니다.
                // 또한 coLoadAssets 코루틴 시작 시 구조체 복사본의 id도 템플릿으로 되돌릴 수 있게 보관합니다.
                __state = sceneInitParam.musicData.id;
                _activeTemplateMusicId = __state;
                sceneInitParam.musicData.id = customMusicId.Value;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "InitializePreFadePrefix 오류");
            }
        }

        public static void InitializePreFadePostfix(
            cRythmGameResultSceneUpdater __instance,
            cRythmGameResultSceneManageObject.InitializeParam sceneInitParam)
        {
            try
            {
                if (__instance == null || __instance.gameObject == null) return;
                if (!CustomAssetManager.IsCustomChartSelected()) return;

                MelonLogger.Msg("[ResultSceneUpdaterPatch] initializePreFade 후킹 진입");

                ApplyMusicNameText(__instance);
                ApplyDifficultyLevel(__instance, sceneInitParam);
                QueueArtwork(__instance);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[ResultSceneUpdaterPatch]", "InitializePreFadePostfix 오류");
            }
        }

        /// <summary>
        /// initializePreFade 중간에 예외가 나더라도 sceneInitParam.musicData.id를 템플릿 원본 ID로 복원해
        /// Retry 시 Addressables 키 조회 실패가 나지 않도록 Finalizer로 보장합니다.
        /// </summary>
        public static void InitializePreFadeFinalizer(
            cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
            soRythmGameMusicDataMap.MusicID? __state)
        {
            try
            {
                _activeTemplateMusicId = null;
                RestoreTemplateMusicId(sceneInitParam, __state);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "InitializePreFadeFinalizer 오류");
            }
        }

        internal static void RestoreTemplateMusicId(
            cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
            soRythmGameMusicDataMap.MusicID? originalTemplateId)
        {
            try
            {
                if (sceneInitParam == null || !originalTemplateId.HasValue)
                    return;

                sceneInitParam.musicData.id = originalTemplateId.Value;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "템플릿 MusicID 복원 오류");
            }
        }

        internal static void RestoreCoLoadAssetsMusicId(ref soRythmGameMusicDataMap.MusicData musicData)
        {
            try
            {
                if (_activeTemplateMusicId.HasValue)
                {
                    musicData.id = _activeTemplateMusicId.Value;
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "coLoadAssets 템플릿 MusicID 복원 오류");
            }
        }

        [HarmonyPatch(typeof(cRythmGameResultSceneUpdater), "coLoadAssets")]
        private static class CoLoadAssetsPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ref soRythmGameMusicDataMap.MusicData musicData)
            {
                RestoreCoLoadAssetsMusicId(ref musicData);
            }
        }

        /// <summary>
        /// 실제로 플레이한 난이도 "하나"의 레벨 숫자만 mMusicLVUI.setLV(int)로 덮어씁니다.
        /// (기존 ResultSceneInjector 폴백은 4개 난이도를 모두 이어붙여 mDifficultyText에 덮어쓰는 버그가 있었음)
        /// </summary>
        private static void ApplyDifficultyLevel(
            cRythmGameResultSceneUpdater updater,
            cRythmGameResultSceneManageObject.InitializeParam sceneInitParam)
        {
            try
            {
                var songInfo = AlbumManager.GetCurrentSongInfo();
                if (songInfo?.DifficultyNumbers == null || songInfo.DifficultyNumbers.Count == 0) return;

                if (sceneInitParam == null || !MusicLvUiRef.IsAvailable) return;

                int difficultyIndex = (int)sceneInitParam.difficulty;
                if (difficultyIndex < 0 || difficultyIndex >= SongInfo.DifficultyKeys.Length) return;

                string key = SongInfo.DifficultyKeys[difficultyIndex];
                if (!songInfo.DifficultyNumbers.TryGetValue(key, out int level)) return;

                var musicLvUi = MusicLvUiRef[updater];
                if (musicLvUi == null || musicLvUi.gameObject == null) return;

                musicLvUi.setLV(level);
                MelonLogger.Msg($"[ResultSceneUpdaterPatch] ✅ 난이도 레벨 직접 적용: {key} = {level}");
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "ApplyDifficultyLevel 오류");
            }
        }

        private static void ApplyMusicNameText(cRythmGameResultSceneUpdater updater)
        {
            try
            {
                var songInfo = AlbumManager.GetCurrentSongInfo();
                if (songInfo == null || string.IsNullOrEmpty(songInfo.Title)) return;

                if (!MusicNameTextRef.IsAvailable) return;

                var textComponent = MusicNameTextRef[updater];
                if (textComponent == null || textComponent.gameObject == null)
                {
                    MelonLogger.Warning("[ResultSceneUpdaterPatch] mMusicNameText가 아직 설정되지 않았습니다.");
                    return;
                }

                textComponent.text = songInfo.Title;
                MelonLogger.Msg($"[ResultSceneUpdaterPatch] ✅ 곡 제목 직접 적용: {songInfo.Title}");

                // 결과 화면 제목 한자 □ 조사용 진단(알려진_문제 L2). initializePreFade가 두 번 불려도 한 번만 돕니다.
                ResultScreenDiagnostics.Run(textComponent);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[ResultSceneUpdaterPatch]", "ApplyMusicNameText 오류");
            }
        }

        private static void QueueArtwork(cRythmGameResultSceneUpdater updater)
        {
            string requestedPath = PathHelper.GetExistingFullPathOrNull(AlbumManager.GetCurrentImageFile());
            if (string.IsNullOrEmpty(requestedPath))
                return;

            if (CustomAssetManager.TryGetCustomArtwork(
                requestedPath,
                out Sprite cachedSprite) &&
                cachedSprite != null &&
                cachedSprite.texture != null)
            {
                MelonCoroutines.Start(
                    WaitAndApplyArtwork(updater, cachedSprite));
                return;
            }

            CustomAssetManager.RequestCustomArtwork(
                requestedPath,
                sprite =>
                {
                    if (updater == null ||
                        !updater ||
                        sprite == null ||
                        sprite.texture == null ||
                        !CustomAssetManager.IsCustomChartSelected() ||
                        !CustomAssetManager.IsCurrentAlbumArtwork(requestedPath))
                    {
                        return;
                    }

                    MelonCoroutines.Start(
                        WaitAndApplyArtwork(updater, sprite));
                });
        }

        private static IEnumerator WaitAndApplyArtwork(
            cRythmGameResultSceneUpdater updater,
            Sprite customSprite)
        {
            if (updater == null || !updater || customSprite == null || customSprite.texture == null)
                yield break;

            float timeout = ArtworkFadeWaitTimeoutSeconds;
            while (timeout > 0f)
            {
                // 씬이 폐기되면 updater도 파괴됩니다.
                if (updater == null || !updater)
                    yield break;

                try
                {
                    if (updater.isAbleFadeOpenOnSceneStart())
                        break;
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("result-fade-check", $"[ResultSceneUpdaterPatch] 페이드 준비 확인 오류: {ex.Message}", ex);
                    yield break;
                }

                // 실제 시간으로 셉니다. 게임이 timeScale을 0으로 두는 구간이 있으면 deltaTime으로는 10초가 끝나지 않습니다.
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            if (updater == null || !updater || customSprite == null || customSprite.texture == null || !ArtworkImageRef.IsAvailable)
                yield break;

            try
            {
                var image = ArtworkImageRef[updater];
                if (image != null)
                {
                    image.sprite = customSprite;
                    MelonLogger.Msg("[ResultSceneUpdaterPatch] ✅ 아트워크 직접 적용 (initializePreFade 후킹 경로)");
                }
                else
                {
                    MelonLogger.Warning("[ResultSceneUpdaterPatch] mArtWorkImage가 설정되어 있지 않습니다.");
                }
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("result-artwork-apply", $"[ResultSceneUpdaterPatch] 아트워크 적용 오류: {ex.Message}", ex);
            }
        }
    }
}
