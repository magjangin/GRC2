using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 119차 감사(2026-12-12, v0.9.98): 파일을 통째로 다시 쓰다 끊기면 빈 파일·잘린 파일이 남던 것(알려진_문제 R48).
    /// <see cref="AtomicFile"/>이 임시 파일에 다 쓴 뒤 한 번에 바꿉니다. 게임의 Mono에서도 같은 테스트를 돌려 <c>File.Replace</c>가 되는지 봅니다(GameMonoRunTests).
    /// </summary>
    public class AtomicFileWritingTests : IDisposable
    {
        private static readonly UTF8Encoding NoBom = new UTF8Encoding(false);
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "grc2-r119-" + Guid.NewGuid().ToString("N"));

        public AtomicFileWritingTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); } catch { }
        }

        private string PathOf(string name) => Path.Combine(_folder, name);

        private void AssertNoTempLeft() =>
            Assert.Empty(Directory.GetFiles(_folder, "*" + AtomicFile.TempSuffix));

        [Fact]
        public void WriteAllText_CreatesAndReplaces_WithoutLeavingTemp()
        {
            string path = PathOf("a.txt");
            AtomicFile.WriteAllText(path, "첫째", NoBom);
            Assert.Equal("첫째", File.ReadAllText(path));
            AtomicFile.WriteAllText(path, "둘째가 더 깁니다", NoBom);
            Assert.Equal("둘째가 더 깁니다", File.ReadAllText(path));
            AtomicFile.WriteAllText(path, "셋", NoBom);
            Assert.Equal("셋", File.ReadAllText(path));
            AssertNoTempLeft();
        }

        [Fact]
        public void WriteAllText_Backup_KeepsPreviousAndOverwritesOldBackup()
        {
            string path = PathOf("r.txt");
            string backup = PathOf("r.prev.txt");

            AtomicFile.WriteAllText(path, "1", NoBom, backup);
            Assert.False(File.Exists(backup), "대상이 없을 때는 보관본을 만들지 않습니다.");

            AtomicFile.WriteAllText(path, "2", NoBom, backup);
            AtomicFile.WriteAllText(path, "3", NoBom, backup);
            Assert.Equal("3", File.ReadAllText(path));
            Assert.Equal("2", File.ReadAllText(backup));
            AssertNoTempLeft();
        }

        [Fact]
        public void WriteAllText_NoTarget_LeavesExistingBackupAlone()
        {
            string path = PathOf("n.txt");
            string backup = PathOf("n.prev.txt");
            File.WriteAllText(backup, "옛 보관본", NoBom);
            AtomicFile.WriteAllText(path, "새", NoBom, backup);
            Assert.Equal("옛 보관본", File.ReadAllText(backup));
        }

        [Fact]
        public void Encoding_PreambleWrittenOnce_AndLinesMatchFrameworkOutput()
        {
            string bom = PathOf("bom.txt");
            AtomicFile.WriteAllText(bom, "가", new UTF8Encoding(true));
            AtomicFile.WriteAllText(bom, "나", new UTF8Encoding(true));
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("나")), File.ReadAllBytes(bom));

            string mine = PathOf("lines.txt");
            string framework = PathOf("lines-framework.txt");
            var lines = new[] { "[GRC2]", "", "키 = 값" };
            AtomicFile.WriteAllLines(mine, lines, NoBom);
            File.WriteAllLines(framework, lines);
            Assert.Equal(File.ReadAllBytes(framework), File.ReadAllBytes(mine));
        }

        [Fact]
        public void Failure_ThrowsAndRemovesTemp_KeepsTarget()
        {
            // 대상 이름이 폴더면 바꾸기가 실패합니다. 예외는 그대로 나가고(호출한 쪽이 처리) 임시 파일은 남지 않습니다.
            string blocked = PathOf("blocked");
            Directory.CreateDirectory(blocked);
            Assert.ThrowsAny<Exception>(() => AtomicFile.WriteAllText(blocked, "x", NoBom));
            Assert.True(Directory.Exists(blocked));
            AssertNoTempLeft();
        }

        [Fact]
        public void CompatReport_TryWrite_KeepsPreviousRun_AndTryRewriteReplaces()
        {
            Assert.True(CompatReport.TryWrite(_folder, "첫 실행", out string path, out string error), error);
            Assert.True(CompatReport.TryWrite(_folder, "둘째 실행", out path, out error), error);
            Assert.Equal("둘째 실행", File.ReadAllText(path));
            Assert.Equal("첫 실행", File.ReadAllText(PathOf(CompatReport.PreviousFileName)));

            Assert.True(CompatReport.TryRewrite(path, "둘째 실행 + 실행 중 경고", out error), error);
            Assert.Equal("둘째 실행 + 실행 중 경고", File.ReadAllText(path));
            Assert.Equal("첫 실행", File.ReadAllText(PathOf(CompatReport.PreviousFileName)));
            AssertNoTempLeft();
        }

        /// <summary>모드 소스에서 파일을 통째로 다시 쓰는 곳은 모두 <see cref="AtomicFile"/>을 거칩니다.</summary>
        [Fact]
        public void ModSource_HasNoDirectWholeFileWrites()
        {
            foreach (var file in TestSourceHelper.EnumerateModSourceFiles())
            {
                if (file.EndsWith("AtomicFile.cs", StringComparison.OrdinalIgnoreCase))
                    continue;
                string source = TestSourceHelper.StripComments(File.ReadAllText(file));
                Assert.False(Regex.IsMatch(source, @"(?<!Atomic)File\.WriteAll(Text|Lines|Bytes)\("), "파일을 바로 다시 씁니다: " + file);
            }
        }
    }
}
