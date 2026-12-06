using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Helpers;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 31차 감사(2026-12-06, v0.9.10): 모드가 패치하는 게임 메서드가 모두 HOOK_MAP에 적혀 있는지 대조합니다(R23).
    ///
    /// 게임이 업데이트되면 가장 먼저 "어떤 게임 메서드에 기대고 있나"를 HOOK_MAP에서 찾습니다([업데이트_대응_가이드.md]).
    /// 훅을 새로 넣고 문서에 빠뜨리면 그 목록이 조용히 틀립니다(30차에서 countAllJudgeNum을 넣을 때 손으로 맞췄음).
    /// </summary>
    public class AuditRound31Tests
    {
        static AuditRound31Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static string HookMapPath =>
            Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "HOOK_MAP.md");

        /// <summary>모드의 모든 Harmony 패치 클래스가 실제로 고치는 게임 메서드(TargetMethod(s) 포함).</summary>
        internal static List<MethodBase> CollectPatchTargets()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var targets = new List<MethodBase>();
            foreach (var type in typeof(GRC2.Core.SceneDetector).Assembly.GetTypes().Where(HarmonyPatchClasses.IsPatchClass))
            {
                var methods = type.GetMethods(all);
                var targetMethod = GameCompatibilityTests.FindTargetMethodResolver(methods);
                var targetMethodsResolver = GameCompatibilityTests.FindTargetMethodsResolver(methods);
                if (targetMethod != null)
                {
                    if (targetMethod.Invoke(null, null) is MethodBase single)
                        targets.Add(single);
                    continue;
                }
                if (targetMethodsResolver != null)
                {
                    targets.AddRange(((System.Collections.IEnumerable)targetMethodsResolver.Invoke(null, null))
                        .Cast<MethodBase>().Where(m => m != null));
                    continue;
                }

                var classAttrs = GameCompatibilityTests.HarmonyInfos(type);
                foreach (var m in methods)
                {
                    var methodAttrs = GameCompatibilityTests.HarmonyInfos(m);
                    bool isPatchMethod = methodAttrs.Count > 0 ||
                        m.Name == "Prefix" || m.Name == "Postfix" || m.Name == "Finalizer" || m.Name == "Transpiler";
                    if (!isPatchMethod)
                        continue;
                    var merged = HarmonyMethod.Merge(classAttrs.Concat(methodAttrs).ToList());
                    if (merged.declaringType == null)
                        continue;
                    var original = GameCompatibilityTests.ResolveOriginal(merged);
                    if (original != null)
                        targets.Add(original);
                }
            }
            return targets.Distinct().ToList();
        }

        /// <summary>
        /// HOOK_MAP의 백틱 표기 중 "형식.멤버" 모양을 모읍니다. <c>*</c>는 이름 일부 와일드카드입니다(예: <c>MusicData.get*Text</c>).
        /// 네임스페이스가 붙은 표기(<c>IntiCreates.cRythmGameManager.coMonitorGameEnd</c>)는 끝의 "형식.멤버"로 맞춥니다.
        /// </summary>
        private static List<Regex> HookMapPatterns(string text)
        {
            var patterns = new List<Regex>();
            foreach (Match m in Regex.Matches(text, "`([^`\\r\\n]+)`"))
            {
                // `cNotecWorkBase.onJudgeMent`/`simulate`처럼 한 칸에 여러 개를 / 로 적은 경우도 나눕니다.
                foreach (var raw in m.Groups[1].Value.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string token = raw.Trim().TrimEnd('(', ')', ';', ':');
                    int paren = token.IndexOf('(');
                    if (paren > 0)
                        token = token.Substring(0, paren);
                    var parts = token.Split('.');
                    if (parts.Length < 2 || parts[parts.Length - 1].Length == 0 || parts[parts.Length - 2].Length == 0)
                        continue;
                    // 끝의 "형식.멤버"만 씁니다(네임스페이스·바깥 형식은 있어도 없어도 됨).
                    string typeAndMember = parts[parts.Length - 2] + "." + parts[parts.Length - 1];
                    string escaped = Regex.Escape(typeAndMember).Replace("\\*", "[A-Za-z0-9_]*");
                    patterns.Add(new Regex("^" + escaped + "$", RegexOptions.CultureInvariant));
                }
            }
            return patterns;
        }

        private static IEnumerable<string> Names(MethodBase method)
        {
            string type = method.DeclaringType?.Name ?? "";
            string name = method.Name;
            yield return type + "." + name;
            if (name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal))
                yield return type + "." + name.Substring(4);   // 속성은 get_/set_ 없이 적어도 됩니다.
            if (method.IsConstructor)
                yield return type + ".ctor";
        }

        [Fact]
        public void EveryPatchedGameMethod_IsListedInHookMap()
        {
            var targets = CollectPatchTargets();
            Assert.NotEmpty(targets);

            string text = File.ReadAllText(HookMapPath);
            var patterns = HookMapPatterns(text);

            var missing = targets
                .Where(t => !Names(t).Any(n => patterns.Any(p => p.IsMatch(n))))
                .Select(t => $"{t.DeclaringType?.FullName}.{t.Name}")
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

            Assert.True(missing.Count == 0,
                "HOOK_MAP.md에 없는 패치 대상(업데이트 때 놓침):\n" + string.Join("\n", missing) +
                "\n\n해당 기능 절의 'Patched game targets'에 `형식.메서드`로 적으세요.");
        }

        /// <summary>패치 대상 수를 문서(session-notes의 "패치된 게임 메서드 n개")와 맞춥니다.</summary>
        [Fact]
        public void PatchedGameMethodCount_MatchesHandoverNotes()
        {
            int count = CollectPatchTargets().Count;
            string notes = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "docs", "handover", "session-notes.md"));
            var match = Regex.Match(notes, "패치된 게임 메서드 ([0-9]+)개");

            Assert.True(match.Success, "session-notes.md에 '패치된 게임 메서드 n개'가 없습니다.");
            Assert.Equal(count, int.Parse(match.Groups[1].Value));
        }

        [Fact]
        public void HookMapPatterns_SupportWildcardsAndNamespaces()
        {
            var patterns = HookMapPatterns("x `soRythmGameMusicDataMap.MusicData.get*Text` y `IntiCreates.cRythmGameManager.coMonitorGameEnd` z `Foo`");

            Assert.Contains(patterns, p => p.IsMatch("MusicData.get_LyricistText"));
            Assert.Contains(patterns, p => p.IsMatch("cRythmGameManager.coMonitorGameEnd"));
            Assert.DoesNotContain(patterns, p => p.IsMatch("cRythmGameManager.coMonitorGameEndX"));
            Assert.Equal(2, patterns.Count);
        }
    }
}
