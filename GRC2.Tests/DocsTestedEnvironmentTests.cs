using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 115차 감사(2026-12-12, v0.9.94): 인수인계 문서의 기준 환경 값이 코드의 검증 상수와 같은지 봅니다(DOC2).
    /// 예전에는 새 빌드를 검증해 상수만 올리면 문서가 조용히 낡았고, MelonLoader는 실제로 쓰는 net35가 아니라 net6로 적혀 있었습니다.
    /// </summary>
    public class DocsTestedEnvironmentTests
    {
        private static string Read(string relative) =>
            File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);

        [Theory]
        [InlineData("AGENTS.md")]
        [InlineData("docs/handover/environment-and-hooks.md")]
        [InlineData("GRC 리드미/maintenance/업데이트_대응_가이드.md")]
        public void HandoverDocs_StateTheTestedEnvironment(string path)
        {
            string text = Read(path);
            Assert.Contains(GameCompatibility.TestedBuildId, text);
            Assert.Contains(GameCompatibility.TestedUnityVersion, text);
            string melonLine = text.Split('\n').First(l => l.Contains("MelonLoader") && l.Contains(GameCompatibility.TestedMelonLoaderVersion));
            Assert.Contains("net35", melonLine);
            Assert.DoesNotContain("(net6)", text);
        }

        [Fact]
        public void UpdateGuide_StatesTheTestedAssembly()
        {
            string text = Read("GRC 리드미/maintenance/업데이트_대응_가이드.md");
            Assert.Contains(GameCompatibility.TestedAssemblyMvid, text);
            // 새 빌드로 올릴 때 같이 고칠 것 목록
            foreach (string name in new[] { "`TestedBuildId`", "`TestedAssemblyMvid`", "`HookedMethodBodies.Tested`" })
                Assert.Contains(name, text);
        }

        /// <summary>인수인계에 꼭 있어야 하는 여섯 가지가 허브에서 이어지는 문서에 있습니다.</summary>
        [Theory]
        [InlineData("environment-and-hooks.md", "## 1. 게임 버전 및 고정 여부")]
        [InlineData("environment-and-hooks.md", "## 2. 런타임 백엔드 및 디컴파일 경로")]
        [InlineData("rationale.md", "## 3. 설계 의도와 우회 사유")]
        [InlineData("environment-and-hooks.md", "## 4. 핵심 훅 시그니처와 주입 파이프라인")]
        [InlineData("dead-ends.md", "## 5. 시도했다가 실패한 것들")]
        [InlineData("build-and-release.md", "## 6. 빌드 명령 및 배포 경로")]
        public void HandoverDocs_HaveTheRequiredSections(string file, string heading)
        {
            Assert.Contains("(docs/handover/" + file + ")", Read("AGENTS.md"));
            Assert.Contains("\n" + heading, Read("docs/handover/" + file));
        }
    }
}
