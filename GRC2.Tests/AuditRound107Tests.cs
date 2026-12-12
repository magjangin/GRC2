using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 107차 감사(2026-12-12, v0.9.86): 게임의 Mono에서 잰 시간으로 곡 스캔의 정렬 병목을 고침(P45).
    /// </summary>
    public class AuditRound107Tests
    {
        /// <summary>이름 부분만 비교해도 전체 경로를 비교한 순서와 같습니다(대소문자·밑줄·한글·일본어·이모지 포함).</summary>
        [Theory]
        [InlineData(@"H:\GUNVOLT\hwa\곡 이름")]
        [InlineData(@"H:\GUNVOLT\hwa\a_B")]
        [InlineData(@"\\?\H:\곡")]
        [InlineData("H:/slash/곡")]
        public void SortByFileName_MatchesFullPathOrder(string folder)
        {
            var random = new Random(107);
            string[] pieces = { "a", "A", "_", "Z", "z", "0", "10", "9", " ", "-", ".", "가", "힣", "ド", "ß", "é", "É", "\ud83d\ude00", "key" };
            for (int round = 0; round < 300; round++)
            {
                // 같은 폴더에는 대소문자만 다른 이름이 둘 있을 수 없으므로 하나만 남깁니다.
                var files = Enumerable.Range(0, random.Next(0, 40))
                    .Select(_ => Path.Combine(folder, string.Concat(Enumerable.Range(0, random.Next(1, 6)).Select(__ => pieces[random.Next(pieces.Length)])) + ".wav"))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var expected = new List<string>(files);
                expected.Sort(StringComparer.OrdinalIgnoreCase);

                AlbumManager.SortByFileName(files);

                Assert.Equal(expected, files);
            }
        }

        /// <summary>
        /// 시간 재기 모드가 동작하는지 봅니다. 시간 자체는 컴퓨터마다 달라 판정하지 않습니다. 환경 변수 <c>GRC2_PERF</c>에 hwa 폴더를 넣으면
        /// 그 폴더로 재고, <c>GRC2_PERF_SONGS</c>에 곡 수를 넣으면 그만큼 곡을 만들어 잽니다(122차, 곡이 많을 때의 비례 확인).
        /// 둘 중 하나가 있으면 결과를 <c>dist/game-mono-perf.txt</c>에 씁니다(docs/handover/build-and-release.md).
        /// </summary>
        [Fact]
        public void GameMono_PerfModeReportsTimings()
        {
            string requested = Environment.GetEnvironmentVariable("GRC2_PERF");
            int.TryParse(Environment.GetEnvironmentVariable("GRC2_PERF_SONGS"), NumberStyles.None, CultureInfo.InvariantCulture, out int songCount);
            bool writeReport = requested != null || songCount > 0;
            string temp = requested == null ? (songCount > 0 ? MakeRealisticSongs(songCount) : MakeSongs(6)) : null;
            try
            {
                string hwa = requested ?? temp;
                string chart = string.Join("\n", Enumerable.Range(1, 60).Select(m => $"#{m:000}11:01000100\n#{m:000}12:00010001"));
                var report = AuditRound103Tests.RunInGameMono("perf", new[] { hwa, "#BPM 150\n" + chart, LargeChart() });

                string[] lines = report["perf"].ToArray();
                Assert.Contains(lines, l => l.StartsWith("곡 스캔(모두 새로) | 처음 ", StringComparison.Ordinal) && l.Contains("| 다음 "));
                Assert.Contains(lines, l => l.StartsWith("차트 1 변환(노트 240개) | ", StringComparison.Ordinal));
                if (!writeReport)
                {
                    Assert.Equal("7", report["songs"].Single());   // 곡 6개 + hwa 폴더 자신
                }
                else
                {
                    string source = requested != null ? "폴더 " + requested : "만든 곡 " + songCount + "개";
                    string dist = Path.Combine(TestSourceHelper.FindRepoRoot(), "dist");
                    Directory.CreateDirectory(dist);
                    File.WriteAllLines(Path.Combine(dist, "game-mono-perf.txt"),
                        new[] { "# " + source + " (스캔한 폴더 " + report["songs"].Single() + "개, hwa 폴더 자신 포함)" }.Concat(lines));
                }
            }
            finally
            {
                if (temp != null)
                    Directory.Delete(temp, true);
            }
        }

        /// <summary>
        /// 실제 차트에 가까운 큰 차트(117차): #WAV 정의 300개, 마디 300개, 마디마다 키음 채널 01 두 줄(16칸)과 레인 채널 11·12·14·15(8칸 중 4노트).
        /// 줄의 대부분이 키음 줄이라 줄마다 드는 비용(마디 머리 읽기)이 드러납니다. 노트는 4,800개입니다.
        /// </summary>
        internal static string LargeChart()
        {
            var sb = new System.Text.StringBuilder("#BPM 172\n");
            for (int i = 1; i <= 300; i++)
                sb.Append("#WAV").Append(Base36(i)).Append(" key").Append(i).Append(".wav\n");
            for (int m = 1; m <= 300; m++)
            {
                string mm = m.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
                sb.Append('#').Append(mm).Append("01:").Append("0A0B0C0D0E0F0G0H0I0J0K0L0M0N0O0P").Append('\n');
                sb.Append('#').Append(mm).Append("01:").Append("1A001B001C001D001E001F001G001H00").Append('\n');
                foreach (string lane in new[] { "11", "12", "14", "15" })
                    sb.Append('#').Append(mm).Append(lane).Append(":0100010001000100\n");
            }
            return sb.ToString();
        }

        private static string Base36(int value)
        {
            const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            return new string(new[] { digits[value / 36], digits[value % 36] });
        }

        /// <summary>
        /// 실제 곡과 같은 파일 구성(info.txt 여러 줄·BMS·BGM·아트워크)의 곡 <paramref name="count"/>개(122차). 만든 뒤 모든 파일을 한 번 읽어 둡니다.
        /// 막 만든 파일은 처음 열 때 백신 검사가 붙어, 곡 400개 "곡 스캔(모두 새로)"의 처음 값이 1381 ms로 재졌습니다(다시 재면 165 ms).
        /// 실제 게임은 오래된 파일을 읽으므로 그 값은 측정 잡음입니다.
        /// </summary>
        internal static string MakeRealisticSongs(int count)
        {
            string root = Path.Combine(Path.GetTempPath(), "grc2-perf-" + Guid.NewGuid().ToString("N"));
            for (int i = 0; i < count; i++)
            {
                string song = Path.Combine(root, "곡 " + i.ToString("000", CultureInfo.InvariantCulture));
                Directory.CreateDirectory(song);
                File.WriteAllText(Path.Combine(song, "info.txt"), "제목: 곡 " + i + "\n아티스트: 테스트 " + (i % 7) + "\n캐릭터: 룩시아\n난이도: 노멀 " + (i % 12 + 1) + "\n");
                File.WriteAllText(Path.Combine(song, "hwa2.bms"), "#BPM 150\n#TITLE t\n#00111:01000100\n#00212:0100\n");
                File.WriteAllBytes(Path.Combine(song, "music.ogg"), new byte[64]);
                File.WriteAllBytes(Path.Combine(song, "jacket.png"), new byte[64]);
            }
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                File.ReadAllBytes(file);
            return root;
        }

        private static string MakeSongs(int count)
        {
            string root = Path.Combine(Path.GetTempPath(), "grc2-perf-" + Guid.NewGuid().ToString("N"));
            for (int i = 0; i < count; i++)
            {
                string song = Path.Combine(root, "곡 " + i);
                Directory.CreateDirectory(song);
                File.WriteAllText(Path.Combine(song, "info.txt"), "제목: 곡 " + i);
                File.WriteAllText(Path.Combine(song, "hwa2.bms"), "#BPM 120\n#00111:01");
            }
            return root;
        }
    }
}
