using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace GRC2.Tests
{
    /// <summary>
    /// 모드 IL 참조 점검(R12, 2026-11-29). 설치된 게임 어셈블리로 실제 모드 DLL을 점검하고, 해석기를 바꿔 끼워
    /// "게임 업데이트로 멤버 하나가 사라진 상황"을 흉내 내 어떤 패치 클래스가 꺼지는지 확인합니다.
    /// </summary>
    public class ModReferenceScannerTests
    {
        private readonly ITestOutputHelper _output;

        static ModReferenceScannerTests()
        {
            TestAssemblyResolver.Ensure();
        }

        public ModReferenceScannerTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static Assembly ModAssembly => typeof(SceneDetector).Assembly;

        private static MemberInfo DefaultResolve(Module module, int token, Type[] typeArgs, Type[] methodArgs) =>
            module.ResolveMember(token, typeArgs, methodArgs);

        [Fact]
        public void Scan_AgainstInstalledGame_FindsNoBrokenReferences()
        {
            var scan = ModReferenceScanner.Scan(ModAssembly, HarmonyPatchClasses.IsPatchClass, collectNames: true);
            _output.WriteLine($"메서드 {scan.ScannedMethods}개, 외부 참조 {scan.ResolvedReferences}개(게임·엔진 {scan.GameReferences}개), " +
                $"판단 불가 {scan.UnknownErrors}개, {scan.ElapsedMs}ms");

            Assert.True(scan.Failures.Count == 0, "찾지 못한 참조:\n" + string.Join("\n", scan.Failures));
            Assert.Equal(0, scan.UnknownErrors);
            Assert.Empty(scan.BlockedPatchTypes);
            Assert.True(scan.IsReliable);
            Assert.True(scan.ScannedMethods > 300, $"점검한 메서드가 너무 적습니다: {scan.ScannedMethods}");
            Assert.True(scan.GameReferences > 150, $"게임 참조가 너무 적습니다(점검이 헛도는지 확인): {scan.GameReferences}");
        }

        /// <summary>필드 계약에 없는, 코드로 직접 쓴 게임 멤버를 실제로 보는지(점검이 헛돌면 업데이트를 못 잡음).</summary>
        [Fact]
        public void Scan_SeesGameMembersUsedDirectlyInCode()
        {
            var scan = ModReferenceScanner.Scan(ModAssembly, null, collectNames: true);

            foreach (var expected in new[]
            {
                "cRythmGameManager.mIsPausing",
                "cRythmGameManager.requestPause",
                "cMusicSelectSceneUIUpdater.mCurentMusicId",
                "OnJudgeParam.judgeType",
                "cNotecWorkBase.getCreateParam",
                "PlayerMusicPlayData.highScoreArray",
            })
            {
                Assert.True(scan.GameMemberNames.Contains(expected), $"'{expected}' 참조를 보지 못했습니다.");
            }
        }

        /// <summary>
        /// 곡 시작 팝업 훅(coOpenPreMusicStartWindow Prefix)이 쓰는 필드가 사라진 경우: 그 패치만 꺼지고, 같은 GameFlowHooks 안의
        /// 다른 패치(backToPreScreen 등)는 그대로 적용돼야 합니다. 패치 메서드는 바깥 클래스의 도우미를 부르므로 호출 관계를 따라가야 잡힙니다.
        /// </summary>
        [Fact]
        public void Scan_MissingFieldBlocksOnlyThePatchThatReachesIt()
        {
            MemberInfo Resolve(Module module, int token, Type[] typeArgs, Type[] methodArgs)
            {
                var member = DefaultResolve(module, token, typeArgs, methodArgs);
                if (member is FieldInfo field && field.Name == "mCurentMusicId")
                    throw new MissingFieldException("IntiCreates.cMusicSelectSceneUIUpdater", "mCurentMusicId");
                return member;
            }

            var scan = ModReferenceScanner.Scan(ModAssembly, HarmonyPatchClasses.IsPatchClass, resolver: Resolve);
            var blocked = scan.BlockedPatchTypes.Keys.Select(t => t.Name).ToList();

            Assert.Contains("OpenPreMusicStartWindowPatch", blocked);
            Assert.DoesNotContain("BackToPreScreenPatch", blocked);
            Assert.DoesNotContain("StartRythmGamePatch", blocked);
            Assert.DoesNotContain("JudgmentBarPatch", blocked);
            Assert.Contains(scan.Failures, f => f.Method?.Name == "CoOpenPreMusicStartWindowPrefix");
            Assert.True(scan.IsReliable);
        }

        /// <summary>
        /// 바깥 클래스의 정적 필드(LazyFieldRef) 초기화가 깨진 경우: 그 필드를 읽는 중첩 패치는 정적 생성자 실패로 깨지므로 끄고,
        /// 필드를 읽지 않는 이웃 패치는 둡니다(AutoPlayPatch: createAllNote Prefix는 끄고 setIsAutoPlay Prefix는 유지).
        /// </summary>
        [Fact]
        public void Scan_BrokenStaticInitializerBlocksPatchesThatReadTheField()
        {
            MemberInfo Resolve(Module module, int token, Type[] typeArgs, Type[] methodArgs)
            {
                var member = DefaultResolve(module, token, typeArgs, methodArgs);
                if (member is ConstructorInfo ctor && ctor.DeclaringType != null && ctor.DeclaringType.IsGenericType &&
                    ctor.DeclaringType.GetGenericTypeDefinition() == typeof(LazyFieldRef<,>))
                {
                    var args = ctor.DeclaringType.GetGenericArguments();
                    if (args[0].Name == "cFairyModeNotesManager" && args[1] == typeof(bool))
                        throw new TypeLoadException("흉내: cFairyModeNotesManager 변경");
                }
                return member;
            }

            var scan = ModReferenceScanner.Scan(ModAssembly, HarmonyPatchClasses.IsPatchClass, resolver: Resolve);
            var blocked = scan.BlockedPatchTypes.Keys.Select(t => t.Name).ToList();

            Assert.Contains("ForceOnNoteCreatePatch", blocked);
            Assert.DoesNotContain("SetterPatch", blocked);
            Assert.DoesNotContain("NoteArrayHooks", blocked);
        }

        /// <summary>해석기가 모든 것을 실패시키면(런타임 차이 등) 점검을 믿지 않아야 합니다. 그래야 모드 전체가 꺼지지 않습니다.</summary>
        [Fact]
        public void Scan_IsUnreliableWhenEverythingFails()
        {
            var scan = ModReferenceScanner.Scan(ModAssembly, HarmonyPatchClasses.IsPatchClass,
                resolver: (m, t, ta, ma) => throw new MissingMethodException("흉내", "전부 실패"));

            Assert.False(scan.IsReliable);
            Assert.True(scan.Failures.Count > 0);
        }

        /// <summary>
        /// IL을 명령 단위로 걸으며 피연산자 크기를 틀리면 그 뒤의 토큰을 엉뚱한 곳에서 읽습니다. switch(가변 길이)·8바이트 상수·
        /// 실수 상수 뒤에 있는 호출을 제대로 찾는지 이 테스트 어셈블리로 확인합니다.
        /// </summary>
        [Fact]
        public void Scan_KeepsInstructionAlignmentAcrossSwitchAndWideOperands()
        {
            var seen = new List<MemberInfo>();
            MemberInfo Recording(Module module, int token, Type[] typeArgs, Type[] methodArgs)
            {
                var member = DefaultResolve(module, token, typeArgs, methodArgs);
                seen.Add(member);
                return member;
            }

            Assert.Equal(1.0, OperandWalkSample(0, 0), 3);
            ModReferenceScanner.Scan(typeof(ModReferenceScannerTests).Assembly, null, resolver: Recording);

            Assert.Contains(seen, m => m.DeclaringType == typeof(Math) && m.Name == nameof(Math.Sqrt));
            Assert.Contains(seen, m => m.DeclaringType == typeof(Math) && m.Name == nameof(Math.Abs));
        }

        private static double OperandWalkSample(int selector, long big)
        {
            double acc;
            switch (selector)
            {
                case 0: acc = 0; break;
                case 1: acc = 2; break;
                case 2: acc = 3; break;
                case 3: acc = 4; break;
                case 4: acc = 5; break;
                case 5: acc = 6; break;
                case 6: acc = 7; break;
                default: acc = 8; break;
            }

            acc += big * 1234567890123L; // ldc.i8
            acc += 0.5;                   // ldc.r8
            acc += 0.5f;                  // ldc.r4
            return Math.Sqrt(acc) * Math.Abs(acc);
        }

        [Theory]
        [InlineData("Assembly-CSharp", true)]
        [InlineData("UnityEngine.CoreModule", true)]
        [InlineData("Unity.TextMeshPro", true)]
        [InlineData("com.rlabrecque.steamworks.net", true)]
        [InlineData("mscorlib", false)]
        [InlineData("MelonLoader", false)]
        [InlineData(null, false)]
        public void IsGameAssemblyName_CountsOnlyGameAndEngine(string name, bool expected)
        {
            Assert.Equal(expected, ModReferenceScanner.IsGameAssemblyName(name));
        }
    }
}
