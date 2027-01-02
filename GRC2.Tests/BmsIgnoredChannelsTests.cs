using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>32차 감사(2026-12-06, v0.9.11): 게임 레인이 없는 연주 채널의 노트 경고(E7).</summary>
    public class BmsIgnoredChannelsTests
    {
        static BmsIgnoredChannelsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>1P 13·17·19, 2P 21~29, 롱노트 51~59·61~69는 레인이 없는 연주 채널이고, 레인·BGM·BGA·BPM 채널은 아닙니다.</summary>
        [Theory]
        [InlineData(13, true)]
        [InlineData(17, true)]
        [InlineData(19, true)]
        [InlineData(21, true)]
        [InlineData(29, true)]
        [InlineData(51, true)]
        [InlineData(59, true)]
        [InlineData(61, true)]
        [InlineData(69, true)]
        [InlineData(11, false)]
        [InlineData(12, false)]
        [InlineData(14, false)]
        [InlineData(15, false)]
        [InlineData(16, false)]
        [InlineData(18, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        [InlineData(4, false)]
        [InlineData(8, false)]
        [InlineData(9, false)]
        [InlineData(31, false)]
        public void IsIgnoredPlayableChannel_MatchesStandardPlayableChannelsWithoutLane(int channel, bool expected)
        {
            Assert.Equal(expected, BmsNoteDataParser.IsIgnoredPlayableChannel(channel));
        }

        /// <summary>노트 종류 표 값(01~0A, 11~1B)만 셉니다. 키음 표시(0I = music.ogg)·표에 없는 값(0C)은 세지 않습니다.</summary>
        [Fact]
        public void IgnoredChannelNotes_CountsOnlyNoteTypeValues()
        {
            var ignored = new BmsNoteDataParser.IgnoredChannelNotes();
            ignored.AddLine(19, "010I0C001A");
            ignored.AddLine(13, "02");
            ignored.AddLine(21, "0I"); // 실제 차트의 BGM 표시

            Assert.Equal(3, ignored.Count);
            Assert.Equal(new[] { "13", "19" }, ignored.Channels.ToArray());
        }

        /// <summary>3자리 키 모드에서도 같은 폭으로 읽습니다(001 = 터치).</summary>
        [Fact]
        public void IgnoredChannelNotes_UsesNoteValueWidth()
        {
            var ignored = new BmsNoteDataParser.IgnoredChannelNotes();
            ignored.AddLine(17, "000001019", valueWidth: 3);

            Assert.Equal(2, ignored.Count);
        }

        /// <summary>레인 없는 채널의 노트는 여전히 게임 노트가 되지 않습니다(결과 불변, 경고만 추가).</summary>
        [Fact]
        public void ParseBmsText_IgnoredChannelNotes_AreNotInjected()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#WAV0I music.ogg",
                "#00021:0I",
                "#00013:01",
                "#00053:0202", // 레인 없는 롱노트 채널(51은 33차부터 홀드로 바꿈, E8)
                "#00011:01"));

            var note = Assert.Single(notes);
            Assert.Equal(11, note.Channel);
        }

        /// <summary>BMS 작성 가이드가 새 경고를 설명합니다(문서와 코드가 같이 움직이게).</summary>
        [Fact]
        public void ChartGuide_DocumentsIgnoredChannelWarning()
        {
            string guide = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "bms", "BMS_파싱_및_변환_로직_가이드.md"));

            Assert.Contains("게임 레인이 없는 채널", guide);
            Assert.Contains("E7", guide);
            Assert.DoesNotContain("게임 시작 시 앨범마다 요약", guide);
        }
    }
}
