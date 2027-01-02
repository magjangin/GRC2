using System;
using GRC2.Core;
using GRC2.Helpers;
using HarmonyLib;
using IntiCreates;
using IntiCreates.RythmGame;
using MelonLoader;

namespace GRC2.Harmony
{
    /// <summary>
    /// savecustomkey/config.txt의 BlockSave 값이 켜져 있으면 플레이 결과가 베스트 스코어/콤보/
    /// 클리어뱃지/세이브 파일에 반영되지 않도록 차단합니다. AutoPlay/AllPerfect와 별개로 독립
    /// 설정이므로, 두 기능이 꺼져 있어도 BlockSave=1이면 계속 차단됩니다.
    /// </summary>
    public static class RecordBlockPatch
    {
        private const string ResultSceneName = GameSceneNames.Result;

        public static bool ShouldBlock => CustomKeySettings.BlockSave;

        private static readonly LazyFieldRef<cRythmGameResultSceneUpdater, int> OldHighScoreRef =
            new LazyFieldRef<cRythmGameResultSceneUpdater, int>("mOldPlayHighScore");

        private sealed class Snapshot
        {
            public int MusicId;
            public int Difficulty;
            public int HighScore;
            public int MaxCombo;
            public int PlayCount;
            public ResultClearBadge PlayFlag;
        }

        /// <summary>
        /// ResultSceneUpdaterPatch가 커스텀 곡일 때 sceneInitParam.musicData.id를 실제 커스텀 MusicID로
        /// 바꿔치기하므로, Harmony 프리픽스 실행 순서에 의존하지 않고 이 메서드에서 직접 동일한 방식으로
        /// 실제 MusicID를 계산합니다.
        /// </summary>
        private static int ResolveMusicId(soRythmGameMusicDataMap.MusicData musicData)
        {
            if (CustomAssetManager.IsCustomChartSelected())
            {
                soRythmGameMusicDataMap.MusicID? customId = AlbumManager.GetCurrentMusicID();
                if (customId != null)
                {
                    return (int)customId.Value;
                }
            }

            return (int)musicData.id;
        }

        [HarmonyPatch(typeof(cRythmGameResultSceneUpdater), "initializePreFade")]
        private static class InitializePreFadePatch
        {
            [HarmonyPrefix]
            private static void Prefix(
                cRythmGameResultSceneManageObject.InitializeParam sceneInitParam,
                out Snapshot __state)
            {
                __state = null;
                try
                {
                    if (!ShouldBlock || sceneInitParam == null)
                        return;

                    __state = CaptureSnapshot(sceneInitParam);
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogWarning(ex, "[RecordBlockPatch]", "스냅샷 캡처 오류");
                }
            }

            [HarmonyFinalizer]
            private static void Finalizer(cRythmGameResultSceneUpdater __instance, Snapshot __state)
            {
                try
                {
                    if (!ShouldBlock)
                        return;

                    // 필드가 사라져도 아래 기록 원복은 계속해야 하므로 이 줄만 건너뜁니다.
                    ResetOldHighScore(__instance, "이전 하이스코어 초기화 오류");

                    if (__state == null)
                        return;

                    if (RestoreSnapshot(__state))
                        MelonLogger.Msg("[RecordBlockPatch] AutoPlay/판정조작 결과 기록 차단: 베스트/콤보/플레이수/클리어뱃지 원복");
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogException(ex, "[RecordBlockPatch]", "기록 원복 오류");
                }
            }
        }

        [HarmonyPatch(typeof(cRythmGameResultSceneUpdater), "coUpdateResultAnim")]
        private static class ResultAnimPatch
        {
            [HarmonyPrefix]
            private static void Prefix(cRythmGameResultSceneUpdater __instance)
            {
                try
                {
                    if (!ShouldBlock)
                        return;

                    ResetOldHighScore(__instance, "결과 애니메이션 이전 하이스코어 초기화 오류");
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogWarning(ex, "[RecordBlockPatch]", "결과 애니메이션 이전 하이스코어 초기화 오류");
                }
            }
        }

        [HarmonyPatch(typeof(sSaveDataDirector), "requestGameDataSaveToFile")]
        private static class RequestSavePatch
        {
            [HarmonyPrefix]
            private static bool Prefix()
            {
                try
                {
                    // 결과 씬에서만 막습니다. 예전에는 어디서든 막아서 세이브 파일이 없는 첫 부팅이 끝나지 않았고(A1),
                    // 옵션 같은 다른 설정도 디스크에 남지 않았습니다(A2). 결과 씬의 기록은 initializePreFade 후킹이 원복합니다.
                    if (!ShouldBlock || !IsResultScene())
                        return true;

                    MelonLogger.Msg("[RecordBlockPatch] AutoPlay/판정조작 결과 저장 차단: 결과 씬의 세이브 파일 저장 요청 스킵");
                    return false;
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogWarning(ex, "[RecordBlockPatch]", "세이브 저장 차단 확인 오류");
                    return true;
                }
            }
        }

        /// <summary>
        /// 기록 배열 네 개가 모두 있고 그 난이도 칸이 있는지. 예전에는 highScoreArray 길이만 봐서, 세이브 JSON에서 다른 배열이
        /// 짧거나 빠진 슬롯(손으로 고친 세이브, 게임 업데이트로 난이도 수가 바뀐 경우)이면 원복 도중 예외가 나 일부 값만 되돌아갔습니다.
        /// </summary>
        internal static bool HasRecordSlot(sSaveDataDirector.PlayerMusicPlayData playData, int difficulty)
        {
            return playData != null &&
                playData.highScoreArray != null &&
                playData.maxComboArray != null &&
                playData.playCountArray != null &&
                playData.playFlagArray != null &&
                HasRecordSlotLengths(
                    difficulty,
                    playData.highScoreArray.Length,
                    playData.maxComboArray.Length,
                    playData.playCountArray.Length,
                    playData.playFlagArray.Length);
        }

        internal static bool HasRecordSlotLengths(int difficulty, int highLen, int comboLen, int countLen, int flagLen)
        {
            return difficulty >= 0 &&
                difficulty < highLen &&
                difficulty < comboLen &&
                difficulty < countLen &&
                difficulty < flagLen;
        }

        private static Snapshot CaptureSnapshot(cRythmGameResultSceneManageObject.InitializeParam sceneInitParam)
        {
            if (!TryGetPlayerMusicData(out var playerMusicData))
                return null;

            int id = ResolveMusicId(sceneInitParam.musicData);
            int difficulty = (int)sceneInitParam.difficulty;
            if (id < 0 || id >= playerMusicData.Length)
                return null;

            var playData = playerMusicData[id];
            if (!HasRecordSlot(playData, difficulty))
                return null;

            return new Snapshot
            {
                MusicId = id,
                Difficulty = difficulty,
                HighScore = playData.highScoreArray[difficulty],
                MaxCombo = playData.maxComboArray[difficulty],
                PlayCount = playData.playCountArray[difficulty],
                PlayFlag = playData.playFlagArray[difficulty]
            };
        }

        private static bool RestoreSnapshot(Snapshot snapshot)
        {
            if (!TryGetPlayerMusicData(out var playerMusicData) ||
                snapshot.MusicId < 0 ||
                snapshot.MusicId >= playerMusicData.Length)
            {
                return false;
            }

            var playData = playerMusicData[snapshot.MusicId];
            if (!HasRecordSlot(playData, snapshot.Difficulty))
                return false;

            playData.highScoreArray[snapshot.Difficulty] = snapshot.HighScore;
            playData.maxComboArray[snapshot.Difficulty] = snapshot.MaxCombo;
            playData.playCountArray[snapshot.Difficulty] = snapshot.PlayCount;
            playData.playFlagArray[snapshot.Difficulty] = snapshot.PlayFlag;
            return true;
        }

        private static void ResetOldHighScore(cRythmGameResultSceneUpdater instance, string errorContext)
        {
            if (instance == null || instance.gameObject == null || !OldHighScoreRef.IsAvailable)
                return;

            try
            {
                OldHighScoreRef[instance] = 0;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[RecordBlockPatch]", errorContext);
            }
        }

        private static bool TryGetPlayerMusicData(out sSaveDataDirector.PlayerMusicPlayData[] playerMusicData)
        {
            var saveDirector = SingletonMonoBehaviour<sSaveDataDirector>.Instance;
            playerMusicData = saveDirector != null ? saveDirector.getCurrentActiveGameData()?.playerMusicData : null;
            return playerMusicData != null;
        }

        private static bool IsResultScene()
        {
            return ActiveSceneName.Is(ResultSceneName);
        }
    }
}
