using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Converters;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 124차 감사(2026-12-12, v0.9.103): BMS 노트 → 게임 노트 변환기의 무작위 점검(알려진_문제 T4, D3 정리).
    /// 무작위 차트 4천 개에서 변환된 601개는 게임에 넘기면 안 되는 상태(시각 역순·0 이하 시각·끝 없는 홀드·페어리·끝이 시작보다 이름)가 없었고
    /// <c>isLast</c>가 정확히 하나였습니다. 취소된 3,399개는 모두 짝이 없는 홀드(02/19)·페어리(11~18/1A·1B) 값 때문이었고, 이는 의도한 주입 금지입니다.
    /// </summary>
    public class ConversionFuzzTests
    {
        private static readonly string[] Lanes = { "11", "12", "14", "15", "16", "18", "51", "52", "54" };
        private static readonly string[] AnyValues = { "01", "02", "19", "03", "04", "05", "06", "07", "08", "09", "0A", "11", "12", "13", "14", "15", "16", "17", "18", "1A", "1B", "0C", "0G", "00", "00", "00", "00" };
        /// <summary>짝이 필요 없는 값(터치·플릭·기본 터치로 읽히는 값)만.</summary>
        private static readonly string[] UnpairedValues = { "01", "03", "04", "05", "06", "07", "08", "09", "0A", "0C", "0G", "00", "00", "00" };
        private static readonly string[] TapLanes = { "11", "12", "14", "15", "16", "18" };

        private static string RandomChart(Random random, string[] lanes, string[] values)
        {
            var sb = new StringBuilder("#BPM 150\n");
            if (random.Next(4) == 0) sb.Append("#LNTYPE 1\n");
            int measures = random.Next(1, 5);
            int lines = random.Next(1, 8);
            for (int l = 0; l < lines; l++)
            {
                int slots = new[] { 1, 2, 4, 8, 16 }[random.Next(5)];
                sb.Append('#').Append(random.Next(1, measures + 1).ToString("000")).Append(lanes[random.Next(lanes.Length)]).Append(':');
                for (int s = 0; s < slots; s++)
                    sb.Append(values[random.Next(values.Length)]);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static string Problem(ChartConversionProbe.Summary summary)
        {
            if (summary.Violations.Count > 0)
                return summary.Violations[0];
            if (summary.NoteCount > 0 && summary.LastFlagCount != 1)
                return "isLast " + summary.LastFlagCount + "개";
            return null;
        }

        /// <summary>어떤 값이 섞여도 변환은 예외 없이 "깨끗하게 변환" 또는 "취소" 둘 중 하나입니다(시드 고정 1천 개).</summary>
        [Fact]
        public void RandomCharts_ConvertCleanly_OrCancel()
        {
            var random = new Random(124);
            int converted = 0;
            for (int n = 0; n < 1000; n++)
            {
                string chart = RandomChart(random, Lanes, AnyValues);
                var summary = ChartConversionProbe.Run(chart);
                if (!summary.Converted)
                    continue;
                converted++;
                string problem = Problem(summary);
                Assert.True(problem == null, problem + "\n" + chart);
            }
            Assert.InRange(converted, 50, 1000);   // 변환된 경로도 충분히 지나갑니다.
        }

        /// <summary>짝이 필요 없는 값만 쓴 차트는 노트가 있으면 반드시 변환됩니다(취소되면 주입이 이유 없이 막힌 것).</summary>
        [Fact]
        public void ChartsWithoutPairedValues_AlwaysConvert()
        {
            var random = new Random(1240);
            for (int n = 0; n < 500; n++)
            {
                string chart = RandomChart(random, TapLanes, UnpairedValues);
                var summary = ChartConversionProbe.Run(chart);
                if (summary.BmsNoteCount == 0)
                    continue;
                Assert.True(summary.Converted, "취소됨:\n" + chart);
                string problem = Problem(summary);
                Assert.True(problem == null, problem + "\n" + chart);
            }
        }

        /// <summary>D3의 "setter마다 HashSet을 새로 만듦"은 이미 고쳐져 있습니다: 원제목 집합은 곡 표가 바뀔 때만 다시 만듭니다.</summary>
        [Fact]
        public void OriginalTitleLookup_UsesCachedSet()
        {
            string root = TestSourceHelper.FindRepoRoot();
            string album = File.ReadAllText(Path.Combine(root, "GRC2", "Core", "AlbumManager.cs"));
            string isOriginal = album.Substring(album.IndexOf("public static bool IsOriginalTitle(", StringComparison.Ordinal));
            isOriginal = isOriginal.Substring(0, isOriginal.IndexOf('}'));
            Assert.Contains("_allOriginalTitles.Contains(value)", isOriginal);
            Assert.DoesNotContain("new HashSet", isOriginal);

            string text = File.ReadAllText(Path.Combine(root, "GRC2", "Harmony", "TextPatch.cs"));
            Assert.DoesNotContain("GetAllOriginalTitles", text);
            Assert.DoesNotContain("new HashSet", text);
        }
    }
}
