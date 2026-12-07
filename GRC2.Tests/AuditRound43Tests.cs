using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GRC2.Core;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 43차 감사(2026-12-07, v0.9.22): 곡이 많을 때의 시작·재스캔 비용(P43).
    /// 1000곡 합성 폴더로 처음 측정했습니다(알려진_문제 P9의 "수천 곡 미측정"). 지문 계산과 스캔이 같은 폴더를 두 번 열거하던 것과
    /// 곡 정보 파일마다의 <c>File.Exists</c>를 없앴습니다. 결과(앨범 내용·지문)는 같아야 합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AuditRound43Tests : IDisposable
    {
        private readonly string _hwa;

        static AuditRound43Tests()
        {
            TestAssemblyResolver.Ensure();
            TestMelonLoggerShim.Ensure();
        }

        public AuditRound43Tests()
        {
            _hwa = Path.Combine(Path.GetTempPath(), "grc2-r43-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_hwa);
        }

        public void Dispose()
        {
            AlbumManager.ResetForTest();
            try { Directory.Delete(_hwa, recursive: true); } catch { }
        }

        private void WriteSong(string folder, string title, bool withInfo = true)
        {
            string dir = Path.Combine(_hwa, folder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "hwa2.bms"), "#TITLE " + title + "\n#BPM 120\n#00111:01\n");
            File.WriteAllBytes(Path.Combine(dir, "music.ogg"), new byte[8]);
            File.WriteAllBytes(Path.Combine(dir, "jacket.png"), new byte[8]);
            if (withInfo)
                File.WriteAllText(Path.Combine(dir, "info.txt"), "곡 제목 : " + title + "\n아티스트 : 화영왕\n난이도 : easy, hard\neasy = 3\n");
        }

        /// <summary>앨범 하나를 비교 가능한 한 줄로(경로·파일 목록·곡 정보).</summary>
        private static string Describe(AlbumInfo album)
        {
            if (album == null)
                return "null";
            var info = album.SongInfo;
            return string.Join("|", new[]
            {
                album.AlbumFolderPath, album.AlbumName, album.TxtFile ?? "-",
                string.Join(",", album.BmsFiles), string.Join(",", album.ImageFiles),
                string.Join(",", album.BgaFiles), string.Join(",", album.BgmFiles),
                info?.Title ?? "-", info?.Artist ?? "-", info == null ? "-" : string.Join(",", info.Difficulties),
            });
        }

        private static List<string> DescribeAll()
        {
            return AlbumManager.GetAlbumsSortedByKey().Select(p => p.Key + "=" + Describe(p.Value)).ToList();
        }

        /// <summary>지문이 모은 파일 이름으로 스캔한 결과가 디스크를 직접 열거한 스캔과 같습니다(루트 앨범·info 없는 곡·fonts 폴더 포함).</summary>
        [Fact]
        public void ScanWithSignatureFileNames_EqualsPlainScan()
        {
            WriteSong("song a", "A");
            WriteSong("song b", "B", withInfo: false);
            WriteSong("한글 곡", "C");
            File.WriteAllText(Path.Combine(_hwa, "root.bms"), "#TITLE R\n#00111:01\n");
            Directory.CreateDirectory(Path.Combine(_hwa, "fonts"));
            File.WriteAllText(Path.Combine(_hwa, "fonts", "LICENSE.txt"), "x");

            AlbumManager.ResetForTest();
            AlbumManager.ScanAlbums(_hwa);
            var plain = DescribeAll();

            var sigs = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            ulong global = AlbumManager.ComputeFolderSignature(_hwa, sigs, names);
            AlbumManager.ResetForTest();
            AlbumManager.ScanAlbums(_hwa, sigs, names);
            var shared = DescribeAll();

            Assert.Equal(plain, shared);
            Assert.Equal(4, shared.Count);
            Assert.Equal(AlbumManager.ComputeFolderSignature(_hwa), global);
            Assert.Equal(new[] { ":root", "song a", "song b", "한글 곡" }, names.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.Equal(sigs.Keys.OrderBy(k => k, StringComparer.Ordinal), names.Keys.OrderBy(k => k, StringComparer.Ordinal));
        }

        /// <summary>파일 이름 목록을 받으면 디스크를 다시 열거하지 않습니다(목록에만 있는 이름이 결과에 들어감).</summary>
        [Fact]
        public void ScanAlbumFolder_WithKnownNames_DoesNotEnumerateDisk()
        {
            WriteSong("song a", "A");
            string dir = Path.Combine(_hwa, "song a");

            var album = AlbumManager.ScanAlbumFolder(dir, new[] { "hwa2.bms", "only-in-list.mp4", "info.txt" });

            Assert.NotNull(album);
            Assert.Equal(new[] { Path.Combine(dir, "only-in-list.mp4") }, album.BgaFiles);
            Assert.Empty(album.BgmFiles);    // music.ogg는 디스크에 있지만 목록에 없음
            Assert.Equal("A", album.SongInfo.Title);
        }

        /// <summary>지문 계산 뒤 폴더가 바뀌어도, 스캔은 지문과 같은 목록으로 끝나고 다음 지문이 달라 다시 읽힙니다.</summary>
        [Fact]
        public void FileAddedAfterSignature_IsPickedUpByNextRescan()
        {
            WriteSong("song a", "A");
            var sigs = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            AlbumManager.ResetForTest();
            AlbumManager.ComputeFolderSignature(_hwa, sigs, names);
            File.WriteAllBytes(Path.Combine(_hwa, "song a", "movie.mp4"), new byte[4]);
            AlbumManager.ScanAlbums(_hwa, sigs, names);
            Assert.Empty(AlbumManager.GetAllAlbums()["song a"].BgaFiles);

            AlbumManager.ComputeFolderSignature(_hwa, sigs, names);
            AlbumManager.ScanAlbums(_hwa, sigs, names);

            Assert.Single(AlbumManager.GetAllAlbums()["song a"].BgaFiles);
            Assert.Equal((1, 1), AlbumManager.LastScanCounts);   // 바뀐 곡 1개 + 그대로인 루트(빈 결과도 기억)
        }

        /// <summary>File.Exists를 빼도 없는 파일·빈 경로는 예전처럼 빈 곡 정보(예외 없음)입니다.</summary>
        [Theory]
        [InlineData("missing")]
        [InlineData("missing-dir")]
        [InlineData("")]
        [InlineData(null)]
        public void ParseTxtFile_MissingFile_ReturnsEmptyInfo(string kind)
        {
            string path = kind == "missing" ? Path.Combine(_hwa, "info.txt")
                : kind == "missing-dir" ? Path.Combine(_hwa, "no-dir", "info.txt")
                : kind;

            var info = SongInfoParser.ParseTxtFile(path);

            Assert.NotNull(info);
            Assert.False(info.HasExplicitTitle);
            Assert.Equal(SongInfo.DefaultTitle, info.Title);
        }

        [Fact]
        public void SongInfoParser_DoesNotProbeExistenceBeforeReading()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2", "Parsers", "SongInfoParser.cs"));
            Assert.DoesNotContain("File.Exists(", source);
        }

        /// <summary>
        /// 규모 확인: 곡 300개를 지문→스캔(처음)→같은 지문으로 재스캔. 시간 상한은 넉넉히(느린 디스크·병렬 테스트) 두고,
        /// 재스캔이 모든 폴더를 재사용하는지(곡 수에 비례해 다시 읽지 않는지)를 확인합니다.
        /// </summary>
        [Fact]
        public void ThreeHundredSongs_ScanAndRescan_StayLinearAndReuse()
        {
            for (int i = 0; i < 300; i++)
                WriteSong("song" + i.ToString("000"), "T" + i);

            var sw = Stopwatch.StartNew();
            var sigs = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            AlbumManager.ResetForTest();
            AlbumManager.ComputeFolderSignature(_hwa, sigs, names);
            AlbumManager.ScanAlbums(_hwa, sigs, names);
            long first = sw.ElapsedMilliseconds;

            sw.Restart();
            AlbumManager.ComputeFolderSignature(_hwa, sigs, names);
            AlbumManager.ScanAlbums(_hwa, sigs, names);
            long again = sw.ElapsedMilliseconds;

            Assert.Equal(300, AlbumManager.GetAllAlbums().Count);
            Assert.Equal((0, 301), AlbumManager.LastScanCounts);   // 곡 300개 + 루트
            Assert.True(first < 20000, "곡 300개 첫 스캔 " + first + "ms");
            Assert.True(again < 10000, "곡 300개 재스캔 " + again + "ms");
        }

        /// <summary>릴리스 스크립트가 dist에 이번 버전의 노트 초안만 남깁니다(지난 노트는 GitHub 릴리즈에 있음).</summary>
        [Fact]
        public void ReleaseScript_KeepsOnlyCurrentNotesDraft()
        {
            string script = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "release.ps1"));

            Assert.Contains("Get-ChildItem $dist -Filter 'release-notes-v*.md' -File | Where-Object { $_.Name -ne \"release-notes-$tag.md\" } | Remove-Item -Force", script);
            Assert.True(script.IndexOf("Remove-Item -Force", StringComparison.Ordinal) > script.IndexOf("WriteAllText($notesFile", StringComparison.Ordinal),
                "새 노트를 쓴 뒤에 지난 노트를 지워야 합니다.");
        }

        [Fact]
        public void KnownIssues_DocumentsP43()
        {
            Assert.Contains("### P43.", File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md")));
        }
    }
}
