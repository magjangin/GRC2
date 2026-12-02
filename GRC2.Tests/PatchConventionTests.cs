using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GRC2.Core;
using GRC2.Helpers;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// Harmony 패치 작성 규칙(Harmony/README.md "패치 작성 규칙")을 고정합니다.
    /// 최상위 클래스는 기능(상태·도우미), 게임 메서드 하나당 중첩 private 클래스 하나가 패치이고,
    /// 패치 메서드 이름은 Prefix/Postfix/Finalizer/TargetMethod(s)만 씁니다.
    /// </summary>
    public class PatchConventionTests
    {
        static PatchConventionTests()
        {
            TestAssemblyResolver.Ensure();
        }

        private static readonly HashSet<string> AllowedPatchMethodNames = new HashSet<string>
        {
            "Prefix", "Postfix", "Finalizer", "Transpiler", "TargetMethod", "TargetMethods", "Prepare", "Cleanup"
        };

        private static List<System.Type> PatchClasses() =>
            ModReferenceScanner.GetLoadableTypes(typeof(SceneDetector).Assembly)
                .Where(HarmonyPatchClasses.IsPatchClass)
                .ToList();

        [Fact]
        public void PatchClasses_AreNestedPrivateClasses()
        {
            var patchClasses = PatchClasses();
            Assert.NotEmpty(patchClasses);

            var violations = patchClasses
                .Where(t => !t.IsNested || !t.IsNestedPrivate)
                .Select(t => t.FullName)
                .ToList();

            Assert.True(violations.Count == 0, "최상위이거나 private가 아닌 패치 클래스: " + string.Join(", ", violations));
        }

        [Fact]
        public void PatchMethods_UseStandardNames()
        {
            const BindingFlags declared = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var violations = new List<string>();

            foreach (var type in PatchClasses())
            {
                foreach (var method in type.GetMethods(declared))
                {
                    bool hasPatchAttribute = method.GetCustomAttributes(inherit: false).Any(a =>
                        a is HarmonyPrefix || a is HarmonyPostfix || a is HarmonyFinalizer || a is HarmonyTranspiler);
                    if (hasPatchAttribute && !AllowedPatchMethodNames.Contains(method.Name))
                        violations.Add(type.FullName + "." + method.Name);
                }
            }

            Assert.True(violations.Count == 0, "표준 이름이 아닌 패치 메서드: " + string.Join(", ", violations));
        }
    }
}
