using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 131차 감사(2026-12-16, v0.10.0): 패치 번호 50 이상 시 마이너 버전 승급 규칙 고정 및 상수 BPM 고속 경로 검증.
    /// </summary>
    public class ReleaseVersionPolicyTests
    {
        private static string ReadRepo(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            string path = root;
            for (int i = 0; i < parts.Length; i++)
                path = Path.Combine(path, parts[i]);
            return File.ReadAllText(path);
        }

        [Fact]
        public void ModVersion_PatchNumber_IsBelow50()
        {
            string asmInfo = ReadRepo("GRC2", "Properties", "AssemblyInfo.cs");
            var match = Regex.Match(asmInfo, "\"GUNVOLT RECORDS Cychronicle\", \"([0-9]+)\\.([0-9]+)\\.([0-9]+)\"");
            Assert.True(match.Success, "AssemblyInfo.cs에서 MelonInfo 버전을 찾지 못했습니다.");

            int patch = int.Parse(match.Groups[3].Value);
            Assert.True(patch < 50, $"패치 번호({patch})가 50 이상입니다. 마이너 버전을 올리세요.");
        }

        [Fact]
        public void ReleaseScript_EnforcesPatchUnder50Rule()
        {
            string script = ReadRepo("tools", "release.ps1");
            Assert.Contains("Build -ge 50", script);
        }

        [Fact]
        public void BpmTimeline_ConstantFastPath_MatchesTickFormula()
        {
            float baseFreq = 60f / 150f; // 150 BPM
            var sameOnly = new List<BpmChange> { new BpmChange { Tick = 1f, Bpm = 150f, Freq = baseFreq } };
            var timeline = new BpmTimeline(baseFreq, sameOnly);
            Assert.False(timeline.HasVariableBpm);

            // 150 BPM에서 1마디(tick=1.0)는 240/150 = 1.6초
            Assert.Equal(0f, timeline.ToSeconds(0f), 5);
            Assert.Equal(1.6f, timeline.ToSeconds(1f), 5);
            Assert.Equal(4.0f, timeline.ToSeconds(2.5f), 5);
        }
    }
}
