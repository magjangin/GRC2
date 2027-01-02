using System;
using System.Reflection;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 121차 감사(2026-12-12, v0.9.100): 아티스트 첫 곡을 같은 값으로 두 번 등록·두 번 찾던 것(알려진_문제 H10 남은 항목)을 키 하나로 줄였습니다.
    /// 예전과 같은 표기에서 같은 곡을 찾는지 고정합니다. 테스트 프로젝트는 게임 형식을 컴파일 때 참조하지 않아 리플렉션으로 부릅니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // AlbumManager 정적 상태를 바꿈: 병렬로 돌면 서로의 등록을 지움(125차)
    public class ArtistFirstSongKeyTests : IDisposable
    {
        private static readonly Type MusicIdType = Assembly.Load("Assembly-CSharp").GetType("IntiCreates.soRythmGameMusicDataMap+MusicID", true);

        public ArtistFirstSongKeyTests() => AlbumManager.ClearArtistFirstSongsForTests();

        public void Dispose() => AlbumManager.ClearArtistFirstSongsForTests();

        private static void Register(string artist, int musicId, string title) =>
            typeof(AlbumManager).GetMethod("RegisterArtistFirstSong").Invoke(null, new[] { artist, Enum.ToObject(MusicIdType, musicId), title });

        private static (int MusicId, string Title)? Find(string artist)
        {
            object boxed = typeof(AlbumManager).GetMethod("GetArtistFirstSong").Invoke(null, new object[] { artist });
            if (boxed == null)
                return null;
            var type = boxed.GetType();
            return (Convert.ToInt32(type.GetField("Item1").GetValue(boxed)), (string)type.GetField("Item2").GetValue(boxed));
        }

        [Theory]
        [InlineData("Luxair")]
        [InlineData("luxair")]
        [InlineData("  Luxair ")]
        [InlineData("룩시아")]
        [InlineData("ルクシア")]
        public void GameEnumName_IsFoundByAnySpellingTheOldLookupAccepted(string spelling)
        {
            Register("Luxair", 7, "첫 곡");
            Assert.Equal((7, "첫 곡"), Find(spelling));
        }

        [Fact]
        public void OneKeyPerArtist_AndUnknownArtistStillWorks()
        {
            Register("Luxair", 7, "a");
            Register("Morpho", 3, "b");
            Register("NewCharacter", 50, "c");   // 별칭 표에 없는 새 캐릭터(게임 업데이트)도 enum 이름 그대로 찾습니다.
            Assert.Equal(3, AlbumManager.ArtistFirstSongCount);
            Assert.Equal((50, "c"), Find("newcharacter"));
            Assert.Null(Find("모르는 아티스트"));
            Assert.Null(Find("   "));
        }
    }
}
