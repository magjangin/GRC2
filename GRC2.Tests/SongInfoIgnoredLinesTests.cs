using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>113차 감사(2026-12-12, v0.9.92): 곡 정보에서 쓰지 못한 줄을 알림, 난이도 전각 숫자(G4).</summary>
    public class SongInfoIgnoredLinesTests : IDisposable
    {
        private readonly string _game = Path.Combine(Path.GetTempPath(), "grc2-r113-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(_game, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        [Theory]
        [InlineData("장르 : EDM", "장르 : EDM")]
        [InlineData("재목 = 오타", "재목 = 오타")]
        [InlineData("expert = 하", "expert = 하")]
        [InlineData("expert 하", "expert 하")]
        [InlineData("expert = 99999999999", "expert = 99999999999")]
        [InlineData("난이도 : 10", "난이도 : 10")]
        [InlineData("장르 : EDM\nBPM = 150\n제목 : 노래", "장르 : EDM|BPM = 150")]
        // 알리지 않는 것
        [InlineData("제목 :\n작사 =\n캐릭터：", null)]                       // 비워 둔 칸
        [InlineData("// 장르 : EDM", null)]                                   // 주석
        [InlineData("이 곡은 연습용입니다", null)]                             // 구분자 없는 문장
        [InlineData("easy peasy lemon squeezy", null)]
        [InlineData("https://example.com/a=b", null)]
        [InlineData("제목 : 장르 = EDM // 부제\n난이도 : easy, hard\nexpert = 12", null)]
        [InlineData("", null)]
        public void IgnoredLines_ListsOnlyLinesThatLookLikeSettings(string text, string expected)
        {
            var info = SongInfoParser.ParseText(text);
            Assert.Equal(expected, info.IgnoredLines == null ? null : string.Join("|", info.IgnoredLines));
        }

        [Theory]
        [InlineData("expert = １０", 10)]
        [InlineData("EXPERT：1２", 12)]
        [InlineData("expert 7", 7)]
        [InlineData("expert = 12+", 12)]   // 예전과 같음
        public void DifficultyNumbers_ReadFullWidthDigits(string text, int expected)
        {
            var info = SongInfoParser.ParseText(text);
            Assert.Equal(expected, info.DifficultyNumbers["expert"]);
            Assert.Null(info.IgnoredLines);
        }

        /// <summary>전각 숫자는 난이도 숫자에서만 바꿉니다(제목은 적은 그대로).</summary>
        [Fact]
        public void FullWidthDigits_StayInTitles()
        {
            Assert.Equal("第１話", SongInfoParser.ParseText("제목 : 第１話").Title);
        }

        [Fact]
        public void CheckSongs_ShowsSongInfoTheModReads()
        {
            string Folder(string name, string info)
            {
                string dir = Path.Combine(_game, "hwa", name);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "chart.bms"), "#BPM 120\r\n#00111:01", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(dir, "info.txt"), info, new UTF8Encoding(false));
                return dir;
            }
            Folder("Good", "곡 제목 : 노래\r\n캐릭터 : 르호\r\neasy = 1\r\nexpert = 12");
            Folder("Typo", "재목 : 노래\r\n캐릭터 : 루호\r\nexpert = 하");

            string Quote(string s) => "'" + s.Replace("'", "''") + "'";
            var result = CompatibilityReportFileTests.RunScript(Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1"),
                $"-GamePath {Quote(_game)} -ModDll {Quote(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.dll"))} -LibraryPath {Quote(TestAssemblyResolver.GamePath)}");
            string[] lines = result.Output.Replace("\r\n", "\n").Split('\n');

            Assert.Equal(0, result.ExitCode);
            Assert.Contains(lines, l => l.StartsWith("[정상] Good:", StringComparison.Ordinal) && l.EndsWith("정보 info.txt(\"노래\", 난이도 1/-/-/12)", StringComparison.Ordinal));
            string[] notes = lines.SkipWhile(l => !l.StartsWith("[정상] Typo:", StringComparison.Ordinal)).Skip(1).ToArray();
            Assert.Contains("       · info.txt: 쓰지 못한 줄: 재목 : 노래", notes);
            Assert.Contains("       · info.txt: 쓰지 못한 줄: expert = 하", notes);
            Assert.Contains(notes, l => l.StartsWith("       · info.txt: 캐릭터 '루호'을(를) 알 수 없어", StringComparison.Ordinal));
        }
    }
}
