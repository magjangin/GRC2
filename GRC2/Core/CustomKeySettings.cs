using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GRC2.Helpers;
using MelonLoader;

namespace GRC2.Core
{
    /// <summary>
    /// savecustomkey/config.txt에서 AutoPlay/판정조작/기록차단/판정바/노트 흔들림 설정을 읽습니다.
    /// 게임 로드 시 한 번 읽고, 이후에는 씬이 바뀔 때마다 <see cref="Reload"/>로 다시 읽습니다.
    /// 값이 바뀌는 시점이 씬 경계뿐이라 곡이 진행되는 도중에는 절대 흔들리지 않습니다. 즉 파일을
    /// 고치면 게임 재시작 없이 다음 플레이부터 적용됩니다.
    /// </summary>
    public static partial class CustomKeySettings
    {
        /// <summary>모드 설정 폴더 이름(게임 폴더 아래). 사용자가 고치는 config.txt만 둡니다.</summary>
        private const string FolderName = "savecustomkey";
        private const string FileName = "config.txt";

        // 기본값은 이 한 곳에만 둡니다. 프로퍼티 초기값, 키가 없을 때의 대체값, 새로 만드는 설정 파일이 모두 이 값을 씁니다(H3).
        private const bool DefaultAutoPlay = false;
        private const bool DefaultAllPerfect = false;
        private const bool DefaultBlockSave = true;
        private const bool DefaultEnableJudgmentBar = true;
        private const bool DefaultJudgmentBarVertical = true;
        private const bool DefaultJudgmentBarCapsule = false;
        private const bool DefaultJudgmentBarLeft = true;
        private const bool DefaultNoteSway = false;
        private const float DefaultNoteSwayAmplitude = 20f;
        private const float DefaultNoteSwaySpeed = 0.8f;
        private const bool DefaultNoteSwayDamping = true;
        private const float DefaultNoteSwayDampingTime = 0.4f;
        private const bool DefaultNoteSpeedChaos = false;
        private const float DefaultNoteSpeedChaosMin = 0.6f;
        private const float DefaultNoteSpeedChaosMax = 1.8f;
        private const bool DefaultNoteSpeedChaosPerLane = true;
        private const bool DefaultVerboseLog = false;
        private const bool DefaultSmokeTest = false;

        // 허용 범위. 범위를 벗어난 값은 가장 가까운 한계로 맞추고 경고를 남깁니다. 0이면 노트가 멈추고 음수면 거꾸로 가므로 하한을 둡니다(H3).
        private const float MinNoteSwayAmplitude = 0f;
        private const float MaxNoteSwayAmplitude = 200f;
        private const float MinNoteSwaySpeed = 0f;
        private const float MaxNoteSwaySpeed = 10f;
        private const float MinNoteSwayDampingTime = 0.01f;
        private const float MaxNoteSwayDampingTime = 5f;
        private const float MinNoteSpeedChaos = 0.1f;
        private const float MaxNoteSpeedChaos = 10f;

        /// <summary>
        /// 이 모드가 아는 설정 키(새 설정 파일과 같은 순서). 여기 없는 키는 오타일 수 있어 경고하고,
        /// 파일에 빠진 키는 기본값을 쓴다고 한 번 알립니다(옛 버전이 만든 파일에는 새 키가 없음, 36차 H3b).
        /// </summary>
        internal static readonly string[] KnownKeyOrder =
        {
            "AutoPlay", "AllPerfect", "BlockSave",
            "EnableJudgmentBar", "JudgmentBarVertical", "JudgmentBarCapsule", "JudgmentBarLeft",
            "NoteSway", "NoteSwayAmplitude", "NoteSwaySpeed", "NoteSwayDamping", "NoteSwayDampingTime",
            "NoteSpeedChaos", "NoteSpeedChaosMin", "NoteSpeedChaosMax", "NoteSpeedChaosPerLane",
            "VerboseLog", "SmokeTest"
        };

        private static readonly HashSet<string> KnownKeys = new HashSet<string>(KnownKeyOrder, StringComparer.OrdinalIgnoreCase);
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        /// <summary>Initialize에서 확정한 설정 파일 경로. Reload/PollFileChange는 이 경로만 사용합니다.</summary>
        private static string _filePath;

        /// <summary>마지막으로 "값까지 반영한" 파일 수정 시각.</summary>
        private static DateTime _loadedWriteTimeUtc = DateTime.MinValue;

        /// <summary>마지막으로 "변경 감지 로그를 띄운" 파일 수정 시각. 같은 수정에 로그가 반복되지 않게 합니다.</summary>
        private static DateTime _announcedWriteTimeUtc = DateTime.MinValue;

        public static bool AutoPlay { get; private set; } = DefaultAutoPlay;
        public static bool AllPerfect { get; private set; } = DefaultAllPerfect;
        public static bool BlockSave { get; private set; } = DefaultBlockSave;

        public static bool EnableJudgmentBar { get; private set; } = DefaultEnableJudgmentBar;
        public static bool JudgmentBarVertical { get; private set; } = DefaultJudgmentBarVertical;
        public static bool JudgmentBarCapsule { get; private set; } = DefaultJudgmentBarCapsule;
        public static bool JudgmentBarLeft { get; private set; } = DefaultJudgmentBarLeft;

        public static bool NoteSway { get; private set; } = DefaultNoteSway;
        public static float NoteSwayAmplitude { get; private set; } = DefaultNoteSwayAmplitude;
        public static float NoteSwaySpeed { get; private set; } = DefaultNoteSwaySpeed;
        public static bool NoteSwayDamping { get; private set; } = DefaultNoteSwayDamping;
        public static float NoteSwayDampingTime { get; private set; } = DefaultNoteSwayDampingTime;

        public static bool NoteSpeedChaos { get; private set; } = DefaultNoteSpeedChaos;
        public static float NoteSpeedChaosMin { get; private set; } = DefaultNoteSpeedChaosMin;
        public static float NoteSpeedChaosMax { get; private set; } = DefaultNoteSpeedChaosMax;
        public static bool NoteSpeedChaosPerLane { get; private set; } = DefaultNoteSpeedChaosPerLane;

        /// <summary>곡·노트마다 찍히는 상세 로그를 남길지(ModLog.Verbose). 문제를 조사할 때만 켭니다.</summary>
        public static bool VerboseLog { get; private set; } = DefaultVerboseLog;

        /// <summary>무인 점검(<see cref="Core.SmokeTest"/>). 게임을 켤 때만 읽습니다. 도중에 켜지면 하던 플레이의 설정이 바뀌기 때문입니다.</summary>
        public static bool SmokeTest { get; private set; } = DefaultSmokeTest;

        public static void Initialize(string gameFolder)
        {
            if (string.IsNullOrWhiteSpace(gameFolder))
                return;

            try
            {
                var filePath = EnsureConfigFileExists(gameFolder);
                _filePath = filePath;

                bool changedWhileReading = false;
                // 게임을 켤 때만 빠진 키를 파일 끝에 덧붙입니다(118차, H16). 플레이 중 다시 읽기(Reload)는 파일을 건드리지 않습니다.
                if (!LoadCore(filePath, out changedWhileReading, appendMissingKeys: true))
                {
                    ModLog.SafeWarning(changedWhileReading
                        ? "[CustomKeySettings] 설정 파일을 읽는 도중 파일이 바뀌어 기본값으로 진행합니다. 다음 씬에서 다시 읽습니다."
                        : "[CustomKeySettings] 설정 파일에서 유효한 항목을 찾지 못했습니다. 기본값으로 진행합니다.");
                }

                // 읽는 도중 바뀌었으면 "읽은 시각"을 비워 두어 다음 Reload가 반드시 다시 읽게 합니다(57차 감사, R33).
                _loadedWriteTimeUtc = changedWhileReading ? DateTime.MinValue : PathHelper.GetLastWriteTimeUtcOrMin(filePath);
                _announcedWriteTimeUtc = _loadedWriteTimeUtc;
                ModLog.SafeInfo("[CustomKeySettings] 로드 완료: " + DescribeSettings());
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[CustomKeySettings]", "초기화 오류");
            }
        }

        private static string EnsureConfigFileExists(string gameFolder)
        {
            var folder = Path.Combine(gameFolder, FolderName);
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                ModLog.SafeInfo($"[CustomKeySettings] {FolderName} 폴더 생성 완료: {folder}");
            }

            var filePath = Path.Combine(folder, FileName);
            if (!File.Exists(filePath))
            {
                AtomicFile.WriteAllLines(filePath, DefaultLines, Utf8NoBom);
                ModLog.SafeInfo($"[CustomKeySettings] 기본 설정 파일 생성: {filePath}");
            }

            return filePath;
        }

        /// <summary>
        /// 설정 파일을 다시 읽습니다. 씬 로드 시점에만 호출되므로 곡이 진행되는 도중에는 값이 바뀌지 않습니다.
        /// 에디터가 파일을 쓰는 도중에 읽히면 항목이 하나도 안 잡혀 전부 기본값으로 떨어질 수 있으므로,
        /// 그런 경우에는 반영하지 않고 이전 값을 그대로 유지합니다.
        /// </summary>
        public static void Reload()
        {
            if (string.IsNullOrEmpty(_filePath))
                return;

            try
            {
                if (!File.Exists(_filePath))
                {
                    ModLog.SafeWarning($"[CustomKeySettings] 설정 파일이 없어 다시 읽기를 건너뜁니다: {_filePath}");
                    return;
                }

                var writeTimeUtc = PathHelper.GetLastWriteTimeUtcOrMin(_filePath);
                if (writeTimeUtc == _loadedWriteTimeUtc)
                    return; // 파일이 그대로면 다시 읽을 이유가 없습니다.

                // Load는 파일을 전부 읽어 딕셔너리를 만든 뒤에야 프로퍼티에 대입하므로,
                // ReadAllLines가 던지면 값이 반쯤 바뀐 상태로 남지 않습니다.
                if (!Load(_filePath, out bool changedWhileReading))
                {
                    // 읽는 도중 바뀐 경우는 저장이 끝나지 않은 것이라 경고 대신 안내만 하고, 다음 씬에서 다시 읽습니다(R33).
                    if (changedWhileReading)
                        ModLog.SafeInfo("[CustomKeySettings] 설정 파일을 읽는 도중 파일이 바뀌어 이번에는 반영하지 않습니다(이전 값 유지, 다음 씬에서 다시 읽음).");
                    else
                        ModLog.SafeWarning("[CustomKeySettings] 설정 파일에서 유효한 항목을 찾지 못해 이전 값을 유지합니다.");
                    return;
                }

                _loadedWriteTimeUtc = writeTimeUtc;
                _announcedWriteTimeUtc = writeTimeUtc;
                ModLog.SafeInfo("[CustomKeySettings] 설정 다시 읽음: " + DescribeSettings());
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[CustomKeySettings]", "설정 다시 읽기 실패 (이전 값 유지)");
            }
        }

        // 미존재 파일에 대해 File.GetLastWriteTimeUtc는 1601-01-01T00:00:00Z를 반환합니다.
        private static readonly DateTime MissingFileWriteTimeUtc = new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>
        /// 설정 파일이 수정됐는지 확인해 한 번만 알립니다. 값은 건드리지 않습니다.
        /// 실제 반영은 다음 플레이 씬에 진입할 때 <see cref="Reload"/>에서 이뤄집니다.
        /// </summary>
        public static void PollFileChange()
        {
            if (string.IsNullOrEmpty(_filePath))
                return;

            try
            {
                var writeTimeUtc = PathHelper.GetLastWriteTimeUtcOrMin(_filePath);
                if (writeTimeUtc == DateTime.MinValue ||
                    writeTimeUtc == MissingFileWriteTimeUtc ||
                    writeTimeUtc == _loadedWriteTimeUtc ||
                    writeTimeUtc == _announcedWriteTimeUtc)
                {
                    return;
                }

                _announcedWriteTimeUtc = writeTimeUtc;
                ModLog.SafeInfo("[CustomKeySettings] 설정 파일 변경 감지 - 다음 플레이부터 적용됩니다.");
            }
            catch
            {
                // 에디터가 저장하는 순간에는 접근이 막힐 수 있습니다. 다음 폴링에서 다시 확인합니다.
            }
        }

        private static string DescribeSettings()
        {
            return
                $"AutoPlay={AutoPlay}, AllPerfect={AllPerfect}, BlockSave={BlockSave}, " +
                $"EnableJudgmentBar={EnableJudgmentBar}(Vertical={JudgmentBarVertical}, Capsule={JudgmentBarCapsule}, Left={JudgmentBarLeft}), " +
                $"NoteSway={NoteSway}(Amplitude={NoteSwayAmplitude}, Speed={NoteSwaySpeed}, " +
                $"Damping={NoteSwayDamping}, DampingTime={NoteSwayDampingTime}), " +
                $"NoteSpeedChaos={NoteSpeedChaos}(Min={NoteSpeedChaosMin}, Max={NoteSpeedChaosMax}, " +
                $"PerLane={NoteSpeedChaosPerLane}), VerboseLog={VerboseLog}";
        }

        private static string Bit(bool value) => value ? "1" : "0";

        private static string Num(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static readonly string[] DefaultLines =
        {
            "# 이 파일은 게임을 재시작하지 않아도 반영됩니다. 저장해두면 다음 플레이(리트라이 포함)부터 적용됩니다.",
            "# 곡이 진행되는 도중에는 값이 바뀌지 않습니다.",
            "",
            "# 지원 형식: 1/0, true/false, 참/거짓, 켜기/끄기(켜짐/꺼짐), 활성화/비활성화, on/off, enable/disable, enabled/disabled, y/n, yes/no, 트루/폴스",
            "",
            "# 오토 플레이 (1 = 켜짐, 0 = 꺼짐)",
            $"AutoPlay={Bit(DefaultAutoPlay)}",
            "",
            "# 올 퍼펙트 판정 조작 - BLUESTAR (1 = 켜짐, 0 = 꺼짐). 기본은 꺼짐입니다.",
            $"AllPerfect={Bit(DefaultAllPerfect)}",
            "",
            "# 베스트 스코어 / 랭킹 저장 차단 (1 = 켜짐, 0 = 꺼짐). 결과 화면에서만 막습니다.",
            $"BlockSave={Bit(DefaultBlockSave)}",
            "",
            "# 실시간 판정바 표시 (1 = 켜짐, 0 = 꺼짐)",
            $"EnableJudgmentBar={Bit(DefaultEnableJudgmentBar)}",
            "",
            "# 판정바 형태 (1 = 세로 판정바, 0 = 가로 판정바)",
            $"JudgmentBarVertical={Bit(DefaultJudgmentBarVertical)}",
            "",
            "# 판정바 모양 (1 = 알약(캡슐) 모양, 0 = 사각 바)",
            $"JudgmentBarCapsule={Bit(DefaultJudgmentBarCapsule)}",
            "",
            "# 세로 판정바를 화면 어느 쪽에 둘지 (1 = 왼쪽, 0 = 오른쪽). 가로 판정바에는 영향 없음(항상 중앙).",
            $"JudgmentBarLeft={Bit(DefaultJudgmentBarLeft)}",
            "",
            "# 노트가 눈송이처럼 좌우로 흔들리며 내려오는 연출 (1 = 켜짐, 0 = 꺼짐)",
            "# 판정에는 전혀 영향이 없는 순수 시각 효과입니다.",
            $"NoteSway={Bit(DefaultNoteSway)}",
            "",
            "# 흔들림 폭. 대략 픽셀 단위지만 실제로는 값 × 0.01을 로컬 좌표에 더합니다. 너무 크면 레인 밖으로 나가 잘릴 수 있습니다.",
            $"NoteSwayAmplitude={Num(DefaultNoteSwayAmplitude)}",
            "",
            "# 흔들림 속도 (초당 왕복 횟수)",
            $"NoteSwaySpeed={Num(DefaultNoteSwaySpeed)}",
            "",
            "# 판정선에 가까워지면 흔들림을 잦아들게 함 (1 = 켜짐, 0 = 꺼짐)",
            "# 끄면 판정선에 닿는 순간까지 계속 흔들립니다.",
            $"NoteSwayDamping={Bit(DefaultNoteSwayDamping)}",
            "",
            "# 판정선 도달 몇 초 전부터 흔들림이 잦아들지",
            $"NoteSwayDampingTime={Num(DefaultNoteSwayDampingTime)}",
            "",
            "# [챌린지] 노트마다 낙하 속도를 제각각으로 (1 = 켜짐, 0 = 꺼짐)",
            "# 노트끼리 서로 추월하므로 읽기가 매우 어려워집니다. 판정에는 영향이 없습니다.",
            $"NoteSpeedChaos={Bit(DefaultNoteSpeedChaos)}",
            "",
            "# 속도 배율 범위 (1 = 원래 속도). 예: 0.6 ~ 1.8",
            $"NoteSpeedChaosMin={Num(DefaultNoteSpeedChaosMin)}",
            $"NoteSpeedChaosMax={Num(DefaultNoteSpeedChaosMax)}",
            "",
            "# 1 = 레인마다 속도가 다름(같은 레인 안에서는 순서 유지, 읽을 수는 있음)",
            "# 0 = 노트마다 속도가 다름(완전 카오스)",
            $"NoteSpeedChaosPerLane={Bit(DefaultNoteSpeedChaosPerLane)}",
            "",
            "# 상세 로그 (1 = 켜짐, 0 = 꺼짐). 곡·노트마다 찍히는 진단 로그입니다. 문제를 조사할 때만 켜세요.",
            $"VerboseLog={Bit(DefaultVerboseLog)}",
            "",
            "# 무인 점검: 1로 두고 게임을 켜면 소리 없이 커스텀 곡 하나를 스스로 플레이하고 로그에 [SmokeTest] PASS/FAIL을 남깁니다. 기록은 저장되지 않습니다.",
            "# 모드가 잘 도는지 볼 때만 켜고, 다 보았으면 0으로 되돌리세요. 다른 설정과 달리 게임을 켤 때만 읽습니다.",
            $"SmokeTest={Bit(DefaultSmokeTest)}"
        };

        /// <summary>
        /// 설정 파일을 읽어 프로퍼티에 반영합니다. 유효한 "키=값" 항목을 하나도 찾지 못하면
        /// (파일이 비었거나 저장 도중이라 반쯤 읽힌 경우) 아무것도 대입하지 않고 false를 돌려줍니다.
        /// </summary>
        private static bool Load(string filePath, out bool changedWhileReading) =>
            LoadCore(filePath, out changedWhileReading, appendMissingKeys: false);

        /// <summary><see cref="Load"/>와 같고, <paramref name="appendMissingKeys"/>면 빠진 키를 파일 끝에 덧붙입니다(게임을 켤 때만, H16).</summary>
        private static bool LoadCore(string filePath, out bool changedWhileReading, bool appendMissingKeys)
        {
            // 에디터가 저장하는 도중(파일을 비운 뒤 다시 쓰는 사이)에 읽으면 키 일부만 잡혀 나머지가 기본값으로 돌아갈 수 있습니다.
            // 예전 방어(항목이 하나도 없을 때만 무시)는 반쯤 쓴 파일을 막지 못했습니다. 읽기 전후 수정 시각이 다르면 반영하지 않습니다(R33).
            if (!TryReadStable(filePath, PathHelper.GetLastWriteTimeUtcOrMin, out byte[] bytes))
            {
                changedWhileReading = true;
                return false;
            }

            changedWhileReading = false;
            string text = Helpers.TextFileDecoder.DecodeWithName(bytes, out string encodingName);
            if (!Helpers.TextFileDecoder.IsReadable(encodingName))
                ModLog.SafeWarning($"[CustomKeySettings] 설정 파일의 글자가 깨져 있습니다({filePath}). UTF-8로 다시 저장하세요.");

            var values = ParseLines(text, out var duplicateKeys);

            if (values.Count == 0)
                return false;

            if (!WarnUnknownKeysAndCheckKnown(values))
                return false;

            foreach (var key in duplicateKeys)
                ModLog.SafeWarning($"[CustomKeySettings] {key} 키가 여러 번 있어 마지막 값을 씁니다.");

            HandleMissingKeys(filePath, text, encodingName, values, appendMissingKeys);
            if (appendMissingKeys)
                SmokeTest = ParseBool(values, "SmokeTest", DefaultSmokeTest);
            ApplyParsedValues(values);
            if (SmokeTest)
                ApplySmokeTestValues(_autoPlayInSmokeTest);
            return true;
        }

        private static void HandleMissingKeys(
            string filePath,
            string text,
            string encodingName,
            Dictionary<string, string> values,
            bool appendMissingKeys)
        {
            var missing = FindMissingKeys(values);
            if (missing.Count == 0)
                return;

            List<string> appended = null;
            if (appendMissingKeys)
                TryAppendMissingKeys(filePath, text, encodingName, values, out appended);
            if (appended != null && appended.Count > 0)
                ModLog.SafeInfo($"[CustomKeySettings] 설정 파일에 없던 키 {appended.Count}개({string.Join(", ", appended)})를 설명과 기본값으로 파일 끝에 덧붙였습니다. " +
                    "지금 쓰는 값은 그대로이고, 다른 줄은 건드리지 않았습니다(이전 버전이 만든 파일이면 정상).");
            else
                ModLog.SafeInfo($"[CustomKeySettings] 설정 파일에 없는 키 {missing.Count}개({string.Join(", ", missing)})는 기본값을 씁니다. " +
                    "이전 버전이 만든 파일이면 정상입니다. 파일을 지우고 게임을 켜면 모든 키와 설명이 든 새 파일이 만들어집니다.");
        }

        /// <summary>무인 점검이 고른 곡을 오토 플레이로 돌리는지. 씬마다 설정을 다시 읽어도 유지되어야 합니다.</summary>
        private static bool _autoPlayInSmokeTest;

        /// <summary>무인 점검은 늘 같은 조건으로 돕니다. 판정바도 켜서 함께 확인합니다. 파일의 값은 그대로 둡니다.</summary>
        internal static void ApplySmokeTestValues(bool autoPlay)
        {
            _autoPlayInSmokeTest = autoPlay;
            AutoPlay = autoPlay;
            AllPerfect = false;
            BlockSave = true;
            EnableJudgmentBar = true;
        }

        private static void ApplyParsedValues(Dictionary<string, string> values)
        {
            AutoPlay = ParseBool(values, "AutoPlay", DefaultAutoPlay);
            AllPerfect = ParseBool(values, "AllPerfect", DefaultAllPerfect);
            BlockSave = ParseBool(values, "BlockSave", DefaultBlockSave);
            EnableJudgmentBar = ParseBool(values, "EnableJudgmentBar", DefaultEnableJudgmentBar);
            JudgmentBarVertical = ParseBool(values, "JudgmentBarVertical", DefaultJudgmentBarVertical);
            JudgmentBarCapsule = ParseBool(values, "JudgmentBarCapsule", DefaultJudgmentBarCapsule);
            JudgmentBarLeft = ParseBool(values, "JudgmentBarLeft", DefaultJudgmentBarLeft);
            NoteSway = ParseBool(values, "NoteSway", DefaultNoteSway);
            NoteSwayAmplitude = ParseRangedFloat(values, "NoteSwayAmplitude", DefaultNoteSwayAmplitude, MinNoteSwayAmplitude, MaxNoteSwayAmplitude);
            NoteSwaySpeed = ParseRangedFloat(values, "NoteSwaySpeed", DefaultNoteSwaySpeed, MinNoteSwaySpeed, MaxNoteSwaySpeed);
            NoteSwayDamping = ParseBool(values, "NoteSwayDamping", DefaultNoteSwayDamping);
            NoteSwayDampingTime = ParseRangedFloat(values, "NoteSwayDampingTime", DefaultNoteSwayDampingTime, MinNoteSwayDampingTime, MaxNoteSwayDampingTime);
            NoteSpeedChaos = ParseBool(values, "NoteSpeedChaos", DefaultNoteSpeedChaos);
            NoteSpeedChaosMin = ParseRangedFloat(values, "NoteSpeedChaosMin", DefaultNoteSpeedChaosMin, MinNoteSpeedChaos, MaxNoteSpeedChaos);
            NoteSpeedChaosMax = ParseRangedFloat(values, "NoteSpeedChaosMax", DefaultNoteSpeedChaosMax, MinNoteSpeedChaos, MaxNoteSpeedChaos);
            NoteSpeedChaosPerLane = ParseBool(values, "NoteSpeedChaosPerLane", DefaultNoteSpeedChaosPerLane);
            VerboseLog = ParseBool(values, "VerboseLog", DefaultVerboseLog);

            if (NoteSpeedChaosMin > NoteSpeedChaosMax)
                ModLog.SafeWarning($"[CustomKeySettings] NoteSpeedChaosMin({Num(NoteSpeedChaosMin)})이 NoteSpeedChaosMax({Num(NoteSpeedChaosMax)})보다 커서 둘을 바꿔 씁니다.");
        }
    }
}
