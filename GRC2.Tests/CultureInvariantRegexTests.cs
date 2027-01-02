using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 125차 감사(2026-12-12, v0.9.104): 대소문자를 무시하는 정규식이 PC의 문화권을 따랐습니다(알려진_문제 R49).
    /// 터키어(tr-TR)·아제르바이잔어 Windows에서는 대문자 I의 소문자가 점 없는 ı라서 info.txt의 <c>TITLE: …</c>·<c>ARTIST: …</c>·<c>DIFFICULTY: …</c>,
    /// BMS의 <c>#title …</c>·<c>#artist …</c>가 키로 읽히지 않았습니다(제목이 폴더 이름으로 나옴). 모든 대소문자 무시 정규식에 <c>CultureInvariant</c>를 붙였습니다.
    /// </summary>
    public class CultureInvariantRegexTests
    {
        private static T WithCulture<T>(string name, Func<T> action)
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
                return action();
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData("tr-TR")]
        [InlineData("az-Latn-AZ")]
        [InlineData("ko-KR")]
        public void SongInfo_UppercaseKeys_ReadUnderAnyCulture(string culture)
        {
            var info = WithCulture(culture, () => SongInfoParser.ParseText("TITLE: 곡 제목\nARTIST: 아티스트\nDIFFICULTY: easy, expert\nCHARACTER: 룩시아\nEXPERT: 11\n"));
            Assert.Equal("곡 제목", info.Title);
            Assert.Equal("아티스트", info.Artist);
            Assert.Equal(new[] { "easy", "expert" }, info.Difficulties);
            Assert.Equal("룩시아", info.Character);
            Assert.Equal(11, info.DifficultyNumbers["expert"]);
        }

        [Theory]
        [InlineData("tr-TR")]
        [InlineData("az-Latn-AZ")]
        public void BmsHeaders_LowercaseKeys_ReadUnderAnyCulture(string culture)
        {
            var header = WithCulture(culture, () => BmsParser.ExtractHeaderMetadata("#title 차트 제목\n#artist 차트 작곡가\n#bpm 150\n"));
            Assert.Equal("차트 제목", header.Title);
            Assert.Equal("차트 작곡가", header.Artist);
        }

        /// <summary>모드의 대소문자 무시 정규식은 모두 문화권과 무관하게 비교합니다(새로 넣는 것도).</summary>
        [Fact]
        public void EveryIgnoreCaseRegex_IsCultureInvariant()
        {
            string source = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2");
            var offenders = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
                .Where(f => f.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) < 0)
                .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
                .Where(x => x.Text.Contains("RegexOptions.IgnoreCase") && !x.Text.Contains("RegexOptions.CultureInvariant"))
                .Select(x => x.File + ":" + x.Line)
                .ToList();
            Assert.True(offenders.Count == 0, string.Join(", ", offenders));
        }

        /// <summary>
        /// AlbumManager의 정적 상태(곡 표·아티스트 첫 곡)를 바꾸는 테스트는 병렬로 돌지 않는 컬렉션에 있어야 합니다.
        /// 125차 릴리스에서 122차의 곡 스캔이 121차 테스트가 등록한 아티스트 첫 곡을 지워, 실행 순서에 따라 실패했습니다.
        /// </summary>
        [Fact]
        public void TestsThatChangeAlbumManagerState_DoNotRunInParallel()
        {
            string tests = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests");
            string[] mutators = new[] { "ScanAlbums(", "RegisterArtistFirstSong(", "ClearArtistFirstSongsForTests(" }.Select(m => "AlbumManager." + m).ToArray();   // 이 파일 자신이 걸리지 않게 이어 붙임
            var offenders = Directory.GetFiles(tests, "*.cs", SearchOption.TopDirectoryOnly)
                .Where(f => { string text = File.ReadAllText(f); return mutators.Any(m => text.Contains(m)) && !text.Contains("[Collection(\"ModLog 전역 상태\")]"); })
                .Select(Path.GetFileName)
                .ToList();
            Assert.True(offenders.Count == 0, string.Join(", ", offenders));
        }

        /// <summary>CultureInvariant가 실제로 차이를 만드는 환경인지 확인합니다(이 런타임이 터키어 I 규칙을 따르지 않으면 위 테스트는 아무것도 증명하지 않음).</summary>
        [Fact]
        public void TurkishCulture_ReallyBreaksCultureSensitiveRegex()
        {
            bool sensitive = WithCulture("tr-TR", () => new Regex("^title", RegexOptions.IgnoreCase).IsMatch("TITLE"));
            bool invariant = WithCulture("tr-TR", () => new Regex("^title", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).IsMatch("TITLE"));
            Assert.False(sensitive);
            Assert.True(invariant);
        }
    }
}
