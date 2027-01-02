using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GRC2.Helpers;
using HarmonyLib;
using IntiCreates;
using IntiCreates.RythmGame;
using IntiCreates.RythmGame.FairyMode;
using MelonLoader;
using UnityEngine;

namespace GRC2.Core
{
    /// <summary>
    /// 무인 점검(config.txt의 SmokeTest=1, 기본 꺼짐). 타이틀 → 메인 메뉴 → 곡 선택 → 커스텀 곡 → 결과 화면까지 스스로 넘어가고
    /// 로그에 "[SmokeTest] PASS" 또는 "FAIL" 한 줄을 남깁니다.
    /// tools/playtest/run.py가 만든 시험 곡이 있으면 자동 재생이 아니라 게임의 입력 함수로 직접 치고, 일부러 앞 절반은 늦게(+20ms),
    /// 뒤 절반은 빠르게(-20ms) 쳐서 판정바까지 확인합니다. 없으면 첫 커스텀 곡을 오토 플레이로 돌립니다(롱노트는 직접 치지 못함).
    /// 판정된 노트는 UserData\playtest-notes.txt에 "시각(초) 판정" 줄로 남기고, 놓침의 원인을 가리도록 "친 때(ms, 노트 기준) 그 프레임의 길이(ms)"를
    /// 덧붙입니다. 소리는 나지 않고 저장 파일에는 아무것도 쓰지 않습니다.
    /// 훅은 켰을 때만 붙입니다. [HarmonyPatch] 특성을 쓰면 꺼져 있을 때도 걸리므로 쓰지 않습니다.
    /// </summary>
    public static class SmokeTest
    {
        private const string TestSongFolder = "000 playtest";
        private const float Lean = 0.02f, SampleRate = 48000f, StallMs = 40f, LatePressWindowSeconds = 0.1f;
        private const float TickSeconds = 0.25f, SettleSeconds = 4f, ResultSeconds = 3f, ScreenTimeoutSeconds = 120f, PlayTimeoutSeconds = 900f;
        /// <summary>20ms쯤 빗나가게 치므로 PERFECT(0)·GREAT(1)까지 정상입니다.</summary>
        private const int WorstNormalJudge = 1;

        private enum Step { Title, MusicSelect, Confirm, Start, Playing, Done }

        private static readonly List<string> Notes = new List<string>();
        private static string _scene = "", _song = "";
        private static float _enteredAt, _nextTick, _middle = -1f, _lastReal;
        private static int _lastSample, _missed;
        private static Step _step;
        private static bool _usesAutoPlay;
        /// <summary>지금 치는 노트의 "친 때 프레임 길이"(ms). 치지 않았는데 판정되면(게임이 놓침 처리) NaN으로 남습니다.</summary>
        private static string _press = "NaN NaN";
        private static cFairyModeNotesManager _play;
        private static Traverse _created;

        public static bool Enabled { get; private set; }

        public static void Begin(HarmonyLib.Harmony harmony)
        {
            try
            {
                // 저장을 막는 훅이 먼저입니다. 하나라도 못 걸면 게임을 진행하지 않습니다.
                Patch(harmony, AccessTools.Method(typeof(sSaveDataDirector), "requestGameDataSaveToFile"), nameof(SkipSave));
                Patch(harmony, AccessTools.Method(typeof(cRythmGameManager), "OnApplicationFocus"), nameof(IgnoreFocusLoss));
                Patch(harmony, AccessTools.Method(typeof(cNotecWorkBase), "onJudgeMent"), nameof(RecordJudge));
                Enabled = true;
                MelonLogger.Msg("[SmokeTest] 무인 점검을 시작합니다. 소리 없이 커스텀 곡 하나를 스스로 플레이합니다. 평소처럼 플레이하려면 config.txt에서 SmokeTest=0으로 되돌리세요.");
            }
            catch (Exception ex)
            {
                Fail("준비", ex);
            }
        }

        private static void Patch(HarmonyLib.Harmony harmony, System.Reflection.MethodInfo target, string prefix) =>
            harmony.Patch(target ?? throw new MissingMethodException(prefix + "을(를) 걸 게임 함수가 없음"), new HarmonyMethod(typeof(SmokeTest), prefix));

        public static void OnSceneLoaded(string sceneName)
        {
            _scene = sceneName ?? "";
            _enteredAt = Time.realtimeSinceStartup;
        }

        public static void Tick()
        {
            try
            {
                AudioListener.volume = 0f;
                UnityEngine.Application.runInBackground = true;
                if (_step == Step.Playing && !_usesAutoPlay)
                    PressDueNotes();

                float now = Time.realtimeSinceStartup;
                if (now < _nextTick || _step == Step.Done)
                    return;
                _nextTick = now + TickSeconds;
                Advance(now, now - _enteredAt);
            }
            catch (Exception ex)
            {
                Fail(_step.ToString(), ex);
            }
        }

        private static void Advance(float now, float stayed)
        {
            if (_step == Step.Playing && _play == null)
                FindPlay();

            // 플레이 중에는 영상·컷신 씬이 겹쳐 로드돼 _scene이 플레이 씬 이름이 아닙니다. 노트 관리자가 살아 있으면 연주 중입니다.
            if (stayed > CalcTimeoutSeconds(_step == Step.Playing && _play != null))
                Finish(false, $"{_step} 단계에서 '{_scene}' 화면을 벗어나지 못함");
            else if (stayed <= (_step == Step.Playing ? ResultSeconds : SettleSeconds))
                return;
            else if (_step == Step.Title && _scene == GameSceneNames.Title)
            {
                var title = UnityEngine.Object.FindObjectOfType<cTitleSceneManageObject>();
                if (title == null)
                {
                    Finish(false, "타이틀 씬 관리자(cTitleSceneManageObject)를 찾지 못함");
                    return;
                }
                _nextTick = now + 2f;
                Traverse.Create(title).Method("onAnyButton").GetValue();
            }
            else if (_step == Step.Title && GameSceneNames.IsMainMenu(_scene))
            {
                var mainMenu = UnityEngine.Object.FindObjectOfType<cMainMenuUIUpdater>();
                if (mainMenu == null)
                {
                    Finish(false, "메인 메뉴 UI(cMainMenuUIUpdater)를 찾지 못함");
                    return;
                }
                _step = Step.MusicSelect;
                mainMenu.gui_changeScene_LiveMode();
            }
            else if (_step == Step.MusicSelect && GameSceneNames.IsMusicSelect(_scene))
            {
                SelectSong();
            }
            else if (_step == Step.Confirm)
            {
                var selectUi = UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>();
                if (selectUi == null)
                {
                    Finish(false, "곡 선택 UI(cMusicSelectSceneUIUpdater)를 찾지 못함");
                    return;
                }
                // 시작 확인 창을 거쳐야 모드가 커스텀 곡의 MusicID를 게임에 있는 곡으로 바꿔 끼웁니다.
                MoveTo(Step.Start);
                selectUi.gui_OnPushdStartGame();
            }
            else if (_step == Step.Start)
            {
                var selectUi = UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>();
                if (selectUi == null)
                {
                    Finish(false, "곡 선택 UI(cMusicSelectSceneUIUpdater)를 찾지 못함");
                    return;
                }
                MoveTo(Step.Playing);
                Traverse.Create(selectUi).Method("startRythmGame").GetValue();
            }
            else if (_step == Step.Playing && _scene == GameSceneNames.Result)
            {
                AtomicFile.WriteAllLines(Path.Combine(PathHelper.ResolveUserDataFolder(null), "playtest-notes.txt"), Notes, new UTF8Encoding(false));
                Finish(Notes.Count > 0 && _missed == 0,
                    $"'{_song}'을(를) {(_usesAutoPlay ? "오토 플레이로" : "직접 쳐서")} 결과 화면까지 감, 판정된 노트 {Notes.Count}개, 놓친 노트 {_missed}개");
            }
        }

        private static void MoveTo(Step step)
        {
            _step = step;
            _enteredAt = Time.realtimeSinceStartup;
        }

        private static void SelectSong()
        {
            AlbumInfo album = null;
            _usesAutoPlay = true;
            foreach (var pair in AlbumManager.GetAlbumsSortedByKey())
            {
                if (pair.Value == null || AlbumManager.GetMusicIDByAlbum(pair.Value) == null)
                    continue;
                bool isTestSong = Path.GetFileName(pair.Value.AlbumFolderPath) == TestSongFolder;
                if (album == null || isTestSong)
                    album = pair.Value;
                if (isTestSong)
                {
                    _usesAutoPlay = false;
                    break;
                }
            }
            if (album == null)
            {
                Finish(false, "앨범 목록에 커스텀 곡이 없음(hwa 폴더에 곡을 넣어 주세요)");
                return;
            }

            _song = Path.GetFileName(album.AlbumFolderPath);
            var selectUi = UnityEngine.Object.FindObjectOfType<cMusicSelectSceneUIUpdater>();
            if (selectUi == null)
            {
                Finish(false, "곡 선택 UI(cMusicSelectSceneUIUpdater)를 찾지 못함");
                return;
            }
            CustomKeySettings.ApplySmokeTestValues(_usesAutoPlay);
            MoveTo(Step.Confirm);
            selectUi.noticeChangedMusic(AlbumManager.GetMusicIDByAlbum(album).Value);
        }

        private static void FindPlay()
        {
            _play = UnityEngine.Object.FindObjectOfType<cFairyModeNotesManager>();
            if (_play != null)
                _created = Traverse.Create(_play).Field("mCreatedNoteArray");
        }

        private static void PressDueNotes()
        {
            if (_play == null)
                return;
            var notes = _created.GetValue() as IEnumerable<cFairyModeNotesManager.CreatedNoteData>;
            if (notes == null)
                return;
            if (_middle < 0f)
            {
                int last = 0;
                foreach (var note in notes)
                {
                    if (note != null && note.noteCreateData != null)
                        last = Math.Max(last, note.noteCreateData.perfectSample);
                }
                _middle = CalcMiddleSample(last);
                if (_middle < 0f)
                    return;
            }

            int now = _play.getCurrentJudgeSample();
            float frame = (now - _lastSample) * 1000f / SampleRate;
            LogStall();
            _lastSample = now;
            foreach (var note in notes)
            {
                if (note == null || note.isJudged || note.isRemoved || note.noteCreateData == null || note.noteCreateData.noteTypeID != NoteTypeId.Touch)
                    continue;
                float at = note.noteCreateData.perfectSample;
                if (!ShouldPressTouchNote(now, at, _middle, SampleRate, Lean, LatePressWindowSeconds))
                    continue;
                _press = string.Format(CultureInfo.InvariantCulture, "{0:F1} {1:F1}", (now - at) * 1000f / SampleRate, frame);
                Traverse.Create(_play).Method("commonControllerTouchInputStart", note.noteCreateData.laneLeftRightID, 0).GetValue();
                _press = "NaN NaN";
            }
        }

        internal static float CalcTimeoutSeconds(bool hasActivePlay) =>
            hasActivePlay ? PlayTimeoutSeconds : ScreenTimeoutSeconds;

        internal static float CalcMiddleSample(int lastSample) =>
            lastSample > 0 ? lastSample / 2f : -1f;

        /// <summary>앞 절반은 늦게(+lean), 뒤 절반은 빠르게(-lean) 쳐서 판정바 양쪽을 확인합니다.</summary>
        internal static bool ShouldPressTouchNote(
            int nowSample,
            float noteSample,
            float middleSample,
            float sampleRate,
            float leanSeconds,
            float lateWindowSeconds)
        {
            float lean = (noteSample < middleSample ? leanSeconds : -leanSeconds) * sampleRate;
            return nowSample >= noteSample + lean && nowSample <= noteSample + lateWindowSeconds * sampleRate;
        }

        /// <summary>
        /// 게임이 통째로 멈춘 때를 로그에 남깁니다. 멈춘 사이 지나간 노트는 칠 수 없습니다.
        /// Time.unscaledDeltaTime은 멈춘 다음 프레임에야 긴 값이 나오므로 실제 시계로 잽니다.
        /// </summary>
        private static void LogStall()
        {
            float real = Time.realtimeSinceStartup;
            if (_lastReal > 0f && (real - _lastReal) * 1000f > StallMs)
                MelonLogger.Msg(string.Format(CultureInfo.InvariantCulture, "[SmokeTest] 멈춤 {0:F3} {1:F0}", _lastSample / SampleRate, (real - _lastReal) * 1000f));
            _lastReal = real;
        }

        private static void Fail(string step, Exception ex)
        {
            ErrorLogger.LogException(ex, "[SmokeTest]", step + " 단계 예외");
            Finish(false, $"{step} 단계에서 예외: {ex.GetType().Name}");
        }

        private static void Finish(bool ok, string detail)
        {
            _step = Step.Done;
            string line = $"[SmokeTest] {(ok ? "PASS" : "FAIL")} — {detail}";
            if (ok)
                MelonLogger.Msg(line);
            else
                MelonLogger.Error(line);
        }

        private static void RecordJudge(cNotecWorkBase __instance, cNotecWorkBase.OnJudgeParam judgeParam)
        {
            try
            {
                // 시작 확인 창의 미리보기도 같은 노트를 스스로 치므로 플레이 화면의 노트만 셉니다.
                var created = __instance.getCreateParam();
                var data = created?.createData;
                if (data == null || _play == null || created.noteManager != _play)
                    return;
                if ((int)judgeParam.judgeType > WorstNormalJudge)
                    _missed++;
                Notes.Add(string.Format(CultureInfo.InvariantCulture, "{0:R} {1} {2}", data.perfectSample / (double)SampleRate, (int)judgeParam.judgeType, _press));
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("smoketest-record", $"[SmokeTest] 판정 기록 오류: {ex.Message}", ex);
            }
        }

        private static bool SkipSave() => false;

        /// <summary>연주 중에 창이 뒤로 가면 게임이 일시정지해 점검이 끝나지 않습니다. 다른 창을 써도 끝까지 돌도록 이 신호를 무시합니다.</summary>
        private static bool IgnoreFocusLoss(bool __0) => __0;
    }
}
