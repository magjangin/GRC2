using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using HarmonyLib;
using IntiCreates;
using IntiCreates.RythmGame;
using IntiCreates.RythmGame.FairyMode;
using MelonLoader;
using UnityEngine;
using MusicID = IntiCreates.soRythmGameMusicDataMap.MusicID;

[assembly: MelonInfo(typeof(Playtest.Driver), "playtest", "1.0", "화영왕")]
[assembly: MelonGame]

namespace Playtest
{
    /// <summary>
    /// 타이틀 → 메인 메뉴 → 곡 선택 → 시험 곡 → 결과 화면까지 스스로 넘어갑니다. 노트는 자동 재생이 아니라 게임의 입력 함수로 직접 치고,
    /// 일부러 앞 절반은 늦게(+20ms), 뒤 절반은 빠르게(-20ms) 쳐서 판정바까지 확인합니다.
    /// 판정된 노트는 UserData\playtest-notes.txt에 "시각(초) 판정" 줄로 남기고, 놓침의 원인을 가리도록 "친 때(ms, 노트 기준) 그 프레임의 길이(ms)"를 덧붙입니다. 저장 파일에는 아무것도 쓰지 않습니다.
    /// </summary>
    public class Driver : MelonMod
    {
        private const string Song = "000 playtest";
        private const float Lean = 0.02f, SampleRate = 48000f;
        private static readonly List<string> Notes = new List<string>();
        private static string _scene = "";
        private static float _enteredAt, _nextTick, _middle = -1f, _lastReal;
        private static int _step, _lastSample;
        /// <summary>지금 치는 노트의 "친 때 프레임 길이"(ms). 치지 않았는데 판정되면(게임이 놓침 처리) NaN으로 남습니다.</summary>
        private static string _press = "NaN NaN";
        private static MusicID _music;
        private static cFairyModeNotesManager _play;
        private static Traverse _created;

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            _scene = sceneName ?? "";
            _enteredAt = Time.realtimeSinceStartup;
            LoggerInstance.Msg("SCENE " + _scene);
        }

        public override void OnUpdate()
        {
            try
            {
                AudioListener.volume = 0f;
                UnityEngine.Application.runInBackground = true;
                if (_step == 4) Press();
                float now = Time.realtimeSinceStartup;
                if (now < _nextTick) return;
                _nextTick = now + 0.25f;
                float stayed = now - _enteredAt;
                if (_step == 0 && _scene == "TitleScene" && stayed > 4f)
                {
                    _nextTick = now + 2f;
                    Traverse.Create(UnityEngine.Object.FindObjectOfType<cTitleSceneManageObject>()).Method("onAnyButton").GetValue();
                }
                else if (_step == 0 && _scene.StartsWith("MainMenu", StringComparison.Ordinal) && stayed > 4f)
                {
                    _step = 1;
                    UnityEngine.Object.FindObjectOfType<cMainMenuUIUpdater>().gui_changeScene_LiveMode();
                }
                else if (_step == 1 && _scene.StartsWith("MusicSelect", StringComparison.Ordinal) && stayed > 5f)
                {
                    if (!FindSong(out _music))
                    {
                        _step = 9;
                        LoggerInstance.Error($"FAIL 시험 곡 '{Song}'이 앨범 목록에 없음");
                        return;
                    }
                    _step = 2;
                    _enteredAt = now;
                    UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>().noticeChangedMusic(_music);
                }
                else if (_step == 2 && stayed > 4f)
                {
                    // 시작 확인 창을 거쳐야 모드가 커스텀 곡의 MusicID를 게임에 있는 곡으로 바꿔 끼웁니다
                    _step = 3;
                    _enteredAt = now;
                    UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>().gui_OnPushdStartGame();
                }
                else if (_step == 3 && stayed > 3f)
                {
                    _step = 4;
                    Traverse.Create(UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>()).Method("startRythmGame").GetValue();
                }
                else if (_step == 4 && _scene.IndexOf("Result", StringComparison.Ordinal) >= 0 && stayed > 3f)
                {
                    _step = 5;
                    File.WriteAllLines(Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "playtest-notes.txt"), Notes.ToArray());
                    LoggerInstance.Msg($"DONE {Notes.Count}");
                }
                else if (_step == 4 && _play == null)
                {
                    _play = UnityEngine.Object.FindObjectOfType<cFairyModeNotesManager>();
                    if (_play == null) return;
                    _created = Traverse.Create(_play).Field("mCreatedNoteArray");
                }
            }
            catch (Exception ex)
            {
                _nextTick = Time.realtimeSinceStartup + 2f;
                LoggerInstance.Error($"FAIL step{_step}: {ex}");
            }
        }

        /// <summary>GRC2 모드의 앨범 목록에서 시험 곡의 MusicID를 찾습니다(모드 DLL을 참조하지 않고 이름으로 부릅니다).</summary>
        private static bool FindSong(out MusicID id)
        {
            id = default;
            var albums = AccessTools.TypeByName("GRC2.Core.AlbumManager");
            foreach (var album in ((System.Collections.IEnumerable)Traverse.Create(albums).Method("GetAllAlbums").GetValue()).Cast<object>())
            {
                object info = Traverse.Create(album).Property("Value").GetValue();
                string folder = Traverse.Create(info).Property("AlbumFolderPath").GetValue<string>();
                if (Path.GetFileName(folder) != Song) continue;
                object found = AccessTools.Method(albums, "GetMusicIDByAlbum").Invoke(null, new[] { info });
                if (found == null) return false;
                id = (MusicID)found;
                return true;
            }
            return false;
        }

        private static void Press()
        {
            if (_play == null) return;
            var notes = _created.GetValue() as IEnumerable<cFairyModeNotesManager.CreatedNoteData>;
            if (notes == null) return;
            if (_middle < 0f)
            {
                var times = notes.Where(n => n != null && n.noteCreateData != null).Select(n => n.noteCreateData.perfectSample).ToList();
                if (times.Count == 0) return;
                _middle = times.Max() / 2f;
            }
            int now = _play.getCurrentJudgeSample();
            float frame = (now - _lastSample) * 1000f / SampleRate;
            // 게임이 통째로 멈춘 때를 로그에 남깁니다. 멈춘 사이 지나간 노트는 칠 수 없습니다.
            // Time.unscaledDeltaTime은 멈춘 다음 프레임에야 긴 값이 나오므로 실제 시계로 잽니다.
            float real = Time.realtimeSinceStartup;
            if (_lastReal > 0f && (real - _lastReal) * 1000f > 40f)
                MelonLogger.Msg(string.Format(CultureInfo.InvariantCulture, "[playtest] 멈춤 {0:F3} {1:F0}", _lastSample / SampleRate, (real - _lastReal) * 1000f));
            _lastReal = real;
            _lastSample = now;
            foreach (var note in notes)
            {
                if (note == null || note.isJudged || note.isRemoved || note.noteCreateData == null || note.noteCreateData.noteTypeID != NoteTypeId.Touch) continue;
                float at = note.noteCreateData.perfectSample, lean = (at < _middle ? Lean : -Lean) * SampleRate;
                if (now < at + lean || now > at + 0.1f * SampleRate) continue;
                _press = string.Format(CultureInfo.InvariantCulture, "{0:F1} {1:F1}", (now - at) * 1000f / SampleRate, frame);
                Traverse.Create(_play).Method("commonControllerTouchInputStart", note.noteCreateData.laneLeftRightID, 0).GetValue();
                _press = "NaN NaN";
            }
        }

        [HarmonyPatch(typeof(cNotecWorkBase), "onJudgeMent")]
        private static class Record
        {
            private static void Prefix(cNotecWorkBase __instance, cNotecWorkBase.OnJudgeParam judgeParam)
            {
                // 시작 확인 창의 미리보기도 같은 노트를 스스로 치므로 플레이 화면의 노트만 셉니다
                var created = __instance.getCreateParam();
                var data = created?.createData;
                if (data != null && _play != null && created.noteManager == _play)
                    Notes.Add(string.Format(CultureInfo.InvariantCulture, "{0:R} {1} {2}", data.perfectSample / (double)SampleRate, (int)judgeParam.judgeType, _press));
            }
        }

        [HarmonyPatch(typeof(sSaveDataDirector), "requestGameDataSaveToFile")]
        private static class NoSave
        {
            private static bool Prefix() => false;
        }

        /// <summary>연주 중에 창이 뒤로 가면 게임이 일시정지해 점검이 끝나지 않는다. 다른 창을 써도 끝까지 돌도록 이 신호를 무시한다.</summary>
        [HarmonyPatch(typeof(IntiCreates.cRythmGameManager), "OnApplicationFocus")]
        private static class IgnoreFocusLoss
        {
            private static bool Prefix(bool __0)
            {
                if (!__0) MelonLogger.Msg("[playtest] 창이 뒤로 감: 게임의 일시정지를 막음");
                return __0;
            }
        }
    }
}
