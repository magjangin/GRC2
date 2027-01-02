using System.Linq;
using System.Reflection;
using GRC2.Helpers;
using GRC2.Parsers;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>30차 감사(2026-12-06, v0.9.9): 전체 노트 수에서 템플릿 곡 페이드 끝 뒤 노트가 빠짐(B2), 36진 3자리 WAV 키(E6b).</summary>
    public class TotalNoteCountTests
    {
        static TotalNoteCountTests()
        {
            TestAssemblyResolver.Ensure();
        }

        /// <summary>템플릿 페이드 끝(100) 뒤의 노트(120, 200)는 원본 계산에서 빠집니다. 마지막 노트(200)까지 늘리면 모두 셉니다.</summary>
        [Fact]
        public void FadeEndCoveringAllNotes_RaisesToLastNote_AndCountsExcluded()
        {
            int required = BgmFinishTimePolicy.FadeEndCoveringAllNotes(100, new[] { 50, 120, 200, 90, 100 }, out int excluded);

            Assert.Equal(200, required);
            Assert.Equal(2, excluded);
        }

        /// <summary>템플릿 곡이 더 길면(차트가 짧으면) 그대로 둡니다. 빈 목록·null도 그대로입니다.</summary>
        [Fact]
        public void FadeEndCoveringAllNotes_KeepsValue_WhenAlreadyCovered()
        {
            Assert.Equal(500, BgmFinishTimePolicy.FadeEndCoveringAllNotes(500, new[] { 10, 499, 500 }, out int excluded));
            Assert.Equal(0, excluded);
            Assert.Equal(7, BgmFinishTimePolicy.FadeEndCoveringAllNotes(7, new int[0], out _));
            Assert.Equal(7, BgmFinishTimePolicy.FadeEndCoveringAllNotes(7, null, out _));
        }

        /// <summary>
        /// 보정은 countAllJudgeNum 동안만 합니다: Prefix가 원래 값을 __state로 넘기고, 예외가 나도 도는 Finalizer가 되돌립니다.
        /// (원본에서 이 값을 읽는 곳은 노트 총수 계산과 coMonitorGameEnd뿐이고, coMonitorGameEnd는 모드가 따로 덮어씁니다.)
        /// </summary>
        [Fact]
        public void CountAllJudgeNumPatch_RaisesOnlyDuringCount_AndRestoresInFinalizer()
        {
            var monitor = typeof(GRC2.Injectors.BgmFinishTimeManager).Assembly.GetType("GRC2.Injectors.BgmGameEndMonitor", throwOnError: true);
            var patch = monitor.GetNestedType("CountAllJudgeNumPatch", BindingFlags.NonPublic);
            Assert.NotNull(patch);

            var target = patch.GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>().Single();
            Assert.Equal("countAllJudgeNum", target.info.methodName);

            const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var prefix = patch.GetMethod("Prefix", any);
            var finalizer = patch.GetMethod("Finalizer", any);
            Assert.NotNull(prefix);
            Assert.NotNull(finalizer);
            Assert.True(prefix.GetParameters().Single(p => p.Name == "__state").IsOut);
            Assert.NotNull(finalizer.GetCustomAttribute<HarmonyFinalizer>());
            Assert.Contains(finalizer.GetParameters(), p => p.Name == "__state");
        }

        /// <summary>36진 3자리 키(#WAV0GZ)가 있으면 노트 데이터를 3자리로 읽습니다. #WAVCMD나 2자리 키(#WAV0I)는 2자리 그대로입니다.</summary>
        [Fact]
        public void DetectWidth_Base36ThreeCharacterKey_IsThree_ButWavCmdIsNot()
        {
            Assert.Equal(3, BmsParser.DetectNoteDataValueWidth(new[] { "#WAV0GZ hit.wav" }));
            Assert.Equal(3, BmsParser.DetectNoteDataValueWidth(new[] { "#wav0gz: Hit Sound.OGG" }));
            Assert.Equal(3, BmsParser.DetectNoteDataValueWidth(new[] { "#WAV00A touch.wav" }));
            Assert.Equal(2, BmsParser.DetectNoteDataValueWidth(new[] { "#WAVCMD 00 0E 61" }));
            Assert.Equal(2, BmsParser.DetectNoteDataValueWidth(new[] { "#WAV0I music.ogg", "#WAV01 touch.wav" }));
        }

        /// <summary>파일 전체 경로: 36진 3자리 키 차트의 노트가 3자리 슬롯으로 읽혀 위치가 맞습니다(2자리로 읽으면 슬롯 3개가 되어 어긋남).</summary>
        [Fact]
        public void ParseBmsText_Base36ThreeCharacterChart_UsesThreeCharacterSlots()
        {
            var notes = BmsParser.ParseBmsText(string.Join("\n",
                "#BPM 120",
                "#WAV0GZ hit.wav",
                "#00016:0GZ001")); // 3자리 슬롯 2개: 0GZ(일반 노트), 001(터치)

            Assert.Equal(new[] { 0f, 1f }, notes.Select(n => n.Time).ToArray());
            Assert.All(notes, n => Assert.Equal(NoteType.Touch, n.Type));
        }
    }
}
