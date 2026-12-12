using System;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// 게임을 켜지 않고 게임 폴더의 Mono 엔진(<c>MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll</c>)만 띄워 관리 코드 메서드 하나를 부릅니다
/// (2026-12-12, 103차 감사, 알려진_문제 R44). 창도 소리도 없습니다.
///
/// 단위 테스트는 .NET Framework에서 돌지만 모드는 Unity의 Mono에서 돕니다. 정규화·인코딩·부동소수·정규식·JIT가 다를 수 있고,
/// .NET Framework에서는 Unity 네이티브 함수(ECall) 때문에 Harmony 패치를 실제로 걸어 볼 수도 없었습니다. 여기서는 게임의 mscorlib·Assembly-CSharp·
/// MelonLoader·Harmony를 그대로 쓰므로 둘 다 확인할 수 있습니다. 부르는 쪽은 <c>GRC2.Tests.GameMono.GameMonoGuest.Run</c>입니다.
///
/// Unity 네이티브 함수는 게임 실행 파일(UnityPlayer.dll) 안에 있어 여기에는 없습니다. 0을 돌려주는 빈 함수로 채웁니다.
/// 그래서 Unity 객체의 동작은 확인할 수 없습니다(JIT·패치 적용·순수 C# 코드만 확인).
/// </summary>
internal static class Program
{
    private const string Mono = "mono";

    [DllImport(Mono)] private static extern void mono_set_dirs(byte[] assemblyDir, byte[] configDir);
    [DllImport(Mono)] private static extern void mono_set_assemblies_path(byte[] path);
    [DllImport(Mono)] private static extern IntPtr mono_jit_init_version(byte[] name, byte[] version);
    [DllImport(Mono)] private static extern void mono_domain_set_config(IntPtr domain, byte[] baseDir, byte[] configFile);
    [DllImport(Mono)] private static extern IntPtr mono_domain_assembly_open(IntPtr domain, byte[] path);
    [DllImport(Mono)] private static extern IntPtr mono_assembly_get_image(IntPtr assembly);
    [DllImport(Mono)] private static extern IntPtr mono_class_from_name(IntPtr image, byte[] nameSpace, byte[] name);
    [DllImport(Mono)] private static extern IntPtr mono_class_get_method_from_name(IntPtr klass, byte[] name, int parameterCount);
    [DllImport(Mono)] private static extern IntPtr mono_string_new(IntPtr domain, byte[] text);
    [DllImport(Mono)] private static extern IntPtr mono_runtime_invoke(IntPtr method, IntPtr target, IntPtr[] arguments, out IntPtr exception);
    [DllImport(Mono)] private static extern IntPtr mono_object_to_string(IntPtr value, out IntPtr exception);
    [DllImport(Mono)] private static extern IntPtr mono_string_to_utf8(IntPtr text);
    [DllImport(Mono)] private static extern void mono_add_internal_call(byte[] name, IntPtr function);

    [DllImport("kernel32")] private static extern IntPtr VirtualAlloc(IntPtr address, nint size, uint type, uint protection);

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length != 6)
        {
            Console.Error.WriteLine("사용: GameMonoHost <게임 폴더> <[먼저 찾을 폴더;]Managed 폴더> <어셈블리.dll> <네임스페이스.형식> <메서드> <문자열 인자>");
            return 2;
        }

        string gamePath = Path.GetFullPath(args[0]);
        // "고친 DLL 폴더;Managed 폴더"처럼 여러 개를 주면 앞 폴더의 DLL이 이깁니다(가상 업데이트 시험, R45). 마지막이 게임의 Managed 폴더입니다.
        string[] searchFolders = Array.ConvertAll(args[1].Split(';'), Path.GetFullPath);
        string managed = searchFolders[^1];
        string assemblyPath = Path.GetFullPath(args[2]);
        string typeName = args[3], methodName = args[4], argument = args[5];

        string monoDll = Path.Combine(gamePath, "MonoBleedingEdge", "EmbedRuntime", "mono-2.0-bdwgc.dll");
        if (!File.Exists(monoDll))
        {
            Console.Error.WriteLine("게임의 Mono 엔진이 없습니다(Il2Cpp로 바뀌었을 수 있음): " + monoDll);
            return 3;
        }
        NativeLibrary.SetDllImportResolver(typeof(Program).Assembly,
            (name, _, _) => name == Mono ? NativeLibrary.Load(monoDll) : IntPtr.Zero);

        mono_set_dirs(Utf8(managed), Utf8(Path.Combine(gamePath, "MonoBleedingEdge", "etc")));
        mono_set_assemblies_path(Utf8(string.Join(";", searchFolders)));
        IntPtr domain = mono_jit_init_version(Utf8("GRC2 GameMonoHost"), Utf8("v4.0.30319"));
        if (domain == IntPtr.Zero)
            return Fail("Mono 도메인을 만들지 못했습니다.");
        // AppDomain.BaseDirectory를 어셈블리 폴더로 맞춥니다(테스트 도우미가 저장소 위치를 여기서부터 찾음).
        mono_domain_set_config(domain, Utf8(Path.GetDirectoryName(assemblyPath)), Utf8(Path.GetFileName(assemblyPath) + ".config"));

        int stubs = StubUnityInternalCalls(managed);

        IntPtr assembly = mono_domain_assembly_open(domain, Utf8(assemblyPath));
        if (assembly == IntPtr.Zero)
            return Fail("어셈블리를 열지 못했습니다: " + assemblyPath);

        int dot = typeName.LastIndexOf('.');
        IntPtr klass = mono_class_from_name(mono_assembly_get_image(assembly),
            Utf8(dot < 0 ? "" : typeName.Substring(0, dot)), Utf8(typeName.Substring(dot + 1)));
        IntPtr method = klass == IntPtr.Zero ? IntPtr.Zero : mono_class_get_method_from_name(klass, Utf8(methodName), 1);
        if (method == IntPtr.Zero)
            return Fail($"메서드를 찾지 못했습니다: {typeName}.{methodName}(string)");

        Console.WriteLine($"Unity 네이티브 함수 {stubs}개를 빈 함수로 채움");
        Console.Out.Flush();

        IntPtr result = mono_runtime_invoke(method, IntPtr.Zero, new[] { mono_string_new(domain, Utf8(argument)) }, out IntPtr exception);
        if (exception != IntPtr.Zero)
            return Fail("게스트 예외: " + Describe(exception));
        if (result != IntPtr.Zero)
            Console.WriteLine(Describe(result));
        Console.Out.Flush();

        // Mono를 정리(mono_jit_cleanup)하지 않고 바로 끝냅니다. 네이티브 함수를 빈 함수로 채워 둔 상태라 종료자에서 멈출 수 있습니다.
        Environment.Exit(0);
        return 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.Flush();
        Environment.Exit(4);
        return 4;
    }

    private static string Describe(IntPtr value)
    {
        IntPtr text = mono_object_to_string(value, out IntPtr nested);
        return nested != IntPtr.Zero || text == IntPtr.Zero ? "(ToString 실패)" : Marshal.PtrToStringUTF8(mono_string_to_utf8(text));
    }

    /// <summary>
    /// <c>Unity*.dll</c>의 <c>extern</c>(InternalCall) 메서드를 모두 0/null을 돌려주는 함수에 연결하고 개수를 돌려줍니다.
    /// 연결하지 않으면 정적 생성자가 네이티브 함수를 부르는 형식(예: TMP_Text)을 패치할 때 MissingMethodException이 납니다.
    /// </summary>
    private static int StubUnityInternalCalls(string managed)
    {
        byte[] code = { 0x31, 0xC0, 0x0F, 0x57, 0xC0, 0xC3 }; // xor eax,eax / xorps xmm0,xmm0 / ret
        IntPtr stub = VirtualAlloc(IntPtr.Zero, 4096, 0x3000 /* COMMIT|RESERVE */, 0x40 /* EXECUTE_READWRITE */);
        if (stub == IntPtr.Zero)
            return 0;
        Marshal.Copy(code, 0, stub, code.Length);

        int count = 0;
        foreach (string file in Directory.GetFiles(managed, "Unity*.dll"))
        {
            using var pe = new PEReader(File.OpenRead(file));
            if (!pe.HasMetadata)
                continue;
            MetadataReader reader = pe.GetMetadataReader();
            foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
            {
                MethodDefinition method = reader.GetMethodDefinition(handle);
                if ((method.ImplAttributes & MethodImplAttributes.InternalCall) == 0)
                    continue;
                mono_add_internal_call(Utf8(MonoTypeName(reader, method.GetDeclaringType()) + "::" + reader.GetString(method.Name)), stub);
                count++;
            }
        }
        return count;
    }

    /// <summary>Mono가 internal call을 찾을 때 쓰는 이름(네임스페이스.바깥형식/안쪽형식).</summary>
    private static string MonoTypeName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        string name = reader.GetString(type.Name);
        while (!type.GetDeclaringType().IsNil)
        {
            type = reader.GetTypeDefinition(type.GetDeclaringType());
            name = reader.GetString(type.Name) + "/" + name;
        }
        string nameSpace = reader.GetString(type.Namespace);
        return nameSpace.Length > 0 ? nameSpace + "." + name : name;
    }
}
