using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>28차 감사(2026-12-06, v0.9.7): BMS 36진수 토큰(E6).</summary>
    public class BmsBase36TokensTests
    {
        private const int Offset = BmsNoteDataParser.Base36NoteValueOffset;

        static BmsBase36TokensTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>
        /// 레인 값: 16진 토큰은 16진 값 그대로, G~Z가 든 토큰은 오프셋을 더한 값(대소문자 무관), 읽을 수 없는 토큰은 빈 슬롯입니다.
        /// 예전에는 0I·0Z가 빈 슬롯이 되어 노트가 사라졌습니다.
        /// </summary>
        [Fact]
        public void ParseNoteValues_ReadsBase36TokensAsNonZero_AndKeepsHexValues()
        {
            var values = BmsNoteDataParser.ParseNoteValues("010I0C0z00!!");

            Assert.Equal(new[] { 0x01, Offset + 18, 0x0C, Offset + 35, 0, 0 }, values);
        }

        /// <summary>노트 종류 표는 16진 값 기준이라 그대로입니다. 0H(36진 17 = 0x11)가 페어리(11)로 오인되면 안 됩니다.</summary>
        [Fact]
        public void ParseNoteData_Base36Token_IsTouch_AndDoesNotCollideWithNoteTypeTable()
        {
            var notes = BmsNoteDataParser.ParseNoteData(1, 11, "110H1A0I");

            Assert.Equal(4, notes.Count);
            Assert.Equal(NoteType.Fairy, notes[0].Type);
            Assert.Equal(NoteType.Touch, notes[1].Type);
            Assert.Equal(NoteType.FairyEnd, notes[2].Type);
            Assert.Equal(NoteType.Touch, notes[3].Type);
            Assert.Equal(1.25f, notes[1].Tick, 5);
        }

        /// <summary>표에 없는 레인 값(16진 0C, 36진 0I)은 집계되어 한 번 경고됩니다. 표에 있는 값은 세지 않습니다.</summary>
        [Fact]
        public void ParseNoteData_CountsUnmappedValues_WithFirstToken()
        {
            var unmapped = new BmsNoteDataParser.UnmappedNoteValues();
            BmsNoteDataParser.ParseNoteData(0, 16, "0102190I0C", unmapped: unmapped);
            BmsNoteDataParser.ParseNoteData(1, 16, "ZZ", unmapped: unmapped);

            Assert.Equal(3, unmapped.Count);
            Assert.Equal("0I", unmapped.FirstToken);
        }

        /// <summary>파일 전체 경로: 레인의 36진 토큰이 노트가 되고 시각도 맞습니다(BPM 120, 마디 0.5 = 1초).</summary>
        [Fact]
        public void ParseBmsText_Base36LaneToken_BecomesNote()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#WAV0I music.ogg",
                "#00016:010I"));

            Assert.Equal(new[] { 0f, 1f }, notes.Select(n => n.Time).ToArray());
            Assert.All(notes, n => Assert.Equal(NoteType.Touch, n.Type));
        }

        /// <summary>채널 08·#BPMxx 인덱스는 36진수입니다. #BPM0g(소문자)를 08:0G로 가리키면 BPM 60이 적용됩니다.</summary>
        [Fact]
        public void Channel08_Base36Index_AppliesBpmChange()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#bpm0g 60",
                "#00108:0G",
                "#00216:01")); // 마디 1 = 2초(@120) + 한 마디 4초(@60)

            Assert.Single(notes);
            Assert.Equal(6f, notes[0].Time, 3);
        }

        /// <summary>16진수로도 읽히는 인덱스(1A)는 정의와 참조가 같은 식(36진수)이라 예전과 같은 BPM이 걸립니다.</summary>
        [Fact]
        public void Channel08_HexLookingIndex_StillMatchesItsDefinition()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#BPM1A 240",
                "#BPM10 30",
                "#00108:1A",
                "#00216:01")); // 마디 1 = 2초 + 한 마디 1초(@240)

            Assert.Single(notes);
            Assert.Equal(3f, notes[0].Time, 3);
        }

        /// <summary>#STOPZZ를 채널 09의 ZZ로 가리키면 정지가 반영됩니다(BPM 120에서 192 = 2초).</summary>
        [Fact]
        public void Channel09_Base36Index_AppliesStop()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#STOPZZ 192",
                "#00109:ZZ",
                "#00216:01"));

            Assert.Single(notes);
            Assert.Equal(6f, notes[0].Time, 3);
        }

        /// <summary>채널 03은 표준대로 16진수 BPM 그대로입니다(3C = 60). 36진수로 읽으면 3C = 120이 됩니다.</summary>
        [Fact]
        public void Channel03_StaysHex()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00103:3C",
                "#00216:01"));

            Assert.Single(notes);
            Assert.Equal(6f, notes[0].Time, 3);
        }

        [Fact]
        public void Base36_IndexAndFormat_RoundTrip()
        {
            Assert.Equal(16, BmsNoteDataParser.ParseBase36Index("0G"));
            Assert.Equal(16, BmsNoteDataParser.ParseBase36Index("0g"));
            Assert.Equal(1295, BmsNoteDataParser.ParseBase36Index("ZZ"));
            Assert.Equal(-1, BmsNoteDataParser.ParseBase36Index("0!"));
            Assert.Equal(-1, BmsNoteDataParser.ParseBase36Index(""));

            Assert.Equal("00", BmsNoteDataParser.FormatBase36(0));
            Assert.Equal("0G", BmsNoteDataParser.FormatBase36(16));
            Assert.Equal("ZZ", BmsNoteDataParser.FormatBase36(1295));
            Assert.Equal("00I", BmsNoteDataParser.FormatBase36(18, 3));

            Assert.Equal("0C", BmsNoteDataParser.FormatNoteValue(0x0C));
            Assert.Equal("00A", BmsNoteDataParser.FormatNoteValue(0x00A, 3));
            Assert.Equal("0I", BmsNoteDataParser.FormatNoteValue(Offset + 18));
        }

        /// <summary>
        /// 16진 파싱(채널 03)은 그대로입니다: G~Z 토큰은 빈 슬롯. 36진 파싱은 같은 토큰을 읽고, 홀수 자투리는 0을 붙인 것으로 칩니다(P28과 같은 규칙).
        /// </summary>
        [Fact]
        public void ParseHexData_Unchanged_AndBase36PadsRemainder()
        {
            Assert.Equal(new[] { 1, 0, 10 }, BmsNoteDataParser.ParseHexData("010Z0A"));
            Assert.Equal(new[] { 1, 35, 10, 36 * 1 }, BmsNoteDataParser.ParseBase36Data("010Z0A1"));
        }
    }
}
