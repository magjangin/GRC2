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

        /// <summary>
        /// 클래스에 [HarmonyPatch]/[HarmonyPatchAll]/[HarmonyReversePatch] 등 패치 특성이 있거나
        /// 메서드에 Prefix/Postfix/Finalizer/Transpiler/TargetMethod/Prepare/Cleanup 특성이 있으면 true입니다.
        /// 특성 인자의 게임 타입이 사라지면 특성 읽기가 던지므로, 호출부는 try 안에서 불러야 합니다.
        /// </summary>
        public static bool IsPatchClass(Type type)
        {
            if (type == null)
                return false;

            foreach (var attribute in type.GetCustomAttributes(inherit: false))
            {
                if (attribute is HarmonyPatch ||
                    attribute is HarmonyPatchAll ||
                    attribute is HarmonyReversePatch)
                {
                    return true;
                }
            }

            foreach (var method in type.GetMethods(DeclaredMethods))
            {
                foreach (var attribute in method.GetCustomAttributes(inherit: false))
                {
                    if (attribute is HarmonyPatch ||
                        attribute is HarmonyPrefix ||
                        attribute is HarmonyPostfix ||
                        attribute is HarmonyFinalizer ||
                        attribute is HarmonyTranspiler ||
                        attribute is HarmonyReversePatch ||
                        attribute is HarmonyILManipulator ||
                        attribute is HarmonyTargetMethod ||
                        attribute is HarmonyTargetMethods ||
                        attribute is HarmonyPrepare ||
                        attribute is HarmonyCleanup)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
