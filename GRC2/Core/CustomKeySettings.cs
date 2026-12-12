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
    public static class CustomKeySettings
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
            "VerboseLog"
        };

        private static readonly HashSet<string> KnownKeys = new HashSet<string>(KnownKeyOrder, StringComparer.OrdinalIgnoreCase);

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

        private static void SafeMsg(string message)
        {
            try { MelonLogger.Msg(message); }
            catch { }
        }

        private static void SafeWarn(string message)
        {
            try { MelonLogger.Warning(message); }
            catch { }
        }

        public static void Initialize(string gameFolder)
        {
            if (string.IsNullOrWhiteSpace(gameFolder))
                return;

            try
            {
                var folder = Path.Combine(gameFolder, FolderName);
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    SafeMsg($"[CustomKeySettings] {FolderName} 폴더 생성 완료: {folder}");
                }

                var filePath = Path.Combine(folder, FileName);
                if (!File.Exists(filePath))
                {
                    AtomicFile.WriteAllLines(filePath, DefaultLines, new UTF8Encoding(false));
                    SafeMsg($"[CustomKeySettings] 기본 설정 파일 생성: {filePath}");
                }

                _filePath = filePath;

                bool changedWhileReading = false;
                // 게임을 켤 때만 빠진 키를 파일 끝에 덧붙입니다(118차, H16). 플레이 중 다시 읽기(Reload)는 파일을 건드리지 않습니다.
                if (!LoadCore(filePath, out changedWhileReading, appendMissingKeys: true))
                {
                    SafeWarn(changedWhileReading
                        ? "[CustomKeySettings] 설정 파일을 읽는 도중 파일이 바뀌어 기본값으로 진행합니다. 다음 씬에서 다시 읽습니다."
                        : "[CustomKeySettings] 설정 파일에서 유효한 항목을 찾지 못했습니다. 기본값으로 진행합니다.");
                }

                // 읽는 도중 바뀌었으면 "읽은 시각"을 비워 두어 다음 Reload가 반드시 다시 읽게 합니다(57차 감사, R33).
                _loadedWriteTimeUtc = changedWhileReading ? DateTime.MinValue : GetWriteTimeUtcOrDefault(filePath);
                _announcedWriteTimeUtc = _loadedWriteTimeUtc;
                SafeMsg("[CustomKeySettings] 로드 완료: " + DescribeSettings());
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[CustomKeySettings]", "초기화 오류");
            }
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
                    SafeWarn($"[CustomKeySettings] 설정 파일이 없어 다시 읽기를 건너뜁니다: {_filePath}");
                    return;
                }

                var writeTimeUtc = GetWriteTimeUtcOrDefault(_filePath);
                if (writeTimeUtc == _loadedWriteTimeUtc)
                    return; // 파일이 그대로면 다시 읽을 이유가 없습니다.

                // Load는 파일을 전부 읽어 딕셔너리를 만든 뒤에야 프로퍼티에 대입하므로,
                // ReadAllLines가 던지면 값이 반쯤 바뀐 상태로 남지 않습니다.
                if (!Load(_filePath, out bool changedWhileReading))
                {
                    // 읽는 도중 바뀐 경우는 저장이 끝나지 않은 것이라 경고 대신 안내만 하고, 다음 씬에서 다시 읽습니다(R33).
                    if (changedWhileReading)
                        SafeMsg("[CustomKeySettings] 설정 파일을 읽는 도중 파일이 바뀌어 이번에는 반영하지 않습니다(이전 값 유지, 다음 씬에서 다시 읽음).");
                    else
                        SafeWarn("[CustomKeySettings] 설정 파일에서 유효한 항목을 찾지 못해 이전 값을 유지합니다.");
                    return;
                }

                _loadedWriteTimeUtc = writeTimeUtc;
                _announcedWriteTimeUtc = writeTimeUtc;
                SafeMsg("[CustomKeySettings] 설정 다시 읽음: " + DescribeSettings());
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
                var writeTimeUtc = GetWriteTimeUtcOrDefault(_filePath);
                if (writeTimeUtc == DateTime.MinValue ||
                    writeTimeUtc == MissingFileWriteTimeUtc ||
                    writeTimeUtc == _loadedWriteTimeUtc ||
                    writeTimeUtc == _announcedWriteTimeUtc)
                {
                    return;
                }

                _announcedWriteTimeUtc = writeTimeUtc;
                SafeMsg("[CustomKeySettings] 설정 파일 변경 감지 - 다음 플레이부터 적용됩니다.");
            }
            catch
            {
                // 에디터가 저장하는 순간에는 접근이 막힐 수 있습니다. 다음 폴링에서 다시 확인합니다.
            }
        }

        private static DateTime GetWriteTimeUtcOrDefault(string filePath)
        {
            try
            {
                return File.GetLastWriteTimeUtc(filePath);
            }
            catch
            {
                return DateTime.MinValue;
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
            $"VerboseLog={Bit(DefaultVerboseLog)}"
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
            if (!TryReadStable(filePath, GetWriteTimeUtcOrDefault, out byte[] bytes))
            {
                changedWhileReading = true;
                return false;
            }

            changedWhileReading = false;
            string text = Helpers.TextFileDecoder.DecodeWithName(bytes, out string encodingName);
            if (!Helpers.TextFileDecoder.IsReadable(encodingName))
                SafeWarn($"[CustomKeySettings] 설정 파일의 글자가 깨져 있습니다({filePath}). UTF-8로 다시 저장하세요.");

            var values = ParseLines(text, out var duplicateKeys);

            if (values.Count == 0)
                return false;

            if (!WarnUnknownKeysAndCheckKnown(values))
                return false;

            foreach (var key in duplicateKeys)
                SafeWarn($"[CustomKeySettings] {key} 키가 여러 번 있어 마지막 값을 씁니다.");

            var missing = FindMissingKeys(values);
            if (missing.Count > 0)
            {
                List<string> appended = null;
                if (appendMissingKeys)
                    TryAppendMissingKeys(filePath, text, encodingName, values, out appended);
                if (appended != null && appended.Count > 0)
                    SafeMsg($"[CustomKeySettings] 설정 파일에 없던 키 {appended.Count}개({string.Join(", ", appended)})를 설명과 기본값으로 파일 끝에 덧붙였습니다. " +
                        "지금 쓰는 값은 그대로이고, 다른 줄은 건드리지 않았습니다(이전 버전이 만든 파일이면 정상).");
                else
                    SafeMsg($"[CustomKeySettings] 설정 파일에 없는 키 {missing.Count}개({string.Join(", ", missing)})는 기본값을 씁니다. " +
                        "이전 버전이 만든 파일이면 정상입니다. 파일을 지우고 게임을 켜면 모든 키와 설명이 든 새 파일이 만들어집니다.");
            }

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
                SafeWarn($"[CustomKeySettings] NoteSpeedChaosMin({Num(NoteSpeedChaosMin)})이 NoteSpeedChaosMax({Num(NoteSpeedChaosMax)})보다 커서 둘을 바꿔 씁니다.");
            return true;
        }

        /// <summary>
        /// 덧붙일 키: 파일에 없는 아는 키 가운데, 파일의 알 수 없는 키(오타)가 가리키는 키는 뺍니다(118차, H16).
        /// <c>AutoPaly=1</c>이 있을 때 <c>AutoPlay=0</c>을 덧붙이면, 나중에 오타를 고친 줄보다 파일 끝의 덧붙인 줄이 뒤에 있어 이깁니다(같은 키는 마지막 값).
        /// </summary>
        internal static List<string> KeysToAppend(Dictionary<string, string> values)
        {
            var keys = FindMissingKeys(values);
            if (values == null || keys.Count == 0)
                return keys;
            foreach (var key in values.Keys)
            {
                if (KnownKeys.Contains(key))
                    continue;
                string suggested = SuggestKnownKey(key);
                if (suggested != null)
                    keys.Remove(suggested);
            }
            return keys;
        }

        /// <summary>
        /// 덧붙일 글: 새 설정 파일과 같은 설명 주석과 기본값 줄입니다. 줄바꿈은 파일이 쓰던 것(CRLF/LF)을 따르고,
        /// 파일이 줄바꿈 없이 끝났으면 먼저 줄을 바꿉니다.
        /// </summary>
        internal static string BuildMissingKeysBlock(IList<string> keys, string existingText)
        {
            if (keys == null || keys.Count == 0)
                return string.Empty;
            string text = existingText ?? string.Empty;
            string newline = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n"
                : text.IndexOf('\n') >= 0 ? "\n" : Environment.NewLine;

            var sb = new StringBuilder();
            if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal))
                sb.Append(newline);
            sb.Append(newline);
            sb.Append("# --- 모드가 새 버전에서 생긴 설정을 덧붙였습니다(파일에 없던 키, 기본값이라 동작은 그대로) ---").Append(newline);
            foreach (var key in KnownKeyOrder)
            {
                if (!keys.Contains(key))
                    continue;
                int line = FindDefaultLine(key);
                if (line < 0)
                    continue;
                foreach (var comment in DefaultCommentsFor(line))
                    sb.Append(comment).Append(newline);
                sb.Append(DefaultLines[line]).Append(newline);
            }
            return sb.ToString();
        }

        private static int FindDefaultLine(string key)
        {
            string prefix = key + "=";
            for (int i = 0; i < DefaultLines.Length; i++)
            {
                if (DefaultLines[i].StartsWith(prefix, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        /// <summary>키 줄 바로 위의 설명 주석. 바로 위가 다른 키 줄이면(예: NoteSpeedChaosMax) 그 위의 주석을 씁니다.</summary>
        private static List<string> DefaultCommentsFor(int keyLine)
        {
            int i = keyLine - 1;
            while (i >= 0 && DefaultLines[i].Length > 0 && !DefaultLines[i].StartsWith("#", StringComparison.Ordinal))
                i--;
            var comments = new List<string>();
            for (; i >= 0 && DefaultLines[i].StartsWith("#", StringComparison.Ordinal); i--)
                comments.Insert(0, DefaultLines[i]);
            return comments;
        }

        /// <summary>
        /// 빠진 키를 파일 끝에 덧붙입니다(118차, H16). UTF-8(또는 ASCII)로 읽힌 파일만 고칩니다. CP949·Shift-JIS·UTF-16 파일에 UTF-8 글을 붙이면 깨지기 때문입니다.
        /// 읽은 뒤 파일이 바뀌었으면(에디터가 저장 중) 붙이지 않습니다. 실패해도 설정 값에는 영향이 없습니다.
        /// </summary>
        internal static bool TryAppendMissingKeys(string filePath, string existingText, string encodingName,
            Dictionary<string, string> values, out List<string> appended)
        {
            appended = null;
            try
            {
                var keys = KeysToAppend(values);
                if (keys.Count == 0 || encodingName != Helpers.TextFileDecoder.Utf8Name)
                    return false;

                string current = Helpers.TextFileDecoder.DecodeWithName(File.ReadAllBytes(filePath), out string currentEncoding);
                if (currentEncoding != encodingName || !string.Equals(current, existingText, StringComparison.Ordinal))
                    return false;

                File.AppendAllText(filePath, BuildMissingKeysBlock(keys, existingText), new UTF8Encoding(false));
                appended = keys;
                return true;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[CustomKeySettings]", "빠진 키 덧붙이기 실패(설정 값은 그대로)");
                return false;
            }
        }

        /// <summary>
        /// 파일을 읽고, 읽기 전후의 수정 시각(<paramref name="writeTimeUtc"/>)이 같을 때만 true를 돌려줍니다(2026-12-09, 57차 감사, R33).
        /// 시각을 읽지 못하면(<see cref="DateTime.MinValue"/>) 비교할 수 없으니 읽은 내용을 그대로 씁니다. 읽기 예외는 그대로 던집니다.
        /// </summary>
        internal static bool TryReadStable(string filePath, Func<string, DateTime> writeTimeUtc, out byte[] bytes)
        {
            DateTime before = writeTimeUtc(filePath);
            bytes = File.ReadAllBytes(filePath);
            DateTime after = writeTimeUtc(filePath);
            if (before == DateTime.MinValue || after == DateTime.MinValue)
                return true;
            if (before == after)
                return true;
            bytes = null;
            return false;
        }

        /// <summary>
        /// 알 수 없는 키와 가장 가까운 아는 키를 찾습니다(2026-12-09, 57차 감사, R33). 대소문자·밑줄·하이픈·공백을 무시하고 같으면 그 키,
        /// 아니면 편집 거리(이웃 글자 바꿈 포함) 2 이하에서 가장 가까운 키(같으면 새 설정 파일 순서로 앞선 키)를, 없으면 null을 돌려줍니다.
        /// 예전에는 <c>AutoPaly=1</c>처럼 쓰면 "알 수 없는 키"라고만 해 어느 키를 잘못 썼는지 직접 찾아야 했습니다.
        /// </summary>
        internal static string SuggestKnownKey(string unknownKey)
        {
            string normalized = NormalizeKey(unknownKey);
            if (normalized.Length == 0)
                return null;

            string best = null;
            int bestDistance = int.MaxValue;
            foreach (var known in KnownKeyOrder)
            {
                int distance = EditDistance(normalized, NormalizeKey(known));
                if (distance < bestDistance)
                {
                    best = known;
                    bestDistance = distance;
                }
            }

            return bestDistance <= 2 ? best : null;
        }

        private static string NormalizeKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;
            var sb = new System.Text.StringBuilder(key.Length);
            foreach (char c in key)
            {
                if (c == '_' || c == '-' || char.IsWhiteSpace(c))
                    continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>최적 문자열 정렬 거리(삽입·삭제·바꿈·이웃 글자 맞바꿈 각 1).</summary>
        private static int EditDistance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int value = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        value = Math.Min(value, d[i - 2, j - 2] + 1);
                    d[i, j] = value;
                }
            }
            return d[a.Length, b.Length];
        }

        /// <summary>
        /// "키=값" 줄을 읽습니다. 빈 줄과 <c>#</c>·<c>//</c>로 시작하는 줄은 주석입니다. 값 뒤의 줄 끝 주석(공백 뒤 <c>#</c>·<c>//</c>)은 떼어 냅니다(H3b).
        /// 예전에는 <c>AutoPlay=1 # 켜기</c>처럼 쓰면 값 전체("1 # 켜기")가 알 수 없는 값이 되어 기본값으로 돌아갔습니다.
        /// 같은 키가 여러 번 있으면 마지막 값을 쓰고 <paramref name="duplicateKeys"/>에 한 번씩 적습니다.
        /// </summary>
        internal static Dictionary<string, string> ParseLines(string text, out List<string> duplicateKeys)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            duplicateKeys = new List<string>();
            if (string.IsNullOrEmpty(text))
                return values;

            var seenDuplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 ||
                        trimmed.StartsWith("#", StringComparison.Ordinal) ||
                        trimmed.StartsWith("//", StringComparison.Ordinal))
                        continue;

                    var idx = trimmed.IndexOf('=');
                    if (idx <= 0)
                        continue;

                    var key = trimmed.Substring(0, idx).Trim();
                    if (values.ContainsKey(key) && seenDuplicates.Add(key))
                        duplicateKeys.Add(key);
                    values[key] = StripInlineComment(trimmed.Substring(idx + 1));
                }
            }

            return values;
        }

        /// <summary>값 뒤의 줄 끝 주석을 뗍니다. 공백 뒤의 <c>#</c>·<c>//</c>만 주석으로 봅니다(<c>1#x</c>나 값 맨 앞의 <c>#</c>는 값의 일부라 잘못된 값으로 경고됨).</summary>
        internal static string StripInlineComment(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            for (int i = 0; i < value.Length; i++)
            {
                bool startsComment = value[i] == '#' || (value[i] == '/' && i + 1 < value.Length && value[i + 1] == '/');
                if (startsComment && i > 0 && char.IsWhiteSpace(value[i - 1]))
                    return value.Substring(0, i).Trim();
            }

            return value.Trim();
        }

        /// <summary>파일에 없는 아는 키를 새 설정 파일 순서로 돌려줍니다.</summary>
        internal static List<string> FindMissingKeys(Dictionary<string, string> values)
        {
            var missing = new List<string>();
            foreach (var key in KnownKeyOrder)
            {
                if (values == null || !values.ContainsKey(key))
                    missing.Add(key);
            }
            return missing;
        }

        /// <summary>오타나 옛 키를 조용히 무시하면 설정이 안 먹는 이유를 알 수 없으므로 한 번씩 알리고, 유효한 키가 하나라도 있는지 반환합니다(H3).</summary>
        private static bool WarnUnknownKeysAndCheckKnown(Dictionary<string, string> values)
        {
            bool hasKnownKey = false;
            foreach (var key in values.Keys)
            {
                if (KnownKeys.Contains(key))
                {
                    hasKnownKey = true;
                    continue;
                }

                string suggestion = SuggestKnownKey(key);
                SafeWarn(suggestion != null
                    ? $"[CustomKeySettings] 알 수 없는 설정 키를 무시합니다: {key} ({suggestion}을(를) 쓰려던 것이면 이름을 고치세요)"
                    : $"[CustomKeySettings] 알 수 없는 설정 키를 무시합니다: {key}");
            }
            return hasKnownKey;
        }

        /// <summary>
        /// 참: true, 트루, 참, 켜기, 켜짐, 활성화, on, 1, enable, enabled, y, yes
        /// 거짓: false, 폴스, 거짓, 비활성화, 끄기, 꺼짐, off, 0, disable, disabled, n, no
        /// 라벨 표현식 파싱
        /// </summary>
        public static bool ParseBool(Dictionary<string, string> values, string key, bool fallback)
        {
            if (!values.TryGetValue(key, out var raw))
                return fallback;

            if (TryParseBoolKeyword(raw, out bool value))
                return value;

            if (!string.IsNullOrWhiteSpace(raw))
                SafeWarn($"[CustomKeySettings] {key}={raw} 은(는) 알 수 없는 값이라 기본값 {fallback}을 씁니다.");

            return fallback;
        }

        public static bool ParseBool(string raw, bool fallback)
        {
            return TryParseBoolKeyword(raw, out bool value) ? value : fallback;
        }

        private static bool TryParseBoolKeyword(string raw, out bool value)
        {
            value = false;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            switch (NormalizeNumberText(raw.Trim()).ToLowerInvariant())
            {
                case "1":
                case "true":
                case "트루":
                case "참":
                case "켜기":
                case "켜짐":
                case "활성화":
                case "on":
                case "enable":
                case "enabled":
                case "y":
                case "yes":
                    value = true;
                    return true;

                case "0":
                case "false":
                case "폴스":
                case "거짓":
                case "비활성화":
                case "끄기":
                case "꺼짐":
                case "off":
                case "disable":
                case "disabled":
                case "n":
                case "no":
                    value = false;
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// 숫자 값을 표준 모양으로 바꿉니다(126차 감사, 알려진_문제 H17). 일본어 입력기의 전각 숫자·기호(<c>１．５</c>, <c>－</c>, <c>＋</c>, <c>，</c>)는 보통 글자로,
        /// 쉼표가 하나뿐이고 마침표가 없으면 그 쉼표를 소수점으로 봅니다(독일어·프랑스어 등 쉼표 소수점 지역의 <c>1,5</c>). 예전에는 둘 다 "숫자가 아님"으로 기본값을 썼습니다.
        /// 천 단위 쉼표(<c>1,000</c>)는 이 설정들의 범위(최대 200)에 맞지 않아 1로 읽힙니다 — 읽은 값을 로그에 남깁니다.
        /// 바꿀 것이 없으면 같은 문자열을 돌려줍니다.
        /// </summary>
        internal static string NormalizeNumberText(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return raw;

            char[] chars = null;
            int commas = 0, dots = 0, commaAt = -1;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                char mapped = c >= '０' && c <= '９' ? (char)(c - '０' + '0')
                    : c == '．' ? '.'
                    : c == '，' ? ','
                    : c == '－' || c == '−' ? '-'
                    : c == '＋' ? '+'
                    : c;
                if (mapped != c)
                {
                    if (chars == null) chars = raw.ToCharArray();
                    chars[i] = mapped;
                }
                if (mapped == ',') { commas++; commaAt = i; }
                else if (mapped == '.') dots++;
            }

            if (commas == 1 && dots == 0)
            {
                if (chars == null) chars = raw.ToCharArray();
                chars[commaAt] = '.';
            }
            return chars == null ? raw : new string(chars);
        }

        /// <summary>
        /// 실수를 읽고 허용 범위로 맞춥니다. NaN과 무한대는 읽지 않은 것으로 보고 기본값을 씁니다(H3).
        /// 키가 없으면 조용히 기본값을 씁니다.
        /// </summary>
        private static float ParseRangedFloat(Dictionary<string, string> values, string key, float fallback, float min, float max)
        {
            if (!values.TryGetValue(key, out var raw))
                return fallback;

            string text = NormalizeNumberText(raw);
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ||
                float.IsNaN(parsed) || float.IsInfinity(parsed))
            {
                SafeWarn($"[CustomKeySettings] {key}={raw} 은(는) 숫자가 아니라 기본값 {Num(fallback)}을 씁니다.");
                return fallback;
            }

            if (!string.Equals(text, raw, StringComparison.Ordinal))
                SafeMsg($"[CustomKeySettings] {key}={raw} 을(를) {Num(parsed)}(으)로 읽었습니다. 소수점은 마침표(.)로 적어 주세요.");

            if (parsed < min || parsed > max)
            {
                float clamped = Math.Max(min, Math.Min(max, parsed));
                SafeWarn($"[CustomKeySettings] {key}={raw} 은(는) 허용 범위 {Num(min)}~{Num(max)}를 벗어나 {Num(clamped)}로 맞춥니다.");
                return clamped;
            }

            return parsed;
        }
    }
}
