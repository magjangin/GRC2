using GRC2.Core;
using HarmonyLib;
using IntiCreates;
using MelonLoader;
using System;
using System.IO;

namespace GRC2.Harmony
{
    /// <summary>
    /// 원본 noticeChangedMusic 완료 후 커스텀 선택 상태와 프리뷰를 동기화합니다.
    /// </summary>
    public static class AudioClipPatch
    {
        private static soRythmGameMusicDataMap.MusicID? _lastHandledMusicId;

        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "noticeChangedMusic")]
        private static class NoticeChangedMusicPatch
        {
            [HarmonyPrefix]
            private static void Prefix(
                cMusicSelectSceneUIUpdater __instance,
                soRythmGameMusicDataMap.MusicID nextMusicID)
            {
                NoticeChangedMusicPrefix(__instance, nextMusicID);
            }

            [HarmonyPostfix]
            private static void Postfix(
                cMusicSelectSceneUIUpdater __instance,
                soRythmGameMusicDataMap.MusicID nextMusicID)
            {
                NoticeChangedMusicPostfix(__instance, nextMusicID);
            }
        }

        private static bool IsAlreadyHandledCustomSong(soRythmGameMusicDataMap.MusicID nextMusicID)
        {
            return CustomAssetManager.IsCustomChartSelected() &&
                   _lastHandledMusicId == nextMusicID &&
                   AlbumManager.IsCustomChartMusicID(nextMusicID);
        }

        /// <summary>
        /// 원본 coChangePreviewBGM은 noticeChangedMusic 안에서 프리뷰 소스의 clip.name을 바로 읽습니다.
        /// 음소거하면서 clip을 비워 둔 상태면 NullReferenceException으로 원본 프리뷰가 나오지 않으므로(D1),
        /// 원본이 실행되기 전에 음소거를 풀어 clip을 돌려놓습니다. 커스텀 곡이면 postfix에서 다시 음소거합니다.
        /// 이미 처리된 같은 커스텀 곡의 중복 호출이면 음소거 유지 코루틴을 끊지 않도록 건너뜁니다.
        /// </summary>
        private static void NoticeChangedMusicPrefix(
            cMusicSelectSceneUIUpdater __instance,
            soRythmGameMusicDataMap.MusicID nextMusicID)
        {
            try
            {
                if (IsAlreadyHandledCustomSong(nextMusicID))
                {
                    return;
                }

                PreviewAudioManager.RestoreMutedAudioSources();
                PreviewAudioManager.ClearEmptyPreviewSource(__instance);
            }
            catch (Exception ex)
            {
                Helpers.ModLog.Warning($"[AudioClipPatch] 프리뷰 복원 전처리 오류: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 곡 선택 씬이 다시 열리면 같은 커스텀 곡을 다시 처리하도록 기억을 지웁니다.
        /// 기억이 남아 있으면 되돌아온 뒤 같은 곡을 골라도 프리뷰가 나오지 않았습니다(D2).
        /// </summary>
        public static void ResetHandledSelection()
        {
            _lastHandledMusicId = null;
        }

        private static void NoticeChangedMusicPostfix(
            cMusicSelectSceneUIUpdater __instance,
            soRythmGameMusicDataMap.MusicID nextMusicID)
        {
            try
            {
                if (!AlbumManager.IsCustomChartMusicID(nextMusicID))
                {
                    HandleNormalSongSelection();
                    return;
                }

                // 원본 UI가 같은 MusicID를 여러 번 알리는 경우 대용량 에셋 요청을
                // 반복해서 시작하지 않습니다.
                if (IsAlreadyHandledCustomSong(nextMusicID))
                {
                    return;
                }

                if (!AlbumManager.SelectAlbumByMusicID(nextMusicID))
                {
                    return;
                }

                _lastHandledMusicId = nextMusicID;
                CustomAssetManager.SetCustomChartSelected(true);
                TextPatch.EnableTextReplacement(true);

                PreviewAudioManager.StopPreviewAndAmbient(__instance);
                ArtworkUpdater.UpdateArtwork(__instance);

                string bgmFile = AlbumManager.GetCurrentBgmFile();
                if (!string.IsNullOrEmpty(bgmFile) && File.Exists(bgmFile))
                {
                    MelonCoroutines.Start(
                        CustomBgmPlayer.InjectCustomBgm(bgmFile));
                }
                else
                {
                    // BGM이 없는 커스텀 곡으로 옮겼을 때 이전 커스텀 곡의 프리뷰가 계속 남지 않게 정리합니다.
                    CustomBgmPlayer.Cleanup();
                }
            }
            catch (Exception ex)
            {
                Helpers.ModLog.Warning(
                    $"[AudioClipPatch] 곡 선택 동기화 실패: {ex.Message}", ex);
            }
        }

        private static void HandleNormalSongSelection()
        {
            _lastHandledMusicId = null;
            TextPatch.EnableTextReplacement(false);

            if (!CustomAssetManager.IsCustomChartSelected())
            {
                return;
            }

            CustomAssetManager.SetCustomChartSelected(false);
            CustomBgmPlayer.CleanupAndRestore();
        }

        /// <summary>
        /// 곡 선택 씬에 처음 진입할 때 lastPlayedMusicID가 커스텀 곡이면 원본 updateSelectingMusicData(isSceneFirst: true)가
        /// noticeChangedMusic을 부르지 않고 initalizeForFirstScreen에서 바로 프리뷰/환경음을 재생합니다.
        /// 여기서도 선택 상태를 동기화해 프리뷰 무음·아트워크·커스텀 곡 플래그가 어긋나지 않게 합니다.
        /// </summary>
        [HarmonyPatch(typeof(cMusicSelectSceneUIUpdater), "initalizeForFirstScreen")]
        private static class InitializeForFirstScreenPatch
        {
            [HarmonyPostfix]
            private static void Postfix(cMusicSelectSceneUIUpdater __instance)
            {
                try
                {
                    if (__instance == null)
                    {
                        return;
                    }

                    NoticeChangedMusicPostfix(__instance, __instance.mCurentMusicId);
                }
                catch (Exception ex)
                {
                    Helpers.ModLog.Warning($"[AudioClipPatch] 초기 화면 곡 동기화 실패: {ex.Message}", ex);
                }
            }
        }
    }
}
