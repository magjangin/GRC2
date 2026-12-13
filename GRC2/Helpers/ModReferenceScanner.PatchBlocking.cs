using System;
using System.Collections.Generic;
using System.Reflection;

namespace GRC2.Helpers
{
    public static partial class ModReferenceScanner
    {
        private static void RecordProblem(Context ctx, MethodBase method, string problem, bool definitive)
        {
            if (!definitive)
            {
                ctx.Result.UnknownErrors++;
                return;
            }

            int key = method?.MetadataToken ?? 0;
            if (!ctx.ReportedProblems.Add((key, problem)))
                return; // 같은 메서드가 같은 멤버를 여러 번 써도 한 번만 남깁니다.
            if (method != null && !ctx.BrokenMethods.ContainsKey(key))
                ctx.BrokenMethods[key] = problem;
            ctx.DeclaringTypes.TryGetValue(key, out Type declaringType);
            ctx.Result.Failures.Add(new Failure { Method = method, DeclaringType = declaringType, Description = problem });
        }

        private static void AddCallee(Context ctx, MethodBase caller, int calleeToken)
        {
            if (!ctx.Callees.TryGetValue(caller.MetadataToken, out var set))
            {
                set = new HashSet<int>();
                ctx.Callees[caller.MetadataToken] = set;
            }
            set.Add(calleeToken);
        }

        private static void AddStaticConstructorEdge(Context ctx, MethodBase method, int fieldToken, Type[] typeArgs, Type[] methodArgs)
        {
            try
            {
                // 같은 타입의 정적 필드도 간선을 둡니다. 바깥 클래스의 도우미 메서드가 자기 정적 필드를 쓰면,
                // 그 메서드에 닿은 패치가 바깥 클래스의 정적 생성자까지 닿기 때문입니다.
                var field = ctx.Module.ResolveField(fieldToken, typeArgs, methodArgs);
                if (field == null || !field.IsStatic)
                    return;
                var cctor = field.DeclaringType?.TypeInitializer;
                if (cctor != null)
                    AddCallee(ctx, method, cctor.MetadataToken);
            }
            catch (Exception ex)
            {
                if (IsDefinitive(ex))
                    RecordProblem(ctx, method, ex.Message, definitive: true);
            }
        }

        private static bool IsGameMember(Context ctx, MemberInfo member)
        {
            Module module;
            try { module = member is Type t ? t.Module : member.Module; }
            catch { return false; }
            if (module == null)
                return false;

            if (!ctx.IsGameModule.TryGetValue(module, out bool isGame))
            {
                string name = null;
                try { name = module.Assembly.GetName().Name; } catch { }
                isGame = IsGameAssemblyName(name);
                ctx.IsGameModule[module] = isGame;
            }
            return isGame;
        }

        /// <summary>게임·엔진 쪽 어셈블리 이름인지(통계용).</summary>
        internal static bool IsGameAssemblyName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            return name.StartsWith("Assembly-CSharp", StringComparison.Ordinal) ||
                name.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                name.StartsWith("Unity.", StringComparison.Ordinal) ||
                string.Equals(name, "com.rlabrecque.steamworks.net", StringComparison.Ordinal);
        }

        private static string DescribeMember(MemberInfo member)
        {
            if (member is Type type)
                return type.FullName ?? type.Name;
            return (member.DeclaringType?.Name ?? "?") + "." + member.Name;
        }

        /// <summary>
        /// 패치 클래스마다 자기 메서드(중첩 타입 포함)에서 시작해, 같은 최상위 클래스 안에서 호출·정적 필드 접근으로 닿는 메서드를 따라갑니다.
        /// 다른 최상위 클래스(AlbumManager 등)로는 따라가지 않습니다. 그쪽 실패는 보고만 하고 훅은 끄지 않습니다
        /// (여러 훅이 공유하는 도우미 하나 때문에 관계없는 훅까지 꺼지지 않게).
        /// </summary>
        private static void FindBlockedPatchTypes(Context ctx, List<Type> types, Func<Type, bool> isPatchClass)
        {
            if (ctx.BrokenMethods.Count == 0 && ctx.BrokenTypes.Count == 0)
                return;

            var typesByOutermost = new Dictionary<Type, List<Type>>();
            foreach (var t in types)
            {
                var outer = Outermost(t);
                if (!typesByOutermost.TryGetValue(outer, out var group))
                {
                    group = new List<Type>();
                    typesByOutermost[outer] = group;
                }
                group.Add(t);
            }

            foreach (var type in types)
            {
                bool isPatch;
                try { isPatch = isPatchClass(type); }
                catch { isPatch = false; }
                if (!isPatch)
                    continue;

                string reason = null;
                var outermost = Outermost(type);
                var visited = new HashSet<int>();
                var queue = new Queue<int>();
                if (typesByOutermost.TryGetValue(outermost, out var groupTypes))
                {
                    foreach (var t in groupTypes)
                    {
                        if (!IsSameOrNested(t, type))
                            continue;
                        if (reason == null && ctx.BrokenTypes.TryGetValue(t, out var typeProblem))
                            reason = typeProblem;
                        if (ctx.MethodsByType.TryGetValue(t, out var methods))
                        {
                            foreach (var m in methods)
                            {
                                if (visited.Add(m.MetadataToken))
                                    queue.Enqueue(m.MetadataToken);
                            }
                        }
                    }
                }

                while (queue.Count > 0 && reason == null)
                {
                    int token = queue.Dequeue();
                    if (ctx.BrokenMethods.TryGetValue(token, out var problem))
                    {
                        ctx.MethodsByToken.TryGetValue(token, out var brokenMethod);
                        reason = (brokenMethod == null ? "" : $"{ctx.DeclaringTypes[token].Name}.{brokenMethod.Name}: ") + problem;
                        break;
                    }

                    if (!ctx.Callees.TryGetValue(token, out var callees))
                        continue;
                    foreach (var callee in callees)
                    {
                        if (!ctx.DeclaringTypes.TryGetValue(callee, out var calleeType))
                        {
                            string missingReason = TryGetBrokenCalleeReason(ctx, callee, outermost);
                            if (missingReason != null)
                            {
                                reason = missingReason;
                                break;
                            }
                            continue;
                        }

                        if (Outermost(calleeType) != outermost)
                            continue;

                        if (TryGetBrokenHierarchyReason(ctx, calleeType, outermost, out var hierarchyReason))
                        {
                            reason = hierarchyReason;
                            break;
                        }

                        if (visited.Add(callee))
                            queue.Enqueue(callee);
                    }
                }

                if (reason != null)
                    ctx.Result.BlockedPatchTypes[type] = reason;
            }
        }

        private static string TryGetBrokenCalleeReason(Context ctx, int calleeToken, Type outermost)
        {
            try
            {
                var resolved = ctx.Module.ResolveMethod(calleeToken);
                if (resolved?.DeclaringType == null || Outermost(resolved.DeclaringType) != outermost)
                    return null;

                if (TryGetBrokenHierarchyReason(ctx, resolved.DeclaringType, outermost, out var brokenReason))
                    return brokenReason;
            }
            catch (Exception ex)
            {
                if (IsDefinitive(ex))
                    return ex.Message;
            }

            return null;
        }

        private static bool TryGetBrokenHierarchyReason(Context ctx, Type candidate, Type outermost, out string reason)
        {
            for (var t = candidate; t != null; t = t.DeclaringType)
            {
                if (ctx.BrokenTypes.TryGetValue(t, out reason))
                    return true;
                if (t == outermost)
                    break;
            }

            reason = null;
            return false;
        }

        private static Type Outermost(Type type)
        {
            while (type.DeclaringType != null)
                type = type.DeclaringType;
            return type;
        }

        private static bool IsSameOrNested(Type candidate, Type container)
        {
            for (var t = candidate; t != null; t = t.DeclaringType)
            {
                if (t == container)
                    return true;
            }
            return false;
        }
    }
}
