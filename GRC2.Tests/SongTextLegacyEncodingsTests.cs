using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using GRC2.Helpers;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 105차 감사(2026-12-12, v0.9.84): 메모장 "ANSI"(CP949)·Shift-JIS로 저장한 곡 정보를 제대로 읽음(G2).
    /// 이 테스트는 게임의 Mono에서도 돕니다(<c>GameMonoRunTests.GameMono_PassesTheWholeTestSuite</c>). 그래서 시험용 바이트도
    /// <c>Encoding.GetEncoding</c>이 아니라 Windows 변환 함수로 만듭니다.
    /// </summary>
    public class SongTextLegacyEncodingsTests
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int WideCharToMultiByte(uint codePage, uint flags, string text, int length, [Out] byte[] bytes, int byteCount,
            IntPtr defaultChar, IntPtr usedDefaultChar);

        internal static byte[] Encode(int codePage, string text)
        {
            var buffer = new byte[text.Length * 4];
            int length = WideCharToMultiByte((uint)codePage, 0, text, text.Length, buffer, buffer.Length, IntPtr.Zero, IntPtr.Zero);
            Array.Resize(ref buffer, length);
            return buffer;
        }

        private static readonly string[] KoreanTexts =
        {
            "제목: 봄바람 피아노\r\n작곡가: 김철수\r\n캐릭터: 로로\r\n난이도: 3, 5, 7, 9",
            "Title: 킥\r\nArtist: 화영왕",
            "제목 = 별",
            "Title: 달빛 아래서 (Piano ver.)",
            "제목: 꿈을 꾸는 쀼\r\n// 주석도 한글",
            "제목: 한자 樂과 가나 さくら",
        };

        private static readonly string[] JapaneseTexts =
        {
            "Title: みむかわナイストライ\r\nArtist: 初音ミク",
            "曲名: 桜の季節\r\n作曲: 田中太郎",
            "Title: 表示ソフト",          // 2바이트째가 0x5C(\)인 글자들
            "Title: 夜",
            "#TITLE 蒼い空と白い雲\r\n#ARTIST ｱﾆｿﾝ 楽団の音楽\r\n#BPM 180",
        };

        [Fact]
        public void Korean_IsReadAsCp949()
        {
            foreach (string text in KoreanTexts)
            {
                Assert.Equal(text, TextFileDecoder.DecodeWithName(Encode(949, text), out string name));
                Assert.Equal(TextFileDecoder.KoreanName, name);
                Assert.True(TextFileDecoder.IsReadable(name));
            }
        }

        [Fact]
        public void Japanese_IsReadAsShiftJis()
        {
            foreach (string text in JapaneseTexts)
            {
                Assert.Equal(text, TextFileDecoder.DecodeWithName(Encode(932, text), out string name));
                Assert.Equal(TextFileDecoder.JapaneseName, name);
            }
        }

        /// <summary>UTF-8 파일은 예전과 똑같이 읽습니다.</summary>
        [Fact]
        public void Utf8_IsUnchanged()
        {
            foreach (string text in KoreanTexts.Concat(JapaneseTexts))
            {
                byte[] plain = Encoding.UTF8.GetBytes(text);
                Assert.Equal(text, TextFileDecoder.DecodeWithName(plain, out string name));
                Assert.Equal(TextFileDecoder.Utf8Name, name);
                Assert.Equal(text, TextFileDecoder.DecodeWithName(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(plain).ToArray(), out name));
                Assert.Equal(TextFileDecoder.Utf8Name, name);
            }
        }

        /// <summary>몇 바이트만 깨진 UTF-8을 CP949·Shift-JIS로 오인하면 멀쩡한 글자까지 모두 깨집니다. 깨진 자리만 �로 두고 나머지는 지킵니다.</summary>
        [Fact]
        public void DamagedUtf8_KeepsTheRest()
        {
            foreach (string text in KoreanTexts.Concat(JapaneseTexts))
            {
                string longer = text + "\r\n제작: 같은 파일의 나머지 줄 ナイストライ";
                byte[] plain = Encoding.UTF8.GetBytes(longer);
                foreach (int cut in new[] { 1, 2 })
                {
                    // 끝 글자가 잘린 파일(저장 도중 끊김)
                    string decoded = TextFileDecoder.DecodeWithName(plain.Take(plain.Length - cut).ToArray(), out string name);
                    Assert.Equal(TextFileDecoder.DamagedName, name);
                    Assert.False(TextFileDecoder.IsReadable(name));
                    Assert.StartsWith(longer.Substring(0, longer.Length - 1), decoded);
                }
            }
        }

        /// <summary>"킥"(C5 B1)처럼 CP949 바이트가 올바른 UTF-8이기도 한 음절이 섞여도 깨진 UTF-8로 오인하지 않습니다.</summary>
        [Fact]
        public void KoreanSyllablesThatLookLikeUtf8_AreStillKorean()
        {
            const string text = "Title: 킥킥 별";
            Assert.Equal(text, TextFileDecoder.DecodeWithName(Encode(949, text), out string name));
            Assert.Equal(TextFileDecoder.KoreanName, name);
        }

        /// <summary>무작위 완성형 한글 제목(2~8자)과 가나·상용한자 제목. 짧을수록 판별 근거가 적어 어렵습니다.</summary>
        [Fact]
        public void RandomTitles_AreDetected()
        {
            var random = new Random(105);
            int wrongKorean = 0, wrongJapanese = 0;
            string examples = "";
            var hiragana = Enumerable.Range(0x3042, 0x3093 - 0x3042).Select(c => (char)c).ToArray();
            const string kanji = "日本語音楽夜空花月星風雪春夏秋冬恋夢愛光影海山川東京大小中心人生世界時間永遠天使悪魔";
            for (int i = 0; i < 4000; i++)
            {
                int length = random.Next(2, 9);
                // KS X 1001 완성형 2,350자(B0A1~C8FE)의 바이트를 바로 만듭니다.
                var bytes = Encoding.ASCII.GetBytes("Title: ").ToList();
                for (int k = 0; k < length; k++)
                    bytes.AddRange(new[] { (byte)random.Next(0xB0, 0xC9), (byte)random.Next(0xA1, 0xFF) });
                string decoded = TextFileDecoder.DecodeWithName(bytes.ToArray(), out string name);
                // 모든 음절이 우연히 올바른 UTF-8인 파일은 바이트만으로 가를 수 없습니다.
                if (name != TextFileDecoder.Utf8Name && (name != TextFileDecoder.KoreanName || !Encode(949, decoded).SequenceEqual(bytes)))
                {
                    wrongKorean++;
                    examples += " / " + name + ":" + decoded;
                }

                var japanese = new StringBuilder("Title: ");
                for (int k = 0; k < length; k++)
                    japanese.Append(random.Next(3) == 0 ? kanji[random.Next(kanji.Length)] : hiragana[random.Next(hiragana.Length)]);
                if (TextFileDecoder.DecodeWithName(Encode(932, japanese.ToString()), out name) != japanese.ToString())
                {
                    wrongJapanese++;
                    examples += " / " + name + "≠" + japanese;
                }
            }
            Assert.True(wrongKorean + wrongJapanese == 0, $"잘못 읽은 제목: 한국어 {wrongKorean}, 일본어 {wrongJapanese} (각 4000개){examples}");
        }

        [Fact]
        public void BrokenBytes_AreReportedAsDamaged()
        {
            TextFileDecoder.DecodeWithName(new byte[] { 0x80, 0xFF }, out string name);
            Assert.Equal(TextFileDecoder.DamagedName, name);
        }

        /// <summary>실제 곡 폴더의 모든 txt·BMS는 UTF-8이고, 같은 글을 CP949·Shift-JIS로 저장해도 같은 글로 읽힙니다.</summary>
        [Fact]
        public void RealSongFiles_SurviveLegacyEncodings()
        {
            string hwa = Path.Combine(TestAssemblyResolver.GamePath, "hwa");
            if (!Directory.Exists(hwa))
                return;
            foreach (string file in Directory.GetFiles(hwa, "*.txt", SearchOption.AllDirectories))
            {
                string text = TextFileDecoder.DecodeWithName(File.ReadAllBytes(file), out string name).TrimStart('﻿');
                if (name != TextFileDecoder.Utf8Name)
                    continue;
                foreach (int codePage in new[] { 949, 932 })
                {
                    byte[] legacy = Encode(codePage, text);
                    if (legacy.Contains((byte)'?') != text.Contains('?') || legacy.All(b => b < 0x80))
                        continue; // 그 코드 페이지에 없는 글자가 있는 파일
                    Assert.Equal(text, TextFileDecoder.DecodeWithName(legacy, out name));
                }
            }
        }

        /// <summary>편집기가 쓰기로 열어 둔 채보·곡 정보도 읽습니다. 전에는 "다른 프로세스에서 사용 중"으로 노트를 모두 버렸습니다.</summary>
        [Fact]
        public void SongFiles_AreReadWhileAnotherProgramKeepsThemOpen()
        {
            string folder = Path.Combine(Path.GetTempPath(), "grc2-open-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string bms = Path.Combine(folder, "a.bms"), info = Path.Combine(folder, "info.txt");
                File.WriteAllText(bms, "#BPM 120\r\n#WAV01 tap.wav\r\n#00111:01\r\n");
                File.WriteAllText(info, "제목: 봄바람 피아노\r\n");
                int expected = BmsParser.ParseBmsFile(bms, false).Count;
                Assert.Equal(1, expected);
                using (new FileStream(bms, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                using (new FileStream(info, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    Assert.Equal(expected, BmsParser.ParseBmsFile(bms, false).Count);
                    Assert.Equal("봄바람 피아노", SongInfoParser.ParseTxtFile(info).Title);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>info.txt 전체 경로: CP949로 저장한 파일의 제목·작곡가·난이도가 UTF-8일 때와 같습니다.</summary>
        [Fact]
        public void SongInfo_FromAnsiFile_MatchesUtf8File()
        {
            const string text = "제목: 봄바람 피아노\r\n아티스트: 화영왕\r\n작곡가: 김철수\r\n";
            string folder = Path.Combine(Path.GetTempPath(), "grc2-ansi-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string utf8 = Path.Combine(folder, "utf8.txt"), ansi = Path.Combine(folder, "ansi.txt");
                File.WriteAllBytes(utf8, Encoding.UTF8.GetBytes(text));
                File.WriteAllBytes(ansi, Encode(949, text));
                var expected = SongInfoParser.ParseTxtFile(utf8);
                var actual = SongInfoParser.ParseTxtFile(ansi);
                Assert.Equal("봄바람 피아노", actual.Title);
                Assert.Equal(expected.Artist, actual.Artist);
                Assert.Equal(expected.Composer, actual.Composer);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
