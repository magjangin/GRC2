using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 176차 감사(2026-12-31, 풀코스 3차 1~7회차):
    /// 1) PathHelper.ToFileUri 루트 경로("/", "C:/", "C:\") 슬래시 보존
    /// 2) PathHelper.IsMacSidecarFile Windows·POSIX 구분자 양쪽 크로스플랫폼 판별
    /// 3) FallbackFontCandidates.Resolve 사용자/내장/시스템 폰트 우선순위 및 예외 격리
    /// 4) BmsLnObj.DetectValues 선행 공백·대소문자·콜론·매핑 충돌 거부·유사 헤더 제외
    /// 5) BmsLongNoteChannels.DetectLnType 선행 공백·대소문자·콜론·잘못된 값 폴백·유사 헤더 제외
    /// 6) BmsParser.ParseBmsText FinalizeAndComputeNoteTimes 분리 후 회귀 확인
    /// 7) MethodFingerprint / GameMethodResolver null 안전 가드 확인
    /// </summary>
    public class PathFontAndLongNoteHeadersTests
    {
        [Theory]
        [InlineData("/", "file:///")]
        [InlineData(@"C:\", "file:///C:/")]
        [InlineData("C:/", "file:///C:/")]
        [InlineData(@"C:\hwa\a #1\bg%20.ogg", "file:///C:/hwa/a%20%231/bg%2520.ogg")]
        public void PathHelper_ToFileUri_PreservesRootsAndEscapesSpecialChars(string input, string expected)
        {
            Assert.Equal(expected, PathHelper.ToFileUri(input));
        }

        [Theory]
        [InlineData(@"hwa\song\._chart.bms", true)]
        [InlineData("hwa/song/._chart.bms", true)]
        [InlineData("._onlyname", true)]
        [InlineData(@"hwa\song\chart.bms", false)]
        [InlineData("hwa/song/chart.bms", false)]
        [InlineData("hwa/song/.", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void PathHelper_IsMacSidecarFile_HandlesWindowsAndPosixSeparators(string path, bool expected)
        {
            Assert.Equal(expected, PathHelper.IsMacSidecarFile(path));
        }

        [Fact]
        public void FallbackFontCandidates_Resolve_OrdersSourcesAndIgnoresSidecarsAndErrors()
        {
            string userFolder = Path.Combine("hwa", "fonts");
            string sysFolder = "fonts";
            string userB = Path.Combine(userFolder, "b.ttf");
            string userA = Path.Combine(userFolder, "a.otf");
            string sidecar = Path.Combine(userFolder, "._a.ttf");
            string unsupported = Path.Combine(userFolder, "readme.txt");
            string bundled = Path.Combine("bundled", "sunflower.ttf");

            var resolved = FallbackFontCandidates.Resolve(
                userFolder,
                new[] { bundled, userA },
                sysFolder,
                _ => new[] { userB, sidecar, unsupported, userA, null, "" },
                path => path.EndsWith("msyh.ttc", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(userA, resolved[0]);
            Assert.Equal(userB, resolved[1]);
            Assert.Equal(bundled, resolved[2]);
            Assert.DoesNotContain(sidecar, resolved);
            Assert.DoesNotContain(unsupported, resolved);
            Assert.Single(resolved.FindAll(p => string.Equals(p, userA, StringComparison.OrdinalIgnoreCase)));
            Assert.Contains(resolved, p => p.EndsWith("msyh.ttc", StringComparison.OrdinalIgnoreCase));

            var onThrow = FallbackFontCandidates.Resolve(
                userFolder,
                new[] { bundled },
                sysFolder,
                _ => throw new IOException("access denied"),
                _ => throw new IOException("denied"));
            Assert.Single(onThrow);
            Assert.Equal(bundled, onThrow[0]);
        }

        [Fact]
        public void BmsLnObj_DetectValues_HandlesWhitespaceCaseColonAndRejectsMapped()
        {
            string[] lines =
            {
                "",
                "#00111:01020304",
                "   #lnobj:zz",
                "\t#LNOBJ 01",
                "#LNOBJX YY",
                "#LNOBJ AA trailing",
                "#LNOBJ 00",
            };

            var values = BmsLnObj.DetectValues(lines, out var rejected);
            Assert.Equal(2, values.Count);
            Assert.Single(rejected);
            Assert.Equal("01", rejected[0]);
        }

        [Fact]
        public void BmsLongNoteChannels_DetectLnType_HandlesWhitespaceCaseAndFallbacks()
        {
            Assert.Equal(2, BmsLongNoteChannels.DetectLnType(new[] { "  #lntype:2" }));
            Assert.Equal(1, BmsLongNoteChannels.DetectLnType(new[] { "#LNTYPEX 2", "#LNTYPE invalid" }));
            Assert.Equal(1, BmsLongNoteChannels.DetectLnType(new[] { "#LNTYPE 0" }));
            Assert.Equal(1, BmsLongNoteChannels.DetectLnType(null));
        }

        [Fact]
        public void BmsParser_ParseBmsText_PreservesPipelineAfterRefactor()
        {
            string bms = string.Join("\n", new[]
            {
                "#BPM 120",
                "#BPM01 240",
                "#LNTYPE 1",
                "#LNOBJ ZZ",
                "#00102:0.5",
                "#00108:01",
                "#00111:0100ZZ00",
                "#00252:0101",
            });

            var notes = BmsParser.ParseBmsText(bms, "audit176");
            Assert.Equal(4, notes.Count);
            Assert.Equal(2, notes.FindAll(n => n.Type == NoteType.Hold && n.EndNote != null).Count);
            Assert.Equal(2, notes.FindAll(n => n.Type == NoteType.HoldEnd && n.StartNote != null).Count);
            Assert.True(notes[0].Time < notes[1].Time);
            Assert.True(notes[1].Time < notes[2].Time);
            Assert.True(notes[2].Time < notes[3].Time);
        }

        [Fact]
        public void MethodFingerprint_And_GameMethodResolver_HandleNullSafely()
        {
            Assert.Null(MethodFingerprint.Compute(null));
            Assert.Equal(string.Empty, MethodFingerprint.Describe(null));
            Assert.Empty(MethodFingerprint.FindChanged(null, new Dictionary<string, string>()));
            Assert.Equal(string.Empty, GameMethodResolver.FormatParameters(null));
            Assert.Null(GameMethodResolver.Resolve(null, "Foo", "", out int c));
            Assert.Equal(0, c);
        }
    }
}
