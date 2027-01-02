using System;
using System.IO;
using System.Reflection;
using GRC2.Core;
using GRC2.Injectors;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 152차 감사(풀코스 1회차): 미리듣기와 플레이의 오디오 형식 일치, 아트워크 콜백 예외 격리.
    /// 테스트 프로젝트는 UnityEngine을 직접 참조하지 않으므로 Unity 형식이 들어간 멤버는 리플렉션으로 부릅니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // ModLog.Warning이 업데이트 신호 기록(전역)을 건드림
    public class AudioTypeAndArtworkCallbacksTests
    {
        private static string ReadSource(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        [Fact]
        public void CustomBgmPlayer_UsesSameAudioTypeTableAsGameplay()
        {
            string source = ReadSource("GRC2", "Harmony", "CustomBgmPlayer.cs");
            Assert.DoesNotContain("GetAudioClip(fileUri, AudioType.UNKNOWN)", source, StringComparison.Ordinal);
            Assert.Contains("BgmLoader.GetAudioType(normalizedPath)", source, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(@"C:\a\song.MP3", "MPEG")]
        [InlineData(@"C:\a\song.Wav", "WAV")]
        [InlineData(@"C:\a\song.ogg", "OGGVORBIS")]
        [InlineData(@"C:\a\song.flac", "UNKNOWN")]
        [InlineData("", "UNKNOWN")]
        public void BgmLoader_GetAudioType_MapsExtensionsIgnoringCase(string path, string expected)
        {
            MethodInfo method = typeof(BgmLoader).GetMethod("GetAudioType", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(method);
            Assert.Equal(expected, method.Invoke(null, new object[] { path }).ToString());
        }

        [Fact]
        public void CustomAssetManager_InvokeArtworkCallback_SwallowsCallbackExceptions()
        {
            MethodInfo method = typeof(CustomAssetManager).GetMethod("InvokeArtworkCallback", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);

            // Action<Sprite>를 컴파일 시점에 쓰지 않고 만듭니다: 부르면 예외를 던지는 콜백.
            Type callbackType = method.GetParameters()[0].ParameterType;
            var thrower = typeof(AudioTypeAndArtworkCallbacksTests).GetMethod(nameof(ThrowingCallback), BindingFlags.NonPublic | BindingFlags.Static);
            Type spriteType = callbackType.GetGenericArguments()[0];
            Delegate callback = Delegate.CreateDelegate(callbackType, thrower.MakeGenericMethod(spriteType));

            _throwingCalls = 0;
            method.Invoke(null, new object[] { callback, null });   // 예외가 새어 나오면 TargetInvocationException으로 실패
            Assert.Equal(1, _throwingCalls);

            method.Invoke(null, new object[] { null, null });       // null 콜백도 조용히 넘어갑니다
        }

        private static int _throwingCalls;

        private static void ThrowingCallback<T>(T sprite)
        {
            _throwingCalls++;
            throw new InvalidOperationException("콜백 실패");
        }

        [Fact]
        public void CustomAssetManager_CacheHitPathUsesIsolatedCallback()
        {
            string source = ReadSource("GRC2", "Core", "CustomAssetManager.cs");
            Assert.DoesNotContain("onLoaded?.Invoke(", source, StringComparison.Ordinal);
            Assert.Contains("InvokeArtworkCallback(onLoaded, cachedSprite)", source, StringComparison.Ordinal);
        }
    }
}
