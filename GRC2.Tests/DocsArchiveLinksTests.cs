using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 66차 감사(2026-12-09, v0.9.45): 52~65차 정리와 인수인계 문서 최신화(R42).
    /// 옛 문서(<c>GRC 리드미/archive</c>)의 깨진 상대 링크 14개를 고치고 링크 검사에 archive 폴더도 넣었습니다.
    /// 52~65차에서 생긴 작업 규칙(보고서 키와 가이드 표, 테스트 독립, CRLF 파일 편집)이 인수인계 문서에 있는지 확인합니다.
    /// </summary>
    public class DocsArchiveLinksTests
    {
        private static readonly string Root = TestSourceHelper.FindRepoRoot();

        private static string Doc(params string[] parts) => File.ReadAllText(Path.Combine(Root, Path.Combine(parts)));

        [Fact]
        public void LinkCheck_IncludesArchiveDocs()
        {
            var ignored = (string[])typeof(DocsLinksAndNullGuardsTests)
                .GetField("IgnoredDocSegments", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);
            Assert.DoesNotContain(ignored, s => string.Equals(s, "archive", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("Decompiled", ignored);   // 게임 디컴파일본은 계속 뺌
        }

        [Fact]
        public void ArchiveDocs_PointAtRepoFilesFromTheirOwnFolder()
        {
            foreach (string name in new[] { "성능_분석_및_최적화_권장사항.md", "최적화_완료_보고서.md" })
            {
                string text = Doc("GRC 리드미", "archive", name);
                Assert.DoesNotContain("](GRC2/", text);   // 저장소 루트 기준으로 쓴 옛 링크
                Assert.Contains("](../../GRC2/", text);
                Assert.Contains("CustomChartHandler.cs(삭제됨)", text);
            }
        }

        [Fact]
        public void HandoverDocs_CarryRulesFromRounds52To65()
        {
            string agents = Doc("AGENTS.md");
            int rule6 = agents.IndexOf("6. **문서의 코드 이름·수치 검증", StringComparison.Ordinal);
            int rule7 = agents.IndexOf("7. **보고서 키·테스트 독립", StringComparison.Ordinal);
            Assert.True(rule6 > 0 && rule7 > rule6, "AGENTS.md 상시 규칙 7이 6 뒤에 있어야 합니다.");

            string notes = Doc("docs", "handover", "session-notes.md");
            string always = notes.Substring(0, notes.IndexOf("### 7.2", StringComparison.Ordinal));
            Assert.Contains("TestModuleInitializer", always);
            Assert.Contains("항목 표", always);
            Assert.Contains("DLC 7개 등록", always);

            string deadEnds = Doc("docs", "handover", "dead-ends.md");
            Assert.Contains("`sed -i`", deadEnds);
            Assert.Contains("TestModuleInitializer", deadEnds);

            Assert.Contains("이어서 게시", Doc("docs", "handover", "build-and-release.md"));
            Assert.Contains("CustomAssetManager.IsKnownBadArtwork", Doc("docs", "handover", "rationale.md"));
        }

        [Fact]
        public void KnownIssues_DocumentsR42()
        {
            Assert.Contains("### R42.", TestSourceHelper.ReadKnownIssues());
        }
    }
}
