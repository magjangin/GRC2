using GRC2.Helpers;
using System;
using System.Collections;
using GRC2.Core;
using GRC2.Injectors;
using HarmonyLib;
using IntiCreates;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace GRC2.Harmony
{
    /// <summary>
    /// 곡 선택 화면에서 실제로 상태를 보정해야 하는 흐름만 처리합니다.
    /// </summary>
    public static class GameFlowHooks
    {
        /// <summary>cMusicSelectSceneUIUpdater.initializePreDataLoad가 실행되는 동안에만 true입니다.</summary>
        private static bool _inMusicSelectPreDataLoad;

        /// <summary>시작 확인 팝업에서 실제 게임 시작을 눌렀을 때만 true입니다(취소 시 템플릿 ID를 되돌릴지 판단).</summary>
        private static bool _startedRhythmGameFromPopup;

        public sealed class PopupMusicIdState
        {
            public readonly soRythmGameMusicDataMap.MusicID OriginalId;
            public readonly soRythmGameMusicDataMap.MusicID TemplateId;

            public PopupMusicIdState(
                soRythmGameMusicDataMap.MusicID originalId,
                soRythmGameMusicDataMap.MusicID templateId)
            {
                OriginalId = originalId;
                TemplateId = templateId;
            }
        }

        public static void InitializePreDataLoadPrefix()
        {
            try
            {
                _inMusicSelectPreDataLoad = true;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("gameflow-predataload-prefix", $"[GameFlowHooks] initializePreDataLoad 전처리 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Finalizer라서 원본이 예외를 던져도 실행됩니다(반환형이 void면 원본 예외는 그대로 전파됩니다).
        /// 플래그가 켜진 채 남으면 갤러리 등 다른 화면에서 커스텀 ID가 다시 "사용 가능"으로 보입니다.
        /// </summary>
        public static void InitializePreDataLoadFinalizer()
        {
            try
            {
                _inMusicSelectPreDataLoad = false;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("gameflow-predataload-finalizer", $"[GameFlowHooks] initializePreDataLoad 정리 오류: {ex.Message}", ex);
            }
        }

        public static void BackToPreScreenPrefix()
        {
            try
            {
                // 곧 씬이 폐기되므로 원본 AudioSource를 전역 복원하지 않고 캐시만 비웁니다.
                CustomBgmPlayer.Cleanup();
                PreviewAudioManager.DiscardMutedSourceState();
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[GameFlowHooks] backToPreScreen 정리 오류: {ex.Message}", ex);
            }
        }

        public static void BackToPreScreenPostfix()
        {
            try
            {
                // 원본 backToPreScreen이 setCurrentSelectDataToGameData(false)로 lastPlayedMusicID를 저장한 뒤에
                // 커스텀 선택·텍스트 치환을 꺼서, 이후 MainMenu -> Gallery(튜토리얼) 등으로 새지 않게 합니다.
                AudioClipPatch.ResetHandledSelection();
                CustomAssetManager.SetCustomChartSelected(false);
                TextPatch.EnableTextReplacement(false);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[GameFlowHooks] backToPreScreen 후처리 정리 오류: {ex.Message}", ex);
            }
        }

        public static void StartRythmGamePrefix()
        {
            try
            {
                _startedRhythmGameFromPopup = true;
                CustomBgmPlayer.Cleanup();
                PreviewAudioManager.DiscardMutedSourceState();

                // 직전 커스텀 곡의 종료 시간이 다음 플레이에 적용되지 않도록 초기화합니다.
                BgmFinishTimeManager.Reset();
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[GameFlowHooks] startRythmGame 정리 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 원본 팝업은 MusicDataMap에 존재하는 MusicID가 필요합니다.
        /// 커스텀 선택일 때만 같은 캐릭터의 실제 첫 곡 ID로 임시 치환합니다.
        /// </summary>
        public static void CoOpenPreMusicStartWindowPrefix(
            cMusicSelectSceneUIUpdater __instance,
            out PopupMusicIdState __state)
        {
            __state = null;
            _startedRhythmGameFromPopup = false;
            try
            {
                if (__instance == null || !CustomAssetManager.ShouldInjectCustomContent())
                    return;

                AlbumInfo album = AlbumManager.GetCurrentAlbum();
                if (album == null)
                    return;

                string artistId = album.SongInfo?.Character;
                if (string.IsNullOrWhiteSpace(artistId))
                    artistId = album.SongInfo?.Artist;

                soRythmGameMusicDataMap.MusicID previousMusicId = __instance.mCurentMusicId;
                var firstSong = string.IsNullOrWhiteSpace(artistId)
                    ? null
                    : AlbumManager.GetArtistFirstSong(artistId);
                soRythmGameMusicDataMap.MusicID? firstMusicId = firstSong?.musicId;
                string firstTitle = firstSong?.title;

                if (firstMusicId == null)
                {
                    MusicScrollViewHooks.TryGetTemplateSong(
                        previousMusicId,
                        out firstMusicId,
                        out firstTitle);
                }

                if (firstMusicId == null)
                {
                    // 곡 목록 주입이 템플릿 곡을 늘 등록하므로 여기까지 오면 목록 구조가 바뀐 신호입니다. 팝업은 원본에 없는 ID로 열립니다(61차 감사, R37).
                    string message = $"[GameFlowHooks] '{artistId ?? "unknown"}'에 대응하는 원본 기준 곡을 찾지 못했습니다.";
                    MelonLogger.Warning(message);
                    GameCompatibility.RecordRuntimeIssue("popup-template-missing",
                        "[호환성] 시작 확인 팝업에 빌려 쓸 원본 곡(템플릿)을 찾지 못했습니다 - 곡 목록 주입(MusicScrollViewHooks)이 템플릿을 등록하지 못했습니다(HOOK_MAP.md).");
                    return;
                }

                if (previousMusicId != firstMusicId.Value)
                {
                    __instance.mCurentMusicId = firstMusicId.Value;
                    __state = new PopupMusicIdState(previousMusicId, firstMusicId.Value);
                }

                AlbumManager.RegisterOriginalTitle(firstMusicId.Value, firstTitle);
            }
            catch (Exception ex)
            {
                ModLog.Warning(
                    $"[GameFlowHooks] coOpenPreMusicStartWindow MusicID 보정 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 시작 확인 팝업을 취소하고 곡 선택으로 돌아온 경우 임시 치환했던 mCurentMusicId를
        /// 원래 커스텀 곡 ID로 복원합니다. (복원하지 않으면 그 템플릿 곡으로 이동 시 프리뷰가 멈춥니다.)
        /// </summary>
        public static void CoOpenPreMusicStartWindowPostfix(
            cMusicSelectSceneUIUpdater __instance,
            ref IEnumerator __result,
            PopupMusicIdState __state)
        {
            try
            {
                if (__state == null || __result == null)
                    return;

                __result = RestoreMusicIdAfterPopupCoroutine(__instance, __result, __state);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[GameFlowHooks] coOpenPreMusicStartWindow 후처리 오류: {ex.Message}", ex);
            }
        }

        internal static IEnumerator RestoreMusicIdAfterPopupCoroutine(
            cMusicSelectSceneUIUpdater updater,
            IEnumerator original,
            PopupMusicIdState state)
        {
            try
            {
                while (original.MoveNext())
                    yield return original.Current;
            }
            finally
            {
                try
                {
                    (original as IDisposable)?.Dispose();
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("gameflow-popup-dispose", $"[GameFlowHooks] 팝업 코루틴 정리 오류: {ex.Message}", ex);
                }

                try
                {
                    if (!_startedRhythmGameFromPopup &&
                        updater != null &&
                        updater.mCurentMusicId == state.TemplateId)
                    {
                        updater.mCurentMusicId = state.OriginalId;
                    }
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("gameflow-popup-restore", $"[GameFlowHooks] 팝업 MusicID 복원 오류: {ex.Message}", ex);
                }
            }
        }

        /// <summary>
        /// setCurrentSelectDataToGameData는 위 coOpenPreMusicStartWindow가 빌려간 템플릿 곡
        /// ID(mCurentMusicId)를 그대로 lastPlayedMusicID/playerMusicData[].isNew에 저장합니다.
        /// mCurentMusicId 자체를 되돌리면 startRythmGame 이후 씬 전환 로직이 실제 MusicData를
        /// 필요로 하는 지점에서 깨져 컷인 씬이 멈추는 회귀가 났던 적이 있어(HOOK_MAP.md 참조),
        /// 여기서는 그 필드는 건드리지 않고 원본이 이미 저장을 마친 "직후"에 세이브 값만
        /// 실제 커스텀 ID로 다시 고쳐씁니다.
        /// </summary>
        public static void SetCurrentSelectDataToGameDataPostfix(bool isRhythmGameStart)
        {
            try
            {
                if (!CustomAssetManager.IsCustomChartSelected())
                    return;

                soRythmGameMusicDataMap.MusicID? currentMusicId = AlbumManager.GetCurrentMusicID();
                if (currentMusicId == null)
                    return;

                soRythmGameMusicDataMap.MusicID customMusicId = currentMusicId.Value;
                sSaveDataDirector saveDirector = SingletonMonoBehaviour<sSaveDataDirector>.Instance;
                sSaveDataDirector.SavableGameData gameData = saveDirector != null ? saveDirector.getCurrentActiveGameData() : null;
                if (gameData == null || gameData.playerData == null)
                    return;

                if (gameData.playerData.lastPlayedMusicID == customMusicId)
                    return;

                soRythmGameMusicDataMap.MusicID previousId = gameData.playerData.lastPlayedMusicID;
                gameData.playerData.lastPlayedMusicID = customMusicId;

                if (isRhythmGameStart)
                {
                    var musicData = gameData.playerMusicData;
                    int index = (int)customMusicId;
                    if (musicData != null && index >= 0 && index < musicData.Length && musicData[index] != null)
                    {
                        musicData[index].isNew = false;
                    }
                }

                MelonLogger.Msg(
                    $"[GameFlowHooks] setCurrentSelectDataToGameData 보정: lastPlayedMusicID {previousId} -> {customMusicId} (isRhythmGameStart={isRhythmGameStart})");
            }
            catch (Exception ex)
            {
                ModLog.Warning(
                    $"[GameFlowHooks] setCurrentSelectDataToGameData 보정 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 커스텀 MusicID는 원본 mMusicDataList에 실제 항목이 없어 getIsUsableMusicID가 항상
        /// false를 반환합니다. 그 결과 곡 선택 씬 재진입 시 getMusicIDUsable이 lastPlayedMusicID를
        /// 무시하고 FIRST_VER_DATA_TOP으로 되돌아가, 위에서 저장을 바로잡아도 커서가 여전히
        /// 엉뚱한 곡에 위치합니다. 등록된 커스텀 ID에 한해 "사용 가능"으로 인정해 되돌려줍니다.
        ///
        /// 이 인정은 곡 선택 씬의 initializePreDataLoad가 실행되는 동안에만 합니다. getIsUsableMusicID는
        /// 갤러리 기록/통계 화면(0~511 전체를 돌며 곡 정보를 조회)과 세이브 초기화도 부르는데, 그쪽에서
        /// 커스텀 ID를 "사용 가능"으로 알리면 존재하지 않는 곡이 목록·통계에 끼어듭니다.
        /// 곡 선택에서 커스텀 ID의 사용 가능 여부를 묻는 곳은 initializePreDataLoad의
        /// getMusicIDUsable(lastPlayedMusicID) 하나뿐입니다.
        /// </summary>
        public static void GetIsUsableMusicIDPostfix(soRythmGameMusicDataMap.MusicID id, ref bool __result)
        {
            try
            {
                if (__result || !_inMusicSelectPreDataLoad)
                    return;

                if (AlbumManager.IsCustomChartMusicID(id))
                {
                    __result = true;
                    MelonLogger.Msg($"[GameFlowHooks] getIsUsableMusicID 보정: {id} -> true (커스텀 곡)");
                }
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("gameflow-usable-id", $"[GameFlowHooks] getIsUsableMusicID 보정 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 팝업의 원본 artwork 로딩이 끝난 직후 실제 Image 필드에 커스텀 이미지를 적용합니다.
        /// </summary>
        public static void PreMusicStartWindowOpenedPostfix(cMusicSelectPreMusicStartWindowManager __instance)
        {
            try
            {
                if (__instance == null || !CustomAssetManager.ShouldInjectCustomContent())
                    return;

                string imageFile = AlbumManager.GetCurrentImageFile();
                if (string.IsNullOrWhiteSpace(imageFile))
                    return;

                if (!PreMusicStartWindowOpenedPatch.ArtworkImageRef.IsAvailable)
                    return;

                Image artworkImage = PreMusicStartWindowOpenedPatch.ArtworkImageRef[__instance];
                if (artworkImage == null)
                    return;

                if (CustomAssetManager.TryGetCustomArtwork(imageFile, out Sprite sprite) &&
                    sprite != null &&
                    sprite.texture != null)
                {
                    artworkImage.sprite = sprite;
                    return;
                }

                string requestedImage = PathHelper.GetFullPathOrNull(imageFile);
                if (string.IsNullOrEmpty(requestedImage))
                    return;

                CustomAssetManager.RequestCustomArtwork(
                    requestedImage,
                    loadedSprite =>
                    {
                        if (loadedSprite == null ||
                            loadedSprite.texture == null ||
                            artworkImage == null ||
                            !CustomAssetManager.ShouldInjectCustomContent() ||
                            !CustomAssetManager.IsCurrentAlbumArtwork(requestedImage))
                        {
                            return;
                        }

                        artworkImage.sprite = loadedSprite;
                    });
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[GameFlowHooks] 시작 전 아트워크 적용 오류: {ex.Message}", ex);
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "backToPreScreen")]
        private static class BackToPreScreenPatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                BackToPreScreenPrefix();
            }

            [HarmonyPostfix]
            private static void Postfix()
            {
                BackToPreScreenPostfix();
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "startRythmGame")]
        private static class StartRythmGamePatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                StartRythmGamePrefix();
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "coOpenPreMusicStartWindow")]
        private static class OpenPreMusicStartWindowPatch
        {
            [HarmonyPrefix]
            private static void Prefix(
                cMusicSelectSceneUIUpdater __instance,
                out PopupMusicIdState __state)
            {
                CoOpenPreMusicStartWindowPrefix(__instance, out __state);
            }

            [HarmonyPostfix]
            private static void Postfix(
                cMusicSelectSceneUIUpdater __instance,
                ref IEnumerator __result,
                PopupMusicIdState __state)
            {
                CoOpenPreMusicStartWindowPostfix(__instance, ref __result, __state);
            }
        }

        [HarmonyPatch(typeof(cMusicSelectPreMusicStartWindowManager), "updateDispParam")]
        private static class PreMusicStartWindowOpenedPatch
        {
            internal static readonly LazyFieldRef<cMusicSelectPreMusicStartWindowManager, Image> ArtworkImageRef =
                new LazyFieldRef<cMusicSelectPreMusicStartWindowManager, Image>("mArtworkImage");

            [HarmonyPostfix]
            private static void Postfix(cMusicSelectPreMusicStartWindowManager __instance)
            {
                PreMusicStartWindowOpenedPostfix(__instance);
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "setCurrentSelectDataToGameData")]
        private static class SetCurrentSelectDataToGameDataPatch
        {
            [HarmonyPostfix]
            private static void Postfix(bool isRhythmGameStart)
            {
                SetCurrentSelectDataToGameDataPostfix(isRhythmGameStart);
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "initializePreDataLoad")]
        private static class InitializePreDataLoadPatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                InitializePreDataLoadPrefix();
            }

            [HarmonyFinalizer]
            private static void Finalizer()
            {
                InitializePreDataLoadFinalizer();
            }
        }

        [HarmonyPatch(typeof(soRythmGameMusicDataMap), "getIsUsableMusicID")]
        private static class GetIsUsableMusicIDPatch
        {
            [HarmonyPostfix]
            private static void Postfix(soRythmGameMusicDataMap.MusicID id, ref bool __result)
            {
                GetIsUsableMusicIDPostfix(id, ref __result);
            }
        }
    }
}
