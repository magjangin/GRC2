using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace GRC2.Tests
{
    /// <summary>
    /// 실제 커스텀 곡 폴더(게임 사본의 <c>hwa</c>)로 앨범 스캔 전체를 검사하는 회귀 테스트(2026-12-06, 23차 감사, 알려진_문제 R19).
    ///
    /// 곡마다 info.txt 파싱 결과(제목·아티스트·캐릭터·난이도 숫자), 고른 BMS·이미지·BGA·BGM 파일, 메모리 MusicID 배정(54부터)을 한 줄로 만들어
    /// <c>Golden/hwa-albums.golden.txt</c>와 비교합니다. <c>SongInfoParser</c>·<c>AlbumManager</c>·<c>ChooseBgmFile</c>·<c>CustomMusicIdAllocator</c>를
    /// 고치다 실제 곡의 표시 정보나 ID가 바뀌면 여기서 실패합니다(ID가 바뀌면 BlockSave=0 기록이 다른 곡에 붙어 보임, C4).
    /// 곡 폴더를 고치면 지문이 달라지므로, 비교는 폴더 구성 지문(<see cref="AlbumManager.ComputeFolderSignature"/>)이 골든과 같을 때만 합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class AlbumGoldenTests
    {
        private readonly ITestOutputHelper _output;

        static AlbumGoldenTests()
        {
            TestAssemblyResolver.Ensure();
        }

        public AlbumGoldenTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static string GoldenPath => Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests", "Golden", "hwa-albums.golden.txt");

        private static string HwaPath => Path.Combine(TestAssemblyResolver.GamePath, "hwa");

        private static string Name(string path) => string.IsNullOrEmpty(path) ? "-" : Path.GetFileName(path);

        /// <summary>현재 hwa를 스캔한 결과를 골든 형식 줄로 돌려줍니다. 첫 줄은 폴더 구성 지문입니다.</summary>
        internal static List<string> Describe(string hwa)
        {
            var lines = new List<string>();
            AlbumManager.ResetForTest();
            try
            {
                lines.Add("signature\t" + AlbumManager.ComputeFolderSignature(hwa).ToString("x16"));
                AlbumManager.ScanAlbums(hwa);
                var sorted = AlbumManager.GetAlbumsSortedByKey();
                var ids = CustomMusicIdAllocator.Allocate(sorted.Select(p => p.Key), new Dictionary<string, int>(),
                    CustomMusicIdRegistry.Start, CustomMusicIdRegistry.End, CustomMusicIdRegistry.IsReserved);

                foreach (var pair in sorted)
                {
                    var album = pair.Value;
                    var info = album.SongInfo;
                    string numbers = string.Join(",", SongInfoDifficultyNumbers(info));
                    ids.Assigned.TryGetValue(pair.Key, out int id);
                    lines.Add(string.Join("\t",
                        pair.Key,
                        "title=" + info?.Title,
                        "artist=" + info?.Artist,
                        "character=" + info?.Character,
                        "levels=" + numbers,
                        "bms=" + Name(album.BmsFiles.FirstOrDefault()),
                        "image=" + Name(album.ImageFiles.FirstOrDefault()),
                        "bga=" + Name(album.BgaFiles.FirstOrDefault()),
                        "bgm=" + Name(AlbumManager.ChooseBgmFile(album.BgmFiles)),
                        "id=" + id));
                }
            }
            finally
            {
                AlbumManager.ResetForTest();
            }
            return lines;
        }

        private static IEnumerable<string> SongInfoDifficultyNumbers(GRC2.Parsers.SongInfo info)
        {
            foreach (var key in GRC2.Parsers.SongInfo.DifficultyKeys)
            {
                int value = 0;
                if (info?.DifficultyNumbers != null && info.DifficultyNumbers.TryGetValue(key, out int v))
                    value = v;
                yield return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        [Fact]
        public void RealAlbums_MatchGoldenWhenFolderUnchanged()
        {
            if (!Directory.Exists(HwaPath))
            {
                _output.WriteLine($"hwa 폴더가 없어 건너뜁니다: {HwaPath}");
                return;
            }

            var current = Describe(HwaPath);
            foreach (var line in current)
                _output.WriteLine(line);

            Assert.True(File.Exists(GoldenPath), "골든 파일이 없습니다. 아래 줄로 만드세요:\n" + string.Join("\n", current));
            var golden = File.ReadAllLines(GoldenPath, Encoding.UTF8)
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal))
                .ToList();

            if (golden.Count == 0 || golden[0] != current[0])
            {
                _output.WriteLine("hwa 폴더 구성이 골든과 달라(곡 추가·수정) 비교를 건너뜁니다. 새 기준이 필요하면 위 줄로 골든 파일을 바꾸세요.");
                return;
            }

            Assert.True(golden.SequenceEqual(current),
                "같은 곡 폴더인데 스캔 결과가 골든과 다릅니다(파서·파일 선택·ID 배정 변경).\n기대:\n" + string.Join("\n", golden) +
                "\n\n현재(의도한 변경이면 이것으로 교체):\n" + string.Join("\n", current));
        }

        [Fact]
        public void RealAlbums_EveryAlbumHasPlayableAssetsAndUniqueIds()
        {
            if (!Directory.Exists(HwaPath))
                return;

            var lines = Describe(HwaPath).Skip(1).ToList();
            Assert.NotEmpty(lines);
            var ids = new HashSet<string>();
            foreach (var line in lines)
            {
                var cells = line.Split('\t');
                Assert.DoesNotContain("bms=-", cells);
                Assert.DoesNotContain("title=", cells);
                Assert.DoesNotContain("id=0", cells);
                Assert.True(ids.Add(cells.Last()), $"MusicID가 겹칩니다: {line}");
                // 키음 wav(Hold.wav 등)가 BGM으로 뽑히면 안 됩니다(C3).
                Assert.DoesNotContain(cells, c => c.StartsWith("bgm=", StringComparison.Ordinal) && c.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) &&
                    !c.StartsWith("bgm=music", StringComparison.OrdinalIgnoreCase) && !c.StartsWith("bgm=bgm", StringComparison.OrdinalIgnoreCase) &&
                    !c.StartsWith("bgm=song", StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}
