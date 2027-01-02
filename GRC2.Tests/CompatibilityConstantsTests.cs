using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 155차 감사(풀코스 4회차): 상수 계약의 null 정적 필드 오탐 방지, MethodFingerprint null 방어·정규식 컴파일·할당 제거,
    /// GameMethodResolver.Apply의 중복 스캔 제거 및 null 가드.
    /// </summary>
    public class CompatibilityConstantsTests
    {
        private static class SampleFields
        {
            public static readonly object NullRefField = null;
            public const int ZeroConst = 0;
        }

        private static class SampleMethods
        {
            public static void GenericAndArray<T>(List<T> items, int[] arr, ref string text) { }
        }

        [Fact]
        public void RuntimeConstValue_ReturnsNull_WhenStaticFieldValueIsNull()
        {
            Assert.Null(GameCompatibility.RuntimeConstValue(typeof(SampleFields), nameof(SampleFields.NullRefField)));
            Assert.Equal(0, GameCompatibility.RuntimeConstValue(typeof(SampleFields), nameof(SampleFields.ZeroConst)));
        }

        [Fact]
        public void MethodFingerprint_Describe_NullMember_ReturnsEmpty()
        {
            Assert.Equal(string.Empty, MethodFingerprint.Describe(null));
        }

        [Fact]
        public void MethodFingerprint_Describe_FormatsGenericArrayAndByRef()
        {
            MethodInfo method = typeof(SampleMethods).GetMethod(nameof(SampleMethods.GenericAndArray));
            Assert.NotNull(method);
            string described = MethodFingerprint.Describe(method);
            Assert.Equal("SampleMethods::GenericAndArray<T>(List`1[T],Int32[],String&)", described);
        }

        [Fact]
        public void MethodFingerprint_CompilerNumberRegex_IsCompiledAndCultureInvariant()
        {
            FieldInfo field = typeof(MethodFingerprint).GetField("CompilerNumber", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            var regex = Assert.IsType<Regex>(field.GetValue(null));
            Assert.True((regex.Options & RegexOptions.Compiled) != 0);
            Assert.True((regex.Options & RegexOptions.CultureInvariant) != 0);
        }

        [Fact]
        public void GameMethodResolver_Apply_NullArguments_DoNotThrow()
        {
            GameMethodResolver.Apply(null, null);
            GameMethodResolver.Apply(null, typeof(CompatibilityConstantsTests));
        }
    }
}
