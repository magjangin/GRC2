using System.IO;
using GRC2.Harmony;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 143차 감사(2026-12-16, v0.10.12): CustomSeriesFilterPatch enum 방어·zh-MO 라벨 일관성 및 ArtworkUpdater null 가드.
    /// </summary>
    public class SeriesFilterAndArtworkLookupTests
    {
        [Fact]
        public void CustomSeriesFilterPatch_ComputeCustomValue_NonEnumOrNull_ReturnsSafeFallback()
        {
            Assert.Equal(4, CustomSeriesFilterPatch.ComputeCustomValue(null));
            Assert.Equal(4, CustomSeriesFilterPatch.ComputeCustomValue(typeof(string)));
        }

        [Fact]
        public void CustomSeriesFilterPatch_LabelFor_HandlesAllLocalesIncludingZhMo()
        {
            Assert.Equal("커스텀 곡", CustomSeriesFilterPatch.LabelFor("ko-KR"));
            Assert.Equal("カスタム", CustomSeriesFilterPatch.LabelFor("ja-JP"));
            Assert.Equal("自定義", CustomSeriesFilterPatch.LabelFor("zh-MO"));
            Assert.Equal("自定義", CustomSeriesFilterPatch.LabelFor("zh-TW"));
            Assert.Equal("自定義", CustomSeriesFilterPatch.LabelFor("zh-HK"));
            Assert.Equal("自定义", CustomSeriesFilterPatch.LabelFor("zh-CN"));
            Assert.Equal("Custom", CustomSeriesFilterPatch.LabelFor("en-US"));
            Assert.Equal("Custom", CustomSeriesFilterPatch.LabelFor(null));
        }

        [Fact]
        public void ArtworkUpdater_FindArtworkInstance_GuardsNullSceneUpdater()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Harmony", "ArtworkUpdater.cs"));
            Assert.Contains("sceneUpdater != null && ArtworkManagerRef.IsAvailable", source);
        }

        [Fact]
        public void CreditTextPatch_CreditByGetter_ContainsAllSevenCreditGetters()
        {
            Assert.Equal(7, CreditTextPatch.CreditByGetter.Count);
            Assert.True(CreditTextPatch.CreditByGetter.ContainsKey("getArtistText"));
            Assert.True(CreditTextPatch.CreditByGetter.ContainsKey("getNoteCreaterText"));
        }
    }
}
