using System;
using System.Collections.Generic;
using System.Linq;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Tests.GameMono;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>111차 감사(2026-12-12, v0.9.90): 업데이트 뒤 훅 대상의 내용이 바뀌었는지 이름으로 알림(R47).</summary>
    public class HookBodyFingerprintsTests
    {
        /// <summary>표가 설치된 게임과 같습니다. 게임이 업데이트되거나 훅을 넣고 빼면 여기서 압니다.</summary>
        [Fact]
        public void Tested_MatchesTheGame()
        {
            var actual = DocsHookMapTests.CollectPatchTargets()
                .Select(m => (Key: GameCompatibility.FormatPatchedMethod(m), Value: MethodFingerprint.Compute(m)))
                .OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
            Assert.DoesNotContain(actual, p => p.Value == null);
            var table = HookedMethodBodies.Tested.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value)).ToList();
            Assert.True(actual.SequenceEqual(table),
                "내용이 바뀐 메서드: " + string.Join(", ", actual.Except(table).Select(p => p.Key)) +
                "\n디컴파일본에서 훅의 전제가 그대로인지 확인한 뒤 HookedMethodBodies.Tested를 아래 목록으로 바꾸세요:\n" +
                string.Join("\n", actual.Select(p => $"            [\"{p.Key}\"] = \"{p.Value}\",")));
            Assert.Equal(GameCompatibility.ExpectedPatchedMethods.OrderBy(n => n, StringComparer.Ordinal), table.Select(p => p.Key));
        }

        /// <summary>다시 빌드돼 토큰과 컴파일러 번호만 달라진 게임: 내용이 같다고 알려 줍니다.</summary>
        [Fact]
        public void RebuiltGame_ReportsSameContent()
        {
            using (var update = new VirtualGameUpdate().Renumber())
            {
                string[] compat = update.Run()["compat"].ToArray();
                Assert.Contains(compat, l => l.Contains("훅을 건 게임 메서드 47개의 내용은 검증 빌드와 같습니다"));
                Assert.DoesNotContain(compat, l => l.Contains("내용이 바뀐 메서드"));
            }
        }

        /// <summary>보통 메서드와 코루틴의 내용이 바뀌면 그 둘만 이름으로 알립니다.</summary>
        [Fact]
        public void ChangedBodies_AreNamed()
        {
            using (var update = new VirtualGameUpdate()
                .ChangeBody("cNotecWorkBase", "onJudgeMent")
                .ChangeBody("cRythmGameResultSceneUpdater", "coLoadAssets", stateMachine: true)
                .ChangeBody("cRythmGameManager", "requestPause"))   // 훅이 없는 메서드는 알리지 않음
            {
                var report = update.Run();
                Assert.Contains(report["compat"], l => l.Contains("내용이 바뀐 메서드 2개: cNotecWorkBase.onJudgeMent, cRythmGameResultSceneUpdater.coLoadAssets."));
                Assert.Equal(GameCompatibility.ExpectedPatchedMethods, report["patched"].OrderBy(n => n, StringComparer.Ordinal).ToArray());
            }
        }

        /// <summary>검증 빌드에서는 비교 결과를 적지 않습니다(시작 시간을 쓰지 않음).</summary>
        [Fact]
        public void TestedBuild_SkipsTheComparison()
        {
            Assert.DoesNotContain(GameMonoRunTests.RunInGameMono("start")["compat"], l => l.Contains("검증 빌드와 같습니다") && l.Contains("내용은"));
        }

        [Theory]
        [InlineData("<coLoadAssets>d__12::MoveNext()", "<coLoadAssets>d__::MoveNext()")]
        [InlineData("<>c__DisplayClass12_0::<Foo>b__3(Int32)", "<>c__DisplayClass::<Foo>b__(Int32)")]
        [InlineData("<>c::<>9__12_0", "<>c::<>9__")]
        [InlineData("X::<i>5__2", "X::<i>5__")]
        [InlineData("X::<>1__state", "X::<>1__state")]
        [InlineData("X::<Foo>g__Local|12_0(Int64)", "X::<Foo>g__Local|(Int64)")]
        [InlineData("Vector3::op_Addition(Vector3,Vector3)", "Vector3::op_Addition(Vector3,Vector3)")]
        public void DropCompilerNumbers_KeepsMeaningfulDigits(string name, string expected)
        {
            Assert.Equal(expected, MethodFingerprint.DropCompilerNumbers(name));
        }

        private class Generic<T>
        {
            public int Method(Dictionary<string, T[]> a, ref int b) => b;
        }

        [Fact]
        public void Describe_UsesNamesThatEveryRuntimeWritesTheSame()
        {
            Assert.Equal("Generic`1[String]::Method(Dictionary`2[String,String[]],Int32&)", MethodFingerprint.Describe(typeof(Generic<string>).GetMethod("Method")));
            Assert.Null(MethodFingerprint.Compute(null));
            Assert.Null(MethodFingerprint.Compute(typeof(IDisposable).GetMethod("Dispose")));   // 본문 없음
        }
    }
}
