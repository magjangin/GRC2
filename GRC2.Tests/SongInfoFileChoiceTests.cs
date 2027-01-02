using System;
using System.IO;
using System.Linq;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 106차 감사(2026-12-12, v0.9.85): txt가 여러 개면 info.txt를 곡 정보로 씀(G3), 곡 정보 파서 무작위 시험.
    /// </summary>
    public class SongInfoFileChoiceTests
    {
        private static string ChosenText(params string[] names) =>
            Path.GetFileName(AlbumManager.ScanAlbumFolder(Path.Combine(Path.GetTempPath(), "grc2-no-such-song"), names).TxtFile);

        [Theory]
        [InlineData("credits.txt|info.txt|readme.txt", "info.txt")]
        [InlineData("info.txt|comment.txt", "info.txt")]          // 열거 순서와 무관
        [InlineData("a.txt|INFO.TXT", "INFO.TXT")]
        [InlineData("readme.txt|곡정보.txt", "readme.txt")]       // info.txt가 없으면 예전처럼 이름순 첫 파일
        [InlineData("info2.txt|b.txt", "b.txt")]
        [InlineData("only.txt", "only.txt")]
        public void InfoTxt_WinsOverOtherTextFiles(string names, string expected)
        {
            Assert.Equal(expected, ChosenText(names.Split('|')));
            Assert.Equal(expected, ChosenText(names.Split('|').Reverse().ToArray()));
        }

        /// <summary>
        /// 짝이 안 맞는 서로게이트가 있는 줄도, 그 뒤의 줄도 읽힙니다. .NET Framework의 <c>Normalize</c>만 예외를 던지고 게임의 Mono는 던지지 않아
        /// 게임에서 드러난 적은 없지만, 테스트와 게임이 같은 결과를 내야 다른 시험을 믿을 수 있습니다.
        /// </summary>
        [Fact]
        public void InvalidCharacter_DoesNotDropTheSongInfo()
        {
            var info = SongInfoParser.ParseText("제목: 깨진\ud800글자\n작곡가: 홍길동\nexpert: 12");
            Assert.StartsWith("깨진", info.Title);
            Assert.EndsWith("글자", info.Title);
            Assert.Equal("홍길동", info.Composer);
            Assert.Equal(12, info.DifficultyNumbers["expert"]);
        }

        /// <summary>같은 <c>info.txt</c>를 다른 리듬게임 모드에 넣어도 읽히도록 키 이름을 맞췄습니다(2027-01-01).</summary>
        [Theory]
        [InlineData("曲名 : A", "曲師 : B", "難易度 : hard")]
        [InlineData("标题＝A", "艺术家＝B", "难度＝hard")]
        [InlineData("標題：A", "藝術家：B", "難度：hard")]
        [InlineData("タイトル=A", "アーティスト=B", "レベル=hard")]
        public void KeysOfOtherMods_AreRead(string title, string artist, string difficulty)
        {
            var info = SongInfoParser.ParseText(title + "\n" + artist + "\n" + difficulty);
            Assert.Equal("A", info.Title);
            Assert.Equal("B", info.Artist);
            Assert.Equal(new[] { "hard" }, info.Difficulties);
        }

        [Fact]
        public void Compose_JoinsDecomposedHangul()
        {
            Assert.Equal("한글", TextFileDecoder.Compose("한글"));
            Assert.Null(TextFileDecoder.Compose(null));
            Assert.Equal("\udc00", TextFileDecoder.Compose("\udc00"));
        }

        /// <summary>무작위 글자로 만든 곡 정보를 읽어도 예외가 나지 않습니다(제어 문자·서로게이트·구분자 포함).</summary>
        [Fact]
        public void RandomText_NeverThrows()
        {
            var random = new Random(106);
            string[] keys = { "제목", "title", "아티스트", "작사", "cd title", "원작 게임", "난이도", "캐릭터", "easy", "expert", "#title", "" };
            const string special = " :=：,，|;/\\#\t\r\n\0﻿￾￿";
            for (int i = 0; i < 3000; i++)
            {
                var text = new System.Text.StringBuilder();
                for (int line = random.Next(1, 6); line > 0; line--)
                {
                    text.Append(keys[random.Next(keys.Length)]);
                    for (int c = random.Next(0, 20); c > 0; c--)
                        text.Append(random.Next(3) == 0 ? special[random.Next(special.Length)] : (char)random.Next(0x20, 0x10000));
                    text.Append('\n');
                }
                Assert.NotNull(SongInfoParser.ParseText(text.ToString()));
            }
        }
    }
}
