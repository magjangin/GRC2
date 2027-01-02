using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 118차 감사(2026-12-12, v0.9.97): 옛 버전이 만든 설정 파일에 새 키가 영영 안 생기던 것(알려진_문제 H16).
    /// 실제 hwa 사본의 config.txt(LF, BOM 없음)에 VerboseLog가 없어 게임 로그가 "기본값을 씁니다"만 알리고,
    /// 사용자는 그 키가 있는지조차 알 수 없었습니다. 게임을 켤 때 빠진 키를 설명·기본값과 함께 파일 끝에 덧붙입니다.
    /// </summary>
    public class SettingsMissingKeyAppendTests
    {
        private const string OldFileLf =
            "# 옛 설정\nAutoPlay=1\nAllPerfect=0\nBlockSave=1\nEnableJudgmentBar=1\nJudgmentBarVertical=0\nJudgmentBarCapsule=0\n" +
            "JudgmentBarLeft=1\nNoteSway=0\nNoteSwayAmplitude=20\nNoteSwaySpeed=0.8\nNoteSwayDamping=1\nNoteSwayDampingTime=0.4\n" +
            "NoteSpeedChaos=0\nNoteSpeedChaosMin=0.6\nNoteSpeedChaosMax=1.8\nNoteSpeedChaosPerLane=1\n";

        [Fact]
        public void Block_FollowsFileNewlines_AndCarriesDescription()
        {
            string block = CustomKeySettings.BuildMissingKeysBlock(new[] { "VerboseLog" }, OldFileLf);
            Assert.DoesNotContain("\r", block);
            Assert.StartsWith("\n# ---", block);
            Assert.Contains("# 상세 로그", block);
            Assert.EndsWith("VerboseLog=0\n", block);

            string crlf = CustomKeySettings.BuildMissingKeysBlock(new[] { "VerboseLog" }, OldFileLf.Replace("\n", "\r\n"));
            Assert.Equal(crlf.Split('\n').Length - 1, crlf.Split(new[] { "\r\n" }, StringSplitOptions.None).Length - 1);
        }

        [Fact]
        public void Block_StartsNewLine_WhenFileHasNoTrailingNewline()
        {
            string block = CustomKeySettings.BuildMissingKeysBlock(new[] { "VerboseLog" }, "AutoPlay=1");
            string merged = "AutoPlay=1" + block;
            var values = CustomKeySettings.ParseLines(merged, out _);
            Assert.Equal("1", values["AutoPlay"]);
            Assert.Equal("0", values["VerboseLog"]);
        }

        [Fact]
        public void Block_SharedCommentKey_UsesCommentAbove()
        {
            string block = CustomKeySettings.BuildMissingKeysBlock(new[] { "NoteSpeedChaosMax" }, "AutoPlay=1\n");
            Assert.Contains("# 속도 배율 범위", block);
            Assert.DoesNotContain("NoteSpeedChaosMin=", block);
            Assert.Contains("NoteSpeedChaosMax=1.8", block);
        }

        [Fact]
        public void KeysToAppend_SkipsKeyThatATypoPointsTo()
        {
            var values = CustomKeySettings.ParseLines(OldFileLf.Replace("AutoPlay=1", "AutoPaly=1"), out _);
            var keys = CustomKeySettings.KeysToAppend(values);
            Assert.DoesNotContain("AutoPlay", keys);
            Assert.Contains("VerboseLog", keys);
        }

        [Fact]
        public void Append_AddsOnlyMissingKeys_KeepsEveryExistingByte()
        {
            string path = Path.Combine(Path.GetTempPath(), "grc2-r118-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                byte[] original = new UTF8Encoding(false).GetBytes(OldFileLf);
                File.WriteAllBytes(path, original);
                string text = TextFileDecoder.DecodeWithName(original, out string encoding);
                var values = CustomKeySettings.ParseLines(text, out _);

                Assert.True(CustomKeySettings.TryAppendMissingKeys(path, text, encoding, values, out var appended));
                Assert.Equal(new[] { "VerboseLog", "SmokeTest" }, appended);

                byte[] after = File.ReadAllBytes(path);
                Assert.True(after.Take(original.Length).SequenceEqual(original), "기존 내용이 바뀌었습니다.");
                Assert.False(after.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "BOM이 생겼습니다.");
                var merged = CustomKeySettings.ParseLines(TextFileDecoder.DecodeWithName(after, out _), out var duplicates);
                Assert.Empty(CustomKeySettings.FindMissingKeys(merged));
                Assert.Empty(duplicates);
                Assert.Equal("1", merged["AutoPlay"]);
                Assert.Equal("0", merged["JudgmentBarVertical"]);

                // 두 번째로 켤 때는 덧붙일 것이 없습니다.
                string again = TextFileDecoder.DecodeWithName(after, out string againEncoding);
                Assert.False(CustomKeySettings.TryAppendMissingKeys(path, again, againEncoding, merged, out _));
                Assert.Equal(after.Length, new FileInfo(path).Length);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(TextFileDecoder.KoreanName, false)]
        [InlineData(TextFileDecoder.Utf16Name, false)]
        [InlineData(TextFileDecoder.Utf8Name, true)]
        public void Append_OnlyForUtf8_AndOnlyIfFileUnchangedSinceRead(string encodingName, bool changeFile)
        {
            string path = Path.Combine(Path.GetTempPath(), "grc2-r118-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, OldFileLf, new UTF8Encoding(false));
                var values = CustomKeySettings.ParseLines(OldFileLf, out _);
                if (changeFile)
                    File.WriteAllText(path, OldFileLf + "AutoPlay=0\n", new UTF8Encoding(false));
                long before = new FileInfo(path).Length;

                Assert.False(CustomKeySettings.TryAppendMissingKeys(path, OldFileLf, encodingName, values, out _));
                Assert.Equal(before, new FileInfo(path).Length);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Initialize_AppendsMissingKeys_ReloadDoesNot()
        {
            string source = TestSourceHelper.StripComments(File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "CustomKeySettings.cs")));
            Assert.Contains("LoadCore(filePath, out changedWhileReading, appendMissingKeys: true)", source);
            Assert.Contains("Load(_filePath, out bool changedWhileReading)", source);
        }
    }
}
