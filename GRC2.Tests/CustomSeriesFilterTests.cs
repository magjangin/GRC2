using System;
using System.Reflection;
using GRC2.Harmony;
using Xunit;

namespace GRC2.Tests
{
    public class CustomSeriesFilterTests
    {
        static CustomSeriesFilterTests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static Type GameType(string name)
        {
            var type = Assembly.Load("Assembly-CSharp").GetType(name);
            Assert.NotNull(type);
            return type;
        }

        [Fact]
        public void CustomValue_IsOneAboveGameSeriesEnum()
        {
            var seriesEnum = GameType("IntiCreates.cMusicSelectScrollView+FilterMethod_Series");
            Assert.Equal(4, CustomSeriesFilterPatch.ComputeCustomValue(seriesEnum));
            Assert.Equal(4, CustomSeriesFilterPatch.CustomValue);
            Assert.Equal(1, CustomSeriesFilterPatch.SeriesKind);
        }

        [Fact]
        public void IsCustomFilterSelected_ChecksSeriesSlotOnly()
        {
            var mapType = GameType("IntiCreates.cMusicSelectScrollView+FilterMethodMap");
            var isSelected = typeof(CustomSeriesFilterPatch).GetMethod("IsCustomFilterSelected", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(isSelected);

            object map = Activator.CreateInstance(mapType);
            var values = (int[])mapType.GetField("mFilterValueArray").GetValue(map);
            bool Check(object m) => (bool)isSelected.Invoke(null, new[] { m });

            Assert.False(Check(map));
            Assert.False(Check(null));

            values[1] = 4;
            Assert.True(Check(map));

            values[1] = 2;
            values[0] = 4;
            Assert.False(Check(map));
        }

        [Theory]
        [InlineData("ko", "커스텀 곡")]
        [InlineData("ko-KR", "커스텀 곡")]
        [InlineData("ja", "カスタム")]
        [InlineData("zh-Hans", "自定义")]
        [InlineData("zh-CN", "自定义")]
        [InlineData("zh-Hant", "自定義")]
        [InlineData("zh-TW", "自定義")]
        [InlineData("en", "Custom")]
        [InlineData("fr", "Custom")]
        [InlineData(null, "Custom")]
        public void LabelFor_UsesGameLocale(string code, string expected)
        {
            Assert.Equal(expected, CustomSeriesFilterPatch.LabelFor(code));
        }
    }
}
