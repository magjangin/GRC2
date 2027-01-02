using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>112차 감사(2026-12-12, v0.9.91): 곡 점검 스크립트가 차트도 모드의 파서·변환기로 읽음(T2).</summary>
    public class ToolsSongCheckChartsTests : IDisposable
    {
        private static readonly string Script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1");
        private readonly string _game = Path.Combine(Path.GetTempPath(), "grc2-r112-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(_game, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string Song(string name, string chart)
        {
            string dir = Path.Combine(_game, "hwa", name);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "chart.bms");
            File.WriteAllText(path, chart.Replace("\n", "\r\n"), new UTF8Encoding(false));
            return path;
        }

        private (int ExitCode, string[] Lines) Run(string modDll)
        {
            string Quote(string s) => "'" + s.Replace("'", "''") + "'";
            var result = CompatibilityReportFileTests.RunScript(Script, $"-GamePath {Quote(_game)} -ModDll {Quote(modDll)} -LibraryPath {Quote(TestAssemblyResolver.GamePath)}");
            return (result.ExitCode, result.Output.Replace("\r\n", "\n").Split('\n'));
        }

        private static string ModDll => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.dll");

        [Fact]
        public void CheckSongs_ReadsChartsWithTheModParserAndConverter()
        {
            Song("Good", "#BPM 120\n#00111:0100\n#00112:02001900\n#00214:110000001A");
            Song("NoEnd", "#BPM 120\n#00111:02000000\n#00212:0100");
            Song("Empty", "#TITLE x");
            Song("Warn", "#BPM 120\n#00111:0100\n#00111:0100\n#00202:0,75\n#00313:0101");

            var (exitCode, lines) = Run(ModDll);
            string all = string.Join("\n", lines);

            Assert.Equal(1, exitCode);
            // 홀드·페어리의 끝은 따로 세지 않음. 마지막은 페어리 끝(2.8번째 마디 = 5.6초).
            Assert.Contains("[정상] Good: BMS chart.bms 노트 3개(마지막 0:05)", lines);
            int noEnd = Array.IndexOf(lines, "[문제] NoEnd: BMS chart.bms");
            Assert.True(noEnd >= 0, all);
            Assert.Contains("게임에 넣을 수 없어 템플릿 곡의 차트가 나옵니다: BMS 노트 주입 실패: 홀드 끝 노트가 없습니다!", lines[noEnd + 1]);
            int empty = Array.IndexOf(lines, "[문제] Empty: BMS chart.bms");
            Assert.True(empty >= 0, all);
            Assert.Contains("노트가 없습니다", lines[empty + 1]);

            int warn = Array.FindIndex(lines, l => l.StartsWith("[정상] Warn: BMS chart.bms 노트 1개", StringComparison.Ordinal));
            Assert.True(warn >= 0, all);
            string[] notes = lines.Skip(warn + 1).TakeWhile(l => l.StartsWith("       ", StringComparison.Ordinal)).ToArray();
            Assert.Contains(notes, l => l.StartsWith("       · 차트: 마디 길이 1개를 읽지 못해", StringComparison.Ordinal));
            Assert.Contains(notes, l => l.StartsWith("       · 차트: 게임 레인이 없는 채널(13)", StringComparison.Ordinal));
            Assert.Contains(notes, l => l.StartsWith("       · 차트: 같은 칸·같은 시각에 겹친 노트가 1개", StringComparison.Ordinal));
            Assert.Contains("곡 4개, 문제 2건", all);
            Assert.DoesNotContain("차트·곡 정보의 내용은 점검하지 않았습니다", all);
        }

        /// <summary>모드 DLL을 쓸 수 없으면 이유를 적고 나머지 점검은 그대로 합니다.</summary>
        [Theory]
        [InlineData(false, "차트·곡 정보의 내용은 점검하지 않았습니다(없음: ")]
        [InlineData(true, "차트·곡 정보의 내용은 점검하지 않았습니다(")]
        public void CheckSongs_WithoutUsableModDll_StillChecksTheRest(bool brokenFile, string expected)
        {
            Song("Song", "#TITLE x");
            string dll = Path.Combine(_game, "GRC2.dll");
            if (brokenFile)
                File.WriteAllBytes(dll, new byte[] { 1, 2, 3 });

            var (exitCode, lines) = Run(dll);

            Assert.Equal(0, exitCode);
            Assert.Contains("[정상] Song: BMS chart.bms", lines);
            Assert.Contains(lines, l => l.StartsWith(expected, StringComparison.Ordinal));
        }

        /// <summary>점검기가 리플렉션으로 부르는 모드 멤버가 그대로 있습니다(이름을 바꾸면 점검이 조용히 꺼지지 않게).</summary>
        [Fact]
        public void ChartCheck_MembersExist()
        {
            Assert.NotNull(typeof(BmsParser).GetMethod("ParseBmsFile", new[] { typeof(string), typeof(bool) }));
            Assert.NotNull(typeof(Converters.BmsNoteConverter).GetMethod("ConvertBmsNotesToNoteCreateData"));
            Assert.NotNull(typeof(BmsNote).GetMember("Time").SingleOrDefault());
            Assert.NotNull(typeof(BmsNote).GetMember("Duration").SingleOrDefault());
        }
    }
}
