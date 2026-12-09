using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 64차 감사(2026-12-09, v0.9.43): 테스트 인프라(R40).
    /// 게임 어셈블리 해석기를 테스트 클래스마다 정적 생성자로 등록하던 것을 모듈 초기화로 옮겼습니다. 등록하지 않던 클래스 25개는 다른 클래스가 먼저 등록해 줄 때만
    /// 통과했습니다(<c>AuditRound16Tests</c>만 골라 실행하면 3개 실패). 퍼즈 테스트는 차트를 시드로 미리 만들고 변환만 병렬로 돌려, 전체 테스트를 붙잡던 9초를 줄였습니다.
    /// 이 클래스는 일부러 정적 생성자를 두지 않습니다.
    /// </summary>
    public class AuditRound64Tests
    {
        [Fact]
        public void ModuleInitializer_RegistersResolverBeforeAnyTest()
        {
            Assert.True(TestModuleInitializer.Ran, "모듈 초기화가 돌지 않았습니다(.NET Framework CLR의 <Module>..cctor).");

            MethodInfo init = typeof(TestModuleInitializer).GetMethod("Initialize", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(init);
            Assert.Contains(init.GetCustomAttributes(false), a => a.GetType().FullName == "System.Runtime.CompilerServices.ModuleInitializerAttribute");
        }

        /// <summary>정적 생성자 없이 게임 형식을 씁니다. 이 클래스만 골라 실행해도(<c>--filter</c>) 통과해야 합니다.</summary>
        [Fact]
        public void GameTypes_LoadWithoutPerClassSetup()
        {
            // 테스트 프로젝트는 게임 DLL을 직접 참조하지 않습니다. 모드가 참조하는 이름으로 불러오려면 해석기가 있어야 합니다.
            AssemblyName[] references = typeof(GRC2.Core.GameCompatibility).Assembly.GetReferencedAssemblies();
            Assembly game = Assembly.Load(references.First(a => a.Name == "Assembly-CSharp"));
            Assert.NotNull(game.GetType("IntiCreates.cBGMBeatManager", throwOnError: true));
            Assembly melon = Assembly.Load(references.First(a => a.Name == "MelonLoader"));
            Assert.NotNull(melon.GetType("MelonLoader.MelonLogger", throwOnError: true));
        }

        [Fact]
        public void FuzzCharts_AreDeterministicPerSeed()
        {
            string[] first = AuditRound55Tests.MakeCharts(55, 200);
            string[] second = AuditRound55Tests.MakeCharts(55, 200);
            Assert.Equal(first, second);
            Assert.NotEqual(first, AuditRound55Tests.MakeCharts(5502, 200));
        }

        [Fact]
        public void FuzzTests_RunChartsInParallel()
        {
            string source = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC2.Tests", "AuditRound55Tests.cs"));
            Assert.Contains("RunParallel(MakeCharts(55, 3000)", source);
            Assert.Contains("RunParallel(MakeCharts(5502, 500)", source);
            Assert.Equal(1, source.Split(new[] { "new Random(" }, StringSplitOptions.None).Length - 1);   // 시드는 MakeCharts 한 곳에서만
        }

        [Fact]
        public void KnownIssues_DocumentsR40()
        {
            string text = File.ReadAllText(Path.Combine(TestSourceHelper.FindRepoRoot(), "GRC 리드미", "maintenance", "알려진_문제.md"));
            Assert.Contains("### R40.", text);
        }
    }
}
