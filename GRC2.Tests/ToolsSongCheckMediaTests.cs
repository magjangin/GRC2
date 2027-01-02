using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Tools;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>114차 감사(2026-12-12, v0.9.93): 곡 점검이 BGM 길이와 BGA 코덱도 봄(T3).</summary>
    public class ToolsSongCheckMediaTests : IDisposable
    {
        private readonly string _game = Path.Combine(Path.GetTempPath(), "grc2-r114-" + Guid.NewGuid().ToString("N"));

        public ToolsSongCheckMediaTests()
        {
            Directory.CreateDirectory(_game);
        }

        public void Dispose()
        {
            try { Directory.Delete(_game, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string Write(string name, byte[] bytes)
        {
            string path = Path.Combine(_game, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
            return path;
        }

        // ---- 시험용 파일 ----

        private static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
        private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

        private static byte[] Big(long value, int count) =>
            Enumerable.Range(0, count).Select(i => (byte)(value >> (8 * (count - 1 - i)))).ToArray();

        private static byte[] Box(string type, params byte[][] content)
        {
            byte[] body = Join(content);
            return Join(Big(body.Length + 8, 4), Ascii(type), body);
        }

        private static byte[] Track(string mediaHeader, string codec, byte[] config) =>
            Box("trak", Box("tkhd", new byte[84]), Box("mdia", Box("mdhd", new byte[24]), Box("minf", Box(mediaHeader, new byte[12]),
                Box("stbl", Box("stsd", new byte[4], Big(1, 4), Box(codec, new byte[78], config)), Box("stts", new byte[8])))));

        /// <summary>소리 트랙 뒤에 영상 트랙이 있는 mp4. 영상 데이터(mdat)는 64비트 크기로 적습니다.</summary>
        private static byte[] Mp4(string codec, byte profile = 100) => Join(
            Box("ftyp", Ascii("isom"), new byte[8]),
            Join(Big(1, 4), Ascii("mdat"), Big(16 + 50, 8), new byte[50]),
            Box("moov", Box("mvhd", new byte[100]), Track("smhd", "mp4a", new byte[0]), Track("vmhd", codec, Box("avcC", new byte[] { 1, profile, 0, 31 }))));

        private static byte[] OggPage(long samples, byte[] body) =>
            Join(Ascii("OggS"), new byte[2], BitConverter.GetBytes(samples), new byte[12], new byte[] { 1, (byte)body.Length }, body);

        private static byte[] Ogg(int rate, long samples) => Join(
            OggPage(0, Join(new byte[] { 1 }, Ascii("vorbis"), new byte[4], new byte[] { 2 }, BitConverter.GetBytes(rate), new byte[14])),
            OggPage(samples / 2, new byte[200]), OggPage(samples, new byte[100]),
            OggPage(-1, new byte[10]));   // 끝난 패킷이 없는 페이지는 위치가 -1

        private static byte[] Wav(int rate, int dataBytes) => Join(
            Ascii("RIFF"), new byte[4], Ascii("WAVE"), Ascii("LIST"), BitConverter.GetBytes(5), new byte[6],   // 홀수 길이 청크 뒤에는 채움 1바이트
            Ascii("fmt "), BitConverter.GetBytes(16), BitConverter.GetBytes((short)1), BitConverter.GetBytes((short)2), BitConverter.GetBytes(rate),
            BitConverter.GetBytes(rate * 4), BitConverter.GetBytes((short)4), BitConverter.GetBytes((short)16),
            Ascii("data"), BitConverter.GetBytes(dataBytes), new byte[dataBytes]);

        // ---- 시험 ----

        [Theory]
        [InlineData("avc1", 100, "avc1")]
        [InlineData("avc1", 66, "avc1")]
        [InlineData("avc1", 110, "avc1/110")]   // 10비트
        [InlineData("avc3", 244, "avc3/244")]   // 4:4:4
        [InlineData("hvc1", 100, "hvc1")]
        [InlineData("av01", 100, "av01")]
        public void VideoCodec_ReadsTheVideoTrack(string codec, byte profile, string expected)
        {
            Assert.Equal(expected, MediaInfo.VideoCodec(Write("v.mp4", Mp4(codec, profile))));
        }

        [Fact]
        public void AudioSeconds_ReadsOggAndWav()
        {
            Assert.Equal(61.5, MediaInfo.AudioSeconds(Write("a.ogg", Ogg(48000, (long)(61.5 * 48000)))), 6);
            Assert.Equal(0.25, MediaInfo.AudioSeconds(Write("a.wav", Wav(48000, 48000))), 6);
            Assert.Equal(0, MediaInfo.AudioSeconds(Write("a.mp3", Ogg(48000, 48000))));
            Assert.Equal(0, MediaInfo.AudioSeconds(Path.Combine(_game, "none.ogg")));
        }

        /// <summary>잘리거나 바이트가 바뀐 파일에서도 던지거나 멈추지 않습니다.</summary>
        [Fact]
        public void DamagedFiles_AreUnknownNotErrors()
        {
            var random = new Random(114);
            string path = Path.Combine(_game, "d");
            foreach (var (extension, original) in new[] { (".mp4", Mp4("avc1")), (".ogg", Ogg(48000, 480000)), (".wav", Wav(48000, 400)) })
            {
                for (int i = 0; i < 400; i++)
                {
                    byte[] bytes = original.Take(i % 2 == 0 ? original.Length : random.Next(original.Length)).ToArray();
                    for (int k = 0; k < 4 && bytes.Length > 0; k++)
                        bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                    File.WriteAllBytes(path + extension, bytes);
                    Assert.NotNull(MediaInfo.VideoCodec(path + extension));
                    Assert.True(MediaInfo.AudioSeconds(path + extension) >= 0);
                }
            }
        }

        [Fact]
        public void CheckSongs_NotesShortBgmAndUnsupportedVideo()
        {
            void Song(string name, double bgmSeconds, byte[] video)
            {
                Write($"hwa/{name}/a.bms", Ascii("#BPM 120\r\n#00311:01"));   // 노트 하나, 6초
                Write($"hwa/{name}/music.ogg", Ogg(48000, (long)(bgmSeconds * 48000)));
                Write($"hwa/{name}/v.mp4", video);
            }
            Song("Good", 7.5, Mp4("avc1"));
            Song("Bad", 5, Mp4("hev1"));
            Song("Cut", 7, Mp4("avc1").Take(90).ToArray());
            Song("TenBit", 7, Mp4("avc1", 110));

            string Quote(string s) => "'" + s.Replace("'", "''") + "'";
            var result = CompatibilityReportFileTests.RunScript(Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1"),
                $"-GamePath {Quote(_game)} -ModDll {Quote(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.dll"))} -LibraryPath {Quote(TestAssemblyResolver.GamePath)}");
            string[] lines = result.Output.Replace("\r\n", "\n").Split('\n');
            string[] Notes(string song) => lines.SkipWhile(l => !l.StartsWith($"[정상] {song}:", StringComparison.Ordinal)).Skip(1)
                .TakeWhile(l => l.StartsWith("       ", StringComparison.Ordinal)).ToArray();

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("[정상] Good: BMS a.bms 노트 1개(마지막 0:06), BGM music.ogg 48000Hz 0:07, BGA v.mp4", lines);
            Assert.Empty(Notes("Good"));
            Assert.Contains(Notes("Bad"), l => l.Contains("마지막 노트(0:06)가 BGM 끝(0:05)보다 늦습니다"));
            Assert.Contains(Notes("Bad"), l => l.Contains("H.265(HEVC)입니다"));
            Assert.Contains("영상 정보를 읽지 못함", Assert.Single(Notes("Cut")));
            Assert.Contains("10비트 또는 4:2:2·4:4:4", Assert.Single(Notes("TenBit")));
        }
    }
}
