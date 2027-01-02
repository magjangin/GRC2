using System;
using System.Collections.Generic;

namespace GRC2.Helpers
{
    /// <summary>
    /// 검증 빌드에서 훅 대상 메서드의 본문 지문(<see cref="MethodFingerprint"/>, 2026-12-12, 111차 감사, 알려진_문제 R47).
    /// 게임이 업데이트되면 시작 점검이 이 표와 비교해 "훅은 걸렸지만 내용이 바뀐 메서드"를 이름으로 알립니다.
    /// 새 빌드를 검증했거나 훅을 넣고 빼면 <c>HookBodyFingerprintsTests.Tested_MatchesTheGame</c>이 새 표를 출력합니다. 내용이 바뀐 메서드는 디컴파일본을
    /// 읽고 훅의 전제가 그대로인지 확인한 다음에 값을 바꾸세요.
    /// </summary>
    internal static class HookedMethodBodies
    {
        /// <summary>키는 <c>GameCompatibility.ExpectedPatchedMethods</c>와 같은 <c>형식.메서드</c>입니다.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Tested = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Application.isDLCEnable"] = "98029bd2",
            ["MusicData.getArrangerText"] = "25a9b347",
            ["MusicData.getArtistText"] = "21dd89fa",
            ["MusicData.getCDTitleText"] = "2a1d754c",
            ["MusicData.getComposerText"] = "fc0ad083",
            ["MusicData.getGameTitleText"] = "05d095f3",
            ["MusicData.getLylicistText"] = "12cda370",
            ["MusicData.getNoteCreaterText"] = "3989788d",
            ["SteamAPI.Init"] = "7f5153d0",
            ["SteamAPI.RestartAppIfNecessary"] = "01cfc8ec",
            ["SteamAPI.RunCallbacks"] = "06a8b27d",
            ["SteamAPI.Shutdown"] = "458e46b2",
            ["SteamApps.BIsDlcInstalled"] = "610bb76c",
            ["SteamApps.GetCurrentGameLanguage"] = "50b3cab1",
            ["TMP_Text.set_text"] = "e14ca6f9",
            ["Text.set_text"] = "b9f61eb4",
            ["cDlcDirector.Initialize"] = "3431ac0d",
            ["cDlcDirector.IsNotYetPurchased"] = "94c90a08",
            ["cFairyModeNotesManager.countAllJudgeNum"] = "88dd26ff",
            ["cFairyModeNotesManager.createAllNote"] = "580c6a0f",
            ["cFairyModeNotesManager.setIsAutoPlay"] = "3d11cc2b",
            ["cMusicSelectArtWork.requestSetArtworkSprite"] = "4af0f63f",
            ["cMusicSelectArtWorkManager.requestSetMusicData"] = "e08b9bd3",
            ["cMusicSelectPreMusicStartWindowManager.updateDispParam"] = "6fa60469",
            ["cMusicSelectSceneSelectingMusicUI.setDispMusicData"] = "9e12ea14",
            ["cMusicSelectSceneUIUpdater.backToPreScreen"] = "d4424ee3",
            ["cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow"] = "78001b98",
            ["cMusicSelectSceneUIUpdater.initalizeForFirstScreen"] = "40b02fe0",
            ["cMusicSelectSceneUIUpdater.initializePreDataLoad"] = "61953422",
            ["cMusicSelectSceneUIUpdater.noticeChangedMusic"] = "bdad533f",
            ["cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData"] = "fa36109e",
            ["cMusicSelectSceneUIUpdater.startRythmGame"] = "54bd23a3",
            ["cMusicSelectScrollView.doFilterMusicList"] = "1d1a15df",
            ["cMusicSelectScrollView.initializeMusicDataByDefault"] = "cd9725c1",
            ["cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow"] = "3ea0f101",
            ["cNotecWorkBase.getNoteSpeed"] = "98e38042",
            ["cNotecWorkBase.onJudgeMent"] = "c8ba27b3",
            ["cNotecWorkBase.simulate"] = "90b51373",
            ["cPlayMovieSceneManager.requestPlay"] = "2c54624a",
            ["cRythmGameManager.coMonitorGameEnd"] = "5660f211",
            ["cRythmGameResultSceneUpdater.coLoadAssets"] = "21e3528a",
            ["cRythmGameResultSceneUpdater.coUpdateResultAnim"] = "bd2e78f4",
            ["cRythmGameResultSceneUpdater.initializePreFade"] = "c88df7ed",
            ["sAddressableDirector.isNotYetPurchased"] = "41255ac1",
            ["sAddressableDirector.isUsableDlc"] = "4acde288",
            ["sSaveDataDirector.requestGameDataSaveToFile"] = "3292dd42",
            ["soRythmGameMusicDataMap.getIsUsableMusicID"] = "da2f5d33",
        };
    }
}
