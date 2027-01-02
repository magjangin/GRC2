using System;

namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// net472에는 이 특성이 없습니다. 정의만 있으면 C# 9 이상의 컴파일러가 모듈 초기화(<c>&lt;Module&gt;..cctor</c>)를 만들고,
    /// .NET Framework CLR도 모듈의 코드를 처음 실행하기 전에 그것을 부릅니다.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute
    {
    }
}

namespace GRC2.Tests
{
    /// <summary>
    /// 게임 어셈블리 해석기와 MelonLogger 대리자를 테스트 DLL이 처음 쓰일 때 한 번 등록합니다(2026-12-09, 64차 감사, R40).
    /// 예전에는 테스트 클래스마다 정적 생성자에서 <see cref="TestAssemblyResolver.Ensure"/>를 불러야 했습니다. 부르지 않은 클래스 25개는
    /// 다른 클래스가 먼저 등록해 줄 때만 통과했습니다. 그 클래스만 골라 실행하면(<c>--filter</c>) <c>DocsLinksAndNullGuardsTests</c> 3개가 실패했습니다.
    /// </summary>
    internal static class TestModuleInitializer
    {
        internal static bool Ran { get; private set; }

        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Initialize()
        {
            try
            {
                TestAssemblyResolver.Ensure();
            }
            catch (Exception)
            {
                // 여기서 던지면 테스트 DLL의 모든 형식이 TypeInitializationException이 됩니다. 등록에 실패한 테스트만 실패하게 둡니다.
            }

            Ran = true;
        }
    }
}
