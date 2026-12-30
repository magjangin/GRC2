using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using MelonLoader;

namespace GRC2.Core
{
    /// <summary>
    /// 게임 업데이트 내성 점검. 이 모드는 게임 내부 필드·메서드를 이름으로 건드립니다. 게임이 업데이트되어 이름이 바뀌면
    /// 지금까지는 어디가 왜 깨졌는지 알 수 없었습니다. 이 클래스는 시작할 때 (1) 설치된 게임 빌드가 검증된 빌드와 같은지,
    /// (2) 이름으로 접근하는 필드가 아직 있고 타입이 같은지를 확인해 로그 한 곳에 모아 남깁니다.
    /// 점검은 읽기 전용이며, 결과가 나빠도 모드 동작은 막지 않습니다(진단 전용).
    /// </summary>
    public static partial class GameCompatibility
    {
        /// <summary>마지막으로 인게임 검증한 Steam Build ID (AGENTS.md 1절과 맞출 것).</summary>
        public const string TestedBuildId = "13530823";

        /// <summary>마지막으로 검증한 Assembly-CSharp.dll의 MVID. Steam이 아닌 사본에서도 업데이트 여부를 알 수 있습니다.</summary>
        public const string TestedAssemblyMvid = "90b8351d-201c-4b67-8d98-87031a628c8e";

        /// <summary>검증 빌드에서의 커스텀 MusicID 시작 번호(원본 곡 마지막 ID 53 + 1). 다르면 게임에 원본 곡이 추가된 것입니다.</summary>
        public const int TestedCustomMusicIdStart = 54;

        /// <summary>
        /// 마지막으로 검증한 MelonLoader 버전(주.부.수). 게임이 그대로여도 MelonLoader를 올리면 Harmony 동작
        /// (예: <c>HarmonyDontPatchAll</c>, 자동 패치 규칙)과 Unity 바인딩이 바뀔 수 있어 따로 봅니다(2026-11-24).
        /// </summary>
        public const string TestedMelonLoaderVersion = "0.7.5";

        /// <summary>그 앞에 검증한 MelonLoader 버전. 아직 이 버전을 쓰는 사람에게 틀린 경고를 띄우지 않습니다(2026-12-30).</summary>
        public const string PreviousTestedMelonLoaderVersion = "0.7.3";

        /// <summary>검증한 MelonLoader 버전인지 봅니다. 읽지 못했으면(null) 판단하지 않습니다.</summary>
        public static bool IsTestedMelonLoader(string version) =>
            version == null || version == TestedMelonLoaderVersion || version == PreviousTestedMelonLoaderVersion;

        /// <summary>마지막으로 검증한 Unity 엔진 버전(<c>Application.unityVersion</c>). 바뀌면 TMP·VideoPlayer·오디오 동작이 달라질 수 있습니다.</summary>
        public const string TestedUnityVersion = "2021.3.31f1";

        /// <summary>어셈블리 버전을 "주.부.수"로 줄입니다(0.7.3.0 → 0.7.3). null이면 null.</summary>
        public static string ToThreePartVersion(Version version)
        {
            if (version == null)
                return null;
            int build = version.Build < 0 ? 0 : version.Build;
            return $"{version.Major}.{version.Minor}.{build}";
        }

        /// <summary>지금 로드된 MelonLoader 어셈블리의 버전(주.부.수). const인 BuildInfo.Version은 빌드 때 박히므로 쓰지 않습니다.</summary>
        public static string RuntimeMelonLoaderVersion()
        {
            try { return ToThreePartVersion(typeof(MelonLogger).Assembly.GetName().Version); }
            catch { return null; }
        }

        /// <summary>
        /// 모드가 직접 기대하는 게임 enum 상수·const 값 계약. 게임 업데이트로 값이 바뀌면 시작 로그와 테스트가 잡습니다.
        ///
        /// 주의: C#은 enum 멤버와 <c>const</c> 필드를 <b>모드 DLL을 빌드할 때 숫자로 박아 넣습니다</b>(인라인).
        /// 그래서 <c>(int)MusicID.UNIQUE_TOP</c>처럼 코드로 읽으면 게임이 값을 바꿔도 예전 빌드의 숫자가 나와
        /// 점검이 영원히 통과합니다(2026-11-20까지의 버그). 실제 값은 반드시 이름으로 런타임에 읽습니다
        /// (<see cref="RuntimeEnumValue"/>, <see cref="RuntimeConstValue"/>).
        /// </summary>
        public struct ConstantContract
        {
            /// <summary>소유 타입 이름(enum 이름 또는 클래스 이름). 소스 커버리지 테스트가 씁니다.</summary>
            public readonly string OwnerName;
            /// <summary>enum 멤버 또는 const 필드 이름.</summary>
            public readonly string MemberName;
            public readonly int Expected;
            /// <summary>네임스페이스를 붙인 소유 타입 이름. <c>State</c>처럼 같은 이름이 여럿인 enum을 가립니다(가상 업데이트 시험이 씀).</summary>
            internal readonly string OwnerFullName;
            private readonly Func<int?> _readActual;

            public ConstantContract(string ownerName, string memberName, int expected, Func<int?> readActual, string ownerFullName = null)
            {
                OwnerFullName = ownerFullName ?? ownerName;
                OwnerName = ownerName;
                MemberName = memberName;
                Expected = expected;
                _readActual = readActual;
            }

            public string Description => $"{OwnerName}.{MemberName}";

            /// <summary>지금 로드된 게임 어셈블리의 값. 이름이 없으면 null.</summary>
            public int? Actual => _readActual?.Invoke();

            public bool IsBroken => Actual != Expected;

            public override string ToString()
            {
                var actual = Actual;
                return actual.HasValue
                    ? $"{Description}: 기대 {Expected}, 현재 {actual.Value}"
                    : $"{Description}: 기대 {Expected}, 현재 없음(이름이 바뀌었거나 삭제됨)";
            }
        }

        private static Assembly FindLoadedOrLoadAssembly(string assemblyName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name;
                try { name = asm.GetName().Name; }
                catch { continue; }
                if (string.Equals(name, assemblyName, StringComparison.OrdinalIgnoreCase))
                    return asm;
            }

            try { return Assembly.Load(assemblyName); }
            catch { return null; }
        }

        private static Assembly FindGameAssembly() => FindLoadedOrLoadAssembly("Assembly-CSharp");

        private static Type ResolveType(Assembly asm, string fullName)
        {
            if (asm == null || string.IsNullOrEmpty(fullName))
                return null;
            try { return asm.GetType(fullName, throwOnError: false); }
            catch { return null; }
        }

        private static string ShortTypeName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
                return string.Empty;
            int plus = fullName.LastIndexOf('+');
            int dot = fullName.LastIndexOf('.');
            int idx = Math.Max(plus, dot);
            return idx >= 0 ? fullName.Substring(idx + 1) : fullName;
        }

        private static ConstantContract EnumContract(Assembly gameAsm, string ownerFullName, string memberName, int expected)
            => new ConstantContract(ShortTypeName(ownerFullName), memberName, expected, () => RuntimeEnumValue(ResolveType(gameAsm, ownerFullName), memberName), ownerFullName);

        private static ConstantContract ConstContract(Assembly gameAsm, string ownerFullName, string fieldName, int expected)
            => new ConstantContract(ShortTypeName(ownerFullName), fieldName, expected, () => RuntimeConstValue(ResolveType(gameAsm, ownerFullName), fieldName), ownerFullName);

        private static readonly Lazy<ConstantContract[]> _constantContracts =
            new Lazy<ConstantContract[]>(BuildConstantContracts, System.Threading.LazyThreadSafetyMode.PublicationOnly);

        /// <summary>
        /// 모드 코드가 이름으로 쓰는 게임 enum 멤버·const 전부. 소스에서 새 게임 enum 멤버를 쓰면
        /// <c>ConstantContracts_CoverEveryGameEnumMemberInSource</c> 테스트가 여기 한 줄 넣으라고 실패합니다.
        /// 정적 생성자(.cctor)나 단일 빌드 메서드에 <c>typeof(게임타입)</c> 토큰을 직접 박으면 타입 하나가 사라졌을 때
        /// 전체 계약 배열과 진단 기능이 한꺼번에 TypeLoadException으로 마비되므로 이름으로 지연 해석합니다.
        /// </summary>
        public static ConstantContract[] ConstantContracts => _constantContracts.Value;

        private static ConstantContract[] BuildConstantContracts()
        {
            var gameAsm = FindGameAssembly();
            return new[]
            {
                // MusicID 범위(CustomMusicIdRegistry): 512 = 세이브 경계, 8000 이상 = 튜토리얼·미리보기 전용.
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+MusicID", "SAVEABLE_ID_END", 512),
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+MusicID", "UNIQUE_TOP", 8000),
                // BGM 48kHz 전제(알려진_문제 B1).
                ConstContract(gameAsm, "IntiCreates.cBGMBeatManager", "defaultFrequency", 48000),
                // 노트 변환(EnumValueHelper·BmsNoteConverter): 값이 바뀌면 노트 종류·방향·레인이 엉뚱하게 주입됩니다.
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Touch", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Flick", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Fairy", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Hold", 3),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteTypeId", "Hold_Middle", 5),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_BOTTOM", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_BOTTOM", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_BOTTOM", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_MIDDLE", 3),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_MIDDLE", 4),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_MIDDLE", 5),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "LEFT_TOP", 6),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "CENTER_TOP", 7),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "RIGHT_TOP", 8),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteDirectionIndex", "NUM", 9), // slideEndFlickDirection "없음" 표시(NoteCreateDataBuilder)
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_1", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_2", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteSubLaneType", "Lane_3", 2),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteLaneLeftRight", "Left", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.FairyMode.NoteLaneLeftRight", "Right", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.TurnDirection", "Right", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.TurnDirection", "Left", 1),
                EnumContract(gameAsm, "IntiCreates.RythmGame.NoteSize", "Scale1", 0),
                // 판정(JudgePerfectPatch·AutoPlayPatch 등).
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "PERFECT", 0),
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "MISS", 4),
                EnumContract(gameAsm, "IntiCreates.RythmGame.JudgeType", "INVALID", 5),
                // 일시정지 상태 및 곡 출처 분류(SceneDetector·MusicScrollViewHooks, R16).
                EnumContract(gameAsm, "IntiCreates.cRythmGamePauseMenuHud+State", "Active", 2),
                EnumContract(gameAsm, "IntiCreates.soRythmGameMusicDataMap+SorceTitleID", "OTHER", 7),
                // 곡 선택 시리즈 필터(CustomSeriesFilterPatch). 커스텀 값은 FilterMethod_Series 최댓값 + 1(현재 4)이라
                // 게임이 시리즈 값을 늘리면 세이브에 남은 커스텀 값의 뜻이 바뀔 수 있어 확인합니다.
                EnumContract(gameAsm, "IntiCreates.cMusicSelectScrollView+FilterMethodKind", "Sorce_Series", 1),
                EnumContract(gameAsm, "IntiCreates.cMusicSelectScrollView+FilterMethod_Series", "VARAETY", 3),
                // 커스텀 필터 버튼의 키보드/패드 이동 연결(CustomSeriesFilterPatch).
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Left", 0),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Right", 1),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Up", 2),
                EnumContract(gameAsm, "IntiCreates.cUICommonSelectableUIManager+SelectMoveDirection", "Bottom", 3),
            };
        }

        /// <summary>enum 멤버의 값을 지금 로드된 게임 어셈블리에서 이름으로 읽습니다. 이름이 없으면 null.</summary>
        public static int? RuntimeEnumValue(Type enumType, string memberName)
        {
            try
            {
                if (enumType == null || !enumType.IsEnum || string.IsNullOrEmpty(memberName))
                    return null;
                if (!Enum.IsDefined(enumType, memberName))
                    return null;
                return Convert.ToInt32(Enum.Parse(enumType, memberName), CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>정수 const/static 필드 값을 지금 로드된 게임 어셈블리에서 이름으로 읽습니다. 없으면 null.</summary>
        public static int? RuntimeConstValue(Type owner, string fieldName)
        {
            if (owner == null || string.IsNullOrEmpty(fieldName))
                return null;
            try
            {
                var field = owner.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null)
                    return null;
                object raw = field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null);
                if (raw == null)
                    return null;
                return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 범위 계산처럼 값 자체가 필요한 곳에서 씁니다. 런타임 값을 우선하고, 이름이 없어졌으면 빌드 당시 값으로 대체합니다.
        /// </summary>
        public static int RuntimeEnumValueOr(Type enumType, string memberName, int fallback)
            => RuntimeEnumValue(enumType, memberName) ?? fallback;

        /// <summary>상수 계약 중 깨진 것을 설명 문자열로 돌려줍니다.</summary>
        public static List<string> FindBrokenConstantContracts()
        {
            var broken = new List<string>();
            foreach (var contract in ConstantContracts)
            {
                int? actual = contract.Actual;
                if (actual != contract.Expected)
                {
                    broken.Add(actual.HasValue
                        ? $"{contract.Description}: 기대 {contract.Expected}, 현재 {actual.Value}"
                        : $"{contract.Description}: 기대 {contract.Expected}, 현재 없음(이름이 바뀌었거나 삭제됨)");
                }
            }

            return broken;
        }
    }
}
