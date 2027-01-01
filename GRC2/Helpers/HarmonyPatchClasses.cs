using System;
using System.Reflection;
using HarmonyLib;

namespace GRC2.Helpers
{
    /// <summary>
    /// Harmony 패치 클래스 판정. SceneDetector의 클래스별 적용과 모드 참조 점검(R12)이 같은 기준을 씁니다
    /// (SceneDetector는 MelonMod라 테스트가 직접 부를 수 없어 따로 둡니다).
    /// </summary>
    public static class HarmonyPatchClasses
    {
        private const BindingFlags DeclaredMethods = BindingFlags.Static | BindingFlags.Instance |
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static readonly Type[] ClassAttributes =
        {
            typeof(HarmonyPatch), typeof(HarmonyPatchAll), typeof(HarmonyReversePatch),
        };

        private static readonly Type[] MethodAttributes =
        {
            typeof(HarmonyPatch), typeof(HarmonyPrefix), typeof(HarmonyPostfix), typeof(HarmonyFinalizer),
            typeof(HarmonyTranspiler), typeof(HarmonyReversePatch), typeof(HarmonyILManipulator),
            typeof(HarmonyTargetMethod), typeof(HarmonyTargetMethods), typeof(HarmonyPrepare), typeof(HarmonyCleanup),
        };

        /// <summary>
        /// 클래스에 [HarmonyPatch]/[HarmonyPatchAll]/[HarmonyReversePatch] 등 패치 특성이 있거나
        /// 메서드에 Prefix/Postfix/Finalizer/Transpiler/TargetMethod/Prepare/Cleanup 특성이 있으면 true입니다.
        /// 특성 인자의 게임 타입이 사라지면 특성 읽기가 던지므로, 호출부는 try 안에서 불러야 합니다.
        /// </summary>
        public static bool IsPatchClass(Type type)
        {
            if (type == null)
                return false;

            if (HasAny(type, ClassAttributes))
                return true;

            foreach (var method in type.GetMethods(DeclaredMethods))
            {
                if (HasAny(method, MethodAttributes))
                    return true;
            }

            return false;
        }

        private static bool HasAny(MemberInfo member, Type[] attributeTypes)
        {
            foreach (var attribute in member.GetCustomAttributes(inherit: false))
            {
                foreach (var attributeType in attributeTypes)
                {
                    if (attributeType.IsInstanceOfType(attribute))
                        return true;
                }
            }
            return false;
        }
    }
}
