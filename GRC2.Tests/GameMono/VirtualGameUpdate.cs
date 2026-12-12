using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace GRC2.Tests.GameMono
{
    /// <summary>
    /// 게임의 <c>Assembly-CSharp.dll</c> 사본을 고쳐 "게임이 이렇게 업데이트되면"을 만듭니다(2026-12-12, 104차 감사, 알려진_문제 R45).
    /// 원본은 읽기만 하고, 고친 사본은 임시 폴더에만 있다가 지워집니다.
    /// </summary>
    internal sealed class VirtualGameUpdate : IDisposable
    {
        private readonly AssemblyDefinition _assembly;

        public string Folder { get; }

        public VirtualGameUpdate()
        {
            string managed = Path.Combine(TestAssemblyResolver.GamePath, "GUNVOLT_RECORDS_Cychronicle_Data", "Managed");
            Folder = Path.Combine(Path.GetTempPath(), "grc2-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managed);
            _assembly = AssemblyDefinition.ReadAssembly(Path.Combine(managed, "Assembly-CSharp.dll"),
                new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
        }

        /// <summary>이름이 같은 형식이 여럿이면(MusicData 등) <paramref name="methodName"/>이 있는 것.</summary>
        private TypeDefinition FindType(string name, string methodName = null) =>
            _assembly.MainModule.GetTypes().Single(t => t.Name == name && (methodName == null || t.Methods.Any(m => m.Name == methodName)));

        private static MethodDefinition FindMethod(TypeDefinition type, string name) => type.Methods.Single(m => m.Name == name);

        /// <summary>같은 이름의 메서드를 하나 더 넣습니다. <paramref name="parameterless"/>면 인자가 없는 것, 아니면 원본 인자 뒤에 int가 하나 더 붙은 것.</summary>
        public VirtualGameUpdate AddOverload(string typeName, string methodName, bool parameterless)
        {
            TypeDefinition type = FindType(typeName, methodName);
            MethodDefinition original = FindMethod(type, methodName);
            var overload = new MethodDefinition(methodName,
                original.Attributes & ~MethodAttributes.Virtual & ~MethodAttributes.Abstract & ~MethodAttributes.NewSlot, original.ReturnType);
            if (!parameterless)
            {
                foreach (ParameterDefinition parameter in original.Parameters)
                    overload.Parameters.Add(new ParameterDefinition(parameter.Name, ParameterAttributes.None, parameter.ParameterType)); // 기본값 표시만 옮기면 Mono가 멈춥니다.
                overload.Parameters.Add(new ParameterDefinition("addedByUpdate", ParameterAttributes.None, _assembly.MainModule.TypeSystem.Int32));
            }
            ILProcessor il = overload.Body.GetILProcessor();
            il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Throw);
            type.Methods.Insert(type.Methods.IndexOf(original), overload); // 원본보다 앞에 넣어 "첫 번째를 고르는" 구현도 걸리게 합니다.
            return this;
        }

        /// <summary>
        /// 모드가 코드로 직접 쓰는 <c>Assembly-CSharp</c>의 형식·메서드·필드. 형식은 <c>T:이름</c>, 멤버는 <c>M:형식::이름</c>·<c>F:형식::이름</c>이고
        /// <see cref="Remove"/>에 그대로 넘깁니다. 이름으로 찾는 필드(필드 계약)는 참조가 아니라서 들어 있지 않습니다.
        /// </summary>
        public static string[] ReferencesUsedByMod()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GRC2.dll");
            using (AssemblyDefinition mod = AssemblyDefinition.ReadAssembly(path))
            {
                IEnumerable<string> types = mod.MainModule.GetTypeReferences()
                    .Where(t => t.Scope.Name == "Assembly-CSharp").Select(t => "T:" + t.FullName);
                IEnumerable<string> members = mod.MainModule.GetMemberReferences()
                    .Where(m => m.DeclaringType.Scope.Name == "Assembly-CSharp" && !m.DeclaringType.IsGenericInstance && m.Name != ".ctor")
                    .Select(m => (m is FieldReference ? "F:" : "M:") + m.DeclaringType.FullName + "::" + m.Name);
                return types.Concat(members).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            }
        }

        /// <summary>형식이나 멤버의 이름을 바꿔 모드가 보기에 사라지게 합니다(실제로 지우면 게임 DLL 안의 다른 참조가 깨져 저장되지 않음).</summary>
        public VirtualGameUpdate Remove(string reference)
        {
            string[] parts = reference.Substring(2).Split(new[] { "::" }, StringSplitOptions.None);
            TypeDefinition type = _assembly.MainModule.GetType(parts[0]);
            if (reference[0] == 'T')
            {
                type.Name += "V2";
                return this;
            }

            // 상위 형식에서 물려받은 멤버면 선언한 형식을 찾아 올라갑니다.
            for (; type != null; type = type.BaseType?.Resolve())
            {
                var members = reference[0] == 'F'
                    ? type.Fields.Where(f => f.Name == parts[1]).Cast<IMemberDefinition>().ToArray()
                    : type.Methods.Where(m => m.Name == parts[1]).Cast<IMemberDefinition>().ToArray();
                if (members.Length == 0)
                    continue;
                foreach (IMemberDefinition member in members)
                    member.Name += "V2";
                return this;
            }
            throw new InvalidOperationException("게임 DLL에 없는 참조: " + reference);
        }

        /// <summary>메서드 본문(코루틴이면 상태 기계의 <c>MoveNext</c>) 맨 앞에 아무 일도 하지 않는 명령을 넣어 내용만 바꿉니다.</summary>
        public VirtualGameUpdate ChangeBody(string typeName, string methodName, bool stateMachine = false)
        {
            TypeDefinition type = FindType(typeName, methodName);
            MethodDefinition method = stateMachine
                ? FindMethod(type.NestedTypes.Single(t => t.Name.StartsWith("<" + methodName + ">d__", StringComparison.Ordinal)), "MoveNext")
                : FindMethod(type, methodName);
            method.Body.GetILProcessor().InsertBefore(method.Body.Instructions[0], Instruction.Create(OpCodes.Nop));
            return this;
        }

        /// <summary>
        /// 내용은 그대로인 채 다시 빌드된 것처럼, 새 형식을 맨 앞에 넣어 토큰 번호를 밀고 컴파일러가 만든 형식·멤버의 번호를 바꿉니다.
        /// </summary>
        public VirtualGameUpdate Renumber()
        {
            var added = new TypeDefinition("IntiCreates", "AddedByUpdate", TypeAttributes.Class, _assembly.MainModule.TypeSystem.Object);
            for (int i = 0; i < 5; i++)
                added.Fields.Add(new FieldDefinition("f" + i, FieldAttributes.Public, _assembly.MainModule.TypeSystem.Int32));
            _assembly.MainModule.Types.Insert(1, added);

            var number = new System.Text.RegularExpressions.Regex(@"(?<=>[a-z]__)\d+");
            foreach (TypeDefinition type in _assembly.MainModule.GetTypes().ToArray())
            {
                type.Name = number.Replace(type.Name, m => (int.Parse(m.Value) + 1000).ToString());
                foreach (MethodDefinition method in type.Methods)
                    method.Name = number.Replace(method.Name, m => (int.Parse(m.Value) + 1000).ToString());
            }
            return this;
        }

        private FieldDefinition FindField(Type owner, string name)
        {
            TypeDefinition type = _assembly.MainModule.GetType(owner.FullName.Replace('+', '/'));
            for (; type != null; type = type.BaseType?.Resolve())
            {
                FieldDefinition field = type.Fields.SingleOrDefault(f => f.Name == name);
                if (field != null)
                    return field;
            }
            return null;
        }

        /// <summary>이름으로 찾는 필드(<c>GameCompatibility.FieldContracts</c>)의 이름을 바꿉니다.</summary>
        public VirtualGameUpdate RenameField(Type owner, string name)
        {
            FindField(owner, name).Name += "V2";
            return this;
        }

        /// <summary>필드의 형식을 바꿉니다(int·bool·클래스 → long, long → int).</summary>
        public VirtualGameUpdate ChangeFieldType(Type owner, string name)
        {
            FindField(owner, name).FieldType = _assembly.MainModule.TypeSystem.Int64;
            return this;
        }

        /// <summary>enum 값이나 const 값을 옮깁니다(예: 원본 곡이 늘어 <c>MusicID</c> 번호가 밀림).</summary>
        public VirtualGameUpdate ShiftConstant(string ownerFullName, string name)
        {
            FieldDefinition field = _assembly.MainModule.GetType(ownerFullName.Replace('+', '/')).Fields.Single(f => f.Name == name && f.HasConstant);
            field.Constant = Convert.ChangeType(Convert.ToInt32(field.Constant) + 1, field.Constant.GetType());
            return this;
        }

        /// <summary>이 DLL에 그 메서드가 있는지(SteamAPI·TMP_Text처럼 다른 DLL의 대상은 false).</summary>
        public bool Contains(string typeName, string methodName) =>
            _assembly.MainModule.GetTypes().Any(t => t.Name == typeName && t.Methods.Any(m => m.Name == methodName));

        /// <summary>고친 DLL을 쓰고 게임 Mono에서 모드의 시작 경로만 돌립니다(<see cref="GameMonoGuest"/>의 start 모드).</summary>
        public ILookup<string, string> Run(string mode = "start")
        {
            _assembly.MainModule.Mvid = Guid.NewGuid();
            _assembly.Write(Path.Combine(Folder, "Assembly-CSharp.dll"));
            ILookup<string, string> report = AuditRound103Tests.RunInGameMono(mode, overrideFolder: Folder);
            Xunit.Assert.Equal(_assembly.MainModule.Mvid.ToString(), report["game_mvid"].Single()); // 원본이 로드되면 시험이 헛돕니다.
            return report;
        }

        public void Dispose()
        {
            _assembly.Dispose();
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }
}
