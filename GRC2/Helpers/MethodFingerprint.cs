using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;

namespace GRC2.Helpers
{
    /// <summary>
    /// 메서드 본문의 지문(2026-12-12, 111차 감사, 알려진_문제 R47). 게임 업데이트 뒤 "훅은 그대로 걸리는데 게임 쪽 내용이 바뀐" 메서드를 찾는 데 씁니다.
    ///
    /// 게임을 다시 빌드하면 메타데이터 토큰 번호와 컴파일러가 만든 이름의 번호(<c>&lt;coFoo&gt;d__12</c>)는 내용이 같아도 달라집니다.
    /// 그래서 토큰 대신 가리키는 멤버의 이름을, 번호를 뺀 채로 섞습니다. 코루틴은 내용이 상태 기계의 <c>MoveNext</c>에 있으므로 그것까지 섞습니다.
    /// </summary>
    internal static class MethodFingerprint
    {
        private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        // <coFoo>d__12, <Foo>b__12_0, <>c__DisplayClass12_0, <>9__12_0, <local>5__2, <Foo>g__Local|12_0
        private static readonly Regex CompilerNumber =
            new Regex(@"(?<=>[a-z0-9]?__(?:DisplayClass)?|\|)[0-9]+(?:_[0-9]+)?", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>16진 8자리 지문. 본문이 없거나 읽을 수 없으면 null입니다(예외를 던지지 않음).</summary>
        internal static string Compute(MethodBase method)
        {
            try
            {
                uint hash = 2166136261;
                return method != null && Mix(ref hash, method, followStateMachine: true) ? hash.ToString("x8", CultureInfo.InvariantCulture) : null;
            }
            catch (Exception)
            {
                return null; // 본문이 사라진 형식을 쓰면 해석이 던집니다. 부르는 쪽이 "바뀜"으로 봅니다.
            }
        }

        /// <summary>
        /// 검증 빌드의 지문 <paramref name="tested"/>(키 <c>형식.메서드</c>)와 달라진 메서드 이름(서수 정렬). 표에 없는 메서드는 건너뜁니다.
        /// </summary>
        internal static List<string> FindChanged(IEnumerable<MethodBase> methods, IReadOnlyDictionary<string, string> tested)
        {
            var changed = new List<string>();
            if (methods == null || tested == null)
                return changed;
            foreach (MethodBase method in methods)
            {
                if (method == null)
                    continue;
                string name = Core.GameCompatibility.FormatPatchedMethod(method);
                if (tested.TryGetValue(name, out string expected) && Compute(method) != expected)
                    changed.Add(name);
            }
            changed.Sort(StringComparer.Ordinal);
            return changed;
        }

        private static bool Mix(ref uint hash, MethodBase method, bool followStateMachine)
        {
            byte[] il = method.GetMethodBody()?.GetILAsByteArray();
            if (il == null || method.Module == null)
                return false;

            Type[] typeArgs = method.DeclaringType != null && method.DeclaringType.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
            Type[] methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
            MethodBase stateMachine = null;
            int pos = 0;
            bool unknown;
            while (IlReader.TryRead(il, ref pos, out OpCode op, out int operand, out unknown))
            {
                Mix(ref hash, op.Value);
                if (IlReader.IsMemberToken(op.OperandType))
                {
                    if (operand + 4 > il.Length)
                        return false;
                    MemberInfo member = method.Module.ResolveMember(BitConverter.ToInt32(il, operand), typeArgs, methodArgs);
                    Mix(ref hash, Describe(member));
                    if (followStateMachine && op.Value == OpCodes.Newobj.Value && member != null && member.DeclaringType != null &&
                        member.DeclaringType.DeclaringType == method.DeclaringType &&
                        member.DeclaringType.Name.StartsWith("<" + method.Name + ">d__", StringComparison.Ordinal))
                    {
                        stateMachine = member.DeclaringType.GetMethod("MoveNext", Declared);
                    }
                }
                else if (op.OperandType == OperandType.InlineString)
                {
                    if (operand + 4 > il.Length)
                        return false;
                    Mix(ref hash, method.Module.ResolveString(BitConverter.ToInt32(il, operand)));
                }
                else if (op.OperandType != OperandType.InlineSig)
                {
                    for (int i = operand; i < pos; i++)
                        Mix(ref hash, il[i]);
                }
            }

            if (unknown)
                return false;
            return stateMachine == null || Mix(ref hash, stateMachine, followStateMachine: false);
        }

        /// <summary>
        /// 멤버를 이름으로 적습니다. <c>MemberInfo.ToString()</c>은 Mono와 .NET Framework의 표기가 다르고, <c>Type.FullName</c>은 제네릭 인자에
        /// 어셈블리 버전이 붙으므로 쓰지 않습니다(표는 테스트가 만들고 비교는 게임의 Mono에서 함).
        /// </summary>
        internal static string Describe(MemberInfo member)
        {
            if (member == null)
                return "";

            string text;
            if (member is Type type)
            {
                text = TypeName(type);
            }
            else
            {
                var sb = new StringBuilder(64);
                AppendTypeName(sb, member.DeclaringType);
                sb.Append("::");
                sb.Append(member.Name);
                if (member is MethodBase method)
                {
                    if (method.IsGenericMethod)
                    {
                        sb.Append('<');
                        AppendTypeNames(sb, method.GetGenericArguments());
                        sb.Append('>');
                    }
                    sb.Append('(');
                    AppendParameterTypeNames(sb, method.GetParameters());
                    sb.Append(')');
                }
                text = sb.ToString();
            }
            return DropCompilerNumbers(text);
        }

        internal static string DropCompilerNumbers(string text) =>
            string.IsNullOrEmpty(text) || text.IndexOf('>') < 0 ? text : CompilerNumber.Replace(text, "");

        private static string TypeName(Type type)
        {
            if (type == null)
                return "";
            if (!type.HasElementType && !type.IsGenericType)
                return type.Name;
            var sb = new StringBuilder(32);
            AppendTypeName(sb, type);
            return sb.ToString();
        }

        private static void AppendTypeName(StringBuilder sb, Type type)
        {
            if (type == null)
                return;
            if (type.HasElementType)
            {
                AppendTypeName(sb, type.GetElementType());
                sb.Append(type.IsArray ? "[]" : type.IsByRef ? "&" : "*");
                return;
            }
            if (!type.IsGenericType)
            {
                sb.Append(type.Name);
                return;
            }
            sb.Append(type.Name);
            sb.Append('[');
            AppendTypeNames(sb, type.GetGenericArguments());
            sb.Append(']');
        }

        private static void AppendTypeNames(StringBuilder sb, Type[] types)
        {
            if (types == null)
                return;
            for (int i = 0; i < types.Length; i++)
            {
                if (i > 0)
                    sb.Append(',');
                AppendTypeName(sb, types[i]);
            }
        }

        private static void AppendParameterTypeNames(StringBuilder sb, ParameterInfo[] parameters)
        {
            if (parameters == null)
                return;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i > 0)
                    sb.Append(',');
                AppendTypeName(sb, parameters[i].ParameterType);
            }
        }

        private static void Mix(ref uint hash, int value)
        {
            unchecked
            {
                for (int shift = 0; shift < 32; shift += 8)
                    hash = (hash ^ (byte)(value >> shift)) * 16777619;
            }
        }

        private static void Mix(ref uint hash, string text)
        {
            unchecked
            {
                foreach (char c in text)
                    hash = (hash ^ c) * 16777619;
                hash = (hash ^ 0xFFFF) * 16777619;
            }
        }
    }
}
