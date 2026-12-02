using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 모드 소스 전체에 지켜야 하는 규칙을 검사합니다. 사람이 리뷰에서 놓치기 쉬운 것만 둡니다.
    /// </summary>
    public class SourceRulesTests
    {
        // 문자열 인자만 받는 오버로드(단일 인자StartsWith/EndsWith/IndexOf/LastIndexOf, char 리터럴 제외)나
        // StringComparison 없는 string.Compare(..., bool), 문자열 .CompareTo("..."), ToLower/ToUpper는 문화권에 의존합니다(P14).
        internal static readonly Regex CultureSensitiveCall = new Regex(
            @"\.(StartsWith|EndsWith|IndexOf|LastIndexOf)\(\s*(?!(?:'[^'\\]'|'\\.')\s*\))[^,()]+\s*\)|\b(?:string|String)\.Compare\(\s*[^,()]+,\s*[^,()]+(?:\s*,\s*(?:true|false))?\s*\)|\.CompareTo\(\s*""(?:[^""\\]|\\.)*""\s*\)|\.ToLower\(\)|\.ToUpper\(\)",
            RegexOptions.Compiled);

        // ModLog.Verbose($"...")는 VerboseLog=0이면 구멍을 실행하지 않습니다(P10). 구멍에 ++/--나 대입이 있으면 동작이 설정에 따라 달라집니다.
        internal static readonly Regex VerboseWithSideEffect = new Regex(
            @"ModLog\.Verbose\(\$""[^\n]*\{[^}\n]*(\+\+|--|[^=!<>]=[^=>])[^}\n]*\}",
            RegexOptions.Compiled);

        // .NET 정규식의 \d는 전각(０-９)·아랍 숫자 같은 유니코드 숫자도 잡습니다. 숫자는 [0-9]로 씁니다(멀티라인 Regex 포함).
        internal static readonly Regex UnicodeDigitClass = new Regex(
            @"\bRegex\b[\s\S]{0,200}?\\d",
            RegexOptions.Compiled);

        // 게임 씬 이름은 GameSceneNames에만 둡니다(2026-11-25, R6).
        internal static readonly Regex SceneNameLiteral = new Regex(
            @"""(FairyModeScene|PlayMovieScene|RenderCutinScene|RythmGameResultScene|SoundPlayerScene|MoviePlayer_MovieSelect|MusicSelectScene[A-Za-z_]*|[A-Za-z]+Scene)""",
            RegexOptions.Compiled);

        // 씬 이름 판별은 ActiveSceneName 도우미를 거쳐야 합니다(PlayMovieScene 등의 빈 이름 가드).
        internal static readonly Regex ActiveSceneNameDirectAccess = new Regex(
            @"\bGetActiveScene\(\)\s*\.name\b",
            RegexOptions.Compiled);

        private static readonly Regex LoopHeaderRegex = new Regex(@"\b(?:while|for)\s*\(", RegexOptions.Compiled);
        private static readonly Regex WaitAllocRegex = new Regex(@"\bnew\s+(?:WaitForSeconds|WaitForSecondsRealtime)\b", RegexOptions.Compiled);

        [Fact]
        public void ModSource_SceneNamesLiveInGameSceneNames()
        {
            var violations = ScanModSourceLines(SceneNameLiteral)
                .Where(v => !v.StartsWith("GameSceneNames.cs:", StringComparison.Ordinal))
                .ToArray();
            Assert.True(violations.Length == 0,
                "씬 이름 문자열이 GameSceneNames 밖에 있습니다. GameSceneNames에 상수를 두고 ExactNames에 넣으세요:\n" + string.Join("\n", violations));
        }

        [Fact]
        public void ModSource_RegexDigitsAreAsciiOnly()
        {
            var violations = ScanModSourceText(UnicodeDigitClass);
            Assert.True(violations.Length == 0,
                "정규식에 \\d가 있습니다. 유니코드 숫자까지 잡지 않도록 [0-9]를 쓰세요:\n" + string.Join("\n", violations));
        }

        [Fact]
        public void ModSource_UsesOrdinalStringComparisons()
        {
            var violations = ScanModSourceLines(CultureSensitiveCall);
            Assert.True(violations.Length == 0,
                "문화권 의존 문자열 비교가 있습니다. StringComparison.Ordinal(IgnoreCase)·ToLowerInvariant를 쓰세요:\n" + string.Join("\n", violations));
        }

        [Fact]
        public void VerboseLogHoles_HaveNoSideEffects()
        {
            var violations = ScanModSourceLines(VerboseWithSideEffect);
            Assert.True(violations.Length == 0,
                "ModLog.Verbose 보간 구멍에 부작용 있는 식이 있습니다(꺼져 있으면 실행되지 않음):\n" + string.Join("\n", violations));
        }

        [Fact]
        public void ModSource_UsesActiveSceneNameHelper()
        {
            var violations = ScanModSourceLines(ActiveSceneNameDirectAccess)
                .Where(v => !v.StartsWith("ActiveSceneName.cs:", StringComparison.Ordinal))
                .ToArray();
            Assert.True(violations.Length == 0,
                "GetActiveScene().name 대신 ActiveSceneName 도우미를 쓰세요:\n" + string.Join("\n", violations));
        }

        [Fact]
        public void ModSource_DoesNotAllocateWaitForSecondsInsideLoops()
        {
            var violations = new List<string>();
            foreach (var file in TestSourceHelper.EnumerateModSourceFiles())
            {
                string stripped = TestSourceHelper.StripComments(File.ReadAllText(file));
                foreach (var hit in FindWaitAllocationsInLoops(stripped))
                {
                    violations.Add($"{Path.GetFileName(file)}:{hit.Line}: {hit.Snippet}");
                }
            }

            Assert.True(violations.Count == 0,
                "while/for 루프 안에서 WaitForSeconds를 새로 할당하고 있습니다. 루프 밖에서 재사용하세요:\n" + string.Join("\n", violations));
        }

        internal static List<(int Line, string Snippet)> FindWaitAllocationsInLoops(string strippedSource)
        {
            var results = new List<(int, string)>();
            if (string.IsNullOrEmpty(strippedSource))
                return results;

            foreach (Match m in LoopHeaderRegex.Matches(strippedSource))
            {
                int parenDepth = 1;
                int idx = m.Index + m.Length;
                while (idx < strippedSource.Length && parenDepth > 0)
                {
                    char c = strippedSource[idx++];
                    if (c == '(') parenDepth++;
                    else if (c == ')') parenDepth--;
                }

                while (idx < strippedSource.Length && char.IsWhiteSpace(strippedSource[idx]))
                    idx++;

                if (idx >= strippedSource.Length)
                    continue;

                int bodyStart = idx;
                int bodyEnd = idx;
                if (strippedSource[idx] == '{')
                {
                    int braceDepth = 1;
                    bodyEnd = idx + 1;
                    while (bodyEnd < strippedSource.Length && braceDepth > 0)
                    {
                        char c = strippedSource[bodyEnd++];
                        if (c == '{') braceDepth++;
                        else if (c == '}') braceDepth--;
                    }
                }
                else
                {
                    int semi = strippedSource.IndexOf(';', idx);
                    bodyEnd = semi >= 0 ? semi + 1 : strippedSource.Length;
                }

                string body = strippedSource.Substring(bodyStart, bodyEnd - bodyStart);
                foreach (Match alloc in WaitAllocRegex.Matches(body))
                {
                    int absIndex = bodyStart + alloc.Index;
                    int line = CountLinesBefore(strippedSource, absIndex);
                    results.Add((line, alloc.Value));
                }
            }

            return results;
        }

        [Fact]
        public void Rules_CatchKnownBadPatterns()
        {
            // 규칙 정규식 자체가 동작하는지(아무것도 못 잡는 정규식이면 위 테스트가 늘 통과합니다).
            Assert.Matches(CultureSensitiveCall, "if (line.StartsWith(\"//\"))");
            Assert.Matches(CultureSensitiveCall, "if (line.StartsWith(prefix))");
            Assert.Matches(CultureSensitiveCall, "int i = path.IndexOf(sub);");
            Assert.Matches(CultureSensitiveCall, "string.Compare(a, b, true)");
            Assert.Matches(CultureSensitiveCall, "a.CompareTo(\"abc\")");
            Assert.Matches(CultureSensitiveCall, "var x = name.ToLower();");
            Assert.DoesNotMatch(CultureSensitiveCall, "line.IndexOf('=')");
            Assert.DoesNotMatch(CultureSensitiveCall, "line.StartsWith(\"//\", StringComparison.Ordinal)");
            Assert.DoesNotMatch(CultureSensitiveCall, "string.Compare(a, b, StringComparison.OrdinalIgnoreCase)");
            Assert.DoesNotMatch(CultureSensitiveCall, "ext.ToLowerInvariant()");
            Assert.Matches(VerboseWithSideEffect, "ModLog.Verbose($\"n={count++}\");");
            Assert.DoesNotMatch(VerboseWithSideEffect, "ModLog.Verbose($\"n={count}, ok={a == b}\");");
            Assert.Matches(SceneNameLiteral, "if (name == \"RythmGameResultScene\")");
            Assert.Matches(SceneNameLiteral, "StartsWith(\"MusicSelectScene\", StringComparison.Ordinal)");
            Assert.DoesNotMatch(SceneNameLiteral, "new LazyFieldRef<A, B>(\"mSceneInitializeParam\")");
            Assert.Matches(UnicodeDigitClass, @"new Regex(@""^#(\d{3}):"")");
            Assert.Matches(UnicodeDigitClass, "new Regex(\n    @\"^#(\\d{3}):\",\n    RegexOptions.Compiled)");
            Assert.DoesNotMatch(UnicodeDigitClass, @"new Regex(@""^#([0-9]{3}):"")");
            Assert.Matches(ActiveSceneNameDirectAccess, "var s = SceneManager.GetActiveScene().name;");
            Assert.Single(FindWaitAllocationsInLoops("while (true) { yield return new WaitForSeconds(1f); }"));
            Assert.Empty(FindWaitAllocationsInLoops("var w = new WaitForSeconds(1f); while (true) { yield return w; }"));
            // 규칙의 전제: \d는 전각 숫자 １(U+FF11)도 잡고, [0-9]는 잡지 않습니다.
            Assert.Matches(@"^\d$", "１");
            Assert.DoesNotMatch(@"^[0-9]$", "１");
        }

        /// <summary>GRC2/ 아래 .cs의 코드 줄(주석 제거 후)에서 정규식에 걸리는 곳을 "파일:줄: 내용"으로 돌려줍니다.</summary>
        private static string[] ScanModSourceLines(Regex rule)
        {
            return TestSourceHelper.EnumerateModSourceFiles()
                .SelectMany(f => TestSourceHelper.StripComments(File.ReadAllText(f))
                    .Split('\n')
                    .Select((line, i) => (File: f, Line: i + 1, Text: line.TrimEnd('\r'))))
                .Where(x => !string.IsNullOrWhiteSpace(x.Text) && rule.IsMatch(x.Text))
                .Select(x => $"{Path.GetFileName(x.File)}:{x.Line}: {x.Text.Trim()}")
                .ToArray();
        }

        /// <summary>GRC2/ 아래 .cs의 주석 제거 전체 텍스트에서 멀티라인 정규식에 걸리는 곳을 돌려줍니다.</summary>
        private static string[] ScanModSourceText(Regex rule)
        {
            var hits = new List<string>();
            foreach (var f in TestSourceHelper.EnumerateModSourceFiles())
            {
                string stripped = TestSourceHelper.StripComments(File.ReadAllText(f));
                foreach (Match m in rule.Matches(stripped))
                {
                    int line = CountLinesBefore(stripped, m.Index);
                    hits.Add($"{Path.GetFileName(f)}:{line}: {m.Value.Replace("\r", "").Replace("\n", " ").Trim()}");
                }
            }
            return hits.ToArray();
        }

        private static int CountLinesBefore(string text, int index)
        {
            int line = 1;
            int limit = Math.Min(index, text.Length);
            for (int i = 0; i < limit; i++)
            {
                if (text[i] == '\n')
                    line++;
            }
            return line;
        }
    }
}
