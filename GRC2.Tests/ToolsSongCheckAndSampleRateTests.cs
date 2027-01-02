using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 45차 감사(2026-12-07, v0.9.24): 곡 폴더를 게임 없이 점검(T1)하고, 샘플레이트가 맞지 않는 BGM을 플레이 화면에도 알림(B1b).
    /// 44.1kHz BGM이나 ANSI로 저장한 info.txt는 지금까지 로그(또는 플레이해 보고 나서)로만 알 수 있었습니다.
    /// <c>tools/check_songs.ps1</c>은 모드와 같은 규칙으로 파일을 고르고 머리만 읽어 샘플레이트를 봅니다.
    /// </summary>
    public class ToolsSongCheckAndSampleRateTests : IDisposable
    {
        private readonly string _temp;
        private readonly string _game;
        private readonly string _hwa;
        private static readonly string Script = Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "check_songs.ps1");

        static ToolsSongCheckAndSampleRateTests()
        {
            TestAssemblyResolver.Ensure();
        }

        public ToolsSongCheckAndSampleRateTests()
        {
            _temp = Path.Combine(Path.GetTempPath(), "grc2-r45-" + Guid.NewGuid().ToString("N"));
            _game = Path.Combine(_temp, "Game");
            _hwa = Path.Combine(_game, "hwa");
            Directory.CreateDirectory(_hwa);
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // ---- 오디오 머리만 있는 가짜 파일(스크립트는 머리만 읽음) ----

        private static byte[] OggHead(int rate)
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("OggS"));
            bytes.AddRange(new byte[24]);                         // 페이지 머리 나머지(스크립트는 보지 않음)
            bytes.Add(0x01);
            bytes.AddRange(Encoding.ASCII.GetBytes("vorbis"));
            bytes.AddRange(BitConverter.GetBytes(0));             // 버전
            bytes.Add(2);                                         // 채널
            bytes.AddRange(BitConverter.GetBytes(rate));
            bytes.AddRange(new byte[16]);
            return bytes.ToArray();
        }

        private static byte[] WavHead(int rate)
        {
            var bytes = new List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            bytes.AddRange(BitConverter.GetBytes(36));
            bytes.AddRange(Encoding.ASCII.GetBytes("WAVEfmt "));
            bytes.AddRange(BitConverter.GetBytes(16));
            bytes.AddRange(BitConverter.GetBytes((short)1));      // PCM
            bytes.AddRange(BitConverter.GetBytes((short)2));      // 채널
            bytes.AddRange(BitConverter.GetBytes(rate));
            bytes.AddRange(new byte[8]);
            return bytes.ToArray();
        }

        /// <summary>ID3v2 태그(크기 300바이트) 뒤 MPEG 프레임 머리. mpeg1 = 0xFB(MPEG1 Layer3), 0xF3 = MPEG2. rateIndex 0/1/2.</summary>
        private static byte[] Mp3Head(byte versionByte, int rateIndex)
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("ID3"));
            bytes.AddRange(new byte[] { 3, 0, 0, 0, 0, 0x02, 0x2C });   // 크기 = 2*128 + 44 = 300(synchsafe)
            bytes.AddRange(Enumerable.Repeat((byte)0xFF, 300));          // 태그 안의 0xFF는 프레임으로 읽으면 안 됨
            bytes.Add(0xFF);
            bytes.Add(versionByte);
            bytes.Add((byte)(0x90 | (rateIndex << 2)));
            bytes.Add(0x00);
            bytes.AddRange(new byte[64]);
            return bytes.ToArray();
        }

        private string Song(string name, params (string File, byte[] Bytes)[] files)
        {
            string dir = Path.Combine(_hwa, name);
            Directory.CreateDirectory(dir);
            foreach (var (file, bytes) in files)
                File.WriteAllBytes(Path.Combine(dir, file), bytes);
            return dir;
        }

        private static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

        private (int ExitCode, string Output) Run() =>
            CompatibilityReportFileTests.RunScript(Script, "-GamePath '" + _game.Replace("'", "''") + "'");

        [Fact]
        public void CheckSongs_AllGood_ExitsZeroAndShowsChosenFiles()
        {
            Song("A", ("hwa2.bms", Utf8("#TITLE a")), ("music.ogg", OggHead(48000)), ("video.mp4", new byte[4]),
                ("Thumbnail.png", new byte[4]), ("info.txt", Utf8("제목: 한글 곡\n")));
            Song("B", ("chart.bme", Utf8("#TITLE b")), ("bgm.wav", WavHead(48000)));
            Song("C", ("c.bms", Utf8("#TITLE c")), ("song.mp3", Mp3Head(0xFB, 1)));

            var result = Run();

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("[정상] A: BMS hwa2.bms, BGM music.ogg 48000Hz, BGA video.mp4, 이미지 Thumbnail.png, 정보 info.txt", result.Output);
            Assert.Contains("[정상] B: BMS chart.bme, BGM bgm.wav 48000Hz", result.Output);
            Assert.Contains("[정상] C: BMS c.bms, BGM song.mp3 48000Hz", result.Output);
            Assert.Contains("곡 3개, 문제 0건", result.Output);
        }

        [Fact]
        public void CheckSongs_FlagsWrongSampleRateAndAnsiInfo()
        {
            Song("Slow", ("hwa2.bms", Utf8("#TITLE s")), ("music.ogg", OggHead(44100)));
            Song("Fast", ("hwa2.bms", Utf8("#TITLE f")), ("bgm.wav", WavHead(96000)));
            Song("Mpeg2", ("hwa2.bms", Utf8("#TITLE m")), ("song.mp3", Mp3Head(0xF3, 0)));   // MPEG2 22050Hz
            Song("Ansi", ("hwa2.bms", Utf8("#TITLE x")), ("music.ogg", OggHead(48000)),
                ("info.txt", new byte[] { 0xC7, 0xD1, 0xB1, 0xDB, 0x0D, 0x0A }));           // CP949 "한글"

            var result = Run();

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("[문제] Slow:", result.Output);
            Assert.Contains("music.ogg이(가) 44100Hz - 노트가 약 " + Pct(44100) + "% 늦게", result.Output);
            Assert.Contains("bgm.wav이(가) 96000Hz - 노트가 약 " + Pct(96000) + "% 일찍", result.Output);
            Assert.Contains("song.mp3이(가) 22050Hz - 노트가 약 " + Pct(22050) + "% 늦게", result.Output);
            // 105차부터 모드가 CP949를 읽습니다. 문제가 아니라 참고로, 모드가 읽은 첫 줄을 보여 줍니다.
            Assert.Contains("[정상] Ansi:", result.Output);
            Assert.Contains("info.txt은(는) UTF-8이 아니라 CP949로 읽습니다(첫 줄: 한글)", result.Output);
            Assert.Contains("곡 4개, 문제 3건", result.Output);
        }

        private static string Pct(int rate) =>
            Math.Abs(NoteSampleTime.DriftPercent(rate)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        [Fact]
        public void CheckSongs_NoHwa_ExitsTwo()
        {
            var result = CompatibilityReportFileTests.RunScript(Script, "-GamePath '" + Path.Combine(_temp, "없음").Replace("'", "''") + "'");
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("hwa 폴더 없음", result.Output);
        }

        /// <summary>
        /// 스크립트가 모드와 다른 BGM을 보여 주면 점검이 거짓말이 됩니다. <c>AlbumManager.ChooseBgmFile</c>은 <c>OrdinalIgnoreCase</c>라
        /// 문화권 정렬(PowerShell <c>Sort-Object</c> 기본)과 다른 경우(<c>_</c> 대 글자)를 일부러 넣습니다.
        /// </summary>
        [Theory]
        [InlineData("music_b.ogg|musica.ogg|a.mp3")]
        [InlineData("Hold end.wav|Song_full.wav|bgm.wav|kick.wav")]
        [InlineData("B.mp3|a.mp3|music.wav")]
        [InlineData("kick.wav|snare.wav")]
        public void CheckSongs_ChoosesSameBgmAsMod(string joinedNames)
        {
            string[] names = joinedNames.Split('|');
            string dir = Song("X", names.Select(n => (n, n.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? OggHead(48000)
                : n.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? WavHead(48000) : Mp3Head(0xFB, 1))).ToArray());
            string expected = AlbumManager.ChooseBgmFile(names.Select(n => Path.Combine(dir, n)).ToList());

            var result = Run();

            string line = result.Output.Split('\n').First(l => l.Contains("] X:") || l.Contains("] X"));
            if (expected == null)
            {
                Assert.DoesNotContain("BGM ", line);
                Assert.Contains("BGM 없음", result.Output);   // 키음 wav만 있어도 모드는 곡으로 침(HasAlbumContent)
            }
            else
            {
                Assert.Contains("BGM " + Path.GetFileName(expected) + " 48000Hz", line);
            }
        }

        /// <summary>곡 정보 txt도 모드와 같은 것을 고릅니다(<c>AlbumManager.IsBetterInfoFile</c>, G3).</summary>
        [Fact]
        public void CheckSongs_ChoosesInfoTxtLikeTheMod()
        {
            Song("Both", ("hwa2.bms", Utf8("#TITLE b")), ("credits.txt", Utf8("x")), ("Info.txt", Utf8("제목: b")));
            Song("NoInfo", ("hwa2.bms", Utf8("#TITLE n")), ("z.txt", Utf8("제목: n")), ("credits.txt", Utf8("x")));

            var result = Run();

            Assert.Contains("[정상] Both: BMS hwa2.bms, 정보 Info.txt", result.Output);
            Assert.Contains("[정상] NoInfo: BMS hwa2.bms, 정보 credits.txt", result.Output);
            Assert.Contains("txt가 2개인데 info.txt가 없어 이름순 첫 파일 credits.txt을(를) 곡 정보로 씁니다", result.Output);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(result.Output, "info.txt가 없어").Cast<object>());
        }

        [Theory]
        [InlineData(48000, 0d)]
        [InlineData(0, 0d)]
        [InlineData(-1, 0d)]
        [InlineData(44100, 8.8d)]
        [InlineData(32000, 50d)]
        [InlineData(96000, -50d)]
        [InlineData(22050, 117.7d)]
        public void DriftPercent_MatchesNoteClockRatio(int rate, double expected)
        {
            Assert.Equal(expected, NoteSampleTime.DriftPercent(rate), 3);
        }

        [Fact]
        public void DescribeSampleRateMismatch_SaysDirectionAndFix()
        {
            Assert.Null(NoteSampleTime.DescribeSampleRateMismatch(NoteSampleTime.SampleRate));
            Assert.Null(NoteSampleTime.DescribeSampleRateMismatch(0));
            Assert.Equal("BGM이 44100Hz라 노트가 약 8.8% 늦게 옵니다 - 48000Hz로 다시 저장하세요 (B1)", NoteSampleTime.DescribeSampleRateMismatch(44100));
            Assert.Contains("50.0% 일찍", NoteSampleTime.DescribeSampleRateMismatch(96000));
        }

        /// <summary>HUD 경고는 Unity 없이 돌릴 수 없어 연결만 소스로 봅니다(플레이 씬은 <c>GameHud.Reset</c> 뒤에 BGM을 넣으므로 지워지지 않음).</summary>
        [Fact]
        public void BgmLoader_ShowsSampleRateWarningOnHud()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Injectors", "BgmLoader.cs"));
            Assert.Contains("NoteSampleTime.DescribeSampleRateMismatch(audioClip.frequency)", source);
            Assert.Contains("GameHud.ShowWarning(sampleRateWarning", source);

            string coreDir = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Core");
            string scene = string.Join("\n", Directory.GetFiles(coreDir, "SceneDetector*.cs").Select(File.ReadAllText));
            int reset = scene.IndexOf("GameHud.Reset();", StringComparison.Ordinal);
            int inject = scene.IndexOf("BgmBgaInjector.StartInjection(isPlayScene: true);", StringComparison.Ordinal);
            Assert.True(reset >= 0 && inject > reset, "플레이 씬에서 HUD 초기화가 BGM 주입보다 먼저여야 경고가 남습니다.");
        }

        [Fact]
        public void CheckSongs_HasBomAndIsDocumented()
        {
            byte[] head = File.ReadAllBytes(Script).Take(3).ToArray();
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, head);   // PowerShell 5.1은 BOM이 없으면 한글을 ANSI로 읽음

            string root = TestSourceHelper.FindRepoRoot();
            Assert.Contains("### B1b.", TestSourceHelper.ReadKnownIssues());
            Assert.Contains("check_songs.ps1", File.ReadAllText(Path.Combine(root, "docs", "handover", "build-and-release.md")));
            Assert.Contains("check_songs.ps1", File.ReadAllText(Path.Combine(root, "AGENTS.md")));
        }
    }
}
