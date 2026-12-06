using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GRC2.Converters;
using Xunit;
using Xunit.Abstractions;

namespace GRC2.Tests
{
    /// <summary>
    /// 실제 커스텀 곡 차트(게임 사본의 <c>hwa/*/*.bms</c>)로 파싱→변환 전체를 돌리는 회귀 테스트(2026-12-06, 22차 감사, R18).
    ///
    /// 1) 모든 차트: 게임에 넘기면 안 되는 상태(시각 역순·0 이하, 끝 없는 홀드·페어리, isLast 위치)가 없어야 합니다.
    /// 2) 골든 파일(<c>Golden/hwa-charts.golden.txt</c>)에 같은 BMS(SHA-256 일치)가 있으면 변환 지문이 같아야 합니다.
    ///    리팩터링이 변환 결과를 바꾸면 여기서 실패합니다. 의도한 변경이면 실패 메시지의 새 줄로 골든 파일을 고칩니다.
    /// 차트 파일은 사용자 데이터라 저장소에 없습니다. 폴더가 없으면(다른 PC) 검사할 것이 없어 통과합니다.
    /// </summary>
    public class ChartGoldenTests
    {
        private readonly ITestOutputHelper _output;

        static ChartGoldenTests()
        {
            TestAssemblyResolver.Ensure();
        }

        public ChartGoldenTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static string GoldenPath => Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests", "Golden", "hwa-charts.golden.txt");

        private static IEnumerable<string> FindCharts()
        {
            string hwa = Path.Combine(TestAssemblyResolver.GamePath, "hwa");
            if (!Directory.Exists(hwa))
                return Enumerable.Empty<string>();
            return Directory.EnumerateFiles(hwa, "*.*", SearchOption.AllDirectories)
                .Where(p => p.EndsWith(".bms", StringComparison.OrdinalIgnoreCase) ||
                            p.EndsWith(".bme", StringComparison.OrdinalIgnoreCase) ||
                            p.EndsWith(".bml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        }

        private static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static Dictionary<string, string> ReadGolden()
        {
            var golden = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!File.Exists(GoldenPath))
                return golden;
            foreach (var line in File.ReadAllLines(GoldenPath, Encoding.UTF8))
            {
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                var parts = line.Split('\t');
                if (parts.Length >= 3)
                    golden[parts[0]] = parts[2];
            }
            return golden;
        }

        [Fact]
        public void RealCharts_ConvertWithoutInvalidNotes_AndMatchGoldenFingerprints()
        {
            var golden = ReadGolden();
            var problems = new List<string>();
            var newLines = new List<string>();
            int compared = 0;
            int charts = 0;

            foreach (var path in FindCharts())
            {
                charts++;
                var bytes = File.ReadAllBytes(path);
                string sha = Sha256(bytes);
                string name = Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileName(path);
                var summary = ChartConversionProbe.Run(GRC2.Helpers.TextFileDecoder.Decode(bytes, out _));
                string line = $"{sha}\t{name}\t{summary.Fingerprint}";
                newLines.Add(line);
                _output.WriteLine(line);

                if (!summary.Converted)
                {
                    problems.Add($"{name}: 변환이 취소됨(null)");
                    continue;
                }
                foreach (var violation in summary.Violations.Take(5))
                    problems.Add($"{name}: {violation}");

                if (golden.TryGetValue(sha, out var expected))
                {
                    compared++;
                    if (!string.Equals(expected, summary.Fingerprint, StringComparison.Ordinal))
                        problems.Add($"{name}: 변환 지문이 골든과 다름\n  기대 {expected}\n  현재 {summary.Fingerprint}");
                }
            }

            _output.WriteLine($"차트 {charts}개, 골든 비교 {compared}개");
            Assert.True(problems.Count == 0,
                string.Join("\n", problems) + "\n\n의도한 변경이면 Golden/hwa-charts.golden.txt를 아래 줄로 바꾸세요:\n" + string.Join("\n", newLines));
            if (charts > 0 && golden.Count > 0)
                Assert.True(compared > 0, "골든 파일의 차트가 하나도 없습니다(차트가 바뀌었으면 골든 줄을 새로 적으세요):\n" + string.Join("\n", newLines));
        }

        /// <summary>골든 파일 형식이 깨져 비교가 헛돌지 않는지 확인합니다.</summary>
        [Fact]
        public void GoldenFile_LinesAreWellFormed()
        {
            Assert.True(File.Exists(GoldenPath), $"골든 파일이 없습니다: {GoldenPath}");
            foreach (var line in File.ReadAllLines(GoldenPath, Encoding.UTF8))
            {
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                var parts = line.Split('\t');
                Assert.True(parts.Length == 3, $"탭으로 나뉜 세 칸이어야 합니다: {line}");
                Assert.Matches("^[0-9a-f]{64}$", parts[0]);
                Assert.StartsWith("bms=", parts[2], StringComparison.Ordinal);
            }
        }
    }
}
