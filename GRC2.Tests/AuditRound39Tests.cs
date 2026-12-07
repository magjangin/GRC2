using System.IO;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>39차 감사(2026-12-07, v0.9.18): 게임 타입을 못 쓸 때의 대체 경로를 드러내고 좁히기(R25).</summary>
    public class AuditRound39Tests
    {
        static AuditRound39Tests()
        {
            TestAssemblyResolver.Ensure();
        }

        [Theory]
        [InlineData("BGM Audio", "music", true, true, 11)]
        [InlineData("Source", "track01", true, true, 6)]
        [InlineData("MusicPlayer", "track01", false, true, 7)]
        [InlineData("Source", "track01", false, true, 2)]
        [InlineData("UI Audio", "SE_click", true, true, 1)]
        [InlineData("UI", "SE_click", true, true, -4)]
        [InlineData(null, null, false, false, 0)]
        public void Score_RewardsPlayingAndBgmNames_PenalizesEffects(string name, string clip, bool playing, bool hasClip, int expected)
        {
            Assert.Equal(expected, BgaBgmSyncManager.ScoreAudioSourceCandidate(name, clip, playing, hasClip));
        }

        /// <summary>재생하지 않고 BGM다운 이름도 없는 소스는 BGM으로 고르지 않습니다(예전에는 0점짜리도 골랐음).</summary>
        [Fact]
        public void Choose_RejectsSilentUnnamedAndEffectSources()
        {
            var candidates = new[]
            {
                ("Source", "track01", false, true),
                ("UI", "SE_ok", true, true),
                ((string)null, (string)null, false, false),
            };

            Assert.Equal(-1, BgaBgmSyncManager.ChooseBgmCandidate(candidates));
        }

        /// <summary>BGM다운 이름이 재생 중인 이름 없는 소스보다 앞서고, 같은 점수면 앞의 것을 고릅니다.</summary>
        [Fact]
        public void Choose_PrefersHighestScore_FirstOnTie()
        {
            var candidates = new[]
            {
                ("Source", "track01", true, true),      // 6
                ("MusicPlayer", "track01", false, true), // 7
                ("BGM", "track02", false, true),         // 7 (뒤)
            };

            Assert.Equal(1, BgaBgmSyncManager.ChooseBgmCandidate(candidates));
            Assert.Equal(-1, BgaBgmSyncManager.ChooseBgmCandidate(null));
        }

        /// <summary>최소 점수는 "재생 중이거나 BGM다운 이름"을 뜻합니다(클립만 있는 2점은 넘지 못함).</summary>
        [Fact]
        public void MinScore_RequiresPlayingOrBgmName()
        {
            Assert.True(BgaBgmSyncManager.ScoreAudioSourceCandidate("x", "y", true, false) >= BgaBgmSyncManager.MinBgmCandidateScore);
            Assert.True(BgaBgmSyncManager.ScoreAudioSourceCandidate("BGM", "y", false, false) >= BgaBgmSyncManager.MinBgmCandidateScore);
            Assert.True(BgaBgmSyncManager.ScoreAudioSourceCandidate("x", "y", false, true) < BgaBgmSyncManager.MinBgmCandidateScore);
        }

        /// <summary>TextMeshPro 필드를 못 찾으면 조용히 넘어가지 않고 경고합니다.</summary>
        [Fact]
        public void FontFallback_WarnsWhenTmpFallbackFieldMissing()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core", "FontFallback.cs"));

            Assert.Contains("m_fallbackFontAssets 필드를 찾지 못했습니다", source);
            Assert.DoesNotContain("\"m_fallbackFontAssets\")?.SetValue", source);
        }

        [Fact]
        public void KnownIssues_DocumentsR25()
        {
            string doc = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));

            Assert.Contains("### R25.", doc);
        }
    }
}
