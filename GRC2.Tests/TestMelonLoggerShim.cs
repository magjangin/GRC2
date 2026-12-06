using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace GRC2.Tests
{
    /// <summary>
    /// 테스트 호스트에서 <c>MelonLogger</c>를 쓸 수 있게 합니다(2026-12-06, 22차 감사).
    ///
    /// MelonLogger는 로그를 네이티브 부트스트랩(<c>MelonLoader.InternalUtils.BootstrapInterop.Library</c>)으로 넘기는데,
    /// 게임 밖에서는 이 값이 null이라 <c>Msg</c>·<c>Warning</c>·<c>Error</c>가 모두 <see cref="NullReferenceException"/>을 던집니다.
    /// 그래서 로그를 남기는 실제 경로(예: <c>BmsNoteConverter.ConvertBmsNotesToNoteCreateData</c>는 첫 줄이 로그)가 테스트에서
    /// 늘 예외로 끝나 "변환 취소"로만 보였습니다(알려진_문제 H11의 "파일 단위 테스트가 어렵다"). 여기서 로그 대리자를 아무것도
    /// 하지 않는 함수로 채워 둡니다. 모드 코드는 바꾸지 않으며, 게임 안에서는 이 코드가 돌지 않습니다.
    /// </summary>
    internal static class TestMelonLoggerShim
    {
        private static readonly object Gate = new object();
        private static bool _done;

        /// <summary>설치에 성공했거나 이미 쓸 수 있는 상태면 true.</summary>
        internal static bool IsInstalled { get; private set; }

        internal static void Ensure()
        {
            lock (Gate)
            {
                if (_done)
                    return;
                _done = true;

                try
                {
                    var melon = Assembly.Load("MelonLoader");
                    var interop = melon.GetType("MelonLoader.InternalUtils.BootstrapInterop", throwOnError: true);
                    var libraryType = melon.GetType("MelonLoader.InternalUtils.BootstrapLibrary", throwOnError: true);
                    const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;

                    var libraryProperty = interop.GetProperty("Library", any | BindingFlags.Static);
                    if (libraryProperty.GetValue(null, null) != null)
                    {
                        IsInstalled = true;
                        return;
                    }

                    object library = Activator.CreateInstance(libraryType, nonPublic: true);
                    foreach (var name in new[] { "LogMsg", "LogError", "LogMelonInfo" })
                    {
                        var property = libraryType.GetProperty(name, any | BindingFlags.Instance);
                        property.GetSetMethod(true).Invoke(library, new object[] { CreateNoOp(property.PropertyType) });
                    }

                    libraryProperty.GetSetMethod(true).Invoke(null, new[] { library });
                    IsInstalled = true;
                }
                catch (Exception)
                {
                    // MelonLoader 구조가 바뀌면 예전처럼 로그 호출이 던지는 상태로 남습니다(그 경로의 테스트만 실패).
                    IsInstalled = false;
                }
            }
        }

        /// <summary>대리자 형식의 시그니처 그대로 아무것도 하지 않는 함수를 만듭니다(포인터 매개변수가 있어 DynamicMethod로 만듭니다).</summary>
        private static Delegate CreateNoOp(Type delegateType)
        {
            var invoke = delegateType.GetMethod("Invoke");
            var parameters = invoke.GetParameters().Select(p => p.ParameterType).ToArray();
            var method = new DynamicMethod("GRC2TestNoOp_" + delegateType.Name, invoke.ReturnType, parameters,
                typeof(TestMelonLoggerShim).Module, skipVisibility: true);
            var il = method.GetILGenerator();
            if (invoke.ReturnType != typeof(void))
            {
                var local = il.DeclareLocal(invoke.ReturnType);
                il.Emit(OpCodes.Ldloc, local);
            }
            il.Emit(OpCodes.Ret);
            return method.CreateDelegate(delegateType);
        }
    }
}
