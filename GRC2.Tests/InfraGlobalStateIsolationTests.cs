using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 130차 감사(2026-12-12, v0.9.109): 125차에 드러난 테스트 경합(122차의 곡 스캔이 121차의 등록을 지움)을 모든 전역 상태로 넓혀 점검했습니다(알려진_문제 R50).
    /// xUnit은 클래스마다 병렬로 돌리고, <c>ModLog 전역 상태</c> 컬렉션(병렬 끔)만 다른 테스트와 겹치지 않습니다.
    /// 처음 돌렸을 때 2곳이 빠져 있었습니다: <c>GameCompatibilityTests</c>(훅 실패 기록의 개수 차이를 단언), <c>ArtworkFileReadingTests</c>(깨진 아트워크 기록).
    /// </summary>
    public class InfraGlobalStateIsolationTests
    {
        /// <summary>문장 맨 앞에서 모드의 전역 상태를 바꾸는 호출. 문자열·주석 속 이름(문서 검사 테스트)은 세지 않습니다.</summary>
        private static readonly Regex GlobalStateMutation = new Regex(
            @"^\s*(AlbumManager\.(ScanAlbums|RegisterArtistFirstSong|ClearArtistFirstSongsForTests)\(" +
            @"|CustomKeySettings\.(Initialize|Reload)\(" +
            @"|ModLog\.VerboseOverride\s*=" +
            @"|GameCompatibility\.Record(HookFailure|RuntimeIssue)\(" +
            @"|CustomAssetManager\.MarkArtworkFailed\()",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

        [Fact]
        public void TestsThatChangeGlobalState_DoNotRunInParallel()
        {
            string folder = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests");
            var offenders = Directory.GetFiles(folder, "*.cs", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    string source = File.ReadAllText(f);
                    return GlobalStateMutation.IsMatch(TestSourceHelper.StripComments(source)) &&
                           !source.Contains("[Collection(\"ModLog 전역 상태\")]");
                })
                .Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            Assert.True(offenders.Count == 0, "병렬로 도는데 전역 상태를 바꾸는 테스트: " + string.Join(", ", offenders));
        }

        /// <summary>검사가 실제로 잡는지: 알려진 변경 테스트 몇 개가 정규식에 걸려야 합니다(정규식이 아무것도 못 잡으면 위 테스트는 늘 통과).</summary>
        [Theory]
        [InlineData("SongScanPerfModeTests.cs")]
        [InlineData("SettingsNumberTextTests.cs")]
        [InlineData("GameCompatibilityTests.cs")]
        [InlineData("ArtworkFileReadingTests.cs")]
        public void Detector_FindsKnownMutators(string file)
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests", file));
            Assert.Matches(GlobalStateMutation, TestSourceHelper.StripComments(source));
        }
    }
}
