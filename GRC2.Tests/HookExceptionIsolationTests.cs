using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using GRC2.Core;
using GRC2.Harmony;
using GRC2.Helpers;
using HarmonyLib;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 47차 감사(2026-12-07, v0.9.26): 모든 Harmony 패치 메서드의 예외 격리 전수 검증 및 보강.
    /// </summary>
    public class HookExceptionIsolationTests
    {
        static HookExceptionIsolationTests()
        {
            TestAssemblyResolver.Ensure();
            foreach (var fi in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (fi.GetValue(null) is OpCode op)
                {
                    ushort value = (ushort)op.Value;
                    if (value < 0x100)
                        OneByteOpCodes[value] = op;
                    else if ((value & 0xFF00) == 0xFE00)
                        TwoByteOpCodes[value & 0xFF] = op;
                }
            }
        }

        private static bool HasCatchClause(MethodBase method)
        {
            var body = method.GetMethodBody();
            if (body == null)
                return false;
            return body.ExceptionHandlingClauses.Any(c => c.Flags == ExceptionHandlingClauseOptions.Clause);
        }

        private static IEnumerable<MethodInfo> GetCalledModMethods(MethodBase caller, Assembly modAssembly)
        {
            var body = caller.GetMethodBody();
            if (body == null)
                yield break;

            byte[] il = body.GetILAsByteArray();
            if (il == null || il.Length == 0)
                yield break;

            Module module = caller.Module;
            int i = 0;
            while (i < il.Length)
            {
                byte op = il[i++];
                OpCode code;
                if (op == 0xFE && i < il.Length)
                {
                    byte op2 = il[i++];
                    code = TwoByteOpCodes[op2];
                }
                else
                {
                    code = OneByteOpCodes[op];
                }

                switch (code.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        i += 1;
                        break;
                    case OperandType.InlineVar:
                        i += 2;
                        break;
                    case OperandType.InlineI:
                    case OperandType.InlineBrTarget:
                    case OperandType.InlineField:
                    case OperandType.InlineSig:
                    case OperandType.InlineString:
                    case OperandType.InlineType:
                    case OperandType.ShortInlineR:
                        i += 4;
                        break;
                    case OperandType.InlineTok:
                        i += 4;
                        break;
                    case OperandType.InlineMethod:
                        int token = BitConverter.ToInt32(il, i);
                        i += 4;
                        MethodBase target = null;
                        try { target = module.ResolveMethod(token, caller.DeclaringType?.GetGenericArguments(), caller.GetGenericArguments()); }
                        catch { }
                        if (target is MethodInfo mi && mi.DeclaringType?.Assembly == modAssembly)
                            yield return mi;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        i += 8;
                        break;
                    case OperandType.InlineSwitch:
                        int count = BitConverter.ToInt32(il, i);
                        i += 4 + count * 4;
                        break;
                }
            }
        }

        private static readonly OpCode[] OneByteOpCodes = new OpCode[256];
        private static readonly OpCode[] TwoByteOpCodes = new OpCode[256];

        /// <summary>
        /// 모든 Harmony Prefix/Postfix/Finalizer가 직접 또는 위임 헬퍼에서 try-catch로 예외를 격리합니다.
        /// 패치 내부 예외가 게임 본체로 전파되면 크래시나 진행 불능으로 이어집니다.
        /// </summary>
        [Fact]
        public void AllHarmonyPatchMethods_HaveExceptionIsolation()
        {
            Assembly modAssembly = typeof(SceneDetector).Assembly;
            const BindingFlags declared = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            var patchClasses = ModReferenceScanner.GetLoadableTypes(modAssembly)
                .Where(HarmonyPatchClasses.IsPatchClass)
                .ToList();

            Assert.NotEmpty(patchClasses);

            var missingIsolation = new List<string>();
            int checkedCount = 0;

            foreach (var type in patchClasses)
            {
                foreach (var method in type.GetMethods(declared))
                {
                    bool isHookMethod = method.GetCustomAttributes(inherit: false).Any(a =>
                        a is HarmonyPrefix || a is HarmonyPostfix || a is HarmonyFinalizer);
                    if (!isHookMethod)
                        continue;

                    checkedCount++;
                    if (HasCatchClause(method))
                        continue;

                    var called = GetCalledModMethods(method, modAssembly).ToList();
                    if (called.Count == 1 && HasCatchClause(called[0]))
                        continue;

                    missingIsolation.Add($"{type.FullName}.{method.Name}");
                }
            }

            Assert.True(checkedCount >= 30, $"검사한 패치 메서드가 너무 적습니다: {checkedCount}");
            Assert.True(missingIsolation.Count == 0,
                "try-catch 예외 격리가 없는 Harmony 패치 메서드: " + string.Join(", ", missingIsolation));
        }

        private sealed class ThrowingDisposeEnumerator : IEnumerator, IDisposable
        {
            public bool DisposeCalled;
            public bool MoveNext() => false;
            public void Reset() { }
            public object Current => null;
            public void Dispose()
            {
                DisposeCalled = true;
                throw new InvalidOperationException("dispose boom");
            }
        }

        /// <summary>
        /// 팝업 코루틴 래퍼의 finally에서 original.Dispose()가 예외를 던져도
        /// 예외가 밖으로 새지 않고 정상 종료됩니다.
        /// </summary>
        [Fact]
        public void RestoreMusicIdAfterPopupCoroutine_WhenOriginalDisposeThrows_DoesNotPropagateException()
        {
            Assembly gameAsm = Assembly.Load("Assembly-CSharp");
            Type musicIdType = gameAsm.GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
            Assert.NotNull(musicIdType);

            object originalId = Enum.ToObject(musicIdType, 54);
            object templateId = Enum.ToObject(musicIdType, 1);

            object state = Activator.CreateInstance(typeof(GameFlowHooks.PopupMusicIdState), originalId, templateId);
            MethodInfo wrapperMethod = typeof(GameFlowHooks).GetMethod(
                "RestoreMusicIdAfterPopupCoroutine",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(wrapperMethod);

            var enumerator = new ThrowingDisposeEnumerator();
            var wrapped = (IEnumerator)wrapperMethod.Invoke(null, new object[] { null, enumerator, state });

            var ex = Record.Exception(() =>
            {
                while (wrapped.MoveNext()) { }
            });

            Assert.Null(ex);
            Assert.True(enumerator.DisposeCalled);
        }

        [Fact]
        public void SteamApiHijacker_PrefixGuards_ReturnExpectedBypassValues()
        {
            bool restartResult = true;
            Assert.False(SteamApiHijacker.RestartAppIfNecessaryPrefix(ref restartResult));
            Assert.False(restartResult);

            bool dlcInstalled = false;
            Assert.False(SteamApiHijacker.BIsDlcInstalledPrefix(ref dlcInstalled));
            Assert.True(dlcInstalled);

            bool dlcEnable = false;
            Assert.False(SteamApiHijacker.IsDlcEnablePrefix(ref dlcEnable));
            Assert.True(dlcEnable);

            bool usableDlc = false;
            Assert.False(SteamApiHijacker.IsUsableDlcPrefix(ref usableDlc));
            Assert.True(usableDlc);

            bool notPurchased = true;
            Assert.False(SteamApiHijacker.IsNotYetPurchasedPrefix(ref notPurchased));
            Assert.False(notPurchased);
        }

        [Fact]
        public void ResultSceneUpdaterPatch_RestoreCoLoadAssetsMusicId_SafeWhenInactive()
        {
            Assembly gameAsm = Assembly.Load("Assembly-CSharp");
            Type musicDataType = gameAsm.GetType("IntiCreates.soRythmGameMusicDataMap+MusicData");
            Type musicIdType = gameAsm.GetType("IntiCreates.soRythmGameMusicDataMap+MusicID");
            Assert.NotNull(musicDataType);
            Assert.NotNull(musicIdType);

            object musicData = Activator.CreateInstance(musicDataType);
            FieldInfo idField = musicDataType.GetField("id", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(idField);
            object expectedId = Enum.ToObject(musicIdType, 10);
            idField.SetValue(musicData, expectedId);

            MethodInfo restoreMethod = typeof(ResultSceneUpdaterPatch).GetMethod(
                "RestoreCoLoadAssetsMusicId",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(restoreMethod);

            object[] args = new object[] { musicData };
            var ex = Record.Exception(() => restoreMethod.Invoke(null, args));

            Assert.Null(ex);
            Assert.Equal(expectedId, idField.GetValue(args[0]));
        }
    }
}
