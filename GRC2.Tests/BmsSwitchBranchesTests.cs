using System.Linq;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>35차 감사(2026-12-07, v0.9.14): #SWITCH/#CASE/#SKIP/#DEF/#ENDSW 분기(E4b).</summary>
    public class BmsSwitchBranchesTests
    {
        static BmsSwitchBranchesTests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        private static string[] Kept(string text, out BmsControlFlow.Report report) =>
            BmsControlFlow.Apply(text.Replace("\r\n", "\n").Split('\n'), out report).Where(l => l.Length > 0).ToArray();

        /// <summary>#SWITCH는 기본 분기(1), #SETSWITCH n은 n의 CASE만 읽고 #SKIP에서 멈춥니다.</summary>
        [Theory]
        [InlineData("#SWITCH 3", "A")]
        [InlineData("#SETSWITCH 2", "B")]
        [InlineData("#SETSWITCH 3", "C")]
        public void Switch_SelectsCase_UntilSkip(string head, string expected)
        {
            var kept = Kept(head + "\n#CASE 1\nA\n#SKIP\n#CASE 2\nB\n#SKIP\n#CASE 3\nC\n#SKIP\n#ENDSW\nAFTER", out var report);

            Assert.Equal(new[] { expected, "AFTER" }, kept);
            Assert.Equal(1, report.SwitchBlocks);
            Assert.Equal(0, report.Mismatches);
        }

        /// <summary>#SKIP이 없는 CASE는 다음 CASE로 이어 읽습니다(C의 fall-through).</summary>
        [Fact]
        public void Switch_FallsThroughWithoutSkip()
        {
            var kept = Kept("#SETSWITCH 1\n#CASE 1\nA\n#CASE 2\nB\n#SKIP\n#CASE 3\nC\n#ENDSW", out var report);

            Assert.Equal(new[] { "A", "B" }, kept);
            Assert.Equal(0, report.Mismatches);
        }

        /// <summary>맞는 CASE가 없으면 #DEF부터 읽고, 맞는 CASE가 있었으면 #DEF는 읽지 않습니다.</summary>
        [Theory]
        [InlineData("#SETSWITCH 9", "D")]
        [InlineData("#SETSWITCH 2", "B")]
        public void Switch_DefaultOnlyWhenNoCaseMatched(string head, string expected)
        {
            var kept = Kept(head + "\n#CASE 1\nA\n#SKIP\n#CASE 2\nB\n#SKIP\n#DEF\nD\n#ENDSW", out _);

            Assert.Equal(new[] { expected }, kept);
        }

        /// <summary>첫 #CASE 앞의 줄은 어느 분기에도 속하지 않아 버립니다(C와 같음). 버린 줄 수는 '#'으로 시작하는 줄만 셉니다.</summary>
        [Fact]
        public void Switch_LinesBeforeFirstCase_AreSkipped()
        {
            var kept = Kept("#SWITCH 2\n#00116:01\n#CASE 1\nA\n#ENDSW", out var report);

            Assert.Equal(new[] { "A" }, kept);
            Assert.Equal(1, report.SkippedLines);
        }

        /// <summary>SWITCH와 RANDOM/IF를 서로 중첩해도 바깥이 버려지면 안쪽도 버립니다.</summary>
        [Fact]
        public void Switch_NestsWithRandom()
        {
            var kept = Kept(string.Join("\n",
                "#RANDOM 2",
                "#IF 1",
                "#SETSWITCH 2",
                "#CASE 2",
                "IN_SWITCH",
                "#IF 1",
                "NESTED_IF",
                "#ENDIF",
                "#SKIP",
                "#ENDSW",
                "#ENDIF",
                "#IF 2",
                "#SWITCH 1",
                "#CASE 1",
                "DROPPED",
                "#ENDSW",
                "#ENDIF",
                "#ENDRANDOM"), out var report);

            Assert.Equal(new[] { "IN_SWITCH", "NESTED_IF" }, kept);
            Assert.Equal(1, report.SwitchBlocks);
            Assert.Equal(0, report.Mismatches);
        }

        /// <summary>짝이 맞지 않는 SWITCH 명령은 세고, #ENDSW는 빠뜨린 #ENDIF를 함께 닫습니다.</summary>
        [Fact]
        public void Switch_Mismatches_AreCounted()
        {
            Kept("#CASE 1\n#SKIP\n#DEF\n#ENDSW\nX", out var stray);
            var kept = Kept("#SWITCH 1\n#CASE 1\n#RANDOM 1\n#IF 1\nA\n#ENDSW\nAFTER", out var unclosedIf);

            Assert.Equal(0, stray.SwitchBlocks);
            Assert.Equal(new[] { "A", "AFTER" }, kept);
            Assert.Equal(1, unclosedIf.Mismatches);
        }

        /// <summary>#DEFEXRANK처럼 이름이 이어지는 헤더는 #DEF가 아닙니다. #SWITCH가 없으면 제어 구문이 없는 것으로 보고 배열을 그대로 돌려줍니다.</summary>
        [Fact]
        public void LookalikeHeaders_AreNotSwitchCommands()
        {
            var input = new[] { "#DEFEXRANK 100", "#SKIPPED 1", "#CASES 2", "#00111:01" };

            var output = BmsControlFlow.Apply(input, out var report);

            Assert.Same(input, output);
            Assert.False(report.HasControlFlow);
        }

        /// <summary>파서 끝까지: 고른 CASE의 노트만 들어갑니다(예전에는 모든 CASE의 노트가 겹쳐 들어감).</summary>
        [Fact]
        public void Parse_SwitchChart_UsesOnlySelectedCase()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#00116:01",
                "#SWITCH 2",
                "#CASE 1",
                "#00216:01",
                "#SKIP",
                "#CASE 2",
                "#00316:01",
                "#00314:01",
                "#SKIP",
                "#ENDSW"));

            Assert.Equal(new[] { 1f, 2f }, notes.Select(n => n.Tick).ToArray());
        }

        /// <summary>BMS 작성 가이드가 #SWITCH 처리를 설명합니다.</summary>
        [Fact]
        public void ChartGuide_DocumentsSwitch()
        {
            string guide = System.IO.File.ReadAllText(System.IO.Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "bms", "BMS_파싱_및_변환_로직_가이드.md"));

            Assert.Contains("#SWITCH", guide);
            Assert.Contains("E4b", guide);
        }
    }
}
