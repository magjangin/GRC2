using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Injectors;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 18차 감사(v0.8.7) 인젝터·헬퍼·코어 UI·앨범·설정 수정 및 누락 단위 테스트를 검증합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound18Tests
    {
        static AuditRound18Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BgmFinishTimePolicy_MaxReachableUnder2_DoesNotInflateDesiredEndUpwards()
        {
            // clipSamples = 10000, SafetyMarginSamples = 12000 -> maxReachable = -2000 < 2, rawLimit = 9999
            // desiredEnd = 4800 (0.1초) < rawLimit(9999)이므로 클램프되지 않고 4800을 유지해야 합니다.
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 0.1f,
                clipSamples: 10000,
                lastNoteTimeSeconds: 0f,
                startSampleOffset: 0);

            Assert.False(window.ClampedToAudioLength);
            Assert.Equal(4800, window.ScreenFadeEnd);
            Assert.Equal(4800, window.MusicFadeEnd);
        }

        [Fact]
        public void AlbumManager_RootKey_DoesNotCollideWithRootSubfolder_AndTrimsTrailingSlash()
        {
            string tempHwa = Path.Combine(Path.GetTempPath(), "grc2_root_test_" + Guid.NewGuid().ToString("N"));
            string rootSub = Path.Combine(tempHwa, "root");
            Directory.CreateDirectory(rootSub);
            File.WriteAllText(Path.Combine(tempHwa, "hwa.bms"), "#BPM 120\n#TITLE RootChart\n#00111:01", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(rootSub, "song.bms"), "#BPM 130\n#TITLE SubRootChart\n#00111:01", new UTF8Encoding(false));

            try
            {
                string rootKey = AlbumManager.GetAlbumKey(tempHwa, tempHwa);
                string subKey = AlbumManager.GetAlbumKey(rootSub, tempHwa);
                Assert.NotEqual(rootKey, subKey);
                Assert.Equal("root", subKey);

                AlbumInfo trailingAlbum = AlbumManager.ScanAlbumFolder(rootSub + Path.DirectorySeparatorChar);
                Assert.NotNull(trailingAlbum);
                Assert.Equal("root", trailingAlbum.AlbumName);
            }
            finally
            {
                if (Directory.Exists(tempHwa))
                    Directory.Delete(tempHwa, true);
            }
        }

        [Fact]
        public void CustomKeySettings_Load_RejectsUnknownOnlyFileAndClampsRangedFloat()
        {
            var filePathField = typeof(CustomKeySettings).GetField("_filePath", BindingFlags.NonPublic | BindingFlags.Static);
            var loadedTimeField = typeof(CustomKeySettings).GetField("_loadedWriteTimeUtc", BindingFlags.NonPublic | BindingFlags.Static);
            var loadMethod = typeof(CustomKeySettings).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static);
            var parseRangedFloat = typeof(CustomKeySettings).GetMethod("ParseRangedFloat", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(filePathField);
            Assert.NotNull(loadedTimeField);
            Assert.NotNull(loadMethod);
            Assert.NotNull(parseRangedFloat);

            string tempDir = Path.Combine(Path.GetTempPath(), "grc2_cfg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string cfgPath = Path.Combine(tempDir, "config.txt");

            string prevPath = (string)filePathField.GetValue(null);
            DateTime prevTime = (DateTime)loadedTimeField.GetValue(null);
            bool prevAutoPlay = CustomKeySettings.AutoPlay;
            float prevAmp = CustomKeySettings.NoteSwayAmplitude;

            try
            {
                // 1) 유효한 설정 로드
                File.WriteAllText(cfgPath, "AutoPlay=1\nNoteSwayAmplitude=999\n", new UTF8Encoding(false));
                bool okValid = (bool)loadMethod.Invoke(null, new object[] { cfgPath, null }) /* 57차: out changedWhileReading */;
                Assert.True(okValid);
                Assert.True(CustomKeySettings.AutoPlay);
                Assert.Equal(200f, CustomKeySettings.NoteSwayAmplitude);

                // 2) 알 수 없는 키만 있는 파일은 false를 반환하고 기존 설정을 유지해야 함
                File.WriteAllText(cfgPath, "UnknownTypoKey=1\nAnotherBadKey=0\n", new UTF8Encoding(false));
                bool okUnknown = (bool)loadMethod.Invoke(null, new object[] { cfgPath, null }) /* 57차: out changedWhileReading */;
                Assert.False(okUnknown);
                Assert.True(CustomKeySettings.AutoPlay);
                Assert.Equal(200f, CustomKeySettings.NoteSwayAmplitude);

                // 3) ParseRangedFloat NaN/Infinity/범위 밖 검증
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["a"] = "NaN",
                    ["b"] = "Infinity",
                    ["c"] = "-10",
                    ["d"] = "12.5"
                };
                Assert.Equal(5f, (float)parseRangedFloat.Invoke(null, new object[] { dict, "a", 5f, 0f, 10f }));
                Assert.Equal(5f, (float)parseRangedFloat.Invoke(null, new object[] { dict, "b", 5f, 0f, 10f }));
                Assert.Equal(0f, (float)parseRangedFloat.Invoke(null, new object[] { dict, "c", 5f, 0f, 10f }));
                Assert.Equal(10f, (float)parseRangedFloat.Invoke(null, new object[] { dict, "d", 5f, 0f, 10f }));
            }
            finally
            {
                filePathField.SetValue(null, prevPath);
                loadedTimeField.SetValue(null, prevTime);
                typeof(CustomKeySettings).GetProperty(nameof(CustomKeySettings.AutoPlay)).SetValue(null, prevAutoPlay);
                typeof(CustomKeySettings).GetProperty(nameof(CustomKeySettings.NoteSwayAmplitude)).SetValue(null, prevAmp);
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void EnumValueHelper_AllMappingsMatchGameEnums()
        {
            var helperType = typeof(EnumValueHelper);
            var getNoteTypeId = helperType.GetMethod("GetNoteTypeId");
            var getDir = helperType.GetMethod("GetDirectionIndex");
            var getDirFromLane = helperType.GetMethod("GetDirectionIndexFromLane");
            var getSubLane = helperType.GetMethod("GetSubLaneType");
            var getLR = helperType.GetMethod("GetLaneLeftRight");
            var toLaneIndex = helperType.GetMethod("ToLaneIndex");
            var toBmsType = helperType.GetMethod("ToBmsNoteType");
            var isLeftDir = helperType.GetMethod("IsLeftDirection");

            var noteTypeEnum = getNoteTypeId.ReturnType;
            var dirEnum = getDir.ReturnType;
            var subLaneEnum = getSubLane.ReturnType;
            var lrEnum = getLR.ReturnType;
            Assert.True(noteTypeEnum.IsEnum);
            Assert.True(dirEnum.IsEnum);
            Assert.True(subLaneEnum.IsEnum);
            Assert.True(lrEnum.IsEnum);

            Assert.Equal(Enum.Parse(noteTypeEnum, "Touch"), getNoteTypeId.Invoke(null, new object[] { NoteType.Touch }));
            Assert.Equal(Enum.Parse(noteTypeEnum, "Hold"), getNoteTypeId.Invoke(null, new object[] { NoteType.Hold }));
            Assert.Equal(Enum.Parse(noteTypeEnum, "Hold"), getNoteTypeId.Invoke(null, new object[] { NoteType.HoldEnd }));
            Assert.Equal(Enum.Parse(noteTypeEnum, "Flick"), getNoteTypeId.Invoke(null, new object[] { NoteType.Flick }));
            Assert.Equal(Enum.Parse(noteTypeEnum, "Fairy"), getNoteTypeId.Invoke(null, new object[] { NoteType.Fairy }));

            Assert.Equal(Enum.Parse(dirEnum, "LEFT_MIDDLE"), getDir.Invoke(null, new object[] { NoteDirection.Left }));
            Assert.Equal(Enum.Parse(dirEnum, "RIGHT_TOP"), getDir.Invoke(null, new object[] { NoteDirection.RightUp }));
            Assert.Equal(Enum.Parse(dirEnum, "CENTER_MIDDLE"), getDir.Invoke(null, new object[] { NoteDirection.None }));

            Assert.Equal(Enum.Parse(dirEnum, "LEFT_BOTTOM"), getDirFromLane.Invoke(null, new object[] { 0, true }));
            Assert.Equal(Enum.Parse(dirEnum, "RIGHT_TOP"), getDirFromLane.Invoke(null, new object[] { 2, false }));

            Assert.Equal(Enum.Parse(subLaneEnum, "Lane_1"), getSubLane.Invoke(null, new object[] { 0 }));
            Assert.Equal(Enum.Parse(subLaneEnum, "Lane_2"), getSubLane.Invoke(null, new object[] { 1 }));
            Assert.Equal(Enum.Parse(subLaneEnum, "Lane_3"), getSubLane.Invoke(null, new object[] { 2 }));

            Assert.Equal(Enum.Parse(lrEnum, "Left"), getLR.Invoke(null, new object[] { true }));
            Assert.Equal(Enum.Parse(lrEnum, "Right"), getLR.Invoke(null, new object[] { false }));

            Assert.Equal(1, (int)toLaneIndex.Invoke(null, new[] { Enum.Parse(subLaneEnum, "Lane_2") }));
            Assert.Equal(NoteType.Hold, (NoteType?)toBmsType.Invoke(null, new[] { Enum.Parse(noteTypeEnum, "Hold_Middle") }));
            Assert.Null(toBmsType.Invoke(null, new[] { Enum.ToObject(noteTypeEnum, 999) }));

            Assert.True((bool)isLeftDir.Invoke(null, new[] { Enum.Parse(dirEnum, "LEFT_TOP") }));
            Assert.False((bool)isLeftDir.Invoke(null, new[] { Enum.Parse(dirEnum, "CENTER_TOP") }));
        }

        [Fact]
        public void ErrorLogger_HandlesNullAndInnerExceptionSafely()
        {
            var prevErr = Console.Error;
            using (var sw = new StringWriter())
            {
                Console.SetError(sw);
                try
                {
                    ErrorLogger.LogException(null, "[Ctx]");
                    ErrorLogger.LogWarning(null, "[Ctx]");
                    ErrorLogger.LogException(
                        new InvalidOperationException("outer", new ArgumentException("inner")),
                        "[Ctx]",
                        "detail");
                    ErrorLogger.LogWarning(
                        new InvalidOperationException("warn", new ArgumentException("innerWarn")),
                        "[Ctx]");
                }
                finally
                {
                    Console.SetError(prevErr);
                }
            }
        }

        [Fact]
        public void BgmLoaderAndBgaInjector_PureHelpers_WorkAsExpected()
        {
            var gameAsm = Assembly.Load("UnityEngine.AudioModule");
            Assert.NotNull(gameAsm);
            var getAudioType = typeof(BgmLoader).GetMethod("GetAudioType", BindingFlags.Public | BindingFlags.Static);
            var calcTimeout = typeof(BgmLoader).GetMethod("CalcTimeoutSeconds", BindingFlags.NonPublic | BindingFlags.Static);
            var buildBgaUrl = typeof(BgaInjector).GetMethod("BuildBgaFileUrl", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(getAudioType);
            Assert.NotNull(calcTimeout);
            Assert.NotNull(buildBgaUrl);

            Assert.Equal("OGGVORBIS", getAudioType.Invoke(null, new object[] { "bgm.OGG" }).ToString());
            Assert.Equal("MPEG", getAudioType.Invoke(null, new object[] { "bgm.mp3" }).ToString());
            Assert.Equal("WAV", getAudioType.Invoke(null, new object[] { "bgm.wav" }).ToString());
            Assert.Equal("UNKNOWN", getAudioType.Invoke(null, new object[] { null }).ToString());

            Assert.Equal(10f, (float)calcTimeout.Invoke(null, new object[] { 0L }));
            Assert.Equal(60f, (float)calcTimeout.Invoke(null, new object[] { 1024L * 1024L * 1000L }));

            string normalUrl = (string)buildBgaUrl.Invoke(null, new object[] { @"C:\songs\a\movie.mp4" });
            Assert.Equal("file://C:/songs/a/movie.mp4", normalUrl);

            string specialUrl = (string)buildBgaUrl.Invoke(null, new object[] { @"C:\songs\a#1\movie%.mp4" });
            Assert.Contains("%23", specialUrl);
            Assert.Contains("%25", specialUrl);
        }

        [Fact]
        public void GameHud_SetJudgeRanges_ValidatesMonotonicity_AndResetClearsState()
        {
            var rangeField = typeof(GameHud).GetField("RangeMs", BindingFlags.NonPublic | BindingFlags.Static);
            var lastHitTextField = typeof(GameHud).GetField("_lastHitText", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(rangeField);
            Assert.NotNull(lastHitTextField);

            var ranges = (float[])rangeField.GetValue(null);
            float[] snapshot = (float[])ranges.Clone();

            try
            {
                GameHud.SetJudgeRanges(20f, 40f, 60f, 80f);
                Assert.Equal(new[] { 20f, 40f, 60f, 80f }, ranges);

                // 비단조(역전) 또는 0 이하 값은 무시되어야 합니다.
                GameHud.SetJudgeRanges(0f, 40f, 60f, 80f);
                GameHud.SetJudgeRanges(50f, 40f, 60f, 80f);
                Assert.Equal(new[] { 20f, 40f, 60f, 80f }, ranges);

                lastHitTextField.SetValue(null, "stale label");
                GameHud.Reset();
                Assert.Null(lastHitTextField.GetValue(null));
            }
            finally
            {
                Array.Copy(snapshot, ranges, snapshot.Length);
            }
        }
    }
}
