using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>24차 감사(2026-12-06, v0.9.3): 곡 종료 경고 구분(P41).</summary>
    public class BgmFadeWindowTests
    {
        /// <summary>BGM 길이 때문에 오디오 끝 안쪽으로 맞춘 평상시 경우는 "노트가 넘었다"로 보지 않습니다.</summary>
        [Fact]
        public void FadeWindow_ClampedByBgmOnly_DoesNotBlameLastNote()
        {
            // 120초 BGM(48kHz 5,760,000샘플), 오프셋 0, 마지막 노트 110초.
            var window = BgmFinishTimePolicy.CalculateFadeSamples(120f, 5760000, 110f, 0);

            Assert.True(window.ClampedToAudioLength);
            Assert.False(window.LastNoteBeyondAudio);
            Assert.Equal(5760000 - BgmFinishTimePolicy.SafetyMarginSamples, window.ScreenFadeEnd);
        }

        /// <summary>마지막 노트가 오디오 끝보다 늦으면 실제 문제로 알립니다(그 노트는 판정되지 못함).</summary>
        [Fact]
        public void FadeWindow_LastNoteAfterAudioEnd_IsReported()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(120f, 5760000, 121f, 0);

            Assert.True(window.ClampedToAudioLength);
            Assert.True(window.LastNoteBeyondAudio);
        }

        /// <summary>오디오 끝까지 여유가 있으면 둘 다 꺼져 있습니다.</summary>
        [Fact]
        public void FadeWindow_WithinAudio_NoFlags()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(100f, 5760000, 90f, 0);

            Assert.False(window.ClampedToAudioLength);
            Assert.False(window.LastNoteBeyondAudio);
            Assert.Equal(4800000, window.ScreenFadeEnd);
        }

        /// <summary>오디오 길이를 모르면(clipSamples=0) 보정·경고가 없습니다.</summary>
        [Fact]
        public void FadeWindow_UnknownClipLength_NoFlags()
        {
            var window = BgmFinishTimePolicy.CalculateFadeSamples(100f, 0, 130f, 0);

            Assert.False(window.ClampedToAudioLength);
            Assert.False(window.LastNoteBeyondAudio);
        }
    }
}
