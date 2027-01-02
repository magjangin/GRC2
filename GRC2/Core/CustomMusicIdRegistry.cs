using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GRC2.Helpers;
using IntiCreates;
using IntiCreates.RythmGame;
using MelonLoader;

namespace GRC2.Core
{
    using MusicID = soRythmGameMusicDataMap.MusicID;

    /// <summary>
    /// 커스텀 곡 MusicID 범위·배정·세이브 칸을 관리합니다.
    ///
    /// 외부 맵 파일을 두지 않고, 시작할 때 레거시 맵 파일(<c>UserData/GRC2/musicid_map.txt</c>,
    /// <c>savecustomkey/musicid_map.txt</c>)이나 <c>MelonPreferences.cfg</c>의 <c>[GRC2_MusicID]</c> 항목이 남아 있으면
    /// 모두 지우고 메모리에서만 이름순으로 배정합니다(<see cref="CustomMusicIdAllocator"/>).
    ///
    /// 범위: 원본 곡 다음 값(지금 54)부터 UNIQUE_TOP(8000) 직전까지, 게임이 이름 붙여 쓰는 값(SAVEABLE_ID_END=512 등)은 제외.
    /// 예전 상한은 SAVEABLE_ID_END 전인 511(458곡)이었습니다. 512 이상을 쓰려면 세이브 배열
    /// <c>playerMusicData</c>(기본 512칸)가 그 ID까지 있어야 하므로 <see cref="EnsureSaveSlots"/>로 늘립니다.
    /// 세이브는 JsonUtility JSON이라 배열 길이가 그대로 저장·로드되고, 게임 코드는 0~511만 돌거나(갤러리·업적)
    /// getIsUsableMusicID로 거르므로 늘어난 칸이 원본 기능에 끼어들지 않습니다(모드를 빼도 같음).
    /// 8000 이상은 튜토리얼·미리보기 전용 ID(id >= UNIQUE_TOP 판정)라 쓰지 않습니다.
    /// </summary>
    public static class CustomMusicIdRegistry
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static HashSet<int> _definedValues;
        private static int _start = -1;
        private static Dictionary<string, int> _sessionMap;

        /// <summary>예전에 MelonPreferences.cfg에서 잠깐 쓰던 섹션 이름(정리용).</summary>
        public const string LegacyPreferencesCategory = "GRC2_MusicID";

        /// <summary>건너뛴 곡 경고 문구에 나열할 최대 곡 수.</summary>
        private const int MaxSkippedSongsInMessage = 10;

        /// <summary>0.6.0까지 맵 파일을 두던 UserData 아래 폴더 이름(정리용).</summary>
        private const string LegacyDataFolderName = "GRC2";

        /// <summary>
        /// UNIQUE_TOP(8000) 직전까지 씁니다. enum 값은 빌드 때 숫자로 박히므로 런타임에 이름으로 읽어
        /// 게임이 값을 옮겨도 따라가게 합니다(<see cref="GameCompatibility.RuntimeEnumValueOr"/>).
        /// </summary>
        public static int End => _end >= 0 ? _end : (_end = UniqueTop - 1);
        private static int _end = -1;

        private static int UniqueTop =>
            GameCompatibility.RuntimeEnumValueOr(typeof(MusicID), nameof(MusicID.UNIQUE_TOP), (int)MusicID.UNIQUE_TOP);

        private static int SaveableIdEnd =>
            GameCompatibility.RuntimeEnumValueOr(typeof(MusicID), nameof(MusicID.SAVEABLE_ID_END), (int)MusicID.SAVEABLE_ID_END);

        /// <summary>원본 곡 MusicID 중 SAVEABLE_ID_END 미만의 최댓값 + 1. 게임에 곡이 추가되면 자동으로 밀립니다(C4 (3)).</summary>
        public static int Start
        {
            get
            {
                if (_start < 0)
                {
                    int saveableEnd = SaveableIdEnd;
                    int maxDefined = -1;
                    foreach (int v in DefinedValues)
                    {
                        if (v >= 0 && v < saveableEnd && v > maxDefined)
                            maxDefined = v;
                    }
                    _start = maxDefined + 1;
                }
                return _start;
            }
        }

        private static HashSet<int> DefinedValues
        {
            get
            {
                if (_definedValues == null)
                {
                    var values = (MusicID[])Enum.GetValues(typeof(MusicID));
                    var set = new HashSet<int>();
                    for (int i = 0; i < values.Length; i++)
                        set.Add((int)values[i]);
                    _definedValues = set;
                }
                return _definedValues;
            }
        }

        /// <summary>게임이 이름을 붙여 쓰는 값(원본 곡·SAVEABLE_ID_END 등)인지.</summary>
        public static bool IsReserved(int value) => DefinedValues.Contains(value);

        /// <summary>커스텀 곡에 배정될 수 있는 값인지(범위 안이고 예약 값이 아님).</summary>
        public static bool IsCustomRange(MusicID id)
        {
            int value = (int)id;
            return value >= Start && value <= End && !IsReserved(value);
        }

        /// <summary>
        /// 메모리 배정을 초기화하고, 예전에 만들어졌던 외부 맵 파일(<c>UserData/GRC2/musicid_map.txt</c>,
        /// <c>savecustomkey/musicid_map.txt</c>)과 <c>MelonPreferences.cfg</c>의 <c>[GRC2_MusicID]</c> 섹션이 남아 있으면 지웁니다.
        /// </summary>
        public static void Initialize(string gameFolder)
        {
            _sessionMap = null;

            var legacyFiles = new List<string>();
            string userData = Helpers.PathHelper.ResolveUserDataFolder(gameFolder);
            if (!string.IsNullOrEmpty(userData))
                legacyFiles.Add(Path.Combine(Path.Combine(userData, LegacyDataFolderName), CustomMusicIdAllocator.LegacyMapFileName));
            if (!string.IsNullOrEmpty(gameFolder))
                legacyFiles.Add(Path.Combine(Path.Combine(gameFolder, "savecustomkey"), CustomMusicIdAllocator.LegacyMapFileName));

            CleanupLegacyMapFiles(legacyFiles);
            if (!string.IsNullOrEmpty(userData))
                CleanupLegacyPreferencesSection(Path.Combine(userData, "MelonPreferences.cfg"));
        }

        /// <summary>예전 외부 맵 파일과 빈 <c>UserData/GRC2</c> 폴더를 지웁니다.</summary>
        internal static void CleanupLegacyMapFiles(IEnumerable<string> legacyPaths)
        {
            if (legacyPaths == null)
                return;

            foreach (var legacyPath in legacyPaths)
            {
                try
                {
                    if (!string.IsNullOrEmpty(legacyPath) && File.Exists(legacyPath))
                    {
                        File.Delete(legacyPath);
                        MelonLogger.Msg($"[MusicID] 레거시 맵 파일을 삭제했습니다: {legacyPath}");
                    }

                    TryDeleteIfEmptyLegacyDirectory(legacyPath);
                }
                catch (Exception ex)
                {
                    ModLog.Warning($"[MusicID] 레거시 맵 파일 삭제 실패({legacyPath}): {ex.Message}", ex);
                }
            }
        }

        private static void TryDeleteIfEmptyLegacyDirectory(string legacyPath)
        {
            var dir = string.IsNullOrEmpty(legacyPath) ? null : Path.GetDirectoryName(legacyPath);
            if (string.IsNullOrEmpty(dir) ||
                !string.Equals(Path.GetFileName(dir), LegacyDataFolderName, StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(dir))
            {
                return;
            }

            using (var enumerator = Directory.EnumerateFileSystemEntries(dir).GetEnumerator())
            {
                if (!enumerator.MoveNext())
                    Directory.Delete(dir);
            }
        }

        /// <summary>MelonPreferences.cfg에 남아 있는 [GRC2_MusicID] 섹션을 지웁니다.</summary>
        internal static void CleanupLegacyPreferencesSection(string cfgPath)
        {
            try
            {
                if (string.IsNullOrEmpty(cfgPath) || !File.Exists(cfgPath))
                    return;

                var rawBytes = Helpers.TextFileDecoder.ReadAllBytesShared(cfgPath);
                string text = Helpers.TextFileDecoder.DecodeWithName(rawBytes, out string encodingName);
                // UTF-8이 아닌(또는 손상된) 다른 모드 설정 파일은 인코딩을 망가뜨리지 않도록 건드리지 않습니다.
                if (encodingName != Helpers.TextFileDecoder.Utf8Name)
                    return;

                var lines = ReadAllLines(text);
                var cleaned = CustomMusicIdAllocator.StripIniSection(lines, LegacyPreferencesCategory, out bool removed);
                if (!removed)
                    return;

                // 다른 모드의 설정도 든 파일이라 쓰다 끊겨도 잘리지 않게 한 번에 바꿉니다(119차, R48).
                Helpers.AtomicFile.WriteAllLines(cfgPath, cleaned, Utf8NoBom);
                MelonLogger.Msg($"[MusicID] MelonPreferences.cfg에서 레거시 [{LegacyPreferencesCategory}] 섹션을 정리했습니다.");
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[MusicID] MelonPreferences.cfg 정리 실패: {ex.Message}", ex);
            }
        }

        private static string[] ReadAllLines(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(text))
                return list.ToArray();
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    list.Add(line);
            }
            return list.ToArray();
        }

        /// <summary>
        /// 앨범 키마다 메모리에서 ID를 정합니다. 외부 파일을 읽거나 쓰지 않습니다.
        /// 한 실행 안에서는 이미 받은 ID를 유지해 게임을 켠 채 곡을 추가해도 방금 선택·플레이하던 곡의 ID가 흔들리지 않습니다.
        /// </summary>
        public static CustomMusicIdAllocator.Result Allocate(IEnumerable<string> albumKeys)
        {
            var existing = _sessionMap ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var result = CustomMusicIdAllocator.Allocate(albumKeys, existing, Start, End, IsReserved);
            _sessionMap = new Dictionary<string, int>(result.FullMap, StringComparer.OrdinalIgnoreCase);

            if (result.Skipped.Count > 0)
            {
                string message = DescribeSkipped(Start, End, result.Skipped);
                MelonLogger.Warning(message);
                // 범위는 게임의 원본 곡 수·UNIQUE_TOP에서 계산하므로, 게임 업데이트로 범위가 줄어도 이렇게 보입니다(61차 감사, R37).
                GameCompatibility.RecordRuntimeIssue("custom-musicid-exhausted", "[호환성] " + message);
            }

            return result;
        }

        /// <summary>커스텀 MusicID가 모자라 건너뛴 곡을 알리는 문구(앞 10곡까지)입니다(61차 감사, R37).</summary>
        internal static string DescribeSkipped(int start, int end, IReadOnlyList<string> skipped)
        {
            int count = skipped?.Count ?? 0;
            if (count == 0)
                return $"[MusicID] 커스텀 MusicID({start}~{end})가 모자라 {count}곡을 건너뜁니다";

            int limit = Math.Min(count, MaxSkippedSongsInMessage);
            var sb = new StringBuilder(": ");
            for (int i = 0; i < limit; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(skipped[i]);
            }
            if (count > MaxSkippedSongsInMessage)
                sb.Append(" …");
            return $"[MusicID] 커스텀 MusicID({start}~{end})가 모자라 {count}곡을 건너뜁니다{sb}";
        }

        /// <summary>
        /// 세이브 배열이 maxId까지 들어가도록 늘립니다. 결과 화면이 playerMusicData[커스텀 ID]를 바로 인덱싱하므로
        /// 512 이상 ID의 곡을 플레이하기 전에 반드시 있어야 합니다. 이미 충분하면 아무것도 하지 않습니다.
        /// </summary>
        public static void EnsureSaveSlots(int maxId)
        {
            if (maxId < 0 || maxId > End)
                return;
            try
            {
                var director = SingletonMonoBehaviour<sSaveDataDirector>.Instance;
                var gameData = director != null ? director.getCurrentActiveGameData() : null;
                var current = gameData != null ? gameData.playerMusicData : null;
                if (current == null || maxId < current.Length)
                    return;

                var expanded = new sSaveDataDirector.PlayerMusicPlayData[maxId + 1];
                Array.Copy(current, expanded, current.Length);
                for (int i = current.Length; i < expanded.Length; i++)
                {
                    // 커스텀 곡은 목록에서 NEW 표시를 쓰지 않으므로(isNeedDispNew=false) 세이브 값도 맞춰 둡니다.
                    expanded[i] = new sSaveDataDirector.PlayerMusicPlayData { isNew = false };
                }

                gameData.playerMusicData = expanded;
                MelonLogger.Msg($"[MusicID] 세이브 곡 칸을 {current.Length} → {expanded.Length}개로 늘렸습니다(커스텀 MusicID {maxId}까지).");
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[MusicID] 세이브 곡 칸 확장 실패: {ex.Message}", ex);
            }
        }
    }
}
