using System;
using System.Collections.Generic;
using System.Reflection;
using GRC2.Core;
using HarmonyLib;

namespace GRC2.Helpers
{
    /// <summary>
    /// 훅 대상 이름이 게임에서 둘 이상이 됐을 때(오버로드 추가) 검증 빌드의 인자 목록으로 원래 메서드를 고릅니다(2026-12-12, 104차 감사, 알려진_문제 R45).
    ///
    /// 패치 클래스는 대상을 이름으로만 적습니다(<c>[HarmonyPatch(typeof(X), "이름")]</c>). 덕분에 인자가 하나 늘어도 훅이 살아남지만, 같은 이름이 하나만 더 생겨도
    /// Harmony가 "Ambiguous match"로 그 클래스를 통째로 버렸습니다. 특성에 인자를 적으면 반대로 인자가 바뀔 때 빠지므로, <b>이름이 여럿일 때만</b> 인자를 봅니다.
    /// </summary>
    internal static class GameMethodResolver
    {
        private const BindingFlags AnyDeclared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance;

        /// <summary>
        /// 검증 빌드의 인자 형식 이름(키는 <see cref="GameCompatibility.ExpectedPatchedMethods"/>와 같은 <c>형식.메서드</c>).
        /// <c>VirtualUpdateOverloadsTests</c>가 실제 게임 DLL과 맞춥니다. 훅을 넣거나 빼면 같이 고칩니다.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> TestedParameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Application.isDLCEnable"] = "Int32,Int32",
            ["MusicData.getArrangerText"] = "",
            ["MusicData.getArtistText"] = "",
            ["MusicData.getCDTitleText"] = "",
            ["MusicData.getComposerText"] = "",
            ["MusicData.getGameTitleText"] = "",
            ["MusicData.getLylicistText"] = "",
            ["MusicData.getNoteCreaterText"] = "",
            ["SteamAPI.Init"] = "",
            ["SteamAPI.RestartAppIfNecessary"] = "AppId_t",
            ["SteamAPI.RunCallbacks"] = "",
            ["SteamAPI.Shutdown"] = "",
            ["SteamApps.BIsDlcInstalled"] = "AppId_t",
            ["SteamApps.GetCurrentGameLanguage"] = "",
            ["TMP_Text.set_text"] = "String",
            ["Text.set_text"] = "String",
            ["cDlcDirector.Initialize"] = "",
            ["cDlcDirector.IsNotYetPurchased"] = "",
            ["cFairyModeNotesManager.countAllJudgeNum"] = "Int32&,Int32&,Int32&,Int32&,Int32&,Int32&,Int32&",
            ["cFairyModeNotesManager.createAllNote"] = "",
            ["cFairyModeNotesManager.setIsAutoPlay"] = "Boolean",
            ["cMusicSelectArtWork.requestSetArtworkSprite"] = "Sprite,Boolean",
            ["cMusicSelectArtWorkManager.requestSetMusicData"] = "Boolean,MusicID",
            ["cMusicSelectPreMusicStartWindowManager.updateDispParam"] = "",
            ["cMusicSelectSceneSelectingMusicUI.setDispMusicData"] = "MusicSelectScrollItemData,Difficulty,Int32",
            ["cMusicSelectSceneUIUpdater.backToPreScreen"] = "",
            ["cMusicSelectSceneUIUpdater.coOpenPreMusicStartWindow"] = "",
            ["cMusicSelectSceneUIUpdater.initalizeForFirstScreen"] = "",
            ["cMusicSelectSceneUIUpdater.initializePreDataLoad"] = "",
            ["cMusicSelectSceneUIUpdater.noticeChangedMusic"] = "MusicID",
            ["cMusicSelectSceneUIUpdater.setCurrentSelectDataToGameData"] = "Boolean",
            ["cMusicSelectSceneUIUpdater.startRythmGame"] = "",
            ["cMusicSelectScrollView.doFilterMusicList"] = "FilterMethodMap,Boolean",
            ["cMusicSelectScrollView.initializeMusicDataByDefault"] = "",
            ["cMusicSelectSortAndFilterUIWindowManager.requestOpenWindow"] = "WindowType,SortMethod,FilterMethodMap",
            ["cNotecWorkBase.getNoteSpeed"] = "",
            ["cNotecWorkBase.onJudgeMent"] = "OnJudgeParam",
            ["cNotecWorkBase.simulate"] = "Int32,Boolean",
            ["cPlayMovieSceneManager.requestPlay"] = "",
            ["cRythmGameManager.coMonitorGameEnd"] = "",
            ["cRythmGameResultSceneUpdater.coLoadAssets"] = "MainCharactor,MusicData",
            ["cRythmGameResultSceneUpdater.coUpdateResultAnim"] = "",
            ["cRythmGameResultSceneUpdater.initializePreFade"] = "InitializeParam",
            ["sAddressableDirector.isNotYetPurchased"] = "",
            ["sAddressableDirector.isUsableDlc"] = "Int32",
            ["sSaveDataDirector.requestGameDataSaveToFile"] = "Boolean,Boolean",
            ["soRythmGameMusicDataMap.getIsUsableMusicID"] = "MusicID",
        };

        internal static string FormatParameters(MethodBase method)
        {
            if (method == null)
                return string.Empty;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters == null || parameters.Length == 0)
                return string.Empty;
            if (parameters.Length == 1)
                return parameters[0]?.ParameterType?.Name ?? string.Empty;
            string[] names = new string[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                names[i] = parameters[i]?.ParameterType?.Name ?? string.Empty;
            return string.Join(",", names);
        }

        /// <summary>
        /// <paramref name="type"/>(없으면 상위 형식)의 <paramref name="name"/> 메서드. 하나뿐이면 인자와 상관없이 그것을, 여럿이면 인자 목록이
        /// <paramref name="testedParameters"/>와 같은 것을 돌려줍니다. 없거나 고를 수 없으면 null입니다.
        /// </summary>
        internal static MethodInfo Resolve(Type type, string name, string testedParameters, out int candidates)
        {
            candidates = 0;
            if (type == null || string.IsNullOrEmpty(name))
                return null;

            for (Type current = type; current != null; current = current.BaseType)
            {
                MethodInfo[] declared = current.GetMethods(AnyDeclared);
                MethodInfo first = null;
                MethodInfo matched = null;
                int count = 0;
                for (int i = 0; i < declared.Length; i++)
                {
                    MethodInfo m = declared[i];
                    if (!string.Equals(m.Name, name, StringComparison.Ordinal))
                        continue;
                    count++;
                    if (count == 1)
                    {
                        first = m;
                    }
                    else if (testedParameters != null && matched == null)
                    {
                        if (count == 2 && string.Equals(SafeFormatParameters(first), testedParameters, StringComparison.Ordinal))
                            matched = first;
                        else if (string.Equals(SafeFormatParameters(m), testedParameters, StringComparison.Ordinal))
                            matched = m;
                    }
                }
                if (count == 0)
                    continue;
                candidates = count;
                return count == 1 ? first : matched;
            }
            return null;
        }

        private static string SafeFormatParameters(MethodBase method)
        {
            try { return FormatParameters(method); }
            catch { return null; }
        }

        /// <summary>검증 빌드의 인자 표로 게임 메서드를 찾습니다. 오버로드 중에서 골랐으면 시작 점검 보고서에 참고로 남깁니다.</summary>
        internal static MethodInfo Resolve(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name))
                return null;
            TestedParameters.TryGetValue(type.Name + "." + name, out string parameters);
            MethodInfo method = Resolve(type, name, parameters, out int candidates);
            if (method != null && candidates > 1)
                GameCompatibility.RecordHookNote($"{type.Name}.{name} 이름의 메서드가 {candidates}개로 늘어 검증 빌드의 인자({parameters})와 같은 것에 훅을 걸었습니다");
            return method;
        }

        /// <summary>
        /// 패치 클래스 하나를 적용합니다. 보통은 Harmony에 그대로 맡기고, 대상 이름이 여럿일 때만 직접 고른 메서드에 겁니다.
        /// 고르지 못하면 Harmony가 원래대로 "Ambiguous match"를 던지고, 부르는 쪽이 훅 실패로 기록합니다.
        /// </summary>
        internal static void Apply(HarmonyLib.Harmony harmony, Type patchClass)
        {
            if (harmony == null || patchClass == null)
                return;

            HarmonyMethod target = HarmonyMethod.Merge(HarmonyMethodExtensions.GetFromType(patchClass));
            if (target != null && target.declaringType != null && target.methodName != null && target.argumentTypes == null)
            {
                TestedParameters.TryGetValue(target.declaringType.Name + "." + target.methodName, out string parameters);
                MethodInfo original = Resolve(target.declaringType, target.methodName, parameters, out int candidates);
                if (candidates > 1 && original != null)
                {
                    GameCompatibility.RecordHookNote(
                        $"{target.declaringType.Name}.{target.methodName} 이름의 메서드가 {candidates}개로 늘어 검증 빌드의 인자({parameters})와 같은 것에 훅을 걸었습니다");
                    MethodInfo[] patchMethods = patchClass.GetMethods(AnyDeclared);
                    harmony.Patch(original,
                        prefix: FindPatch<HarmonyPrefix>(patchMethods, "Prefix"),
                        postfix: FindPatch<HarmonyPostfix>(patchMethods, "Postfix"),
                        transpiler: FindPatch<HarmonyTranspiler>(patchMethods, "Transpiler"),
                        finalizer: FindPatch<HarmonyFinalizer>(patchMethods, "Finalizer"),
                        ilmanipulator: null); // 이 인자가 없는 오버로드는 HarmonyX가 폐기했습니다(컴파일 오류).
                    return;
                }
            }

            harmony.CreateClassProcessor(patchClass).Patch();
        }

        /// <summary>패치 클래스의 Prefix/Postfix 등. Harmony와 같이 특성이나 이름으로 찾고, 우선순위 특성은 <see cref="HarmonyMethod"/>가 읽습니다.</summary>
        private static HarmonyMethod FindPatch<TAttribute>(MethodInfo[] methods, string name) where TAttribute : Attribute
        {
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.IsStatic && (string.Equals(m.Name, name, StringComparison.Ordinal) || m.IsDefined(typeof(TAttribute), false)))
                    return new HarmonyMethod(m);
            }
            return null;
        }
    }
}
