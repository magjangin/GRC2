using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GRC2.Converters;
using GRC2.Core;
using GRC2.Tests.GameMono;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 103차 감사(2026-12-12, v0.9.82): 게임을 켜지 않고 게임의 Mono에서 확인(R44).
    /// 지금까지 테스트는 .NET Framework에서만 돌았고 게임은 Unity Mono에서 돕니다. 감사 기록에는 회차마다 "인게임 실행은 안 했다"가 남았고,
    /// Harmony 패치는 "테스트 호스트에서 ECall 때문에 적용 불가"라 대상 이름만 확인했습니다. 이제 게임 폴더의 Mono 엔진을 따로 띄워
    /// 모든 메서드의 JIT, 실제 패치 적용, 차트 변환 결과, 단위 테스트 전체를 같은 런타임에서 확인합니다.
    /// </summary>
    public class AuditRound103Tests
    {
        private static string HostExe => Path.Combine(TestSourceHelper.FindRepoRoot(), "tools", "GameMonoHost", "bin", "GameMonoHost.exe");

        /// <summary>게임 Mono에서 <see cref="GameMonoGuest.Run"/>을 돌리고 보고서를 (키, 값) 줄로 돌려줍니다.</summary>
        internal static ILookup<string, string> RunInGameMono(string mode, string[] charts = null, string overrideFolder = null)
        {
            Assert.True(File.Exists(HostExe), "GameMonoHost가 빌드되지 않았습니다: " + HostExe);
            string gamePath = TestAssemblyResolver.GamePath;
            string folder = Path.Combine(Path.GetTempPath(), "grc2-mono-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string output = Path.Combine(folder, "out.txt"), input = Path.Combine(folder, "in.txt");
                File.WriteAllText(input, string.Join("\f", charts ?? new string[0]), new UTF8Encoding(false));

                var arguments = new[]
                {
                    gamePath, (overrideFolder == null ? "" : overrideFolder + ";") + Path.Combine(gamePath, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed"),
                    // Assembly.Location은 쓰지 않습니다. xUnit은 .NET Framework에서 테스트 DLL을 임시 폴더로 복사해 돌려 옆에 GRC2.dll이 없습니다.
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.Tests.dll"), typeof(GameMonoGuest).FullName, nameof(GameMonoGuest.Run),
                    mode + "|" + output + "|" + input,
                };
                var info = new ProcessStartInfo(HostExe, string.Join(" ", arguments.Select(a => "\"" + a.TrimEnd('\\') + "\"")))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                using (var process = Process.Start(info))
                {
                    var stdout = process.StandardOutput.ReadToEndAsync();
                    var stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(180000))
                    {
                        process.Kill();
                        Assert.Fail("게임 Mono가 3분 안에 끝나지 않았습니다.");
                    }
                    Assert.True(process.ExitCode == 0 && File.Exists(output),
                        $"게임 Mono 실행 실패(종료 코드 {process.ExitCode})\n{stdout.Result}\n{stderr.Result}");
                }

                var report = File.ReadAllLines(output, Encoding.UTF8)
                    .Select(line => line.Split(new[] { '\t' }, 2))
                    .ToLookup(pair => pair[0], pair => pair.Length > 1 ? pair[1] : "");
                Assert.True(!report["fatal"].Any(), string.Join("\n", report["fatal"]));
                return report;
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { }
            }
        }

        [Fact]
        public void GameMono_CompilesConvertsAndPatchesLikeTheTests()
        {
            // 무작위 차트 + 게임 폴더의 실제 차트. 같은 입력을 두 런타임에서 변환해 지문(모든 노트의 시각·종류·레인)을 비교합니다.
            var charts = new List<string>(AuditRound55Tests.MakeCharts(103, 600));
            string hwa = Path.Combine(TestAssemblyResolver.GamePath, "hwa");
            if (Directory.Exists(hwa))
                charts.AddRange(Directory.GetFiles(hwa, "*.bms", SearchOption.AllDirectories).Select(File.ReadAllText));

            var report = RunInGameMono("runtime", charts.ToArray());

            Assert.Equal("True", report["mono"].Single());
            Assert.Contains("GUNVOLT_RECORDS_Cychronicle_Data", report["corlib"].Single());

            string[] mono = report["chart"].ToArray();
            string[] framework = charts.Select(c => ChartConversionProbe.Run(c).Fingerprint).ToArray();
            Assert.Equal(framework, mono);

            Assert.Empty(report["jit_fail"]);
            Assert.True(int.Parse(report["jit_ok"].Single()) > 1000, "컴파일한 메서드가 너무 적음: " + report["jit_ok"].Single());

            // 실제로 적용된 패치가 시작 점검의 기대 목록과 같아야 합니다(게임 로그의 patched_methods와 같은 값).
            Assert.Empty(report["hook_failure"]);
            Assert.Equal(GameCompatibility.ExpectedPatchedMethods, report["patched"].OrderBy(n => n, StringComparer.Ordinal).ToArray());
        }

        /// <summary>모드가 기대는 런타임 성질. 게임이 엔진을 올려 달라지면 여기서 압니다.</summary>
        [Fact]
        public void GameMono_RuntimeFacts()
        {
            var report = RunInGameMono("runtime");
            Assert.Equal("\ud55c\uae00 \u304c \u00e9", report["nfc"].Single());           // 정규화 동작(SongInfoParser·BmsParser가 씀)
            Assert.Equal("ok", report["nfc_invalid"].Single());                              // .NET Framework는 예외(TextFileDecoder.Compose)
            Assert.Equal("throws", report["strict_utf8"].Single());                          // TextFileDecoder의 UTF-8 판별
            Assert.StartsWith("exception NotSupportedException", report["cp949"].Single());  // I18N.CJK 없음(G2)
            Assert.StartsWith("exception NotSupportedException", report["cp932"].Single());
        }

        [Fact]
        public async System.Threading.Tasks.Task GameMono_PassesTheWholeTestSuite()
        {
            // 게임 Mono 여섯 개에 나눠 동시에 돌립니다. 한 개로는 이 시험 하나가 전체 시험 시간을 정했습니다(약 30초).
            const int shares = 6;
            string[] modes = Enumerable.Range(0, shares).Select(i => "tests:" + i + "/" + shares).ToArray();
            int expected = GameMonoGuest.DiscoverTests().Count;
            Assert.Equal(expected, modes.Sum(mode => GameMonoGuest.SelectShare(mode).Count)); // 나누면서 빠지거나 겹치는 시험이 없어야 합니다

            var reports = await System.Threading.Tasks.Task.WhenAll(modes.Select(mode => System.Threading.Tasks.Task.Factory.StartNew(
                () => RunInGameMono(mode), System.Threading.Tasks.TaskCreationOptions.LongRunning)));
            string[] failures = reports.SelectMany(report => report["test_fail"]).ToArray();
            Assert.True(failures.Length == 0, string.Join("\n", failures.Take(10)));
            Assert.Equal(expected, reports.Sum(report => int.Parse(report["test_ok"].Single())));
            Assert.True(expected > 650);
        }

        [Fact]
        public void ProcessSpawningTestClasses_AreExcluded()
        {
            string folder = Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests");
            var spawning = Directory.GetFiles(folder, "*.cs")
                .Where(file => Regex.IsMatch(TestSourceHelper.StripComments(File.ReadAllText(file)), @"\bnew\s+(System\.Diagnostics\.)?ProcessStartInfo\b|\bRunInGameMono\(|\bnew\s+VirtualGameUpdate\("))
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n, StringComparer.Ordinal);
            Assert.Equal(GameMonoGuest.ProcessSpawningTestClasses.OrderBy(n => n, StringComparer.Ordinal), spawning);
        }
    }
}
