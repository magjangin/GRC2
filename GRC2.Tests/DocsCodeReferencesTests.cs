using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 46차 감사(2026-12-07, v0.9.25): 문서가 가리키는 코드 이름이 실제로 있는지(DOC1).
    /// 인수인계·설명 문서는 <c>`GameCompatibility.RecordRuntimeIssue`</c>처럼 모드·게임의 형식과 멤버를 백틱으로 적습니다.
    /// 이름을 바꾸거나 지워도 문서는 그대로 남아 다음 사람이 없는 함수를 찾게 됩니다. 링크(파일 경로)는 16차부터 검사했지만 코드 이름은 아니었습니다.
    /// 처음 돌렸을 때 9곳이 틀렸습니다(<c>StableSort.InPlace</c> → <c>SortInPlace</c>, 중첩 클래스 안의 <c>TargetMethods</c> 등).
    /// 지운 이름을 일부러 적을 때는 백틱 없이 쓰거나, 문서 끝의 기록 절(<c>## Removed …</c>, <c>## Cleanup Log</c>)에 둡니다.
    /// </summary>
    public class DocsCodeReferencesTests
    {
        static DocsCodeReferencesTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>
        /// 지금도 맞아야 하는 문서들입니다. <c>GRC 리드미</c> 아래 새 문서는 저절로 들어옵니다.
        /// 회차 기록(session-notes, dead-ends, 알려진_문제, 정리_이력, CHANGELOG)과 archive는 그때의 이름을 적은 역사라 뺍니다.
        /// </summary>
        internal static IReadOnlyList<string> LivingDocs(string root)
        {
            var docs = new List<string>
            {
                "AGENTS.md",
                "README.md",
                "GRC2/Harmony/README.md",
                "GRC2/Harmony/README.en.md",
                "GRC2/Harmony/README.ja.md",
                "GRC2/Harmony/README.zh-CN.md",
                "docs/handover/build-and-release.md",
                "docs/handover/custom-character.md",
                "docs/handover/environment-and-hooks.md",
                "docs/handover/rationale.md",
            };
            // 디컴파일 결과는 게임 원본이라 git에 없습니다. 새로 받은 저장소에는 없는 것이 정상이므로 있을 때만 봅니다(160차).
            const string outline = "Decompiled-outline/README.md";
            if (File.Exists(Path.Combine(root, outline)))
                docs.Add(outline);
            foreach (string folder in new[] { "GRC 리드미", "GRC 리드미-en", "GRC 리드미-ja", "GRC 리드미-zh-CN" })
            {
                string readme = Path.Combine(root, folder);
                if (!Directory.Exists(readme))
                    continue;
                foreach (string path in Directory.GetFiles(readme, "*.md", SearchOption.AllDirectories))
                {
                    string relative = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar).Replace(Path.DirectorySeparatorChar, '/');
                    if (relative.IndexOf("/archive/", StringComparison.Ordinal) >= 0 ||
                        relative.IndexOf("/알려진_문제.", StringComparison.Ordinal) >= 0 ||
                        relative.IndexOf("/정리_이력.", StringComparison.Ordinal) >= 0)
                        continue;
                    docs.Add(relative);
                }
            }
            return docs;
        }

        private static readonly Regex CodeSpan = new Regex("`([^`\\r\\n]+)`", RegexOptions.Compiled);

        /// <summary>
        /// <c>Type.Member</c>(뒤에 <c>(…)</c>·<c>.Member</c>가 더 붙어도 됨)만 봅니다. 멤버의 <c>*</c>는 와일드카드(<c>MusicData.get*Text</c>).
        /// 파일 이름(<c>Foo.cs</c>, <c>NoteArrayHooks.MusicDataAdjust.cs</c>)은 끝의 확장자로 거릅니다.
        /// </summary>
        private static readonly Regex TypeMember = new Regex("^([A-Za-z_][A-Za-z0-9_]*)(?:<[^>]*>)?\\.([A-Za-z_*][A-Za-z0-9_*]*)", RegexOptions.Compiled);

        /// <summary>이 제목부터 문서 끝까지는 지운 코드를 적은 기록이라 보지 않습니다(HOOK_MAP의 Removed Diagnostic Code·Cleanup Log).</summary>
        private static readonly Regex HistoryHeading = new Regex("^#{2,3} (Removed|Cleanup Log|정리 이력|변경 이력)", RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly HashSet<string> FileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cs", "md", "ps1", "bat", "dll", "pdb", "txt", "json", "csproj", "sln", "bms", "bme", "bml", "ogg", "mp3", "wav",
            "mp4", "png", "jpg", "jpeg", "ttf", "otf", "ttc", "acf", "exe", "zip", "log", "xml", "yml", "yaml", "cfg", "ini", "props", "targets"
        };

        /// <summary>형식 이름(제네릭 arity 뺌) → 형식들, 확장 메서드 이름 → 첫 매개변수 형식들.</summary>
        internal sealed class SymbolIndex
        {
            public readonly Dictionary<string, List<Type>> Types = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<Type>> Extensions = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
        }

        internal static SymbolIndex BuildIndex(params Assembly[] assemblies)
        {
            var index = new SymbolIndex();
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }

                foreach (var type in types)
                {
                    string name = type.Name;
                    int tick = name.IndexOf('`');
                    if (tick > 0)
                        name = name.Substring(0, tick);
                    Add(index.Types, name, type);

                    if (!type.IsSealed || !type.IsAbstract || !type.IsDefined(typeof(ExtensionAttribute), false))
                        continue;
                    MethodInfo[] methods;
                    try { methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static); }
                    catch (TypeLoadException) { continue; }
                    catch (FileNotFoundException) { continue; }
                    foreach (var method in methods)
                    {
                        if (!method.IsDefined(typeof(ExtensionAttribute), false))
                            continue;
                        try { Add(index.Extensions, method.Name, method.GetParameters()[0].ParameterType); }
                        catch (TypeLoadException) { }
                        catch (FileNotFoundException) { }
                    }
                }
            }
            return index;
        }

        private static void Add(Dictionary<string, List<Type>> map, string key, Type value)
        {
            if (!map.TryGetValue(key, out var list))
                map[key] = list = new List<Type>();
            list.Add(value);
        }

        internal static bool HasMember(Type type, string member, SymbolIndex index)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            Regex wildcard = member.IndexOf('*') >= 0
                ? new Regex("^" + Regex.Escape(member).Replace("\\*", "[A-Za-z0-9_]*") + "$")
                : null;
            for (var t = type; t != null; t = t.BaseType)
            {
                try
                {
                    if (wildcard == null ? t.GetMember(member, all).Length > 0 : t.GetMembers(all).Any(x => wildcard.IsMatch(x.Name)))
                        return true;
                }
                catch (TypeLoadException) { return true; }        // 확인할 수 없으면 문서를 탓하지 않음
                catch (FileNotFoundException) { return true; }
            }

            // Texture2D.LoadImage처럼 다른 정적 클래스의 확장 메서드
            return wildcard == null && index.Extensions.TryGetValue(member, out var targets) &&
                targets.Any(target => SafeIsAssignable(target, type));
        }

        /// <summary>확장 메서드의 첫 매개변수가 열린 제네릭(<c>IEnumerable&lt;T&gt;</c>)이면 제네릭 정의끼리 비교합니다.</summary>
        private static bool SafeIsAssignable(Type target, Type type)
        {
            try
            {
                if (target.IsGenericParameter)
                    return true;
                if (!target.ContainsGenericParameters)
                    return target.IsAssignableFrom(type);

                Type definition = target.IsGenericType ? target.GetGenericTypeDefinition() : target;
                for (var t = type; t != null; t = t.BaseType)
                {
                    if (t.IsGenericType && t.GetGenericTypeDefinition() == definition)
                        return true;
                }
                return type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == definition);
            }
            catch (TypeLoadException) { return true; }
            catch (FileNotFoundException) { return true; }
        }

        /// <summary>문서 본문에서 아는 형식의 없는 멤버를 찾습니다. 모르는 형식은 보지 않습니다.</summary>
        internal static IEnumerable<string> FindStaleReferences(string markdown, SymbolIndex index)
        {
            var history = HistoryHeading.Match(markdown);
            if (history.Success)
                markdown = markdown.Substring(0, history.Index);

            foreach (Match span in CodeSpan.Matches(markdown))
            {
                string code = span.Groups[1].Value.Trim();
                var m = TypeMember.Match(code);
                if (!m.Success)
                    continue;

                string typeName = m.Groups[1].Value;
                string member = m.Groups[2].Value;
                if (FileExtensions.Contains(code.Substring(code.LastIndexOf('.') + 1)))
                    continue;                                     // GameCompatibility.cs 같은 파일 이름
                if (!index.Types.TryGetValue(typeName, out var candidates))
                    continue;
                if (candidates.Any(t => HasMember(t, member, index)))
                    continue;
                yield return code;
            }
        }

        private static SymbolIndex _modAndGame;

        /// <summary>모드·게임 형식에 더해, 같은 이름이 있을 수 있는 BCL·엔진·라이브러리 형식도 넣어(예: <c>File</c>, <c>Application</c>) 그쪽 멤버면 맞는 것으로 봅니다.</summary>
        private static SymbolIndex ModAndGame()
        {
            if (_modAndGame != null)
                return _modAndGame;

            var assemblies = new List<Assembly> { typeof(GameCompatibility).Assembly, typeof(object).Assembly, typeof(Enumerable).Assembly };
            foreach (string name in new[] { "Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.AudioModule", "UnityEngine.ImageConversionModule",
                "UnityEngine.UnityWebRequestModule", "UnityEngine.UI", "Unity.TextMeshPro", "0Harmony", "MelonLoader" })
            {
                try { assemblies.Add(Assembly.Load(name)); }
                catch (FileNotFoundException) { }                 // 게임 없는 PC에서는 있는 것만 봄
                catch (FileLoadException) { }
                catch (BadImageFormatException) { }
            }
            return _modAndGame = BuildIndex(assemblies.ToArray());
        }

        [Fact]
        public void LivingDocs_ReferOnlyToExistingMembers()
        {
            string root = TestSourceHelper.FindRepoRoot();
            var index = ModAndGame();
            var stale = new List<string>();
            var docs = LivingDocs(root);
            foreach (string doc in docs)
            {
                string text = File.ReadAllText(Path.Combine(root, doc.Replace('/', Path.DirectorySeparatorChar)));
                foreach (string code in FindStaleReferences(text, index).Distinct())
                    stale.Add(doc + ": `" + code + "`");
            }

            Assert.True(docs.Count >= 30, "살아 있는 문서 목록이 너무 적습니다: " + docs.Count);
            Assert.True(stale.Count == 0, "문서가 없는 코드 이름을 가리킵니다(이름을 바꿨으면 문서도 고칠 것):\n" + string.Join("\n", stale));
        }

        [Fact]
        public void LivingDocs_ExcludeHistoryDocs()
        {
            var docs = LivingDocs(TestSourceHelper.FindRepoRoot());
            Assert.Contains("GRC 리드미/maintenance/HOOK_MAP.md", docs);
            Assert.Contains("GRC 리드미/maintenance/업데이트_대응_가이드.md", docs);
            Assert.DoesNotContain(docs, d => d.Contains("/archive/") || d.EndsWith("알려진_문제.md", StringComparison.Ordinal) || d.Contains("session-notes"));
        }

        [Fact]
        public void FindStaleReferences_CatchesRenamesAndSkipsTheRest()
        {
            var index = BuildIndex(typeof(GameCompatibility).Assembly, typeof(object).Assembly, typeof(Enumerable).Assembly);
            string md = string.Join("\n",
                "- 있음 `GameCompatibility.RecordRuntimeIssue(key, message)`, `NoteSampleTime.SampleRate`, `AlbumManager.ChooseBgmFile`",
                "- 바뀜 `StableSort.InPlace`, `GameCompatibility.RecordRuntimeProblem`",
                "- 와일드카드 `NoteSampleTime.To*`, `NoteSampleTime.Zz*`",
                "- 중첩 `CreditTextPatch.CreditGetterPatch.TargetMethods`, 확장 `Enumerable.Where`, `new[] { 1 }.Where`",
                "- 파일 `GameCompatibility.cs`, `NoteArrayHooks.MusicDataAdjust.cs`, 모르는 형식 `Foo.Bar`, 네임스페이스 `GRC2.Core`",
                "- 제네릭 `LazyFieldRef<T, F>.IsAvailable`, 시스템 `File.ReadAllLines`, `<Type>.<Method>`",
                "",
                "## Cleanup Log",
                "- 지움 `StableSort.Gone`");

            var stale = FindStaleReferences(md, index).ToList();

            Assert.Equal(new[] { "StableSort.InPlace", "GameCompatibility.RecordRuntimeProblem", "NoteSampleTime.Zz*" }, stale);
        }

        [Fact]
        public void HasMember_FindsExtensionMethodsByFirstParameter()
        {
            var index = BuildIndex(typeof(object).Assembly, typeof(Enumerable).Assembly);
            Assert.True(HasMember(typeof(List<int>), "Where", index));       // IEnumerable<T> 확장(열린 제네릭 정의로 비교)
            Assert.True(HasMember(typeof(string), "Length", index));
            Assert.False(HasMember(typeof(string), "NoSuchMember", index));
        }

        [Fact]
        public void KnownIssues_DocumentsDoc1()
        {
            string root = TestSourceHelper.FindRepoRoot();
            Assert.Contains("### DOC1.", TestSourceHelper.ReadKnownIssues());
        }
    }
}
