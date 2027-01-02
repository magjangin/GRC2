using System.IO;
using System.Text.RegularExpressions;
using GRC2.Harmony;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 116차 감사(2026-12-12, v0.9.95): 커스텀 곡 미리듣기가 게임의 믹서 그룹을 건너뛰어 마스터·BGM 옵션 음량을 따르지 않던 것(알려진_문제 D3).
    /// 게임은 미리듣기를 <c>sSoundManager2D.requestLoopPlay(clip, MixerGroupID.BGM_SUB)</c>로 틀고 음량은 <c>SoundGroupGetter</c>가 믹서에 적용합니다
    /// (마스터 기본 0.23). 소리는 게임에서만 들을 수 있어, 여기서는 연결이 빠지지 않았는지만 고정합니다.
    /// </summary>
    public class BgmPreviewMixerGroupTests
    {
        private static string ModSource(string relative) =>
            TestSourceHelper.StripComments(File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", relative)));

        private static string MethodBody(string source, string signature)
        {
            int start = source.IndexOf(signature, System.StringComparison.Ordinal);
            Assert.True(start >= 0, "메서드를 찾지 못했습니다: " + signature);
            int open = source.IndexOf('{', start);
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0)
                    return source.Substring(open, i - open + 1);
            }
            return source.Substring(open);
        }

        [Fact]
        public void CustomPreview_PlaysThroughOriginalPreviewMixerGroup()
        {
            string play = MethodBody(ModSource(Path.Combine("Harmony", "CustomBgmPlayer.cs")), "private static void PlayClip(");
            int assign = play.IndexOf("outputAudioMixerGroup = mixerGroup", System.StringComparison.Ordinal);
            int start = play.IndexOf(".Play()", System.StringComparison.Ordinal);
            Assert.True(play.Contains("PreviewAudioManager.LastPreviewMixerGroup"), "커스텀 미리듣기가 원본 미리듣기의 믹서 그룹을 쓰지 않습니다.");
            Assert.True(assign >= 0 && assign < start, "믹서 그룹은 재생을 시작하기 전에 정해야 합니다.");
        }

        [Fact]
        public void StopPreview_RemembersMixerGroupBeforeMuting()
        {
            string stop = MethodBody(ModSource(Path.Combine("Harmony", "PreviewAudioManager.cs")), "public static void StopPreviewAndAmbient(");
            int remember = stop.IndexOf("RememberMixerGroup(preview)", System.StringComparison.Ordinal);
            int mute = stop.IndexOf("MuteSource(preview)", System.StringComparison.Ordinal);
            Assert.True(remember >= 0 && remember < mute, "원본 미리듣기의 믹서 그룹을 음소거 전에 기억해야 합니다.");
        }

        [Fact]
        public void KnownIssues_D3_RecordsMixerGroupFix()
        {
            string doc = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Matches(new Regex("### D3\\.[^\\n]*\\n[\\s\\S]*?BGM_SUB"), doc);
        }
    }
}
