using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using GRC2.Converters;
using GRC2.Parsers;
using GRC2.Helpers;
using GRC2.Core;

namespace GRC2.Tests.GameMono
{
    /// <summary>
    /// 게임의 Mono 안에서 도는 쪽입니다(2026-12-12, 103차 감사, 알려진_문제 R44). <c>tools/GameMonoHost</c>가 <see cref="Run"/>을 부릅니다.
    /// 결과는 UTF-8 파일에 한 줄씩 적습니다(Mono 콘솔은 CP949 코드 페이지가 없어 <c>Console.WriteLine</c>이 던집니다).
    /// </summary>
    public static class GameMonoGuest
    {
        /// <summary>지금 게임의 Mono에서 도는지. 프로세스를 새로 띄우는 테스트 등이 스스로 건너뛸 때 봅니다.</summary>
        public static bool IsGameMono => Type.GetType("Mono.Runtime") != null;

        /// <summary>
        /// 게임 Mono에서 돌리지 않는 테스트 클래스. PowerShell·GameMonoHost 같은 바깥 프로세스를 띄우므로 런타임과 무관하고 느립니다.
        /// <c>GameMonoRunTests.ProcessSpawningTestClasses_AreExcluded</c>가 소스와 맞춥니다.
        /// </summary>
        internal static readonly string[] ProcessSpawningTestClasses =
        {
            "ToolsScriptParsingTests", "ToolsModsFolderCheckTests", "ToolsReleaseDeployTests", "ToolsGameUpdatedDryRunTests", "CompatibilityReportFileTests", "DocsReadmeAndToolsTests",
            "GameMonoRunTests", "VirtualUpdateOverloadsTests", "SongSortSpeedTests", "VirtualUpdateFieldsTests", "HookBodyFingerprintsTests",
        };

        /// <summary>인자 형식: <c>모드|출력 파일|입력 파일</c>. 모드는 <c>runtime</c>(런타임 사실·JIT·Harmony·차트 변환), <c>start</c>(모드 시작 경로의 Harmony 적용만),
        /// <c>tests</c>(단위 테스트 전체), <c>perf</c>(시간 재기).</summary>
        public static string Run(string argument)
        {
            // xunit은 .NET Standard 1.x용이라 System.Runtime 같은 형식 전달 어셈블리가 필요한데 게임 Managed 폴더에는 없습니다.
            // .NET Framework가 GAC에 깔아 둔 것을 씁니다. 여기서 xunit 형식을 건드리면 등록 전에 로드되므로 실제 일은 RunCore가 합니다.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveFacade;
            return RunCore(argument.Split('|'));
        }

        private static Assembly ResolveFacade(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (!name.StartsWith("System.", StringComparison.Ordinal))
                return null;
            string windows = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows";
            string path = Path.Combine(windows, "Microsoft.NET", "assembly", "GAC_MSIL", name, "v4.0_4.0.0.0__b03f5f7f11d50a3a", name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string RunCore(string[] parts)
        {
            var report = new StringBuilder();
            try
            {
                if (parts[0] == "tests" || parts[0].StartsWith("tests:", StringComparison.Ordinal))
                    RunTests(report, parts[0]);
                else if (parts[0] == "perf")
                    RunPerf(report, File.ReadAllText(parts[2], Encoding.UTF8).Split('\f'));
                else if (parts[0] == "start")
                {
                    ApplyPatches(report, typeof(ChartConversionProbe).Assembly);
                    WriteStartupReport(report, Path.GetDirectoryName(parts[1]));
                }
                else
                    RunRuntimeChecks(report, File.ReadAllText(parts[2], Encoding.UTF8).Split('\f'));
            }
            catch (Exception ex)
            {
                report.Append("fatal\t").Append(OneLine(ex.ToString())).Append('\n');
            }
            File.WriteAllText(parts[1], report.ToString(), new UTF8Encoding(false));
            return "ok";
        }

        // ── runtime 모드 ──

        private static void RunRuntimeChecks(StringBuilder report, string[] charts)
        {
            Line(report, "mono", IsGameMono.ToString());
            Line(report, "corlib", typeof(object).Assembly.Location);


            // 모드가 기대는 런타임 성질. DEFLATE(게임 안 .NET 6)에서는 Normalize가 아무 일도 하지 않는 설정이었습니다.
            Line(report, "nfc", Fact(() => "\u1112\u1161\u11ab\u1100\u1173\u11af \u304b\u3099 e\u0301".Normalize(NormalizationForm.FormC)));
            Line(report, "nfc_invalid", Fact(() => { "\ud800x".Normalize(NormalizationForm.FormC); return "ok"; }));
            Line(report, "strict_utf8", Fact(() =>
            {
                try { return new UTF8Encoding(false, true).GetString(new byte[] { 0xC7, 0xD1 }); }
                catch (DecoderFallbackException) { return "throws"; }
            }));
            Line(report, "cp949", Fact(() => Encoding.GetEncoding(949).GetString(new byte[] { 0xC7, 0xD1 })));
            Line(report, "cp932", Fact(() => Encoding.GetEncoding(932).GetString(new byte[] { 0x82, 0xA0 })));

            foreach (string chart in charts)
                Line(report, "chart", Fact(() => ChartConversionProbe.Run(chart).Fingerprint));

            Assembly mod = typeof(ChartConversionProbe).Assembly;
            JitEverything(report, mod);
            ApplyPatches(report, mod);
        }

        /// <summary>모드의 모든 메서드를 컴파일해 봅니다. 게임 멤버가 사라졌으면 여기서 MissingMethod/MissingField/TypeLoadException이 납니다.</summary>
        private static void JitEverything(StringBuilder report, Assembly mod)
        {
            // 시그니처의 게임 형식이 사라진 메서드를 컴파일하면 예외 대신 Mono가 통째로 죽습니다(접근 위반, 104차). 사라진 형식이 있으면 그 이름과
            // 모드 자신의 참조 점검(R12) 결과만 알리고 컴파일은 하지 않습니다. 형식부터 고치고 다시 돌리면 됩니다.
            int missingTypes = 0;
            for (int token = 0x01000001; ; token++)
            {
                try { mod.ManifestModule.ResolveType(token); }
                catch (ArgumentOutOfRangeException) { break; }
                catch (Exception ex)
                {
                    missingTypes++;
                    Line(report, "jit_fail", "형식 참조 " + token.ToString("x8", CultureInfo.InvariantCulture) + ": " + ex.Message);
                }
            }
            if (missingTypes > 0)
            {
                foreach (var failure in GRC2.Helpers.ModReferenceScanner.Scan(mod, GRC2.Helpers.HarmonyPatchClasses.IsPatchClass).Failures)
                    Line(report, "jit_fail", failure.ToString());
                return;
            }

            int compiled = 0;
            foreach (Type type in mod.GetTypes())
            {
                if (type.ContainsGenericParameters)
                    continue;
                const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                var methods = new List<MethodBase>(type.GetMethods(all));
                methods.AddRange(type.GetConstructors(all));
                foreach (MethodBase method in methods)
                {
                    if (method.IsAbstract || method.ContainsGenericParameters)
                        continue;
                    try
                    {
                        RuntimeHelpers.PrepareMethod(method.MethodHandle);
                        compiled++;
                    }
                    catch (Exception ex)
                    {
                        Line(report, "jit_fail", type.FullName + "." + method.Name + ": " + ex.GetType().Name + " " + ex.Message);
                    }
                }
            }
            Line(report, "jit_ok", compiled.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>모드가 시작할 때 쓰는 경로(<c>SceneDetector.InitializeHarmony</c>) 그대로 패치를 겁니다.</summary>
        private static void ApplyPatches(StringBuilder report, Assembly mod)
        {
            Line(report, "game_mvid", Assembly.Load("Assembly-CSharp").ManifestModule.ModuleVersionId.ToString());
            Type detector = mod.GetType("GRC2.Core.SceneDetector", true);
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            detector.GetMethod("InitializeHarmony", hidden).Invoke(null, null);

            var harmony = (HarmonyLib.Harmony)detector.GetField("_harmonyInstance", hidden).GetValue(null);
            foreach (MethodBase method in harmony.GetPatchedMethods())
            {
                Line(report, "patched", method.DeclaringType.Name + "." + method.Name);
                HarmonyLib.Patches patches = HarmonyLib.Harmony.GetPatchInfo(method);
                Line(report, "patched_detail", method.DeclaringType.Name + "." + method.Name + "(" + GRC2.Helpers.GameMethodResolver.FormatParameters(method) + ")" +
                    DescribePatches(" prefix=", patches.Prefixes) + DescribePatches(" postfix=", patches.Postfixes) +
                    DescribePatches(" transpiler=", patches.Transpilers) + DescribePatches(" finalizer=", patches.Finalizers));
            }
            // 걸린 패치 메서드가 컴파일되지 않으면 게임이 그 원본 메서드를 부를 때마다 예외가 납니다. 이런 패치는 애초에 걸리지 않아야 합니다(R12).
            foreach (MethodBase method in harmony.GetPatchedMethods())
            {
                HarmonyLib.Patches patches = HarmonyLib.Harmony.GetPatchInfo(method);
                foreach (ICollection<HarmonyLib.Patch> group in new ICollection<HarmonyLib.Patch>[] { patches.Prefixes, patches.Postfixes, patches.Finalizers })
                {
                    foreach (HarmonyLib.Patch patch in group)
                    {
                        try { RuntimeHelpers.PrepareMethod(patch.PatchMethod.MethodHandle); }
                        catch (Exception ex) { Line(report, "unsafe_patch", patch.PatchMethod.DeclaringType.FullName + ": " + ex.Message); }
                    }
                }
            }
            foreach (string failure in GRC2.Core.GameCompatibility.HookFailures)
                Line(report, "hook_failure", failure);
            foreach (string note in GRC2.Core.GameCompatibility.HookNotes)
                Line(report, "hook_note", note);
        }

        /// <summary>시작 점검을 돌려 사용자가 보게 될 <c>compat_report.txt</c> 본문을 그대로 옮깁니다(임시 폴더를 게임 폴더로 줌).</summary>
        private static void WriteStartupReport(StringBuilder report, string gameFolder)
        {
            GRC2.Core.GameCompatibility.LogStartupReport(gameFolder);
            foreach (string path in Directory.GetFiles(gameFolder, "compat_report.txt", SearchOption.AllDirectories))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    Line(report, "compat", line);
            }
        }

        private static string DescribePatches(string label, ICollection<HarmonyLib.Patch> patches)
        {
            var names = new List<string>();
            foreach (HarmonyLib.Patch patch in patches)
                names.Add(patch.PatchMethod.DeclaringType.FullName + ":" + patch.priority.ToString(CultureInfo.InvariantCulture));
            names.Sort(StringComparer.Ordinal);
            return names.Count == 0 ? "" : label + string.Join("|", names.ToArray());
        }

        // ── perf 모드 ──

        /// <summary>
        /// 시작·스캔·차트 변환에 걸리는 시간을 게임의 Mono에서 잽니다(2026-12-12, 107차 감사, P45). .NET Framework에서 잰 시간은 게임과 많이 다릅니다
        /// (예: 한글이 든 경로의 대소문자 무시 비교). 첫 입력은 hwa 폴더, 나머지는 차트 본문입니다. "처음"에는 JIT 시간이 들어갑니다.
        /// </summary>
        private static void RunPerf(StringBuilder report, string[] inputs)
        {
            string hwa = inputs[0];
            Assembly mod = typeof(ChartConversionProbe).Assembly;
            // 처음 만든 정규식이 정규식 엔진 자체의 JIT를 떠안아, 예전에는 그 비용이 "SongInfoParser 준비"에 섞여 보였습니다(117차).
            // 해석형·컴파일형 엔진을 먼저 데워 두고 파서마다의 비용만 봅니다.
            Measure(report, "정규식 엔진 준비(해석형)", 1, () => new System.Text.RegularExpressions.Regex("^[a-z]+:", System.Text.RegularExpressions.RegexOptions.IgnoreCase).IsMatch("ab:"));
            Measure(report, "정규식 엔진 준비(컴파일형)", 1, () => new System.Text.RegularExpressions.Regex("^[0-9]+:", System.Text.RegularExpressions.RegexOptions.Compiled).IsMatch("12:"));
            Measure(report, "SongInfoParser 준비", 1, () => RuntimeHelpers.RunClassConstructor(typeof(SongInfoParser).TypeHandle));
            Measure(report, "BmsParser 준비", 1, () => RuntimeHelpers.RunClassConstructor(typeof(BmsParser).TypeHandle));
            List<MethodBase> hooked = DocsHookMapTests.CollectPatchTargets();
            Measure(report, "훅 내용 비교(업데이트된 게임에서만)", 3, () => MethodFingerprint.FindChanged(hooked, HookedMethodBodies.Tested));
            Measure(report, "게임 참조 점검", 3, () => ModReferenceScanner.Scan(mod, HarmonyPatchClasses.IsPatchClass));

            var signatures = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            Measure(report, "폴더 지문", 3, () => { signatures.Clear(); names.Clear(); AlbumManager.ComputeFolderSignature(hwa, signatures, names); });
            AlbumManager.ResetForTest();
            Measure(report, "곡 스캔(모두 새로)", 4, () => AlbumManager.ScanAlbums(hwa));
            Line(report, "songs", AlbumManager.LastScanCounts.Rescanned.ToString(CultureInfo.InvariantCulture));
            AlbumManager.ScanAlbums(hwa, signatures, names);
            Measure(report, "곡 스캔(바뀐 것 없음)", 3, () => AlbumManager.ScanAlbums(hwa, signatures, names));

            for (int i = 1; i < inputs.Length; i++)
            {
                string chart = inputs[i];
                List<BmsNote> notes = null;
                Measure(report, "차트 " + i + " 파싱", 4, () => notes = BmsParser.ParseBmsText(chart));
                Measure(report, "차트 " + i + " 변환(노트 " + notes.Count + "개)", 4, () => ChartConversionProbe.RunNotes(notes));
            }
        }

        /// <summary><c>perf 이름 | 처음 ms | 그 뒤 가장 빠른 ms</c> 한 줄.</summary>
        private static void Measure(StringBuilder report, string name, int repeat, Action action)
        {
            double first = 0, best = double.MaxValue;
            for (int i = 0; i < repeat; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                action();
                double ms = watch.Elapsed.TotalMilliseconds;
                if (i == 0)
                    first = ms;
                else
                    best = Math.Min(best, ms);
            }
            Line(report, "perf", string.Format(CultureInfo.InvariantCulture, "{0} | 처음 {1:0.00} ms{2}", name, first,
                repeat > 1 ? string.Format(CultureInfo.InvariantCulture, " | 다음 {0:0.00} ms", best) : ""));
        }

        // ── tests 모드 ──

        internal sealed class TestCase
        {
            public Type Class;
            public MethodInfo Method;
            public object[] Arguments;
            public string Name => Class.Name + "." + Method.Name;
        }

        /// <summary>게임 Mono에서 돌릴 테스트(Theory는 데이터 줄마다 하나). 두 런타임이 같은 수를 세는지도 테스트가 봅니다.</summary>
        internal static List<TestCase> DiscoverTests()
        {
            var cases = new List<TestCase>();
            foreach (Type type in typeof(GameMonoGuest).Assembly.GetTypes())
            {
                if (type.IsAbstract || Array.IndexOf(ProcessSpawningTestClasses, type.Name) >= 0)
                    continue;
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                {
                    // TheoryAttribute는 FactAttribute를 상속합니다.
                    object[] facts = method.GetCustomAttributes(typeof(Xunit.FactAttribute), true);
                    if (facts.Length == 0 || ((Xunit.FactAttribute)facts[0]).Skip != null)
                        continue;
                    if (method.GetParameters().Length == 0)
                    {
                        cases.Add(new TestCase { Class = type, Method = method, Arguments = new object[0] });
                        continue;
                    }
                    foreach (Xunit.Sdk.DataAttribute data in method.GetCustomAttributes(typeof(Xunit.Sdk.DataAttribute), true))
                    {
                        // [InlineData(null)]은 배열 자체가 null로 옵니다.
                        foreach (object[] row in data.GetData(method))
                            cases.Add(new TestCase { Class = type, Method = method, Arguments = row ?? new object[] { null } });
                    }
                }
            }
            return cases;
        }

        /// <summary>"tests"는 전부, "tests:1/4"는 네 몫 가운데 둘째. 한 클래스의 시험은 늘 같은 몫에 들어갑니다.</summary>
        internal static List<TestCase> SelectShare(string mode)
        {
            List<TestCase> all = DiscoverTests();
            int colon = mode.IndexOf(':');
            if (colon < 0)
                return all;
            string[] share = mode.Substring(colon + 1).Split('/');
            int index = int.Parse(share[0], CultureInfo.InvariantCulture), count = int.Parse(share[1], CultureInfo.InvariantCulture);
            List<Type> classes = all.Select(test => test.Class).Distinct().ToList();
            return all.Where(test => classes.IndexOf(test.Class) % count == index).ToList();
        }

        private static void RunTests(StringBuilder report, string mode)
        {
            int passed = 0;
            foreach (TestCase test in SelectShare(mode))
            {
                object instance = null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (!test.Method.IsStatic)
                        instance = CreateInstance(test.Class);
                    object result = test.Method.Invoke(instance, ConvertArguments(test));
                    if (result is System.Threading.Tasks.Task task)
                        task.GetAwaiter().GetResult();
                    passed++;
                }
                catch (Exception ex)
                {
                    Exception inner = ex;
                    while (inner.InnerException != null && (inner is TargetInvocationException || inner is TypeInitializationException))
                        inner = inner.InnerException;
                    Line(report, "test_fail", test.Name + ": " + inner.GetType().Name + " " + inner.Message + " @ " + inner.StackTrace);
                }
                finally
                {
                    (instance as IDisposable)?.Dispose();
                }
                if (watch.ElapsedMilliseconds >= 1000)
                    Line(report, "test_slow", test.Name + " " + watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + "ms");
            }
            Line(report, "test_ok", passed.ToString(CultureInfo.InvariantCulture));
        }

        private static object CreateInstance(Type type)
        {
            ConstructorInfo constructor = type.GetConstructors()[0];
            ParameterInfo[] parameters = constructor.GetParameters();
            var arguments = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].ParameterType == typeof(Xunit.Abstractions.ITestOutputHelper))
                    arguments[i] = new SilentOutput();
                else
                    throw new NotSupportedException("GameMonoGuest가 모르는 생성자 인자: " + parameters[i].ParameterType);
            }
            return constructor.Invoke(arguments);
        }

        private static object[] ConvertArguments(TestCase test)
        {
            ParameterInfo[] parameters = test.Method.GetParameters();
            var converted = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                object value = i < test.Arguments.Length ? test.Arguments[i] : parameters[i].DefaultValue;
                Type target = Nullable.GetUnderlyingType(parameters[i].ParameterType) ?? parameters[i].ParameterType;
                converted[i] = value == null || target.IsInstanceOfType(value) ? value
                    : target.IsEnum ? Enum.ToObject(target, value)
                    : Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            }
            return converted;
        }

        private sealed class SilentOutput : Xunit.Abstractions.ITestOutputHelper
        {
            public void WriteLine(string message) { }
            public void WriteLine(string format, params object[] args) { }
        }

        // ── 공용 ──

        private static string Fact(Func<string> read)
        {
            try { return read(); }
            catch (Exception ex) { return "exception " + ex.GetType().Name + ": " + ex.Message; }
        }

        private static void Line(StringBuilder report, string key, string value) =>
            report.Append(key).Append('\t').Append(OneLine(value)).Append('\n');

        private static string OneLine(string value) => (value ?? "").Replace("\r", "").Replace("\n", " | ");
    }
}
