using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Tests.GameMono;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 104차 감사(2026-12-12, v0.9.83): 가상 게임 업데이트 시험, 오버로드 내성, Mono에서 멈추던 참조 점검(R45).
    /// 업데이트 내성 코드(R12·R13·H4·R29)는 지금까지 조각으로만 시험했습니다. 여기서는 게임 DLL 사본을 실제로 고쳐
    /// 게임의 Mono에서 모드를 시작해 보고, 무엇이 꺼지고 무엇이 남는지를 확인합니다.
    /// </summary>
    public class VirtualUpdateOverloadsTests
    {
        private static readonly Lazy<string[]> UnmodifiedGame = new Lazy<string[]>(() =>
            GameMonoRunTests.RunInGameMono("start")["patched_detail"].OrderBy(l => l, StringComparer.Ordinal).ToArray());

        private static string[] Missing(ILookup<string, string> report) =>
            GameCompatibility.FindMissingPatchedMethods(GameCompatibility.ExpectedPatchedMethods, report["patched"].ToArray()).ToArray();

        /// <summary>훅 대상마다 같은 이름의 메서드가 하나씩 더 생겨도 모든 훅이 원래 메서드에 같은 패치·우선순위로 걸립니다.</summary>
        [Theory]
        [InlineData(false)] // 인자가 하나 더 있는 오버로드
        [InlineData(true)]  // 인자가 없는 오버로드
        public void Overloads_KeepEveryHookOnTheOriginalMethod(bool parameterless)
        {
            using (var update = new VirtualGameUpdate())
            {
                var changed = new List<string>();
                foreach (var pair in GameMethodResolver.TestedParameters)
                {
                    string[] name = pair.Key.Split('.');
                    if (!update.Contains(name[0], name[1]) || (parameterless && pair.Value.Length == 0))
                        continue;
                    update.AddOverload(name[0], name[1], parameterless);
                    changed.Add(pair.Key);
                }
                Assert.True(changed.Count > (parameterless ? 10 : 35), "고친 대상이 너무 적음: " + changed.Count);

                var report = update.Run();

                Assert.Empty(report["hook_failure"]);
                Assert.Equal(UnmodifiedGame.Value, report["patched_detail"].OrderBy(l => l, StringComparer.Ordinal).ToArray());
                // 골라서 걸었다는 사실은 보고서에 남습니다(검증 빌드와 다르다는 신호).
                Assert.Equal(changed.OrderBy(n => n, StringComparer.Ordinal),
                    report["hook_note"].Select(n => n.Substring(0, n.IndexOf(' '))).OrderBy(n => n, StringComparer.Ordinal));
            }
        }

        /// <summary>대상 메서드 이름이 바뀌면 그 훅만 빠지고 나머지 훅은 남습니다(H4·R29).</summary>
        [Fact]
        public void RenamedMethod_LosesOnlyThatHook()
        {
            using (var update = new VirtualGameUpdate().Remove("M:IntiCreates.cRythmGameResultSceneUpdater::coLoadAssets"))
            {
                var report = update.Run();
                Assert.Equal(new[] { "cRythmGameResultSceneUpdater.coLoadAssets" }, Missing(report));
                Assert.Contains("ResultSceneUpdaterPatch", Assert.Single(report["hook_failure"]));
            }
        }

        /// <summary>
        /// 형식이 사라진 빌드를 개발자가 전체 컴파일 검사로 볼 때도 Mono가 죽지 않고 문제 메서드를 이름으로 알려 줍니다
        /// (시그니처의 형식이 사라진 메서드를 컴파일하면 Mono는 예외 대신 접근 위반으로 죽음).
        /// </summary>
        [Fact]
        public void RenamedType_FullCompileCheckNamesTheMethods()
        {
            using (var update = new VirtualGameUpdate().Remove("T:IntiCreates.cDlcDirector"))
                Assert.Contains(update.Run("runtime")["jit_fail"], l => l.Contains("SteamApiHijacker.InitializePostfix"));
        }

        /// <summary>평소에 시험하는 참조. 앞의 넷은 v0.9.82까지 참조 점검이 게임의 Mono에서 스스로 멈춰 꺼야 할 훅을 하나도 끄지 못하던 경우입니다(R45).</summary>
        private static readonly string[] RepresentativeReferences =
        {
            "T:IntiCreates.RythmGame.JudgeType",
            "T:IntiCreates.soRythmGameMusicDataMap",
            "T:IntiCreates.soRythmGameMusicDataMap/MusicData",
            "T:IntiCreates.soRythmGameMusicDataMap/MusicID",
            "T:IntiCreates.cDlcDirector",
            "T:IntiCreates.cBGMBeatManager",
            "F:IntiCreates.cNotecWorkBase/OnJudgeParam::judgeType",
            "M:IntiCreates.cRythmGameManager::requestPause",
        };

        /// <summary>
        /// 모드가 쓰는 게임 형식·메서드·필드가 하나 사라진 업데이트마다: 모드 시작이 죽지 않고, 깨진 패치가 걸리지 않고, 점검이 중간에 멈추지 않고,
        /// 보고서가 사라진 것의 이름을 적습니다. 환경 변수 <c>GRC2_UPDATE_SWEEP=full</c>이면 모드의 모든 참조(약 150개, 30초)를 하나씩 돌립니다.
        /// </summary>
        [Fact]
        public void EachMissingGameMember_IsSurvivedAndNamed()
        {
            string[] all = VirtualGameUpdate.ReferencesUsedByMod();
            Assert.Empty(RepresentativeReferences.Except(all));
            bool full = string.Equals(Environment.GetEnvironmentVariable("GRC2_UPDATE_SWEEP"), "full", StringComparison.OrdinalIgnoreCase);

            var problems = new ConcurrentBag<string>();
            Parallel.ForEach(full ? all : RepresentativeReferences, new ParallelOptions { MaxDegreeOfParallelism = 8 }, reference =>
            {
                try
                {
                    using (var update = new VirtualGameUpdate().Remove(reference))
                    {
                        var report = update.Run();
                        string compat = string.Join("\n", report["compat"]);
                        foreach (string unsafePatch in report["unsafe_patch"])
                            problems.Add(reference + ": 깨진 패치가 걸림 - " + unsafePatch);
                        if (compat.Contains("참조 점검 자체 오류") || compat.Contains("모드 참조 점검 중 예외"))
                            problems.Add(reference + ": 참조 점검이 중간에 멈춤");
                        if (!compat.Contains("verdict=problems"))
                            problems.Add(reference + ": 시작 점검이 통과로 나옴");
                        string name = reference.Split('.', '/', ':').Last();
                        if (!compat.Contains(name))
                            problems.Add(reference + ": 보고서에 이름이 없음");
                    }
                }
                catch (Exception ex)
                {
                    problems.Add(reference + ": " + ex.Message);
                }
            });
            Assert.True(problems.IsEmpty, string.Join("\n", problems.OrderBy(p => p, StringComparer.Ordinal)));
        }

        /// <summary>판정 형식이 사라지면 판정 훅을 쓰는 두 패치 모두 꺼집니다(v0.9.82까지는 막대 패치가 그대로 걸려 판정마다 예외가 났을 자리).</summary>
        [Fact]
        public void MissingJudgeType_BlocksTheJudgmentHooks()
        {
            using (var update = new VirtualGameUpdate().Remove("T:IntiCreates.RythmGame.JudgeType"))
            {
                var report = update.Run();
                Assert.Equal(new[] { "cNotecWorkBase.onJudgeMent" }, Missing(report));
                Assert.Contains(report["hook_failure"], f => f.Contains("JudgmentBarPatch") && f.Contains("적용 안 함"));
            }
        }

        /// <summary>인자 표가 실제 게임과 같습니다. 훅을 넣거나 빼면, 또는 게임이 업데이트되면 여기서 압니다.</summary>
        [Fact]
        public void TestedParameters_MatchTheGame()
        {
            var actual = DocsHookMapTests.CollectPatchTargets()
                .Select(m => (Key: GameCompatibility.FormatPatchedMethod(m), Value: GameMethodResolver.FormatParameters(m)))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToList();
            var table = GameMethodResolver.TestedParameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value)).ToList();
            Assert.True(actual.SequenceEqual(table),
                "GameMethodResolver.TestedParameters를 아래 목록으로 바꾸세요:\n" +
                string.Join("\n", actual.Select(p => $"            [\"{p.Key}\"] = \"{p.Value}\",")));
        }

        private class Base { public void Inherited(int a) { } }

        private class Sample : Base
        {
            public void Single(string changed) { }
            public void Twice() { }
            public void Twice(int a, string b) { }
        }

        [Theory]
        [InlineData("Single", "Int32", 1, "String")]          // 하나뿐이면 인자가 바뀌어도 그것
        [InlineData("Inherited", "Int32", 1, "Int32")]        // 상위 형식
        [InlineData("Twice", "Int32,String", 2, "Int32,String")]
        [InlineData("Twice", "", 2, "")]
        [InlineData("Twice", "Boolean", 2, null)]             // 여럿인데 맞는 것이 없으면 고르지 않음
        [InlineData("Twice", null, 2, null)]
        [InlineData("Gone", "", 0, null)]
        public void Resolve_PicksByParametersOnlyWhenOverloaded(string name, string tested, int expectedCandidates, string expected)
        {
            var method = GameMethodResolver.Resolve(typeof(Sample), name, tested, out int candidates);
            Assert.Equal(expectedCandidates, candidates);
            Assert.Equal(expected, method == null ? null : GameMethodResolver.FormatParameters(method));
        }
    }
}
