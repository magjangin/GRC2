using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>145차 감사에서 추가한 시험.</summary>
    public class GameMethodResolverTests
    {
        private class SampleOverloads
        {
            public void Unique(int x) { }
            public void Overloaded() { }
            public void Overloaded(int x) { }
            public void Overloaded(int x, string y) { }
        }

        [Fact]
        public void GameMethodResolver_FormatParameters_HandlesNullZeroSingleAndMulti()
        {
            Assert.Equal(string.Empty, GameMethodResolver.FormatParameters(null));

            MethodInfo m0 = typeof(SampleOverloads).GetMethod(nameof(SampleOverloads.Overloaded), Type.EmptyTypes);
            MethodInfo m1 = typeof(SampleOverloads).GetMethod(nameof(SampleOverloads.Overloaded), new[] { typeof(int) });
            MethodInfo m2 = typeof(SampleOverloads).GetMethod(nameof(SampleOverloads.Overloaded), new[] { typeof(int), typeof(string) });

            Assert.Equal(string.Empty, GameMethodResolver.FormatParameters(m0));
            Assert.Equal("Int32", GameMethodResolver.FormatParameters(m1));
            Assert.Equal("Int32,String", GameMethodResolver.FormatParameters(m2));
        }

        [Fact]
        public void GameMethodResolver_Resolve_NullOrEmptyArguments_ReturnsNullSafely()
        {
            Assert.Null(GameMethodResolver.Resolve(null, "Overloaded", "", out int c1));
            Assert.Equal(0, c1);
            Assert.Null(GameMethodResolver.Resolve(typeof(SampleOverloads), null, "", out int c2));
            Assert.Equal(0, c2);
            Assert.Null(GameMethodResolver.Resolve(typeof(SampleOverloads), "", "", out int c3));
            Assert.Equal(0, c3);
            Assert.Null(GameMethodResolver.Resolve(null, "Overloaded"));
            Assert.Null(GameMethodResolver.Resolve(typeof(SampleOverloads), ""));
        }

        [Fact]
        public void GameMethodResolver_Resolve_SingleAndOverloaded_SelectsExpectedMethod()
        {
            MethodInfo single = GameMethodResolver.Resolve(typeof(SampleOverloads), nameof(SampleOverloads.Unique), "Different", out int cSingle);
            Assert.NotNull(single);
            Assert.Equal(1, cSingle);
            Assert.Equal("Int32", GameMethodResolver.FormatParameters(single));

            MethodInfo m0 = GameMethodResolver.Resolve(typeof(SampleOverloads), nameof(SampleOverloads.Overloaded), "", out int c0);
            Assert.NotNull(m0);
            Assert.Equal(3, c0);
            Assert.Equal(string.Empty, GameMethodResolver.FormatParameters(m0));

            MethodInfo m1 = GameMethodResolver.Resolve(typeof(SampleOverloads), nameof(SampleOverloads.Overloaded), "Int32", out int c1);
            Assert.NotNull(m1);
            Assert.Equal(3, c1);
            Assert.Equal("Int32", GameMethodResolver.FormatParameters(m1));

            MethodInfo m2 = GameMethodResolver.Resolve(typeof(SampleOverloads), nameof(SampleOverloads.Overloaded), "Int32,String", out int c2);
            Assert.NotNull(m2);
            Assert.Equal(3, c2);
            Assert.Equal("Int32,String", GameMethodResolver.FormatParameters(m2));

            MethodInfo none = GameMethodResolver.Resolve(typeof(SampleOverloads), nameof(SampleOverloads.Overloaded), "Double", out int cNone);
            Assert.Null(none);
            Assert.Equal(3, cNone);
        }

        [Fact]
        public void ModSource_ContainsNoSystemLinqImports()
        {
            string modRoot = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2");
            var offenders = new List<string>();
            foreach (string file in Directory.GetFiles(modRoot, "*.cs", SearchOption.AllDirectories))
            {
                string rel = file.Substring(modRoot.Length + 1);
                if (rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue;

                string content = File.ReadAllText(file);
                if (content.IndexOf("using System.Linq;", StringComparison.Ordinal) >= 0)
                    offenders.Add(rel);
            }
            Assert.Empty(offenders);
        }
    }
}
