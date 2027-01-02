using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace GRC2.Helpers
{
    /// <summary>
    /// 모드 DLL의 IL이 컴파일 때 박아 둔 외부 참조(게임·엔진·라이브러리의 타입·필드·메서드)를 지금 로드된 어셈블리에서
    /// 하나씩 해석해 봅니다(2026-11-29, 11차 감사, 알려진_문제 R12).
    ///
    /// 왜 필요한가: <c>manager.mIsPausing</c>, <c>__instance.mCurentMusicId</c>, <c>judgeParam.judgeType</c>처럼 코드로 직접 쓴 게임 멤버는
    /// <c>FieldContracts</c>(이름으로 접근하는 필드만)에도 훅 대상 점검에도 없습니다. 게임 업데이트로 이런 멤버 하나가 사라지면,
    /// 그 멤버를 쓰는 메서드는 <b>JIT 컴파일 단계에서 통째로</b> 실패합니다(메서드 안의 try가 실행되기도 전). 그 메서드가 Harmony
    /// Prefix/Postfix면 예외가 원본 게임 메서드로 새어 나가 판정·곡 시작 같은 원본 기능까지 깨지는데, 시작 점검은 "통과"였습니다.
    ///
    /// 이 클래스는 모든 모드 메서드의 IL 토큰을 그 메서드의 제네릭 문맥으로 해석합니다(JIT와 같은 해석). 해석이
    /// <see cref="MissingMemberException"/>·<see cref="TypeLoadException"/>·<see cref="FileNotFoundException"/>으로 실패하면 JIT도 같은
    /// 이유로 실패하므로 확정 실패로 셉니다. 그리고 패치 클래스마다 같은 최상위 클래스 안에서 호출·정적 필드 접근으로 닿는 메서드를
    /// 따라가, 확정 실패에 닿는 패치 클래스를 <see cref="Result.BlockedPatchTypes"/>로 알려 줍니다(SceneDetector가 적용하지 않음).
    /// 읽기 전용이며 어떤 예외도 밖으로 내보내지 않습니다.
    /// </summary>
    public static partial class ModReferenceScanner
    {
        /// <summary>해석 실패 하나. <see cref="Method"/>는 참조가 들어 있는 모드 메서드(타입 로드 실패면 null).</summary>
        public sealed class Failure
        {
            public MethodBase Method;
            public string Description;

            /// <summary>
            /// <see cref="Method"/>가 선언된 형식. <c>Method.DeclaringType</c>을 쓰지 않습니다: 시그니처의 게임 형식이 사라진 메서드는 게임의 Mono에서
            /// <c>DeclaringType</c>을 읽는 것만으로 TypeLoadException이 납니다(.NET Framework는 안 남, 104차 감사, R45).
            /// </summary>
            public Type DeclaringType;

            public override string ToString() =>
                (Method == null ? "(모드 타입 로드)" : $"{DeclaringType?.FullName ?? "?"}.{Method.Name}") + " → " + Description;
        }

        public sealed class Result
        {
            internal Result(bool collectNames)
            {
                GameMemberNames = collectNames ? new HashSet<string>(StringComparer.Ordinal) : null;
            }

            public int ScannedMethods;
            /// <summary>해석에 성공한 서로 다른 외부 참조 수.</summary>
            public int ResolvedReferences;
            /// <summary>그중 게임·엔진 어셈블리(Assembly-CSharp, UnityEngine.*, Unity.*, steamworks) 멤버 수.</summary>
            public int GameReferences;
            /// <summary>확정 실패로 볼 수 없는 예외(예상하지 못한 형식). 문제로 세지 않고 신뢰도 판단에만 씁니다.</summary>
            public int UnknownErrors;
            public readonly List<Failure> Failures = new List<Failure>();
            /// <summary>확정 실패에 닿는 패치 클래스 → 이유. 적용하면 원본 메서드가 예외를 받습니다.</summary>
            public readonly Dictionary<Type, string> BlockedPatchTypes = new Dictionary<Type, string>();
            /// <summary>collectNames일 때만: 해석된 게임 멤버 이름("타입.멤버"). 테스트가 점검이 헛돌지 않는지 확인합니다.</summary>
            public readonly HashSet<string> GameMemberNames;
            public long ElapsedMs;

            /// <summary>
            /// 결과를 믿고 훅을 끌 만한지. 실패(+판단 불가)가 성공의 10%를 넘으면 게임이 아니라 점검 자체가 이상하다고 보고
            /// 훅을 끄지 않습니다(예: 다른 런타임에서 해석 방식이 다를 때 모드 전체가 꺼지는 것을 막음).
            /// </summary>
            public bool IsReliable => ResolvedReferences > 0 && (Failures.Count + UnknownErrors) * 10 <= ResolvedReferences;
        }

        /// <summary>토큰 → 멤버 해석. 테스트가 실패를 흉내 내려고 바꿔 끼웁니다.</summary>
        public delegate MemberInfo Resolver(Module module, int token, Type[] typeArgs, Type[] methodArgs);

        private static readonly Resolver DefaultResolver = (module, token, typeArgs, methodArgs) =>
            module.ResolveMember(token, typeArgs, methodArgs);

        private const BindingFlags DeclaredMembers = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        // 메타데이터 테이블 번호(토큰의 최상위 바이트).
        private const int TypeRefTable = 0x01, TypeDefTable = 0x02, FieldDefTable = 0x04, MethodDefTable = 0x06,
            MemberRefTable = 0x0A, TypeSpecTable = 0x1B, MethodSpecTable = 0x2B;

        private struct CacheEntry
        {
            public MemberInfo Member;
            public string Problem;
            public bool Definitive;
        }

        private sealed class Context
        {
            public Module Module;
            public Resolver Resolve;
            public Result Result;
            public readonly Dictionary<int, CacheEntry> TokenCache = new Dictionary<int, CacheEntry>();
            public readonly Dictionary<Module, bool> IsGameModule = new Dictionary<Module, bool>();
            /// <summary>메서드 토큰 → 그 메서드가 부르는 모드 메서드(정적 필드 접근이면 그 타입의 정적 생성자) 토큰.</summary>
            public readonly Dictionary<int, HashSet<int>> Callees = new Dictionary<int, HashSet<int>>();
            /// <summary>메서드 토큰 → 첫 확정 실패 설명.</summary>
            public readonly Dictionary<int, string> BrokenMethods = new Dictionary<int, string>();
            /// <summary>메서드 목록 조회 자체가 실패한 타입 → 첫 확정 실패 설명.</summary>
            public readonly Dictionary<Type, string> BrokenTypes = new Dictionary<Type, string>();
            public readonly HashSet<(int Method, string Problem)> ReportedProblems = new HashSet<(int, string)>();
            public readonly Dictionary<int, MethodBase> MethodsByToken = new Dictionary<int, MethodBase>();
            /// <summary>메서드 토큰 → 선언 형식. <c>MethodBase.DeclaringType</c>은 Mono에서 던질 수 있어 훑을 때 적어 둡니다(<see cref="Failure.DeclaringType"/>).</summary>
            public readonly Dictionary<int, Type> DeclaringTypes = new Dictionary<int, Type>();
            public readonly Dictionary<Type, List<MethodBase>> MethodsByType = new Dictionary<Type, List<MethodBase>>();
            public readonly HashSet<int> CountedTokens = new HashSet<int>();
        }

        /// <param name="assembly">점검할 모드 어셈블리.</param>
        /// <param name="isPatchClass">Harmony 패치 클래스인지(예외를 던지면 패치 클래스가 아닌 것으로 봄 — Harmony가 따로 실패를 기록).</param>
        /// <param name="collectNames">해석된 게임 멤버 이름을 모을지(테스트용).</param>
        /// <param name="resolver">토큰 해석기(테스트용). null이면 <see cref="Module.ResolveMember(int, Type[], Type[])"/>.</param>
        public static Result Scan(Assembly assembly, Func<Type, bool> isPatchClass, bool collectNames = false, Resolver resolver = null)
        {
            var result = new Result(collectNames);
            var sw = Stopwatch.StartNew();
            if (assembly == null)
            {
                result.UnknownErrors++;
                result.ElapsedMs = sw.ElapsedMilliseconds;
                return result;
            }
            try
            {
                var ctx = new Context { Module = assembly.ManifestModule, Resolve = resolver ?? DefaultResolver, Result = result };
                var types = GetLoadableTypes(assembly, result);

                foreach (var type in types)
                {
                    InspectTypeMetadata(ctx, type);

                    var declared = new List<MethodBase>();
                    foreach (var method in GetDeclaredMethods(type, ctx))
                    {
                        declared.Add(method);
                        result.ScannedMethods++;
                        ctx.MethodsByToken[method.MetadataToken] = method;
                        ctx.DeclaringTypes[method.MetadataToken] = type;
                        ScanMethod(ctx, method);
                    }
                    ctx.MethodsByType[type] = declared;
                }

                if (isPatchClass != null)
                    FindBlockedPatchTypes(ctx, types, isPatchClass);
            }
            catch (Exception ex)
            {
                // 점검이 스스로 깨지면 아무것도 끄지 않습니다(판단 불가로만 남김).
                result.UnknownErrors++;
                result.BlockedPatchTypes.Clear();
                result.Failures.Add(new Failure { Description = "참조 점검 자체 오류: " + ex.Message });
            }

            result.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }

        /// <summary><see cref="Assembly.GetTypes"/>가 일부 타입 로드 실패로 던져도 나머지 타입을 돌려줍니다. 실패는 확정 실패로 남깁니다.</summary>
        public static List<Type> GetLoadableTypes(Assembly assembly, Result result = null)
        {
            var list = new List<Type>();
            if (assembly == null)
                return list;
            try
            {
                list.AddRange(assembly.GetTypes());
            }
            catch (ReflectionTypeLoadException ex)
            {
                foreach (var type in ex.Types)
                {
                    if (type != null)
                        list.Add(type);
                }
                if (result != null && ex.LoaderExceptions != null)
                {
                    var seenMessages = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var loaderException in ex.LoaderExceptions)
                    {
                        if (loaderException == null)
                            continue;
                        if (IsDefinitive(loaderException))
                        {
                            if (seenMessages.Add(loaderException.Message ?? string.Empty))
                                result.Failures.Add(new Failure { Description = loaderException.Message });
                        }
                        else
                        {
                            result.UnknownErrors++;
                        }
                    }
                }
            }
            return list;
        }

        private static void InspectTypeMetadata(Context ctx, Type type)
        {
            try
            {
                _ = type.BaseType;
                _ = type.GetInterfaces();
                foreach (var field in type.GetFields(DeclaredMembers))
                    _ = field.FieldType;
            }
            catch (Exception ex)
            {
                RecordTypeProblem(ctx, type, ex);
            }
        }

        /// <summary>타입 자체를 읽지 못한 것을 적습니다. 확실한 깨짐이 아니면(환경 문제 등) 수만 셉니다.</summary>
        private static void RecordTypeProblem(Context ctx, Type type, Exception ex)
        {
            if (!IsDefinitive(ex))
            {
                ctx.Result.UnknownErrors++;
                return;
            }

            string problem = $"{type.Name}: {ex.Message}";
            if (!ctx.BrokenTypes.ContainsKey(type))
                ctx.BrokenTypes[type] = problem;
            RecordProblem(ctx, null, problem, definitive: true);
        }

        private static IEnumerable<MethodBase> GetDeclaredMethods(Type type, Context ctx = null)
        {
            MethodBase[] methods;
            ConstructorInfo[] ctors;
            try
            {
                methods = type.GetMethods(DeclaredMembers);
                ctors = type.GetConstructors(DeclaredMembers);
            }
            catch (Exception ex)
            {
                if (ctx != null)
                    RecordTypeProblem(ctx, type, ex);
                yield break;
            }

            foreach (var m in methods)
                yield return m;
            foreach (var c in ctors)
                yield return c;
        }

        private static void ScanMethod(Context ctx, MethodBase method)
        {
            ValidateMethodSignature(ctx, method);

            byte[] il = ReadAndValidateMethodBody(ctx, method);
            if (il == null || il.Length == 0)
                return;

            GetGenericContext(method, out Type[] typeArgs, out Type[] methodArgs);
            WalkInstructions(ctx, method, il, typeArgs, methodArgs);
        }

        private static void ValidateMethodSignature(Context ctx, MethodBase method)
        {
            // 시그니처(매개변수·반환형)에 사라진 타입이 있으면 이 메서드도 불릴 때 실패합니다.
            try
            {
                foreach (var p in method.GetParameters())
                    _ = p.ParameterType;
                if (method is MethodInfo mi)
                    _ = mi.ReturnType;
            }
            catch (Exception ex)
            {
                RecordProblem(ctx, method, ex.Message, IsDefinitive(ex));
            }
        }

        private static byte[] ReadAndValidateMethodBody(Context ctx, MethodBase method)
        {
            try
            {
                var body = method.GetMethodBody();
                if (body == null)
                    return null;
                // 지역 변수 타입과 catch 절 예외 타입도 JIT가 해석하므로 명시적으로 만져 확인합니다(R15).
                foreach (var local in body.LocalVariables)
                    _ = local.LocalType;
                foreach (var clause in body.ExceptionHandlingClauses)
                {
                    if (clause.Flags == ExceptionHandlingClauseOptions.Clause)
                        _ = clause.CatchType;
                }
                return body.GetILAsByteArray();
            }
            catch (Exception ex)
            {
                RecordProblem(ctx, method, ex.Message, IsDefinitive(ex));
                return null;
            }
        }

        private static void GetGenericContext(MethodBase method, out Type[] typeArgs, out Type[] methodArgs)
        {
            typeArgs = null;
            methodArgs = null;
            try
            {
                if (method.DeclaringType != null && method.DeclaringType.IsGenericType)
                    typeArgs = method.DeclaringType.GetGenericArguments();
                if (method.IsGenericMethod)
                    methodArgs = method.GetGenericArguments();
            }
            catch
            {
                // 문맥을 못 얻으면 문맥 없이 해석합니다(실패는 판단 불가로 셈).
            }
        }

        private static void WalkInstructions(Context ctx, MethodBase method, byte[] il, Type[] typeArgs, Type[] methodArgs)
        {
            int pos = 0;
            bool unknown;
            while (IlReader.TryRead(il, ref pos, out OpCode op, out int operand, out unknown))
            {
                if (IlReader.IsMemberToken(op.OperandType) && operand + 4 <= il.Length)
                    HandleToken(ctx, method, BitConverter.ToInt32(il, operand), op.OperandType, typeArgs, methodArgs);
            }

            // 모르는 명령: 이 메서드의 나머지는 읽지 않습니다(위치를 잃으면 엉뚱한 바이트를 토큰으로 읽음).
            if (unknown)
                ctx.Result.UnknownErrors++;
        }

        private static void HandleToken(Context ctx, MethodBase method, int token, OperandType operandType, Type[] typeArgs, Type[] methodArgs)
        {
            int table = (int)((uint)token >> 24);
            switch (table)
            {
                case MethodDefTable:
                    AddCallee(ctx, method, token);
                    AddStateMachineMoveNextEdge(ctx, method, token, typeArgs, methodArgs);
                    return;
                case FieldDefTable:
                    // 다른 모드 타입의 정적 필드를 건드리면 그 타입의 정적 생성자가 돕니다(예: 바깥 클래스의 LazyFieldRef 필드).
                    if (operandType == OperandType.InlineField)
                        AddStaticConstructorEdge(ctx, method, token, typeArgs, methodArgs);
                    return;
                case TypeDefTable:
                    return;
                case TypeRefTable:
                case MemberRefTable:
                case TypeSpecTable:
                case MethodSpecTable:
                    break;
                default:
                    return;
            }

            CacheEntry entry = ResolveCached(ctx, token, typeArgs, methodArgs);
            bool firstTime = ctx.CountedTokens.Add(token);

            if (entry.Member == null)
            {
                if (entry.Definitive)
                    RecordProblem(ctx, method, entry.Problem, definitive: true);
                else if (firstTime)
                    ctx.Result.UnknownErrors++;
                return;
            }

            if (firstTime)
            {
                ctx.Result.ResolvedReferences++;
                if (IsGameMember(ctx, entry.Member))
                {
                    ctx.Result.GameReferences++;
                    ctx.Result.GameMemberNames?.Add(DescribeMember(entry.Member));
                }
            }

            AddModCallee(ctx, method, entry.Member);
        }

        /// <summary>제네릭 문맥이 없으면 같은 토큰은 한 번만 풀어 둡니다(문맥이 있으면 같은 토큰도 다른 형식이 됩니다).</summary>
        private static CacheEntry ResolveCached(Context ctx, int token, Type[] typeArgs, Type[] methodArgs)
        {
            if (typeArgs != null || methodArgs != null)
                return Resolve(ctx, token, typeArgs, methodArgs);
            if (!ctx.TokenCache.TryGetValue(token, out var entry))
            {
                entry = Resolve(ctx, token, null, null);
                ctx.TokenCache[token] = entry;
            }
            return entry;
        }

        /// <summary>닫힌 제네릭 모드 타입(LazyFieldRef&lt;게임타입, …&gt;)의 메서드처럼 MemberRef로 가리킨 모드 멤버도 호출 관계에 넣습니다.</summary>
        private static void AddModCallee(Context ctx, MethodBase caller, MemberInfo member)
        {
            if (member.Module != ctx.Module)
                return;
            if (member is MethodBase callee)
                AddCallee(ctx, caller, callee.MetadataToken);
            else if (member is FieldInfo field && field.IsStatic && field.DeclaringType?.TypeInitializer is ConstructorInfo cctor)
                AddCallee(ctx, caller, cctor.MetadataToken);
        }

        private static void AddStateMachineMoveNextEdge(Context ctx, MethodBase caller, int methodToken, Type[] typeArgs, Type[] methodArgs)
        {
            if (ctx.Module == null)
                return;
            try
            {
                var callee = ctx.Module.ResolveMethod(methodToken, typeArgs, methodArgs);
                if (!(callee is ConstructorInfo ctor) || ctor.DeclaringType == null)
                    return;

                var stateType = ctor.DeclaringType;
                if (!typeof(System.Collections.IEnumerator).IsAssignableFrom(stateType) &&
                    !typeof(System.Runtime.CompilerServices.IAsyncStateMachine).IsAssignableFrom(stateType))
                {
                    return;
                }

                var moveNext = stateType.GetMethod("MoveNext", DeclaredMembers);
                if (moveNext != null)
                    AddCallee(ctx, caller, moveNext.MetadataToken);
            }
            catch
            {
                // 상태 머신 판별 실패 시 호출 간선만 생략합니다(토큰 자체는 ScanMethod에서 따로 검증됨).
            }
        }

        private static CacheEntry Resolve(Context ctx, int token, Type[] typeArgs, Type[] methodArgs)
        {
            try
            {
                var member = ctx.Resolve(ctx.Module, token, typeArgs, methodArgs);
                if (member != null)
                    return new CacheEntry { Member = member };
                return new CacheEntry { Problem = $"토큰 0x{token:x8}을 해석하지 못했습니다", Definitive = false };
            }
            catch (Exception ex)
            {
                return new CacheEntry { Problem = ex.Message, Definitive = IsDefinitive(ex) };
            }
        }

        /// <summary>JIT도 같은 이유로 실패하는 예외인지. 제네릭 문맥 문제처럼 점검 쪽 한계일 수 있는 예외는 제외합니다.</summary>
        internal static bool IsDefinitive(Exception ex)
        {
            if (ex is TargetInvocationException tie && tie.InnerException != null)
                ex = tie.InnerException;
            return ex is MissingMemberException || ex is TypeLoadException ||
                ex is FileNotFoundException || ex is FileLoadException;
        }
    }
}
