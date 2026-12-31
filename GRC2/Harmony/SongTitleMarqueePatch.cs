using GRC2.Helpers;
using System;
using GRC2.Core;
using HarmonyLib;
using IntiCreates;
using TMPro;

namespace GRC2.Harmony
{
    /// <summary>
    /// 곡 선택 화면에서 선택한 곡의 제목(큰 막대)이 칸보다 길면 옆으로 흘려 끝까지 보여 줍니다(<see cref="TextMarquee"/>).
    /// 제목을 쓰는 setDispMusicData 뒤에 한 번 붙여 두면, 이후 제목이 바뀔 때마다 컴포넌트가 스스로 다시 잽니다.
    /// 원본 곡에도 똑같이 적용됩니다(넘치지 않는 제목은 아무것도 바꾸지 않습니다).
    /// </summary>
    public static class SongTitleMarqueePatch
    {
        private static readonly LazyFieldRef<cMusicSelectSceneSelectingMusicUI, TextMeshProUGUI> MusicNameText =
            new LazyFieldRef<cMusicSelectSceneSelectingMusicUI, TextMeshProUGUI>("mMusicNameText");

        [HarmonyPatch(typeof(cMusicSelectSceneSelectingMusicUI), nameof(cMusicSelectSceneSelectingMusicUI.setDispMusicData))]
        private static class SetDispMusicDataPatch
        {
            [HarmonyPostfix]
            private static void Postfix(cMusicSelectSceneSelectingMusicUI __instance)
            {
                try
                {
                    // 곡 선택 커서가 움직일 때마다 불리므로 필드가 없으면 경고를 반복하지 않고 조용히 넘어갑니다(경고는 LazyFieldRef가 한 번).
                    if (__instance == null || __instance.gameObject == null || !MusicNameText.IsAvailable)
                        return;

                    TextMarquee.Attach(MusicNameText[__instance]);
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("song-title-marquee", $"[제목 스크롤] 붙이기 실패: {ex.Message}", ex);
                }
            }
        }
    }
}
