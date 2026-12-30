using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 게임 업데이트 뒤 test_debug.bat만 돌려도 "어느 훅·필드가 깨졌는지" 알 수 있게 하는 계약 테스트입니다.
    /// 참조하는 Assembly-CSharp.dll이 새 게임 버전이면 여기서 먼저 실패합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // 전역 기록(깨진 아트워크·훅 실패)을 바꿈: 병렬로 돌면 다른 테스트의 개수 단언과 겹침(130차)
    public class GameCompatibilityTests
    {
        static GameCompatibilityTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>
        /// 스팀 없이 실행할 때 모드가 대신 답하는 언어 이름이 게임의 언어 판정(sLocalizeDirector.getCurrentLocale)에
        /// 실제로 있는 문자열인지, 메서드 IL의 ldstr을 읽어 확인합니다(2026-11-26, 알려진_문제 A4b: "korean"은 없고 "koreana"만 있음).
        /// </summary>
        [Fact]
        public void SteamLanguageNames_ExistInGameLocaleSwitch()
        {
            var type = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.sLocalizeDirector");
            Assert.NotNull(type);
            var method = type.GetMethod("getCurrentLocale", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);

            var il = method.GetMethodBody().GetILAsByteArray();
            var strings = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x72) // ldstr
                    continue;
                int token = BitConverter.ToInt32(il, i + 1);
                if ((token >> 24) != 0x70)
                    continue;
                try { strings.Add(method.Module.ResolveString(token)); } catch (ArgumentException) { }
            }

            foreach (var name in GRC2.Helpers.SteamLanguage.GameKnownNames)
                Assert.True(strings.Contains(name), $"게임 언어 판정에 '{name}'이 없습니다. 게임 문자열: {string.Join(", ", strings)}");
            Assert.DoesNotContain("korean", strings);
        }

        private static string GamePath => TestAssemblyResolver.GamePath;

        [Theory]
        [InlineData("0.7.3.0", "0.7.3")]
        [InlineData("1.2", "1.2.0")]
        [InlineData(null, null)]
        public void ToThreePartVersion_DropsRevision(string input, string expected)
        {
            Assert.Equal(expected, GameCompatibility.ToThreePartVersion(input == null ? null : new Version(input)));
        }

        [Theory]
        [InlineData("0.7.5", true)]
        [InlineData("0.7.3", true)]
        [InlineData(null, true)]
        [InlineData("0.7.4", false)]
        [InlineData("0.8.0", false)]
        public void IsTestedMelonLoader_AcceptsOnlyVerifiedVersions(string version, bool expected)
        {
            Assert.Equal(expected, GameCompatibility.IsTestedMelonLoader(version));
        }

        /// <summary>설치된 MelonLoader를 올리면 게임 파일이 그대로여도 여기서 먼저 알 수 있습니다(시작 점검과 같은 기준).</summary>
        [Fact]
        public void InstalledMelonLoader_MatchesTestedVersion()
        {
            var dll = Path.Combine(GamePath, "MelonLoader", "net35", "MelonLoader.dll");
            Assert.True(File.Exists(dll), $"MelonLoader.dll 없음: {dll}");
            var installed = GameCompatibility.ToThreePartVersion(AssemblyName.GetAssemblyName(dll).Version);
            Assert.Equal(GameCompatibility.TestedMelonLoaderVersion, installed);
        }

        /// <summary>UnityPlayer.dll의 제품 버전("2021.3.31f1 (해시)")이 검증 Unity 버전과 같은지 봅니다.</summary>
        [Fact]
        public void InstalledUnityPlayer_MatchesTestedVersion()
        {
            var dll = Path.Combine(GamePath, "UnityPlayer.dll");
            Assert.True(File.Exists(dll), $"UnityPlayer.dll 없음: {dll}");
            var product = System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).ProductVersion ?? string.Empty;
            var unityVersion = product.Split(' ')[0];
            Assert.Equal(GameCompatibility.TestedUnityVersion, unityVersion);
        }

        [Fact]
        public void RecordHookFailure_KeepsEachDescriptionOnce()
        {
            // PatchAll 실패 뒤 클래스별 재적용에서 TargetMethods가 다시 불려도 같은 실패가 두 번 세어지지 않아야 합니다.
            string description = "테스트 훅 " + Guid.NewGuid().ToString("N");
            int before = GameCompatibility.HookFailures.Count;

            try
            {
                GameCompatibility.RecordHookFailure(description);
                GameCompatibility.RecordHookFailure(description);
                GameCompatibility.RecordHookFailure(null);

                Assert.Equal(before + 1, GameCompatibility.HookFailures.Count);
                Assert.Contains(description, GameCompatibility.HookFailures);
            }
            finally
            {
                var field = typeof(GameCompatibility).GetField("_hookFailures", BindingFlags.NonPublic | BindingFlags.Static);
                if (field?.GetValue(null) is System.Collections.Generic.ICollection<string> list)
                    list.Remove(description);
            }
        }

        [Fact]
        public void FieldContracts_ResolveAgainstReferencedGameAssembly()
        {
            var broken = GameCompatibility.FindBrokenFieldContracts();
            Assert.True(broken.Count == 0, "깨진 게임 필드:\n" + string.Join("\n", broken));
        }

        [Fact]
        public void ConstantContracts_MatchExpectedGameValues()
        {
            var broken = GameCompatibility.FindBrokenConstantContracts();
            Assert.True(broken.Count == 0, "깨진 게임 상수:\n" + string.Join("\n", broken));
        }

        [Fact]
        public void CustomMusicIdRange_StartsAfterOriginalSongsAndSkipsNamedEnumValues()
        {
            Assert.Equal(GameCompatibility.TestedCustomMusicIdStart, CustomMusicIdRegistry.Start);
            Assert.Equal(54, GameCompatibility.TestedCustomMusicIdStart);
            Assert.Equal(7999, CustomMusicIdRegistry.End);
            Assert.True(CustomMusicIdRegistry.IsReserved(512));
            Assert.True(CustomMusicIdRegistry.IsReserved(0));
            Assert.True(CustomMusicIdRegistry.IsReserved(53));
            Assert.False(CustomMusicIdRegistry.IsReserved(54));
        }

        [Fact]
        public void FieldContracts_CoverEveryNamedFieldRefInSource()
        {
            var modSources = TestSourceHelper.EnumerateModSourceFiles()
                .Where(p => !p.EndsWith("GameCompatibility.cs", StringComparison.OrdinalIgnoreCase));

            var known = GameCompatibility.FieldContracts
                .Select(c => (Owner: c.Owner.Name, c.Name))
                .ToHashSet();

            var pattern = new Regex(@"(?:FieldRefAccess|LazyFieldRef)<([^,<>]+),\s*(?:[^<>]|<[^>]*>)+>\(""(\w+)""\)", RegexOptions.Singleline);
            var missing = modSources
                .SelectMany(p => pattern.Matches(TestSourceHelper.StripComments(File.ReadAllText(p))).Cast<Match>())
                .Select(m => (Owner: SimpleTypeName(m.Groups[1].Value), Name: m.Groups[2].Value))
                .Distinct()
                .Where(pair => !known.Contains(pair))
                .Select(pair => $"{pair.Owner}.{pair.Name}")
                .ToList();

            Assert.True(missing.Count == 0,
                "GameCompatibility.FieldContracts에 없는 FieldRefAccess/LazyFieldRef 필드: " + string.Join(", ", missing));
        }

        private static string SimpleTypeName(string typeName)
        {
            string trimmed = typeName.Trim();
            int idx = trimmed.LastIndexOfAny(new[] { '.', '+' });
            return idx >= 0 ? trimmed.Substring(idx + 1) : trimmed;
        }

        /// <summary>
        /// 모드 소스가 쓰는 게임 enum 멤버(빌드 때 숫자로 박힘)가 전부 ConstantContracts에 있는지 확인합니다.
        /// Assembly-CSharp에서 모든 enum 타입을 동적으로 수집하므로 새 게임 enum을 쓰기 시작해도 빠뜨리지 않습니다.
        /// </summary>
        [Fact]
        public void ConstantContracts_CoverEveryGameEnumMemberInSource()
        {
            var gameAsm = Assembly.Load("Assembly-CSharp");
            Type[] allTypes;
            try
            {
                allTypes = gameAsm.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                allTypes = ex.Types.Where(t => t != null).ToArray();
            }

            var allEnumTypes = allTypes.Where(t => t.IsEnum).ToList();
            var duplicateShortNames = allEnumTypes
                .GroupBy(t => t.Name, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToHashSet(StringComparer.Ordinal);

            var gameEnums = allEnumTypes
                .SelectMany(t =>
                {
                    var list = new List<string>();
                    if (t.DeclaringType != null)
                        list.Add($"{t.DeclaringType.Name}.{t.Name}");
                    if (!duplicateShortNames.Contains(t.Name))
                        list.Add(t.Name);
                    return list;
                })
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(s => s.Length)
                .ToArray();

            Assert.True(gameEnums.Length >= 100, $"동적으로 수집한 게임 enum 수가 너무 적습니다: {gameEnums.Length}");

            var known = GameCompatibility.ConstantContracts.Select(c => c.Description).ToHashSet();
            var pattern = new Regex(@"\b(" + string.Join("|", gameEnums.Select(Regex.Escape)) + @")\.([A-Za-z_]\w*)\b");
            var missing = TestSourceHelper.EnumerateModSourceFiles()
                .Where(p => !p.EndsWith("GameCompatibility.cs", StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => pattern.Matches(TestSourceHelper.StripComments(File.ReadAllText(p))).Cast<Match>())
                .Select(m => SimpleTypeName(m.Groups[1].Value) + "." + m.Groups[2].Value)
                .Distinct()
                .Where(n => !known.Contains(n))
                .ToList();

            Assert.True(missing.Count == 0,
                "GameCompatibility.ConstantContracts에 없는 게임 enum 멤버: " + string.Join(", ", missing));
        }

        [Fact]
        public void CharacterNames_CanonicalNamesExistInMainCharactorEnum()
        {
            var mainCharactor = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.PCD+MainCharactor");
            Assert.NotNull(mainCharactor);
            var validNames = Enum.GetNames(mainCharactor).ToHashSet(StringComparer.Ordinal);

            var invalid = GRC2.Helpers.CharacterNames.KnownAliases.Values
                .Distinct(StringComparer.Ordinal)
                .Where(v => !validNames.Contains(v))
                .ToList();

            Assert.True(invalid.Count == 0,
                "CharacterNames 정규화 결과가 PCD.MainCharactor에 없습니다: " + string.Join(", ", invalid));
        }

        [Fact]
        public void RuntimeLookups_ReadLoadedAssemblyAndReportMissingNames()
        {
            var musicId = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
            Assert.Equal(8000, GameCompatibility.RuntimeEnumValue(musicId, "UNIQUE_TOP"));
            Assert.Null(GameCompatibility.RuntimeEnumValue(musicId, "NO_SUCH_MEMBER"));
            Assert.Equal(-7, GameCompatibility.RuntimeEnumValueOr(musicId, "NO_SUCH_MEMBER", -7));

            var beat = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.cBGMBeatManager");
            Assert.Equal(48000, GameCompatibility.RuntimeConstValue(beat, "defaultFrequency"));
            Assert.Null(GameCompatibility.RuntimeConstValue(beat, "noSuchField"));

            var missing = new GameCompatibility.ConstantContract("X", "Y", 1, () => null);
            Assert.True(missing.IsBroken);
            Assert.Contains("현재 없음", missing.ToString());
        }

        private static string StripComments(string source) => TestSourceHelper.StripComments(source);

        internal static MethodInfo FindTargetMethodResolver(MethodInfo[] methods) =>
            methods.FirstOrDefault(m =>
                m.GetParameters().Length == 0 &&
                (m.Name == "TargetMethod" || m.GetCustomAttributes(typeof(HarmonyTargetMethod), false).Length > 0));

        internal static MethodInfo FindTargetMethodsResolver(MethodInfo[] methods) =>
            methods.FirstOrDefault(m =>
                m.GetParameters().Length == 0 &&
                (m.Name == "TargetMethods" || m.GetCustomAttributes(typeof(HarmonyTargetMethods), false).Length > 0));

        /// <summary>
        /// 패치 대상(원본 메서드)이 게임 어셈블리에 아직 존재하는지 확인합니다. 테스트 호스트에서는 Unity 내부 호출 때문에
        /// 실제 패치를 적용할 수 없으므로, Harmony가 하는 대상 해석만 그대로 따라 합니다.
        /// </summary>
        [Fact]
        public void EveryPatchTarget_ResolvesInReferencedGameAssembly()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var unresolved = new System.Collections.Generic.List<string>();
            int checkedTargets = 0;

            foreach (var type in typeof(GRC2.Core.SceneDetector).Assembly.GetTypes())
            {
                var classAttrs = HarmonyInfos(type);
                var methods = type.GetMethods(all);
                bool isPatchClass = classAttrs.Count > 0 || methods.Any(m => HarmonyInfos(m).Count > 0);
                if (!isPatchClass)
                    continue;

                try
                {
                    var targetMethod = FindTargetMethodResolver(methods);
                    var targetMethods = FindTargetMethodsResolver(methods);
                    if (targetMethod != null)
                    {
                        checkedTargets++;
                        if (targetMethod.Invoke(null, null) == null)
                            unresolved.Add($"{type.FullName}.{targetMethod.Name}() -> null");
                    }
                    else if (targetMethods != null)
                    {
                        var list = ((System.Collections.IEnumerable)targetMethods.Invoke(null, null)).Cast<object>().ToList();
                        checkedTargets += list.Count;
                        if (list.Count == 0 || list.Any(m => m == null))
                            unresolved.Add($"{type.FullName}.{targetMethods.Name}() -> 비었거나 null 포함");
                    }
                    else
                    {
                        foreach (var m in methods)
                        {
                            bool isPatchMethod = HarmonyInfos(m).Count > 0
                                || m.Name == "Prefix" || m.Name == "Postfix" || m.Name == "Finalizer" || m.Name == "Transpiler";
                            if (!isPatchMethod)
                                continue;

                            var merged = HarmonyMethod.Merge(classAttrs.Concat(HarmonyInfos(m)).ToList());
                            if (merged.declaringType == null)
                                continue;

                            checkedTargets++;
                            if (ResolveOriginal(merged) == null)
                                unresolved.Add($"{type.FullName}.{m.Name} -> {merged.declaringType.Name}.{merged.methodName} 대상 없음");
                        }
                    }
                }
                catch (Exception ex)
                {
                    unresolved.Add($"{type.FullName}: {ex.GetBaseException().Message}");
                }
            }

            Assert.True(checkedTargets > 0, "검사한 패치 대상이 하나도 없습니다(테스트가 헛돌고 있음).");
            Assert.True(unresolved.Count == 0, "게임에서 찾지 못한 패치 대상:" + Environment.NewLine + string.Join(Environment.NewLine, unresolved));
        }

        [Fact]
        public void CreditGetters_AllResolveOnMusicData()
        {
            var musicDataType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicData");
            Assert.NotNull(musicDataType);
            var missing = GRC2.Harmony.CreditTextPatch.CreditByGetter.Keys
                .Where(n => AccessTools.Method(musicDataType, n) == null)
                .ToList();
            Assert.True(missing.Count == 0, "MusicData에 없는 크레딧 게터: " + string.Join(", ", missing));
        }

        [Fact]
        public void TmpSettings_FallbackFontAssetsFieldResolves()
        {
            var tmpSettingsType = Assembly.Load("Unity.TextMeshPro").GetType("TMPro.TMP_Settings");
            Assert.NotNull(tmpSettingsType);
            var field = AccessTools.Field(tmpSettingsType, "m_fallbackFontAssets");
            Assert.NotNull(field);
        }

        [Theory]
        [InlineData("\"AppState\"\n{\n\t\"buildid\"\t\t\"13530823\"\n}", "13530823")]
        [InlineData("\"BuildID\" \"42\"", "42")]
        [InlineData("no build here", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void ParseBuildId_ReadsAcfValue(string text, string expected)
        {
            Assert.Equal(expected, SteamBuildInfo.ParseBuildId(text));
        }

        /// <summary>
        /// 패치 메서드의 매개변수(__instance/__result/__state/___필드 포함)가 대상 메서드의 같은 이름·같은 타입 매개변수와 맞는지 확인합니다.
        /// TargetMethod/TargetMethods 패치 클래스까지 포함해 검사하며, 이름이 다르거나 타입이 어긋나면 Harmony가 게임 안에서 예외를 냅니다.
        /// </summary>
        [Fact]
        public void PatchMethodParameters_MatchTargetMethodSignatures()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var problems = new System.Collections.Generic.List<string>();
            var patchNames = new[] { "Prefix", "Postfix", "Finalizer", "Transpiler" };
            int checkedParams = 0;

            foreach (var type in typeof(GRC2.Core.SceneDetector).Assembly.GetTypes())
            {
                var classAttrs = HarmonyInfos(type);
                var methods = type.GetMethods(all);
                if (classAttrs.Count == 0 && !methods.Any(m => HarmonyInfos(m).Count > 0))
                    continue;

                var targetMethodResolver = FindTargetMethodResolver(methods);
                var targetMethodsResolver = FindTargetMethodsResolver(methods);
                List<MethodBase> customTargets = null;
                if (targetMethodResolver != null)
                {
                    var single = targetMethodResolver.Invoke(null, null) as MethodBase;
                    customTargets = single != null ? new List<MethodBase> { single } : new List<MethodBase>();
                }
                else if (targetMethodsResolver != null)
                {
                    customTargets = ((System.Collections.IEnumerable)targetMethodsResolver.Invoke(null, null))
                        .Cast<MethodBase>()
                        .Where(t => t != null)
                        .ToList();
                }

                foreach (var m in methods)
                {
                    bool byAttr = m.GetCustomAttributes(typeof(HarmonyPrefix), false).Length > 0
                        || m.GetCustomAttributes(typeof(HarmonyPostfix), false).Length > 0
                        || m.GetCustomAttributes(typeof(HarmonyFinalizer), false).Length > 0
                        || m.GetCustomAttributes(typeof(HarmonyTranspiler), false).Length > 0;
                    if (!byAttr && !patchNames.Contains(m.Name))
                        continue;

                    IEnumerable<MethodBase> targets;
                    if (customTargets != null)
                    {
                        targets = customTargets;
                    }
                    else
                    {
                        var merged = HarmonyMethod.Merge(classAttrs.Concat(HarmonyInfos(m)).ToList());
                        if (merged.declaringType == null)
                            continue;
                        var singleTarget = ResolveOriginal(merged);
                        if (singleTarget == null)
                            continue;
                        targets = new[] { singleTarget };
                    }

                    bool isTranspiler = m.GetCustomAttributes(typeof(HarmonyTranspiler), false).Length > 0 || m.Name == "Transpiler";
                    if (isTranspiler)
                        continue;

                    foreach (var target in targets)
                    {
                        var targetParams = target.GetParameters();
                        foreach (var p in m.GetParameters())
                        {
                            var name = p.Name;
                            checkedParams++;
                            var pType = p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType;

                            if (name == "__instance")
                            {
                                if (target.IsStatic)
                                    problems.Add($"{type.Name}.{m.Name}: 정적 메서드 {target.DeclaringType?.Name}.{target.Name}에 __instance를 선언함");
                                else if (target.DeclaringType != null && !pType.IsAssignableFrom(target.DeclaringType))
                                    problems.Add($"{type.Name}.{m.Name}: __instance 타입 {pType.Name}이(가) {target.DeclaringType.Name}과 호환되지 않음");
                                continue;
                            }

                            if (name == "__result" || name == "__state" || name == "__originalMethod"
                                || name == "__runOriginal" || name.StartsWith("___") || name == "__args")
                                continue;

                            if (name.StartsWith("__") && int.TryParse(name.Substring(2), out var idx))
                            {
                                if (idx >= targetParams.Length)
                                    problems.Add($"{type.Name}.{m.Name}: {name} 인덱스가 대상 매개변수 수({targetParams.Length})를 넘음");
                                continue;
                            }

                            var tp = targetParams.FirstOrDefault(x => x.Name == name);
                            if (tp == null)
                                problems.Add($"{type.Name}.{m.Name}: 매개변수 '{name}'이(가) {target.DeclaringType?.Name}.{target.Name}에 없음 (실제: {string.Join(", ", targetParams.Select(x => x.Name))})");
                            else if ((tp.ParameterType.IsByRef ? tp.ParameterType.GetElementType() : tp.ParameterType) != pType)
                                problems.Add($"{type.Name}.{m.Name}: 매개변수 '{name}' 타입 {p.ParameterType.Name} != 대상 {tp.ParameterType.Name}");
                        }

                        // __result 타입 확인
                        var resultParam = m.GetParameters().FirstOrDefault(x => x.Name == "__result");
                        if (resultParam != null && target is MethodInfo mi)
                        {
                            var rt = resultParam.ParameterType.IsByRef ? resultParam.ParameterType.GetElementType() : resultParam.ParameterType;
                            if (!rt.IsAssignableFrom(mi.ReturnType))
                                problems.Add($"{type.Name}.{m.Name}: __result 타입 {rt.Name}이(가) 대상 반환형 {mi.ReturnType.Name}과 호환되지 않음");
                        }

                        // ___필드 존재 및 타입 확인
                        foreach (var fp in m.GetParameters().Where(x => x.Name.StartsWith("___")))
                        {
                            var fieldName = fp.Name.Substring(3);
                            var fi = AccessTools.Field(target.DeclaringType, fieldName);
                            if (fi == null)
                            {
                                problems.Add($"{type.Name}.{m.Name}: 필드 '{fieldName}'을(를) {target.DeclaringType?.Name}에서 찾지 못함");
                            }
                            else
                            {
                                var fpType = fp.ParameterType.IsByRef ? fp.ParameterType.GetElementType() : fp.ParameterType;
                                if (!fpType.IsAssignableFrom(fi.FieldType))
                                    problems.Add($"{type.Name}.{m.Name}: 필드 '{fieldName}' 매개변수 타입 {fpType.Name}이(가) 실제 필드 타입 {fi.FieldType.Name}과 호환되지 않음");
                            }
                        }
                    }
                }
            }

            Assert.True(checkedParams > 10, "검사한 패치 매개변수가 너무 적습니다: " + checkedParams);
            Assert.True(problems.Count == 0, "패치 매개변수 불일치:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        }

        internal static System.Collections.Generic.List<HarmonyMethod> HarmonyInfos(MemberInfo member)
        {
            return member.GetCustomAttributes(typeof(HarmonyAttribute), false)
                .Cast<HarmonyAttribute>()
                .Select(a => a.info)
                .ToList();
        }

        internal static MethodBase ResolveOriginal(HarmonyMethod info)
        {
            switch (info.methodType)
            {
                case MethodType.Getter: return AccessTools.DeclaredPropertyGetter(info.declaringType, info.methodName);
                case MethodType.Setter: return AccessTools.DeclaredPropertySetter(info.declaringType, info.methodName);
                case MethodType.Constructor: return AccessTools.DeclaredConstructor(info.declaringType, info.argumentTypes);
                default: return AccessTools.DeclaredMethod(info.declaringType, info.methodName, info.argumentTypes);
            }
        }
    }
}
