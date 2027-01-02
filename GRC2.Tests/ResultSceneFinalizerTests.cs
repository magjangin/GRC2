using System;
using System.Reflection;
using System.Runtime.Serialization;
using GRC2.Core;
using GRC2.Harmony;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>17차 감사에서 추가한 시험.</summary>
    [Collection("ModLog 전역 상태")]
    public class ResultSceneFinalizerTests
    {
        static ResultSceneFinalizerTests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Fact]
        public void ResultSceneUpdaterPatch_HasFinalizerAndCoLoadAssetsPatch()
        {
            Assert.NotNull(typeof(ResultSceneUpdaterPatch).GetMethod(
                "InitializePreFadeFinalizer",
                BindingFlags.Public | BindingFlags.Static));

            var preFadePatch = typeof(ResultSceneUpdaterPatch).GetNestedType(
                "InitializePreFadePatch",
                BindingFlags.NonPublic);
            Assert.NotNull(preFadePatch);
            Assert.Equal("initializePreFade", preFadePatch.GetCustomAttribute<HarmonyPatch>().info.methodName);
            var finalizer = preFadePatch.GetMethod("Finalizer", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(finalizer);
            Assert.NotNull(finalizer.GetCustomAttribute<HarmonyFinalizer>());

            var coLoadPatch = typeof(ResultSceneUpdaterPatch).GetNestedType(
                "CoLoadAssetsPatch",
                BindingFlags.NonPublic);
            Assert.NotNull(coLoadPatch);
            var harmonyAttr = coLoadPatch.GetCustomAttribute<HarmonyPatch>();
            Assert.NotNull(harmonyAttr);
            Assert.Equal("coLoadAssets", harmonyAttr.info.methodName);
        }

        [Fact]
        public void ResultSceneUpdaterPatch_FinalizerAndCoLoadAssets_RestoreTemplateMusicId()
        {
            var gameAsm = Assembly.Load("Assembly-CSharp");
            var initParamType = gameAsm.GetType("IntiCreates.cRythmGameResultSceneManageObject+InitializeParam");
            var musicDataType = gameAsm.GetType("IntiCreates.soRythmGameMusicDataMap+MusicData");
            var musicIdType = gameAsm.GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
            Assert.NotNull(initParamType);
            Assert.NotNull(musicDataType);
            Assert.NotNull(musicIdType);

            object customId = Enum.ToObject(musicIdType, 54);
            object templateId = Enum.ToObject(musicIdType, 12);

            FieldInfo idField = musicDataType.GetField("id", BindingFlags.Public | BindingFlags.Instance);
            FieldInfo initMusicDataField = initParamType.GetField("musicData", BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(idField);
            Assert.NotNull(initMusicDataField);

            object initParam = FormatterServices.GetUninitializedObject(initParamType);
            object musicData = Activator.CreateInstance(musicDataType);
            idField.SetValue(musicData, customId);
            initMusicDataField.SetValue(initParam, musicData);

            var activeField = typeof(ResultSceneUpdaterPatch).GetField(
                "_activeTemplateMusicId",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(activeField);

            var restoreCoLoadMethod = typeof(ResultSceneUpdaterPatch).GetMethod(
                "RestoreCoLoadAssetsMusicId",
                BindingFlags.NonPublic | BindingFlags.Static);
            var finalizerMethod = typeof(ResultSceneUpdaterPatch).GetMethod(
                "InitializePreFadeFinalizer",
                BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(restoreCoLoadMethod);
            Assert.NotNull(finalizerMethod);

            try
            {
                activeField.SetValue(null, templateId);
                object[] coLoadArgs = { Activator.CreateInstance(musicDataType) };
                idField.SetValue(coLoadArgs[0], customId);
                restoreCoLoadMethod.Invoke(null, coLoadArgs);
                Assert.Equal(templateId, idField.GetValue(coLoadArgs[0]));

                finalizerMethod.Invoke(null, new object[] { initParam, templateId });
                object updatedMusicData = initMusicDataField.GetValue(initParam);
                Assert.Equal(templateId, idField.GetValue(updatedMusicData));
                Assert.Null(activeField.GetValue(null));
            }
            finally
            {
                activeField.SetValue(null, null);
            }
        }

        [Fact]
        public void RecordBlockPatch_InitializePreFadePatch_UsesFinalizer()
        {
            var nested = typeof(RecordBlockPatch).GetNestedType("InitializePreFadePatch", BindingFlags.NonPublic);
            Assert.NotNull(nested);

            var finalizer = nested.GetMethod("Finalizer", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(finalizer);
            Assert.NotNull(finalizer.GetCustomAttribute<HarmonyFinalizer>());
            Assert.Null(nested.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static));
        }

        [Fact]
        public void AudioClipPatch_PatchesInitializeForFirstScreen_AndGameFlowHooksTargetsUpdateDispParam()
        {
            var firstScreenPatch = typeof(AudioClipPatch).GetNestedType(
                "InitializeForFirstScreenPatch",
                BindingFlags.NonPublic);
            Assert.NotNull(firstScreenPatch);
            var firstScreenAttr = firstScreenPatch.GetCustomAttribute<HarmonyPatch>();
            Assert.NotNull(firstScreenAttr);
            Assert.Equal("initalizeForFirstScreen", firstScreenAttr.info.methodName);

            var preMusicPatch = typeof(GameFlowHooks).GetNestedType(
                "PreMusicStartWindowOpenedPatch",
                BindingFlags.NonPublic);
            Assert.NotNull(preMusicPatch);
            var preMusicAttr = preMusicPatch.GetCustomAttribute<HarmonyPatch>();
            Assert.NotNull(preMusicAttr);
            Assert.Equal("updateDispParam", preMusicAttr.info.methodName);

            var backPatch = typeof(GameFlowHooks).GetNestedType(
                "BackToPreScreenPatch",
                BindingFlags.NonPublic);
            Assert.NotNull(backPatch);
            var backPostfix = backPatch.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(backPostfix);
            Assert.NotNull(backPostfix.GetCustomAttribute<HarmonyPostfix>());
        }

        [Fact]
        public void TextPatch_SetTextPrefix_DoesNotReplaceWhenCustomChartNotSelected()
        {
            bool wasSelected = CustomAssetManager.IsCustomChartSelected();
            var sceneFlagField = typeof(TextPatch).GetField("_isReplacementSceneByName", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(sceneFlagField);
            bool wasScene = (bool)sceneFlagField.GetValue(null);

            try
            {
                TextPatch.EnableTextReplacement(true);
                sceneFlagField.SetValue(null, true);
                CustomAssetManager.SetCustomChartSelected(false);

                string text = "Original Song Title";
                TextPatch.SetTextPrefix(ref text);
                Assert.Equal("Original Song Title", text);
            }
            finally
            {
                sceneFlagField.SetValue(null, wasScene);
                CustomAssetManager.SetCustomChartSelected(wasSelected);
                TextPatch.EnableTextReplacement(false);
            }
        }
    }
}
