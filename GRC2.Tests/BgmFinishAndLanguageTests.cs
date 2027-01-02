using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 14차 감사(v0.8.3) 수정·업데이트 내성·최적화 항목을 검증합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class BgmFinishAndLanguageTests
    {
        static BgmFinishAndLanguageTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void BgmFinishTimePolicy_ClampsWhenLastNoteExceedsAudioLength()
        {
            // 10초 오디오(480000 샘플)인데 마지막 노트가 15초, 시작 오프셋이 0인 경우
            int clipSamples = NoteSampleTime.ToSamples(10f);
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 10f,
                clipSamples: clipSamples,
                lastNoteTimeSeconds: 15f,
                startSampleOffset: 0);

            Assert.True(window.ClampedToAudioLength);
            Assert.Equal(clipSamples - BgmFinishTimePolicy.SafetyMarginSamples, window.ScreenFadeEnd);
            Assert.Equal(window.ScreenFadeEnd, window.MusicFadeEnd);
            Assert.True(window.ScreenFadeStart < window.ScreenFadeEnd);
            Assert.True(window.MusicFadeStart < window.MusicFadeEnd);
        }

        [Fact]
        public void BgmFinishTimePolicy_HandlesNegativeStartOffsetAndShortAudioWithoutZeroDivision()
        {
            // 1초짜리 매우 짧은 BGM + 음수 오프셋(-0.1초)
            int clipSamples = NoteSampleTime.ToSamples(1.0f);
            int startOffset = -NoteSampleTime.ToSamples(0.1f);
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 1.0f,
                clipSamples: clipSamples,
                lastNoteTimeSeconds: 2.0f,
                startSampleOffset: startOffset);

            Assert.True(window.ClampedToAudioLength);
            int expectedLimit = clipSamples + startOffset - BgmFinishTimePolicy.SafetyMarginSamples;
            Assert.Equal(expectedLimit, window.ScreenFadeEnd);
            // 1.5초보다 짧아도 screenFadeEnd - screenFadeStart >= 1 이어야 0-나눗셈이 나지 않습니다.
            Assert.True(window.ScreenFadeEnd - window.ScreenFadeStart >= 1);
            Assert.Equal(0, window.ScreenFadeStart);
        }

        [Fact]
        public void BgmFinishTimePolicy_NormalSong_UsesBgmLengthWithoutClamp()
        {
            int clipSamples = NoteSampleTime.ToSamples(120f);
            int startOffset = NoteSampleTime.ToSamples(0.5f);
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: 120f,
                clipSamples: clipSamples,
                lastNoteTimeSeconds: 118f,
                startSampleOffset: startOffset);

            Assert.False(window.ClampedToAudioLength);
            Assert.Equal(clipSamples, window.ScreenFadeEnd);
            Assert.Equal(NoteSampleTime.ToSamples(119f), window.MusicFadeStart);
            Assert.Equal(NoteSampleTime.ToSamples(118.5f), window.ScreenFadeStart);
        }

        [Fact]
        public void BgmFinishTimePolicy_SanitizesNaNAndZero()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(
                bgmLengthSeconds: float.NaN,
                clipSamples: 0,
                lastNoteTimeSeconds: -5f,
                startSampleOffset: 0);

            Assert.Equal(2, window.ScreenFadeEnd);
            Assert.True(window.ScreenFadeEnd - window.ScreenFadeStart >= 1);
        }

        [Fact]
        public void SteamApiHijacker_GetCurrentGameLanguage_FallsBackWhenInitIsNullOrFalse()
        {
            var prop = typeof(SteamApiHijacker).GetProperty(
                nameof(SteamApiHijacker.SteamInitResult),
                BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(prop);

            var patchType = typeof(SteamApiHijacker).GetNestedType(
                "GetCurrentGameLanguagePatch",
                BindingFlags.NonPublic);
            Assert.NotNull(patchType);
            var prefix = patchType.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(prefix);

            object prev = prop.GetValue(null);
            try
            {
                string expectedFallback = SteamApiHijacker.FallbackGameLanguage();

                // null (DllNotFoundException 등으로 Init 미완료) -> OS 언어 폴백
                prop.SetValue(null, null);
                object[] argsNull = { null };
                bool runOriginalWhenNull = (bool)prefix.Invoke(null, argsNull);
                Assert.False(runOriginalWhenNull);
                Assert.Equal(expectedFallback, (string)argsNull[0]);

                // false (Init 실패) -> OS 언어 폴백
                prop.SetValue(null, false);
                object[] argsFalse = { null };
                bool runOriginalWhenFalse = (bool)prefix.Invoke(null, argsFalse);
                Assert.False(runOriginalWhenFalse);
                Assert.Equal(expectedFallback, (string)argsFalse[0]);

                // true (Init 성공) -> 원본 Steamworks 호출 유지
                prop.SetValue(null, true);
                object[] argsTrue = { null };
                bool runOriginalWhenTrue = (bool)prefix.Invoke(null, argsTrue);
                Assert.True(runOriginalWhenTrue);
            }
            finally
            {
                prop.SetValue(null, prev);
            }
        }

        [Fact]
        public void TextPatch_CacheInvalidatesAcrossAlbumSwitch()
        {
            bool? prevVerbose = ModLog.VerboseOverride;
            bool prevSelected = CustomAssetManager.IsCustomChartSelected();
            string tempDirA = Path.Combine(Path.GetTempPath(), "grc2_tp_a_" + Guid.NewGuid().ToString("N"));
            string tempDirB = Path.Combine(Path.GetTempPath(), "grc2_tp_b_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirA);
            Directory.CreateDirectory(tempDirB);

            try
            {
                ModLog.VerboseOverride = false;
                var musicIdType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
                Assert.NotNull(musicIdType);
                object idA = Enum.ToObject(musicIdType, 701);
                object idB = Enum.ToObject(musicIdType, 702);
                object templateA = Enum.ToObject(musicIdType, 1);
                object templateB = Enum.ToObject(musicIdType, 2);

                File.WriteAllText(Path.Combine(tempDirA, "info.txt"), "title: Custom Alpha\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(tempDirB, "info.txt"), "title: Custom Beta\n", new UTF8Encoding(false));

                var albumA = AlbumManager.ScanAlbumFolder(tempDirA);
                var albumB = AlbumManager.ScanAlbumFolder(tempDirB);

                var registerAlbum = typeof(AlbumManager).GetMethod("RegisterMusicIDToAlbum", BindingFlags.Public | BindingFlags.Static);
                var selectAlbum = typeof(AlbumManager).GetMethod("SelectAlbumByMusicID", BindingFlags.Public | BindingFlags.Static);
                var registerTemplate = typeof(MusicScrollViewHooks).GetMethod("RememberTemplateSong", BindingFlags.NonPublic | BindingFlags.Static);
                var registerTitle = typeof(AlbumManager).GetMethod("RegisterOriginalTitle", BindingFlags.Public | BindingFlags.Static);

                registerAlbum.Invoke(null, new[] { idA, albumA });
                registerAlbum.Invoke(null, new[] { idB, albumB });
                registerTemplate.Invoke(null, new[] { idA, templateA, "Template One" });
                registerTemplate.Invoke(null, new[] { idB, templateB, "Template Two" });
                registerTitle.Invoke(null, new[] { templateA, "Template One" });
                registerTitle.Invoke(null, new[] { templateB, "Template Two" });

                CustomAssetManager.SetCustomChartSelected(true);
                TextPatch.OnSceneLoaded(GameSceneNames.FairyMode);
                TextPatch.EnableTextReplacement(true);

                Assert.True((bool)selectAlbum.Invoke(null, new[] { idA }));
                string textA = "Now Playing: Template One";
                TextPatch.SetTextPrefix(ref textA);
                Assert.Equal("Now Playing: Custom Alpha", textA);

                // EnableTextReplacement(true)가 중복 호출로 조기 반환하더라도 앨범 전환을 감지해야 합니다.
                Assert.True((bool)selectAlbum.Invoke(null, new[] { idB }));
                string textB = "Now Playing: Template Two";
                TextPatch.SetTextPrefix(ref textB);
                Assert.Equal("Now Playing: Custom Beta", textB);
            }
            finally
            {
                CustomAssetManager.SetCustomChartSelected(prevSelected);
                TextPatch.EnableTextReplacement(false);
                TextPatch.OnSceneLoaded(string.Empty);
                MusicScrollViewHooks.ResetForTest();
                AlbumManager.ResetForTest();
                ModLog.VerboseOverride = prevVerbose;
                if (Directory.Exists(tempDirA)) Directory.Delete(tempDirA, true);
                if (Directory.Exists(tempDirB)) Directory.Delete(tempDirB, true);
            }
        }

        [Fact]
        public void GameCompatibility_RegistersFairyMusicDataFadeAndOffsetFields()
        {
            var musicDataType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.FairyNoteEditorLoader+MusicData");
            Assert.NotNull(musicDataType);
            string[] expectedFields =
            {
                "musicFadeOutStartSample",
                "musicFadeOutEndSample",
                "screenFadeOutStartSample",
                "screenFadeOutEndSample",
                "offset"
            };

            foreach (string fieldName in expectedFields)
            {
                Assert.Contains(
                    GameCompatibility.FieldContracts,
                    c => c.Owner == musicDataType && c.Name == fieldName);
            }
        }

        [Fact]
        public void AssemblyInfo_MelonColor_IsOpaqueCyan()
        {
            var melonAsm = Assembly.Load("MelonLoader");
            var colorAttrType = melonAsm.GetType("MelonLoader.MelonColorAttribute");
            Assert.NotNull(colorAttrType);

            object colorAttr = typeof(SceneDetector).Assembly
                .GetCustomAttributes(colorAttrType, false)
                .FirstOrDefault();
            Assert.NotNull(colorAttr);

            object drawingColor = colorAttrType.GetProperty("DrawingColor").GetValue(colorAttr);
            Type argbType = drawingColor.GetType();
            Assert.Equal((byte)255, (byte)argbType.GetProperty("A").GetValue(drawingColor));
            Assert.Equal((byte)0, (byte)argbType.GetProperty("R").GetValue(drawingColor));
            Assert.Equal((byte)255, (byte)argbType.GetProperty("G").GetValue(drawingColor));
            Assert.Equal((byte)255, (byte)argbType.GetProperty("B").GetValue(drawingColor));
        }
    }
}
