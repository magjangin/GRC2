using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>26차 감사(2026-12-06, v0.9.5): #RANDOM/#IF 분기와 #STOP 경고(E4).</summary>
    public class AuditRound26Tests
    {
        static AuditRound26Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static string[] Lines(string text) => text.Replace("\r\n", "\n").Split('\n');

        /// <summary>분기가 있는 차트에서 분기 1의 노트만 남아야 합니다(예전에는 두 분기의 노트가 겹쳐 들어감).</summary>
        [Fact]
        public void Parse_RandomBlock_UsesOnlyFirstBranch()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00116:01",
                "#RANDOM 2",
                "#IF 1",
                "#00216:01",
                "#ENDIF",
                "#IF 2",
                "#00316:01",
                "#00314:01",
                "#ENDIF",
                "#ENDRANDOM"));

            Assert.Equal(new[] { 1f, 2f }, notes.Select(n => n.Tick).ToArray());
        }

        [Fact]
        public void Apply_SetRandomSelectsThatBranch_AndElseWorks()
        {
            var lines = BmsControlFlow.Apply(Lines(
                "#SETRANDOM 2\n#IF 1\nA\n#ELSEIF 2\nB\n#ELSE\nC\n#ENDIF\n#ENDRANDOM\n#RANDOM 3\n#IF 3\nD\n#ELSE\nE\n#ENDIF"), out var report);

            Assert.Equal(new[] { "B", "E" }, lines.Where(l => l.Length > 0).ToArray());
            Assert.Equal(2, report.RandomBlocks);
            Assert.Equal(0, report.Mismatches);
        }

        /// <summary>바깥 분기가 버려지면 안쪽 분기도 버리고, 안쪽 ENDRANDOM이 바깥 RANDOM 값을 꺼내지 않아야 합니다.</summary>
        [Fact]
        public void Apply_NestedRandomInsideSkippedBranch_DoesNotLeakOrPopOuterValue()
        {
            var lines = BmsControlFlow.Apply(Lines(
                "#RANDOM 2\n#IF 2\n#RANDOM 5\n#IF 1\nINNER\n#ENDIF\n#ENDRANDOM\n#ENDIF\n#IF 1\nOUTER1\n#ENDIF\n#ENDRANDOM\nAFTER"), out var report);

            Assert.Equal(new[] { "OUTER1", "AFTER" }, lines.Where(l => l.Length > 0).ToArray());
            Assert.Equal(0, report.Mismatches);
        }

        [Fact]
        public void Apply_NoControlFlow_ReturnsSameArray()
        {
            var input = Lines("#BPM 120\n#00116:01\n#IFX not a command");
            Assert.Same(input, BmsControlFlow.Apply(input, out var report));
            Assert.False(report.HasControlFlow);
        }

        /// <summary>RANDOM 없는 IF는 잘못된 파일이지만 내용을 버리지 않습니다(노트가 통째로 사라지지 않게). 짝 오류로 셉니다.</summary>
        [Fact]
        public void Apply_IfWithoutRandom_KeepsContentAndCountsMismatch()
        {
            var lines = BmsControlFlow.Apply(Lines("#IF 1\nKEEP\n#ENDIF"), out var report);

            Assert.Equal(new[] { "KEEP" }, lines.Where(l => l.Length > 0).ToArray());
            Assert.Equal(1, report.Mismatches);
        }

        /// <summary>ENDIF를 빠뜨린 채 ENDRANDOM이 오면 그 RANDOM의 IF를 함께 닫아 뒤 줄이 버려지지 않게 합니다.</summary>
        [Fact]
        public void Apply_EndRandomClosesForgottenEndIf()
        {
            // 버린 줄 수는 명령 줄(#…)만 셉니다. #이 없는 줄은 BMS 주석입니다.
            var lines = BmsControlFlow.Apply(Lines("#RANDOM 2\n#IF 2\n#00116:01\n#ENDRANDOM\nAFTER"), out var report);

            Assert.Equal(new[] { "AFTER" }, lines.Where(l => l.Length > 0).ToArray());
            Assert.Equal(1, report.Mismatches);
            Assert.Equal(1, report.SkippedLines);
        }

        [Fact]
        public void CountStopEvents_CountsNonZeroChannel09Values()
        {
            Assert.Equal(2, BmsParser.CountStopEvents(Lines("#00109:01000200\n#00209:0000\n#00116:01")));
            Assert.Equal(0, BmsParser.CountStopEvents(Lines("#00116:01\n#STOP01 48")));
        }
    }
}
