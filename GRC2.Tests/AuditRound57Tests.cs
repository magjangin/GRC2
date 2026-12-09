using System;
using System.IO;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 57차 감사(2026-12-09, v0.9.36): 사용자 설정 파일(<c>savecustomkey/config.txt</c>) 읽기(R33).
    /// 저장 도중에 읽은 반쪽 파일을 반영하지 않고, 오타 난 키에 가까운 키를 알려 줍니다.
    /// </summary>
    public class AuditRound57Tests : IDisposable
    {
        private readonly string _temp;

        static AuditRound57Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound57Tests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r57-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); } catch { }
        }

        [Theory]
        [InlineData("AutoPaly", "AutoPlay")]
        [InlineData("auto_play", "AutoPlay")]
        [InlineData("Auto Play", "AutoPlay")]
        [InlineData("AUTO-PLAY", "AutoPlay")]
        [InlineData("NoteSwaySped", "NoteSwaySpeed")]
        [InlineData("BlockSaves", "BlockSave")]
        [InlineData("JudgementBarLeft", "JudgmentBarLeft")]
        [InlineData("NoteSpeedChaosMn", "NoteSpeedChaosMin")]
        [InlineData("VerbseLog", "VerboseLog")]
        [InlineData("Banana", null)]
        [InlineData("VerboseLogging", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void SuggestKnownKey_FindsClosestKeyWithinTwoEdits(string unknown, string expected)
        {
            Assert.Equal(expected, CustomKeySettings.SuggestKnownKey(unknown));
        }

        [Fact]
        public void SuggestKnownKey_EveryKnownKeySuggestsItself()
        {
            foreach (var key in CustomKeySettings.KnownKeyOrder)
            {
                Assert.Equal(key, CustomKeySettings.SuggestKnownKey(key));
                Assert.Equal(key, CustomKeySettings.SuggestKnownKey(key.ToLowerInvariant()));
            }
        }

        [Fact]
        public void TryReadStable_SameWriteTime_ReturnsBytes()
        {
            string path = Path.Combine(_temp, "config.txt");
            File.WriteAllText(path, "AutoPlay=1");
            var t = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);

            Assert.True(CustomKeySettings.TryReadStable(path, _ => t, out byte[] bytes));
            Assert.Equal(10, bytes.Length);
        }

        [Fact]
        public void TryReadStable_WriteTimeChangesDuringRead_RejectsBytes()
        {
            string path = Path.Combine(_temp, "config.txt");
            File.WriteAllText(path, "AutoPlay=1");
            var t = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
            int calls = 0;

            Assert.False(CustomKeySettings.TryReadStable(path, _ => t.AddTicks(calls++), out byte[] bytes));
            Assert.Null(bytes);
            Assert.Equal(2, calls);
        }

        [Fact]
        public void TryReadStable_UnknownWriteTime_TrustsTheRead()
        {
            string path = Path.Combine(_temp, "config.txt");
            File.WriteAllText(path, "AutoPlay=1");
            int calls = 0;

            Assert.True(CustomKeySettings.TryReadStable(path, _ => calls++ == 0 ? DateTime.MinValue : DateTime.UtcNow, out byte[] bytes));
            Assert.NotNull(bytes);
        }

        [Fact]
        public void TryReadStable_MissingFile_Throws()
        {
            string path = Path.Combine(_temp, "none.txt");
            Assert.Throws<FileNotFoundException>(() => CustomKeySettings.TryReadStable(path, _ => DateTime.MinValue, out _));
        }

        [Fact]
        public void ReloadAndInitialize_DoNotApplyHalfWrittenFile()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "CustomKeySettings.cs"));
            Assert.Contains("if (!Load(_filePath, out bool changedWhileReading))", source);
            Assert.Contains("_loadedWriteTimeUtc = changedWhileReading ? DateTime.MinValue : GetWriteTimeUtcOrDefault(filePath);", source);
            Assert.Contains("TryReadStable(filePath, GetWriteTimeUtcOrDefault, out byte[] bytes)", source);
            Assert.DoesNotContain("File.ReadAllBytes(filePath), out bool isValidUtf8", source);
        }

        [Fact]
        public void KnownIssues_DocumentsR33()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R33.", text);
            Assert.Contains("CustomKeySettings.TryReadStable", text);
        }
    }
}
