using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 20차 감사(v0.8.9) 호환성 진단 격리·IL 참조 스캐너·초기화 안전성·테스트 규칙 강화를 검증합니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]
    public class CompatibilityDiagnosticsTests
    {
        static CompatibilityDiagnosticsTests()
        {
            TestAssemblyResolver.Ensure();
        }

        private sealed class FieldContractProbe
        {
#pragma warning disable 0169, 0649
            public static int StaticField;
            public int InstanceField;
#pragma warning restore 0169, 0649
        }

        [Fact]
        public void GameCompatibility_FindBrokenFieldContracts_RejectsNullTypesAndStaticFields()
        {
            var contracts = new[]
            {
                new GameCompatibility.FieldContract(null, "MissingOwner", typeof(int), "DeletedOwner", "Int32"),
                new GameCompatibility.FieldContract(typeof(FieldContractProbe), "InstanceField", null, "FieldContractProbe", "DeletedType"),
                new GameCompatibility.FieldContract(typeof(FieldContractProbe), nameof(FieldContractProbe.StaticField), typeof(int)),
                new GameCompatibility.FieldContract(typeof(FieldContractProbe), nameof(FieldContractProbe.InstanceField), typeof(int)),
            };

            var broken = GameCompatibility.FindBrokenFieldContracts(contracts);

            Assert.Equal(3, broken.Count);
            Assert.Contains(broken, b => b.Contains("DeletedOwner.MissingOwner") && b.Contains("소유 타입 없음"));
            Assert.Contains(broken, b => b.Contains("FieldContractProbe.InstanceField") && b.Contains("기대 필드 타입 없음"));
            Assert.Contains(broken, b => b.Contains("StaticField") && b.Contains("정적 필드로 변경됨"));
        }

        [Fact]
        public void GameCompatibility_CountModReferenceScanProblems_CountsUnreliableEvenWhenFailuresEmpty()
        {
            var zeroResolved = new ModReferenceScanner.Result(collectNames: false)
            {
                ResolvedReferences = 0
            };
            int p1 = GameCompatibility.CountModReferenceScanProblems(zeroResolved, out bool w1);
            Assert.True(w1);
            Assert.Equal(1, p1);

            var tooManyUnknown = new ModReferenceScanner.Result(collectNames: false)
            {
                ResolvedReferences = 10,
                UnknownErrors = 2
            };
            int p2 = GameCompatibility.CountModReferenceScanProblems(tooManyUnknown, out bool w2);
            Assert.True(w2);
            Assert.Equal(1, p2);

            var healthy = new ModReferenceScanner.Result(collectNames: false)
            {
                ResolvedReferences = 100,
                UnknownErrors = 1
            };
            int p3 = GameCompatibility.CountModReferenceScanProblems(healthy, out bool w3);
            Assert.False(w3);
            Assert.Equal(0, p3);
        }

        [Fact]
        public void GameFlowHooks_BrokenPreArtworkType_OnlyBlocksPreMusicStartWindowOpenedPatch()
        {
            var result = ModReferenceScanner.Scan(
                typeof(SceneDetector).Assembly,
                HarmonyPatchClasses.IsPatchClass,
                collectNames: false,
                resolver: (module, token, typeArgs, methodArgs) =>
                {
                    var member = module.ResolveMember(token, typeArgs, methodArgs);
                    string full = member is Type t ? t.FullName : member?.DeclaringType?.FullName;
                    if (full != null && full.IndexOf("cMusicSelectPreMusicStartWindowManager", StringComparison.Ordinal) >= 0)
                        throw new TypeLoadException("Simulated removed type cMusicSelectPreMusicStartWindowManager");
                    return member;
                });

            Assert.True(result.IsReliable);

            var preMusicPatch = typeof(GameFlowHooks).GetNestedType("PreMusicStartWindowOpenedPatch", BindingFlags.NonPublic);
            var backPatch = typeof(GameFlowHooks).GetNestedType("BackToPreScreenPatch", BindingFlags.NonPublic);
            var startPatch = typeof(GameFlowHooks).GetNestedType("StartRythmGamePatch", BindingFlags.NonPublic);

            Assert.NotNull(preMusicPatch);
            Assert.NotNull(backPatch);
            Assert.NotNull(startPatch);

            Assert.True(result.BlockedPatchTypes.ContainsKey(preMusicPatch),
                "PreMusicStartWindowOpenedPatch는 mArtworkImage를 참조하므로 차단되어야 합니다.");
            Assert.False(result.BlockedPatchTypes.ContainsKey(backPatch),
                "BackToPreScreenPatch는 GameFlowHooks..cctor 격리 덕분에 차단되지 않아야 합니다.");
            Assert.False(result.BlockedPatchTypes.ContainsKey(startPatch),
                "StartRythmGamePatch는 GameFlowHooks..cctor 격리 덕분에 차단되지 않아야 합니다.");
        }

        [Fact]
        public void ModReferenceScanner_BrokenTypes_PropagatesToEnclosingCaller()
        {
            var result = new ModReferenceScanner.Result(collectNames: false);
            var patchType = typeof(CompatibilityDiagnosticsTests).GetNestedType(nameof(FakeOuterWithBrokenMember), BindingFlags.NonPublic)
                .GetNestedType(nameof(FakeOuterWithBrokenMember.InnerPatch), BindingFlags.Public);
            Assert.NotNull(patchType);

            // BrokenTypes에 바깥 클래스가 등록되었을 때 InnerPatch -> Outer.Helper 호출이 차단되는지 확인
            var contextType = typeof(ModReferenceScanner).GetNestedType("Context", BindingFlags.NonPublic);
            Assert.NotNull(contextType);
            var ctx = Activator.CreateInstance(contextType);
            contextType.GetField("Module").SetValue(ctx, typeof(CompatibilityDiagnosticsTests).Module);
            contextType.GetField("Result").SetValue(ctx, result);

            var outerType = typeof(FakeOuterWithBrokenMember);
            var helperMethod = outerType.GetMethod(nameof(FakeOuterWithBrokenMember.Helper), BindingFlags.Public | BindingFlags.Static);
            var patchMethod = patchType.GetMethod(nameof(FakeOuterWithBrokenMember.InnerPatch.Postfix), BindingFlags.Public | BindingFlags.Static);

            var brokenTypes = (Dictionary<Type, string>)contextType.GetField("BrokenTypes").GetValue(ctx);
            brokenTypes[outerType] = "Simulated TypeLoad on outer class";

            var callees = (Dictionary<int, HashSet<int>>)contextType.GetField("Callees").GetValue(ctx);
            callees[patchMethod.MetadataToken] = new HashSet<int> { helperMethod.MetadataToken };

            var methodsByType = (Dictionary<Type, List<MethodBase>>)contextType.GetField("MethodsByType").GetValue(ctx);
            methodsByType[patchType] = new List<MethodBase> { patchMethod };

            var methodsByToken = (Dictionary<int, MethodBase>)contextType.GetField("MethodsByToken").GetValue(ctx);
            methodsByToken[patchMethod.MetadataToken] = patchMethod;

            var findBlocked = typeof(ModReferenceScanner).GetMethod("FindBlockedPatchTypes", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(findBlocked);
            findBlocked.Invoke(null, new object[]
            {
                ctx,
                new List<Type> { outerType, patchType },
                new Func<Type, bool>(t => t == patchType)
            });

            Assert.True(result.BlockedPatchTypes.TryGetValue(patchType, out string reason));
            Assert.Contains("Simulated TypeLoad on outer class", reason);
        }

        [Fact]
        public void ModLog_VerboseOverride_IsThreadStatic()
        {
            var field = typeof(ModLog).GetField("VerboseOverride", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            Assert.NotEmpty(field.GetCustomAttributes(typeof(ThreadStaticAttribute), false));
        }

        private static class FakeOuterWithBrokenMember
        {
            public static void Helper() { }

            public static class InnerPatch
            {
                public static void Postfix() => Helper();
            }
        }
    }
}
