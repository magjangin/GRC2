using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 120차 감사(2026-12-12, v0.9.99): 마디 줄 데이터 길이가 칸 폭의 배수가 아니면 조용히 노트 값·위치가 틀어지던 것(알려진_문제 E12)과
    /// 3자리 모드에서 BPM·정지 채널의 칸 폭을 정하지 않았던 것(H5)을 고정합니다.
    /// </summary>
    public class BmsMisalignedLinesTests : IDisposable
    {
        private static readonly string Script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1");
        private readonly string _game = Path.Combine(Path.GetTempPath(), "grc2-r120-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(_game, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        [Theory]
        [InlineData("01000100", 2, 0)]
        [InlineData("0100010", 2, 1)]
        [InlineData("001000", 3, 0)]
        [InlineData("01000100", 3, 1)]
        [InlineData("", 2, 0)]
        public void MisalignedLines_CountsOnlyLengthsThatAreNotMultiples(string data, int width, int expected)
        {
            var misaligned = new BmsNoteDataParser.MisalignedLines();
            misaligned.Check(12, 11, data, width);
            Assert.Equal(expected, misaligned.Count);
            if (expected > 0)
            {
                Assert.Equal("마디 012 채널 11, " + data.Length + "자", misaligned.First);
                Assert.Equal(width, misaligned.FirstWidth);
            }
        }

        /// <summary>
        /// H5: 3자리 모드에서도 채널 08은 2자리 <c>#BPMxx</c> 인덱스입니다. 3자리로 읽으면 <c>01</c>이 <c>010</c>(=36)이 되어 정의가 없다며 BPM 변화가 사라집니다.
        /// 마디 0(120 BPM, 2초) + 마디 1(240 BPM, 1초) 뒤의 노트는 3초입니다.
        /// </summary>
        [Fact]
        public void ThreeDigitMode_BpmChannelStaysTwoDigits()
        {
            const string chart = "#BPM 120\n#WAV001 a.wav\n#BPM01 240\n#00108:01\n#00211:001\n";
            Assert.Equal(3, BmsParser.DetectNoteDataValueWidth(chart.Split('\n')));
            var notes = BmsParser.ParseBmsText(chart, "h5");
            Assert.Single(notes);
            Assert.Equal(3f, notes[0].Time, 3);
        }

        private void Song(string name, string chart)
        {
            string dir = Path.Combine(_game, "hwa", name);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "chart.bms"), chart.Replace("\n", "\r\n"), new UTF8Encoding(false));
        }

        /// <summary>곡 점검(check_songs.ps1)이 모드 파서의 경고로 이 줄을 알려 줍니다(게임 없이).</summary>
        [Fact]
        public void CheckSongs_ReportsMisalignedLines()
        {
            Song("Typo", "#BPM 120\n#00111:0100010\n#00212:0100");
            Song("TwoDigitIn3", "#BPM 120\n#WAV001 a.wav\n#00111:01000100\n#00212:001000");
            Song("Fine", "#BPM 120\n#00111:01000100");

            string Quote(string s) => "'" + s.Replace("'", "''") + "'";
            string modDll = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.dll");
            var result = CompatibilityReportFileTests.RunScript(Script, $"-GamePath {Quote(_game)} -ModDll {Quote(modDll)} -LibraryPath {Quote(TestAssemblyResolver.GamePath)}");
            string[] lines = result.Output.Replace("\r\n", "\n").Split('\n');
            string all = string.Join("\n", lines);

            string[] NotesOf(string song)
            {
                int at = Array.FindIndex(lines, l => l.StartsWith("[정상] " + song + ": ", StringComparison.Ordinal));
                Assert.True(at >= 0, all);
                return lines.Skip(at + 1).TakeWhile(l => l.StartsWith("       ", StringComparison.Ordinal)).ToArray();
            }

            Assert.Contains(NotesOf("Typo"), l => l.Contains("칸 폭의 배수가 아닌 마디 줄이 1개") && l.Contains("마디 001 채널 11, 7자"));
            Assert.Contains(NotesOf("TwoDigitIn3"), l => l.Contains("마디 001 채널 11, 8자") && l.Contains("3자리로 맞추세요"));
            Assert.DoesNotContain(NotesOf("Fine"), l => l.Contains("칸 폭"));
        }
    }
}
