using System.Collections.Generic;
using System.IO;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 138차 감사(2026-12-16, v0.10.7): CustomKeySettings 불리언 사전 조회 및 설정 덧붙이기 원자적 쓰기 검증.
    /// </summary>
    public class SettingsBooleansTests
    {
        [Fact]
        public void ParseBool_DictionaryLookup_MatchesAllTrueAndFalseKeywordsCaseInsensitively()
        {
            string[] trues = { "1", "１", "TRUE", "True", "트루", "참", "켜기", "켜짐", "활성화", "ON", "Enable", "ENABLED", "Y", "Yes" };
            string[] falses = { "0", "０", "FALSE", "False", "폴스", "거짓", "비활성화", "끄기", "꺼짐", "OFF", "Disable", "DISABLED", "N", "No" };

            foreach (var raw in trues)
                Assert.True(CustomKeySettings.ParseBool(raw, false), raw);
            foreach (var raw in falses)
                Assert.False(CustomKeySettings.ParseBool(raw, true), raw);
        }

        [Fact]
        public void ParseBool_UnknownOrEmpty_ReturnsFallback()
        {
            Assert.True(CustomKeySettings.ParseBool("", true));
            Assert.False(CustomKeySettings.ParseBool("   ", false));
            Assert.True(CustomKeySettings.ParseBool("maybe", true));
            Assert.False(CustomKeySettings.ParseBool("maybe", false));
        }

        [Fact]
        public void TryAppendMissingKeys_AtomicWrite_PreservesExistingContentAndLeavesNoTempFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "grc2-audit138-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.txt");
                string existing = "AutoPlay=1\n";
                File.WriteAllText(path, existing, new UTF8Encoding(false));
                var values = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase) { ["AutoPlay"] = "1" };

                bool ok = CustomKeySettings.TryAppendMissingKeys(path, existing, TextFileDecoder.Utf8Name, values, out var appended);
                Assert.True(ok);
                Assert.NotNull(appended);
                Assert.True(appended.Count > 0);
                Assert.False(File.Exists(path + AtomicFile.TempSuffix));

                string finalContent = File.ReadAllText(path, Encoding.UTF8);
                Assert.StartsWith("AutoPlay=1\n", finalContent);
                Assert.Contains("VerboseLog=", finalContent);
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void TryAppendMissingKeys_NonUtf8Encoding_SkipsWrite()
        {
            var values = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase) { ["AutoPlay"] = "1" };
            bool ok = CustomKeySettings.TryAppendMissingKeys("nonexistent.txt", "AutoPlay=1\n", "CP949", values, out var appended);
            Assert.False(ok);
            Assert.Null(appended);
        }
    }
}
