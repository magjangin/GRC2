using System;
using System.Collections.Generic;
using GRC2.Helpers;
using GRC2.Parsers;
using IntiCreates;
using MelonLoader;
using System.IO;

namespace GRC2.Core
{
    using MusicID = soRythmGameMusicDataMap.MusicID;

    /// <summary>
    /// 앨범별 파일 관리 클래스
    /// </summary>
    public class AlbumInfo
    {
        public string AlbumFolderPath { get; set; }
        public string AlbumName { get; set; }
        public List<string> BmsFiles { get; set; } = new List<string>();
        public List<string> ImageFiles { get; set; } = new List<string>();
        public List<string> BgaFiles { get; set; } = new List<string>();
        public List<string> BgmFiles { get; set; } = new List<string>();
        public string TxtFile { get; set; }
        public SongInfo SongInfo { get; set; }

        /// <summary>모드가 읽지 않는 형식의 곡 파일(.bmson·.flac·.webm·.bmp 등, 129차 G7). 읽을 수 있는 같은 종류가 없을 때 알리는 데만 씁니다.</summary>
        public List<string> UnsupportedFiles { get; set; } = new List<string>();

        /// <summary>
        /// <see cref="AlbumManager.GetCurrentBgmFile"/>가 고른 BGM(없으면 null)과 고른 적이 있는지.
        /// 주입 루프(2초마다)·곡 종료 훅·곡 선택마다 후보를 다시 정렬하지 않게 둡니다. 다시 스캔하면 AlbumInfo가 새로 만들어져 저절로 비워집니다.
        /// </summary>
        internal string ChosenBgmFile;
        internal bool HasChosenBgm;
    }

    /// <summary>
    /// 앨범 폴더 스캔 및 파일 매핑 관리
    /// </summary>
    public static class AlbumManager
    {
        // 대소문자 무시 비교자로 두어 파일마다 확장자를 소문자로 복사하지 않습니다(102차 감사). 키음 wav가 수백~수천 개인 BMS 폴더에서
        // 예전 Path.GetExtension(...).ToLowerInvariant()는 파일당 문자열을 하나 더 만들었습니다.
        private static readonly HashSet<string> BmsExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".bms", ".bme", ".bml" };
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".png", ".jpeg" };
        private static readonly HashSet<string> AudioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".ogg" };

        /// <summary>
        /// 곡 파일로 흔히 쓰이지만 모드가 읽지 않는 형식과 그 종류(2026-12-12, 129차 감사, 알려진_문제 G7). 차트는 BMS 계열만, BGM은 Unity가 실행 중에 읽는
        /// ogg·mp3·wav만, BGA는 mp4만, 아트워크는 <c>Texture2D.LoadImage</c>가 읽는 png·jpg만 씁니다. 같은 종류의 읽을 수 있는 파일이 없으면
        /// 템플릿 곡의 것이 대신 나오므로, 그 이유를 로그와 <c>check_songs.ps1</c>로 알립니다.
        /// </summary>
        private static readonly Dictionary<string, string> UnsupportedSongFileKinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".bmson", ChartKind }, { ".pms", ChartKind },
            { ".flac", BgmKind }, { ".m4a", BgmKind }, { ".aac", BgmKind }, { ".opus", BgmKind }, { ".wma", BgmKind },
            { ".webm", BgaKind }, { ".avi", BgaKind }, { ".mov", BgaKind }, { ".wmv", BgaKind }, { ".mkv", BgaKind }, { ".m4v", BgaKind },
            { ".bmp", ArtworkKind }, { ".webp", ArtworkKind }, { ".gif", ArtworkKind }
        };
        private const string ChartKind = "차트";
        private const string BgmKind = "BGM";
        private const string BgaKind = "BGA";
        private const string ArtworkKind = "아트워크";

        /// <summary>hwa 루트 앨범의 키입니다. Windows 폴더명으로 나올 수 없는 값(":root")을 써서 hwa/root 하위 폴더와 겹치지 않게 합니다.</summary>
        private const string RootAlbumKey = ":root";

        private static Dictionary<string, AlbumInfo> _albums = new Dictionary<string, AlbumInfo>(StringComparer.OrdinalIgnoreCase);
        private static string _hwaRootPath;

        /// <summary>
        /// 앨범 키별 마지막 스캔 결과와 그때의 폴더 지문(P42). 다시 스캔할 때 지문이 같은 폴더는 info.txt·BMS 헤더를 다시 읽지 않고 이 결과를 씁니다.
        /// 예전에는 곡 하나를 추가해도 모든 곡 폴더를 다시 읽었습니다. 스캔 결과가 null(곡이 아닌 폴더)인 것도 기억합니다.
        /// </summary>
        private static readonly Dictionary<string, (ulong Signature, AlbumInfo Info)> _scanCache =
            new Dictionary<string, (ulong Signature, AlbumInfo Info)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>마지막 스캔에서 이전 결과를 그대로 쓴 앨범 폴더(끝 구분자 없는 전체 경로). BMS 캐시를 폴더 단위로 남길 때 씁니다.</summary>
        private static readonly HashSet<string> _lastReusedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _lastNestedSongFolders = new List<string>();
        private static readonly List<string> _lastUnsupportedWarnings = new List<string>();

        /// <summary>마지막 스캔에서 "읽지 않는 형식이라 템플릿 곡의 것이 나옴"을 알린 곡(<c>폴더: 종류 파일(권하는 형식), …</c>, 129차 G7).</summary>
        internal static IReadOnlyList<string> LastUnsupportedWarnings => _lastUnsupportedWarnings;

        /// <summary>마지막 스캔에서 "곡 파일이 한 겹 아래 폴더에 있다"고 경고한 곡 폴더(<c>바깥\안쪽</c>, 128차 G6). 바뀌지 않은 폴더는 다시 경고하지 않습니다.</summary>
        internal static IReadOnlyList<string> LastNestedSongFolders => _lastNestedSongFolders;

        /// <summary>마지막 스캔에서 다시 읽은 폴더 수와 이전 결과를 쓴 폴더 수(로그·테스트용).</summary>
        internal static (int Rescanned, int Reused) LastScanCounts { get; private set; }

        /// <summary>
        /// 앨범 목록이 바뀔 때마다 올라가는 번호. 곡 목록 postfix는 곡 선택 씬 한 번에 4번쯤 불리는데, 그때마다 앨범 전체를
        /// 정렬하고 ID 배정기(정렬 3번)를 돌리면 곡이 수천 개일 때 씬 진입이 무거워집니다. 이 번호가 같으면 결과를 재사용합니다(P18).
        /// </summary>
        public static int AlbumsVersion { get; private set; }

        private static int _sortedAlbumsVersion = -1;
        private static List<KeyValuePair<string, AlbumInfo>> _sortedAlbums = new List<KeyValuePair<string, AlbumInfo>>();

        /// <summary>앨범을 키 이름순(서수, 대소문자 무시)으로. 목록이 바뀌지 않았으면 같은 목록을 돌려줍니다. 바꾸지 말 것.</summary>
        public static IReadOnlyList<KeyValuePair<string, AlbumInfo>> GetAlbumsSortedByKey()
        {
            if (_sortedAlbumsVersion != AlbumsVersion)
            {
                var sorted = new List<KeyValuePair<string, AlbumInfo>>(_albums);
                sorted.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key));
                _sortedAlbums = sorted;
                _sortedAlbumsVersion = AlbumsVersion;
            }
            return _sortedAlbums;
        }
        private static AlbumInfo _currentAlbum = null;
        private static Dictionary<MusicID, AlbumInfo> _musicIdToAlbumMap = new Dictionary<MusicID, AlbumInfo>();
        private static Dictionary<MusicID, string> _musicIdToOriginalTitleMap = new Dictionary<MusicID, string>();

        /// <summary>_musicIdToOriginalTitleMap의 값만 모은 집합입니다. 제목이 바뀔 때만 다시 만듭니다(H9: 텍스트 설정마다 새로 만들지 않게).</summary>
        private static readonly HashSet<string> _allOriginalTitles = new HashSet<string>();

        /// <summary>앨범 → 커스텀 MusicID의 역방향 사전입니다. 텍스트 설정마다 선형 탐색하지 않게 둡니다(H9).</summary>
        private static readonly Dictionary<AlbumInfo, MusicID> _albumToMusicId = new Dictionary<AlbumInfo, MusicID>();

        /// <summary>
        /// 아티스트 ID별 첫 곡 정보 저장 (아티스트ID -> (MusicID, 제목))
        /// </summary>
        private static Dictionary<string, (MusicID musicId, string title)> _artistIdToFirstSong =
            new Dictionary<string, (MusicID, string)>(StringComparer.OrdinalIgnoreCase);

        #region 아티스트 첫 곡 매핑

        /// <summary>
        /// 아티스트(게임 <c>PCD.MainCharactor</c> 이름)의 첫 원본 곡을 기억합니다. 키는 <see cref="CharacterNames.Normalize"/>한 이름 하나입니다(121차, H10).
        /// 예전에는 정규화한 키와 원래 키를 둘 다 넣었는데, 게임이 주는 값은 enum 이름이라 정규화해도 같은 키(사전은 대소문자 무시)였고,
        /// 조회도 "원래 키 → 정규화 키" 두 번을 찾았습니다. 정규화는 공백을 지우고 별칭(룩시아·ルクシア → Luxair)만 바꾸므로 한 키로 같은 결과입니다.
        /// </summary>
        public static void RegisterArtistFirstSong(string artistId, MusicID musicId, string title)
        {
            if (string.IsNullOrWhiteSpace(artistId) || string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            string key = CharacterNames.Normalize(artistId);
            _artistIdToFirstSong[key] = (musicId, title);
            ModLog.Verbose($"[AlbumManager] 아티스트 첫 곡 등록: {artistId} (키: {key}) -> MusicID: {musicId}, 제목: '{title}'");
        }

        /// <summary>info.txt의 캐릭터·아티스트 표기(별칭·앞뒤 공백·대소문자 무관)로 그 아티스트의 첫 원본 곡을 찾습니다. 없으면 null.</summary>
        public static (MusicID musicId, string title)? GetArtistFirstSong(string artistId)
        {
            if (string.IsNullOrWhiteSpace(artistId))
                return null;

            return _artistIdToFirstSong.TryGetValue(CharacterNames.Normalize(artistId), out var songInfo)
                ? songInfo
                : ((MusicID musicId, string title)?)null;
        }

        /// <summary>테스트용: 기억한 아티스트 수(키 하나에 한 아티스트).</summary>
        internal static int ArtistFirstSongCount => _artistIdToFirstSong.Count;

        /// <summary>테스트용: 아티스트 첫 곡 기억을 비웁니다.</summary>
        internal static void ClearArtistFirstSongsForTests() => _artistIdToFirstSong.Clear();

        #endregion

        #region 현재 앨범 파일 접근

        /// <summary>
        /// 현재 선택된 앨범의 BMS 파일 가져오기
        /// </summary>
        public static string GetCurrentBmsFile()
        {
            if (_currentAlbum == null || _currentAlbum.BmsFiles.Count == 0)
                return null;
            return _currentAlbum.BmsFiles[0];
        }

        /// <summary>
        /// 현재 선택된 앨범의 이미지 파일 가져오기
        /// </summary>
        public static string GetCurrentImageFile()
        {
            if (_currentAlbum == null || _currentAlbum.ImageFiles.Count == 0)
                return null;
            return _currentAlbum.ImageFiles[0];
        }

        /// <summary>
        /// 현재 선택된 앨범의 BGA 파일 가져오기
        /// </summary>
        public static string GetCurrentBgaFile()
        {
            if (_currentAlbum == null || _currentAlbum.BgaFiles.Count == 0)
                return null;
            return _currentAlbum.BgaFiles[0];
        }

        /// <summary>
        /// 현재 선택된 앨범의 BGM 파일 가져오기 (OGG 우선)
        /// </summary>
        public static string GetCurrentBgmFile()
        {
            var album = _currentAlbum;
            if (album == null || album.BgmFiles.Count == 0)
                return null;

            if (!album.HasChosenBgm)
            {
                album.ChosenBgmFile = ChooseBgmFile(album.BgmFiles);
                album.HasChosenBgm = true;
            }

            return album.ChosenBgmFile;
        }

        /// <summary>
        /// BGM 후보를 고릅니다. ogg, mp3 순으로 쓰고, wav는 파일명이 music/bgm/song으로 시작하는 것만 씁니다.
        /// 키음(Hold end.wav 등)이 BGM으로 뽑히지 않게 하려는 것입니다(C3). 맞는 파일이 없으면 null이라 원본 BGM이 나옵니다.
        /// 같은 확장자가 여럿이면 파일 이름순으로 앞선 것을 씁니다.
        /// </summary>
        internal static string ChooseBgmFile(IReadOnlyList<string> candidates)
        {
            if (candidates == null || candidates.Count == 0)
                return null;

            // LINQ OrderBy + ToList + FirstOrDefault 3회의 힙 할당을 단일 패스(O(N)) 탐색으로 최적화(P22).
            string bestOgg = null;
            string bestMp3 = null;
            string bestWav = null;

            for (int i = 0; i < candidates.Count; i++)
            {
                string file = candidates[i];
                if (string.IsNullOrEmpty(file))
                    continue;

                if (HasExtension(file, ".ogg"))
                {
                    if (bestOgg == null || StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(file), Path.GetFileName(bestOgg)) < 0)
                        bestOgg = file;
                }
                else if (HasExtension(file, ".mp3"))
                {
                    if (bestMp3 == null || StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(file), Path.GetFileName(bestMp3)) < 0)
                        bestMp3 = file;
                }
                else if (HasExtension(file, ".wav") && IsBgmFileName(file))
                {
                    if (bestWav == null || StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(file), Path.GetFileName(bestWav)) < 0)
                        bestWav = file;
                }
            }

            return bestOgg ?? bestMp3 ?? bestWav;
        }

        private static bool HasExtension(string path, string extension)
        {
            return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsBgmFileName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return name.StartsWith("music", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("bgm", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("song", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 현재 선택된 앨범의 곡 정보 가져오기
        /// </summary>
        public static SongInfo GetCurrentSongInfo()
        {
            return _currentAlbum?.SongInfo;
        }

        /// <summary>
        /// 현재 선택된 앨범 정보 가져오기
        /// </summary>
        public static AlbumInfo GetCurrentAlbum()
        {
            return _currentAlbum;
        }

        #endregion

        #region MusicID 매핑

        /// <summary>
        /// 현재 선택된 앨범에 배정된 커스텀 MusicID입니다. 매핑이 없으면 null입니다.
        /// </summary>
        public static MusicID? GetCurrentMusicID()
        {
            if (_currentAlbum == null) return null;
            return GetMusicIDByAlbum(_currentAlbum);
        }

        public static MusicID? GetMusicIDByAlbum(AlbumInfo album)
        {
            if (album == null) return null;

            // 역방향 사전에서 바로 찾습니다. 매핑이 없으면 null입니다.
            return _albumToMusicId.TryGetValue(album, out MusicID musicId) ? musicId : (MusicID?)null;
        }

        public static IReadOnlyDictionary<string, AlbumInfo> GetAllAlbums()
        {
            return _albums;
        }

        public static bool SelectAlbumByMusicID(MusicID musicID)
        {
            try
            {
                if (_musicIdToAlbumMap.TryGetValue(musicID, out AlbumInfo album))
                {
                    _currentAlbum = album;
                    ModLog.Verbose($"[AlbumManager] MusicID로 앨범 선택: {album.AlbumName} (MusicID: {musicID})");
                    return true;
                }

                SafeLogMsg($"[AlbumManager] MusicID로 앨범을 찾을 수 없습니다: {musicID}");
                return false;
            }
            catch (Exception ex)
            {
                SafeLogError($"[AlbumManager] MusicID로 앨범 선택 오류: {ex.Message}");
                return false;
            }
        }

        public static void RegisterMusicIDToAlbum(MusicID musicID, AlbumInfo album)
        {
            if (album != null)
            {
                // 앨범 하나는 ID 하나입니다. 같은 앨범이 다른 ID에 붙어 있던 옛 연결과
                // 같은 ID가 다른 앨범에 붙어 있던 옛 역방향 연결을 모두 정리합니다.
                if (_albumToMusicId.TryGetValue(album, out MusicID previousId) &&
                    !previousId.Equals(musicID) &&
                    _musicIdToAlbumMap.TryGetValue(previousId, out AlbumInfo previousAlbum) &&
                    previousAlbum == album)
                {
                    _musicIdToAlbumMap.Remove(previousId);
                }

                if (_musicIdToAlbumMap.TryGetValue(musicID, out AlbumInfo existingAlbum) &&
                    existingAlbum != album &&
                    _albumToMusicId.TryGetValue(existingAlbum, out MusicID existingMappedId) &&
                    existingMappedId.Equals(musicID))
                {
                    _albumToMusicId.Remove(existingAlbum);
                }

                _musicIdToAlbumMap[musicID] = album;
                _albumToMusicId[album] = musicID;
                ModLog.Verbose($"[AlbumManager] MusicID-앨범 매핑 등록: {musicID} -> {album.AlbumName}");
            }
        }

        public static bool IsCustomChartMusicID(MusicID musicID)
        {
            return _musicIdToAlbumMap.ContainsKey(musicID);
        }

        /// <summary>
        /// 커스텀 MusicID에 등록된 앨범입니다. 원본 곡 ID처럼 등록되지 않은 ID면 null입니다.
        /// 현재 앨범을 바꾸지 않으므로 커서와 무관하게 특정 곡의 정보를 읽을 때 씁니다.
        /// </summary>
        public static AlbumInfo GetAlbumByMusicID(MusicID musicID)
        {
            _musicIdToAlbumMap.TryGetValue(musicID, out AlbumInfo album);
            return album;
        }

        public static void RegisterOriginalTitle(MusicID musicID, string originalTitle)
        {
            if (!string.IsNullOrWhiteSpace(originalTitle))
            {
                _musicIdToOriginalTitleMap.TryGetValue(musicID, out string previousTitle);
                _musicIdToOriginalTitleMap[musicID] = originalTitle;
                if (previousTitle == null)
                {
                    _allOriginalTitles.Add(originalTitle);
                }
                else if (!string.Equals(previousTitle, originalTitle, StringComparison.Ordinal))
                {
                    RebuildOriginalTitleSet();
                }

                ModLog.Verbose($"[AlbumManager] MusicID-원본 제목 매핑 등록: {musicID} -> {originalTitle}");
            }
        }

        public static string GetOriginalTitle(MusicID? musicID)
        {
            if (musicID == null) return null;
            _musicIdToOriginalTitleMap.TryGetValue(musicID.Value, out string originalTitle);
            return originalTitle;
        }

        /// <summary>
        /// 값이 어떤 원제목과 완전히 같은지 봅니다. 캐시한 집합은 밖으로 내보내지 않습니다(H9).
        /// 집합을 돌려주면 호출하는 쪽이 바꿔 버릴 수 있어서 조회만 제공합니다.
        /// </summary>
        public static bool IsOriginalTitle(string value)
        {
            return !string.IsNullOrEmpty(value) && _allOriginalTitles.Contains(value);
        }

        private static void RebuildOriginalTitleSet()
        {
            _allOriginalTitles.Clear();
            foreach (var title in _musicIdToOriginalTitleMap.Values)
            {
                if (!string.IsNullOrWhiteSpace(title))
                {
                    _allOriginalTitles.Add(title);
                }
            }
        }

        #endregion

        #region 앨범 폴더 스캔

        /// <summary>
        /// hwa 폴더 내의 모든 앨범 폴더를 스캔
        /// </summary>
        public static void ScanAlbums(string hwaFolderPath) => ScanAlbums(hwaFolderPath, null);

        /// <summary>
        /// 앨범을 다시 스캔합니다. <paramref name="folderSignatures"/>(<see cref="ComputeFolderSignature(string, Dictionary{string, ulong})"/>가 채운
        /// 앨범 키별 지문)가 있으면, 지문이 지난 스캔과 같은 폴더는 이전 결과를 다시 씁니다(P42).
        /// </summary>
        public static void ScanAlbums(string hwaFolderPath, IReadOnlyDictionary<string, ulong> folderSignatures)
            => ScanAlbums(hwaFolderPath, folderSignatures, null);

        /// <summary>
        /// <see cref="ScanAlbums(string, IReadOnlyDictionary{string, ulong})"/>와 같고, <paramref name="folderFileNames"/>(지문 계산이 함께 모은
        /// 앨범 키별 파일 이름)가 있으면 다시 읽는 폴더의 파일 목록을 디스크에서 또 열거하지 않고 그 목록을 씁니다(P43).
        /// 스캔 결과가 지문과 정확히 같은 파일 목록에서 나오므로, 지문과 스캔 사이에 파일이 바뀌어도 둘이 어긋나지 않습니다.
        /// </summary>
        public static void ScanAlbums(string hwaFolderPath, IReadOnlyDictionary<string, ulong> folderSignatures,
            IReadOnlyDictionary<string, string[]> folderFileNames)
        {
            try
            {
                // 같은 hwa 경로를 재스캔할 때 기존 (앨범 키 -> MusicID) 매핑과 선택 앨범 키를 기억해
                // initializePreDataLoad의 getIsUsableMusicID(lastPlayedMusicID)가 커서를 초기화하지 않게 합니다.
                var previousIdsByKey = new Dictionary<string, MusicID>(StringComparer.OrdinalIgnoreCase);
                string previousSelectedKey = null;
                bool sameRoot = !string.IsNullOrEmpty(_hwaRootPath) &&
                    !string.IsNullOrEmpty(hwaFolderPath) &&
                    string.Equals(_hwaRootPath, hwaFolderPath, StringComparison.OrdinalIgnoreCase);

                if (sameRoot)
                {
                    foreach (var kvp in _musicIdToAlbumMap)
                    {
                        if (kvp.Value != null && !string.IsNullOrEmpty(kvp.Value.AlbumFolderPath))
                        {
                            string key = GetAlbumKey(kvp.Value.AlbumFolderPath, _hwaRootPath);
                            previousIdsByKey[key] = kvp.Key;
                        }
                    }

                    if (_currentAlbum != null && !string.IsNullOrEmpty(_currentAlbum.AlbumFolderPath))
                        previousSelectedKey = GetAlbumKey(_currentAlbum.AlbumFolderPath, _hwaRootPath);
                }

                _albums.Clear();
                AlbumsVersion++;
                _currentAlbum = null;
                _musicIdToAlbumMap.Clear();
                _musicIdToOriginalTitleMap.Clear();
                _artistIdToFirstSong.Clear();
                _allOriginalTitles.Clear();
                _albumToMusicId.Clear();

                SafeLogMsg("[AlbumManager] 앨범 폴더 스캔 시작");

                _hwaRootPath = hwaFolderPath;
                _lastReusedFolders.Clear();
                _lastNestedSongFolders.Clear();
                _lastUnsupportedWarnings.Clear();
                LastScanCounts = (0, 0);
                if (!sameRoot)
                    _scanCache.Clear();
                if (!Directory.Exists(hwaFolderPath))
                {
                    _scanCache.Clear();
                    SafeLogWarning($"[AlbumManager] hwa 폴더가 없습니다: {hwaFolderPath}");
                    return;
                }

                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int rescanned = 0, reused = 0;
                foreach (var albumFolder in EnumerateAlbumFolders(hwaFolderPath))
                {
                    string albumKey = GetAlbumKey(albumFolder, hwaFolderPath);
                    seenKeys.Add(albumKey);
                    AlbumInfo albumInfo;
                    ulong signature = 0;
                    bool hasSignature = folderSignatures != null && folderSignatures.TryGetValue(albumKey, out signature);
                    if (hasSignature && _scanCache.TryGetValue(albumKey, out var cached) && cached.Signature == signature)
                    {
                        // 파일 이름·크기·수정 시각이 모두 같으므로 스캔 결과도 같습니다. info.txt·BMS 헤더를 다시 읽지 않습니다.
                        albumInfo = cached.Info;
                        _lastReusedFolders.Add(albumFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        reused++;
                    }
                    else
                    {
                        string[] knownFileNames = null;
                        folderFileNames?.TryGetValue(albumKey, out knownFileNames);
                        albumInfo = ScanAlbumFolder(albumFolder, knownFileNames);
                        if (albumInfo != null)
                        {
                            WarnIfUnsupportedFiles(albumFolder, albumInfo);
                        }
                        else if (!string.Equals(albumKey, RootAlbumKey, StringComparison.Ordinal))
                        {
                            // 곡이 아닌 폴더: 한 겹 아래에 곡이 있거나(G6) 읽지 않는 형식만 있는지(G7) 알립니다. 드문 경로라 파일을 다시 셉니다.
                            WarnIfSongFilesAreNested(albumFolder);
                            var probe = new AlbumInfo { AlbumFolderPath = albumFolder };
                            if (TryPopulateAlbumFiles(probe, knownFileNames))
                                WarnIfUnsupportedFiles(albumFolder, probe);
                        }
                        if (hasSignature)
                            _scanCache[albumKey] = (signature, albumInfo);
                        else
                            _scanCache.Remove(albumKey);
                        rescanned++;
                    }
                    RegisterAlbumInfo(albumKey, albumInfo);
                }

                // 사라진 폴더의 결과는 버립니다(같은 이름으로 다시 생기면 새로 읽음).
                if (_scanCache.Count > seenKeys.Count)
                {
                    var stale = new List<string>();
                    foreach (var key in _scanCache.Keys)
                    {
                        if (!seenKeys.Contains(key))
                            stale.Add(key);
                    }
                    for (int i = 0; i < stale.Count; i++)
                        _scanCache.Remove(stale[i]);
                }

                LastScanCounts = (rescanned, reused);
                if (reused > 0)
                    SafeLogMsg($"[AlbumManager] 폴더 {rescanned + reused}개 중 바뀐 {rescanned}개만 다시 읽었습니다(나머지 {reused}개는 이전 결과).");

                foreach (var kvp in previousIdsByKey)
                {
                    if (_albums.TryGetValue(kvp.Key, out var rescannedAlbum))
                        RegisterMusicIDToAlbum(kvp.Value, rescannedAlbum);
                }

                if (!string.IsNullOrEmpty(previousSelectedKey) &&
                    _albums.TryGetValue(previousSelectedKey, out var previousAlbum))
                {
                    SelectAlbum(previousAlbum.AlbumFolderPath);
                }
                else
                {
                    SelectDefaultAlbum();
                }
            }
            catch (Exception ex)
            {
                SafeLogError($"[AlbumManager] 앨범 스캔 오류: {ex.Message}");
                SafeLogError(ex.StackTrace);
            }
        }

        /// <summary>
        /// hwa 폴더 구성의 지문(파일 이름·크기·수정 시각)입니다. 곡 선택 씬에 들어올 때 이 값이 바뀌었으면
        /// 다시 스캔해, 곡을 추가하거나 info.txt·BMS를 고친 뒤 게임을 재시작하지 않아도 되게 합니다(H12).
        /// DirectoryInfo 열거는 파일 정보를 목록 조회 결과에서 바로 채우므로 파일마다 따로 stat하지 않습니다.
        /// </summary>
        public static ulong ComputeFolderSignature(string hwaFolderPath) => ComputeFolderSignature(hwaFolderPath, null);

        /// <summary>
        /// <see cref="ComputeFolderSignature(string)"/>와 같고, <paramref name="perFolderSignatures"/>가 있으면 앨범 키(<see cref="GetAlbumKey"/>, 루트는 ":root")별
        /// 폴더 지문도 채웁니다(P42). 읽다가 오류가 난 폴더는 넣지 않아 다음 스캔에서 늘 다시 읽습니다.
        /// </summary>
        public static ulong ComputeFolderSignature(string hwaFolderPath, Dictionary<string, ulong> perFolderSignatures)
            => ComputeFolderSignature(hwaFolderPath, perFolderSignatures, null);

        /// <summary>
        /// 위와 같고, <paramref name="perFolderFileNames"/>가 있으면 폴더마다 열거한 파일 이름(이름순)도 앨범 키별로 채웁니다(P43).
        /// 곧바로 <see cref="ScanAlbums(string, IReadOnlyDictionary{string, ulong}, IReadOnlyDictionary{string, string[]})"/>에 넘기면 스캔이
        /// 같은 폴더를 다시 열거하지 않습니다(1000곡 측정에서 약 145ms). 지문과 함께 버리고, 나중 스캔에 다시 쓰지 않습니다.
        /// </summary>
        public static ulong ComputeFolderSignature(string hwaFolderPath, Dictionary<string, ulong> perFolderSignatures,
            Dictionary<string, string[]> perFolderFileNames)
        {
            perFolderSignatures?.Clear();
            perFolderFileNames?.Clear();
            ulong hash = FnvOffset;

            try
            {
                var root = new DirectoryInfo(hwaFolderPath);
                if (!root.Exists)
                    return 0;

                ulong rootSignature = ComputeSingleFolderSignature(root, out string[] rootNames, perFolderFileNames != null);
                if (perFolderSignatures != null)
                    perFolderSignatures[RootAlbumKey] = rootSignature;
                if (perFolderFileNames != null)
                    perFolderFileNames[RootAlbumKey] = rootNames;
                MixInt64(ref hash, (long)rootSignature);

                var dirs = new List<DirectoryInfo>();
                foreach (var d in root.EnumerateDirectories())
                {
                    if (!string.Equals(d.Name, FallbackFontCandidates.UserFontFolderName, StringComparison.OrdinalIgnoreCase))
                        dirs.Add(d);
                }
                StableSort.SortInPlace(dirs, CompareDirectoryByName);

                for (int i = 0; i < dirs.Count; i++)
                {
                    var dir = dirs[i];
                    try
                    {
                        ulong folderSignature = ComputeSingleFolderSignature(dir, out string[] names, perFolderFileNames != null);
                        if (perFolderSignatures != null)
                            perFolderSignatures[dir.Name] = folderSignature;
                        if (perFolderFileNames != null)
                            perFolderFileNames[dir.Name] = names;
                        MixInt64(ref hash, (long)folderSignature);
                    }
                    catch (Exception subEx)
                    {
                        // 한 하위 폴더의 권한/잠금 오류 때문에 나머지 폴더의 핫리로드가 멈추지 않게 격리합니다.
                        MixText(ref hash, "err:" + dir.Name + ":" + subEx.GetType().Name);
                    }
                }
                // 0은 "폴더 없음"이라 실제 지문으로 쓰지 않습니다.
                return hash == 0 ? 1UL : hash;
            }
            catch (Exception ex)
            {
                SafeLogWarning($"[AlbumManager] hwa 폴더 지문 계산 실패: {ex.Message}");
                return 0;
            }
        }

        private const ulong FnvOffset = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        private static readonly Comparison<DirectoryInfo> CompareDirectoryByName =
            (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a?.Name, b?.Name);

        private static readonly Comparison<FileInfo> CompareFileByName =
            (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a?.Name, b?.Name);

        /// <summary>폴더 하나의 지문: 폴더 이름과 파일마다 이름·크기·수정 시각(이름순). 하위 폴더는 보지 않습니다(곡 폴더는 한 단계).</summary>
        private static ulong ComputeSingleFolderSignature(DirectoryInfo dir, out string[] fileNames, bool collectNames)
        {
            ulong hash = FnvOffset;
            MixText(ref hash, dir.Name);
            // StableSort.SortInPlace(안정 정렬)를 써서 대소문자만 다른 이름이 있는 폴더에서도 지문 순서가 예전과 같습니다(골든 지문).
            var files = new List<FileInfo>(dir.EnumerateFiles());
            StableSort.SortInPlace(files, CompareFileByName);
            fileNames = collectNames ? new string[files.Count] : null;
            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];
                MixText(ref hash, file.Name);
                MixInt64(ref hash, file.Length);
                MixInt64(ref hash, file.LastWriteTimeUtc.Ticks);
                if (fileNames != null)
                    fileNames[i] = file.Name;
            }
            return hash;
        }

        private static void MixText(ref ulong hash, string text)
        {
            if (text != null)
            {
                foreach (char ch in text)
                {
                    hash ^= ch;
                    hash *= FnvPrime;
                }
            }
            hash ^= '|';
            hash *= FnvPrime;
        }

        private static void MixInt64(ref ulong hash, long value)
        {
            ulong u = (ulong)value;
            for (int i = 0; i < 8; i++)
            {
                hash ^= (byte)(u & 0xFF);
                hash *= FnvPrime;
                u >>= 8;
            }
        }

        /// <summary>
        /// 곡 파일이 없는 곡 폴더 안에서 곡 파일이 든 하위 폴더 이름(이름순 첫 번째)을 찾습니다. 없으면 null(2026-12-12, 128차 감사, 알려진_문제 G6).
        /// zip을 풀 때 폴더가 한 겹 더 생겨 <c>hwa\곡\곡\hwa2.bms</c>가 되면, 모드는 hwa 바로 아래 폴더만 곡으로 읽으므로 그 곡을 아무 말 없이 건너뛰었습니다.
        /// 곡 폴더가 비었을 때만 불리므로(드묾) 평소 스캔 비용은 그대로입니다. <c>tools/check_songs.ps1</c>도 같은 규칙으로 알립니다.
        /// </summary>
        internal static string FindNestedSongFolder(string albumFolderPath)
        {
            try
            {
                var dirs = new List<string>(Directory.GetDirectories(albumFolderPath, "*", SearchOption.TopDirectoryOnly));
                SortByFileName(dirs);
                for (int i = 0; i < dirs.Count; i++)
                {
                    var probe = new AlbumInfo { AlbumFolderPath = dirs[i] };
                    if (TryPopulateAlbumFiles(probe, null) && HasAlbumContent(probe))
                        return Path.GetFileName(dirs[i]);
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[AlbumManager] 곡 폴더 안을 살피지 못했습니다 ({albumFolderPath}): {ex.Message}", ex);
            }
            return null;
        }

        private static void WarnIfSongFilesAreNested(string albumFolder)
        {
            string inner = FindNestedSongFolder(albumFolder);
            if (inner == null)
                return;
            string outer = Path.GetFileName(albumFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _lastNestedSongFolders.Add(outer + Path.DirectorySeparatorChar + inner);
            SafeLogWarning($"[AlbumManager] '{outer}' 폴더에는 곡 파일이 없고 그 안의 '{inner}' 폴더에 있어 이 곡을 읽지 않았습니다. " +
                $"모드는 hwa 바로 아래 폴더만 곡으로 읽습니다. '{inner}' 안의 파일을 '{outer}'로 한 단계 올려 주세요(zip을 풀 때 폴더가 한 겹 더 생긴 경우).");
        }

        private static List<string> EnumerateAlbumFolders(string hwaFolderPath)
        {
            // hwa/fonts는 FontFallback이 읽는 사용자 폰트 폴더입니다. 라이선스 txt 등이 있으면 가짜 곡으로 잡히므로 뺍니다.
            var rawDirs = Directory.GetDirectories(hwaFolderPath, "*", SearchOption.TopDirectoryOnly);
            var albumFolders = new List<string>(rawDirs.Length + 1);
            for (int i = 0; i < rawDirs.Length; i++)
            {
                var dir = rawDirs[i];
                if (!string.Equals(Path.GetFileName(dir), FallbackFontCandidates.UserFontFolderName, StringComparison.OrdinalIgnoreCase))
                    albumFolders.Add(dir);
            }
            albumFolders.Add(hwaFolderPath);
            SafeLogMsg($"[AlbumManager] {albumFolders.Count}개 앨범 폴더 발견");
            return albumFolders;
        }

        /// <summary>마지막 <see cref="ScanAlbums(string, IReadOnlyDictionary{string, ulong})"/>가 이 폴더의 이전 결과를 그대로 썼는지(바뀌지 않은 폴더).</summary>
        internal static bool WasReusedInLastScan(string albumFolderPath)
        {
            if (string.IsNullOrEmpty(albumFolderPath))
                return false;
            return _lastReusedFolders.Contains(albumFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        private static void RegisterAlbumInfo(string albumKey, AlbumInfo albumInfo)
        {
            if (albumInfo == null)
            {
                return;
            }

            _albums[albumKey] = albumInfo;
            AlbumsVersion++;
            ModLog.Verbose($"[AlbumManager] 앨범 등록: {albumKey} ({albumInfo.BmsFiles.Count}개 BMS, {albumInfo.ImageFiles.Count}개 이미지, {albumInfo.BgaFiles.Count}개 BGA, {albumInfo.BgmFiles.Count}개 BGM)");
        }

        /// <summary>
        /// 루트 앨범이 있으면 그것을, 없으면 키 순서상 첫 앨범을 고릅니다. 열거 순서에 기대지 않으려고 정렬합니다.
        /// </summary>
        private static void SelectDefaultAlbum()
        {
            if (_albums.Count == 0)
            {
                return;
            }

            if (_albums.TryGetValue(RootAlbumKey, out var rootAlbum))
            {
                SelectAlbum(rootAlbum.AlbumFolderPath);
                return;
            }

            var sorted = GetAlbumsSortedByKey();
            if (sorted.Count > 0 && sorted[0].Value != null)
            {
                SelectAlbum(sorted[0].Value.AlbumFolderPath);
            }
        }

        /// <summary>
        /// 특정 앨범 폴더 스캔
        /// </summary>
        internal static AlbumInfo ScanAlbumFolder(string albumFolderPath) => ScanAlbumFolder(albumFolderPath, null);

        /// <summary>
        /// 앨범 폴더 하나를 읽습니다. <paramref name="knownFileNames"/>가 있으면 디스크를 열거하지 않고 그 이름들을 이 폴더의 파일로 씁니다(P43,
        /// 지문 계산이 방금 열거한 목록). 경로는 열거할 때와 같은 <c>Path.Combine(폴더, 이름)</c>이라 결과가 같습니다.
        /// </summary>
        internal static AlbumInfo ScanAlbumFolder(string albumFolderPath, string[] knownFileNames)
        {
            try
            {
                string trimmedPath = string.IsNullOrEmpty(albumFolderPath)
                    ? albumFolderPath
                    : albumFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                // 폴더 이름은 info.txt·BMS 제목이 없을 때 곡 제목이 됩니다. macOS에서 압축한 곡은 이름이 자소 분리(NFD)라
                // "ㅎㅏㄴㄱㅡㄹ"처럼 나오므로 info.txt·BMS 헤더와 같이 합쳐 둡니다(127차 감사, 알려진_문제 G5). 경로(키)는 그대로 둡니다.
                var albumInfo = new AlbumInfo
                {
                    AlbumFolderPath = trimmedPath,
                    AlbumName = Helpers.TextFileDecoder.Compose(Path.GetFileName(trimmedPath))
                };

                if (!TryPopulateAlbumFiles(albumInfo, knownFileNames))
                {
                    return null;
                }

                // 열거 순서는 보장되지 않으므로 파일 목록을 이름순으로 정렬해 "첫 번째 파일"이 항상 같게 합니다(H8).
                SortByFileName(albumInfo.BmsFiles);
                SortByFileName(albumInfo.ImageFiles);
                SortByFileName(albumInfo.BgaFiles);
                SortByFileName(albumInfo.BgmFiles);

                if (!string.IsNullOrEmpty(albumInfo.TxtFile))
                {
                    albumInfo.SongInfo = SongInfoParser.ParseTxtFile(albumInfo.TxtFile);
                }

                // info.txt가 없거나 제목이 명시되지·비어 있는 경우, BMS 헤더(#TITLE, #ARTIST) 또는 폴더 이름을 폴백으로 활용(F1)
                if (NeedsTitleFallback(albumInfo.SongInfo))
                {
                    albumInfo.SongInfo = CreateFallbackSongInfo(albumInfo);
                }

                return HasAlbumContent(albumInfo) ? albumInfo : null;
            }
            catch (Exception ex)
            {
                SafeLogError($"[AlbumManager] 앨범 폴더 스캔 오류 ({albumFolderPath}): {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 한 폴더에서 나온 경로들을 <c>OrdinalIgnoreCase</c> 순으로 정렬합니다. 폴더 부분은 모두 같으므로 파일 이름 부분만 비교해도 순서가 같습니다.
        /// 게임의 Mono는 한글이 든 긴 경로의 대소문자 무시 비교가 느려, 키음 wav가 300개인 폴더에서 정렬이 스캔 시간의 절반이었습니다
        /// (2026-12-12, 107차 감사, P45). 이름이 다른 폴더의 경로를 섞어 넣으면 안 됩니다.
        /// </summary>
        internal static void SortByFileName(List<string> filesInOneFolder)
        {
            if (filesInOneFolder.Count < 2)
                return;
            int start = filesInOneFolder[0].LastIndexOfAny(PathSeparators) + 1;
            filesInOneFolder.Sort((a, b) => string.Compare(a, start, b, start, int.MaxValue, StringComparison.OrdinalIgnoreCase));
        }

        private static readonly char[] PathSeparators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

        internal static bool NeedsTitleFallback(SongInfo info)
        {
            return info == null || !info.HasExplicitTitle || string.IsNullOrWhiteSpace(info.Title);
        }

        internal static SongInfo CreateFallbackSongInfo(AlbumInfo albumInfo)
        {
            var info = albumInfo.SongInfo ?? new SongInfo();

            if (albumInfo.BmsFiles.Count > 0)
            {
                try
                {
                    string firstBms = albumInfo.BmsFiles[0];
                    if (File.Exists(firstBms))
                    {
                        var (bmsTitle, bmsArtist) = BmsParser.ExtractHeaderMetadataFromFile(firstBms);
                        if (!string.IsNullOrWhiteSpace(bmsTitle) && NeedsTitleFallback(info))
                            info.Title = bmsTitle;
                        if (!string.IsNullOrWhiteSpace(bmsArtist) && string.IsNullOrWhiteSpace(info.Artist))
                            info.Artist = bmsArtist;
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Verbose($"[AlbumManager] BMS 헤더 메타데이터 추출 생략: {ex.Message}");
                }
            }

            if (NeedsTitleFallback(info) && !string.IsNullOrWhiteSpace(albumInfo.AlbumName))
            {
                info.Title = albumInfo.AlbumName;
            }

            return info;
        }

        private static bool TryPopulateAlbumFiles(AlbumInfo albumInfo, string[] knownFileNames)
        {
            if (knownFileNames != null)
            {
                foreach (var name in knownFileNames)
                {
                    if (!string.IsNullOrEmpty(name))
                        AddAlbumFile(albumInfo, Path.Combine(albumInfo.AlbumFolderPath, name));
                }
                return true;
            }

            try
            {
                foreach (var filePath in Directory.EnumerateFiles(albumInfo.AlbumFolderPath, "*.*", SearchOption.TopDirectoryOnly))
                {
                    AddAlbumFile(albumInfo, filePath);
                }

                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
        }

        private static void AddAlbumFile(AlbumInfo albumInfo, string filePath)
        {
            var ext = Path.GetExtension(filePath);

            if (BmsExtensions.Contains(ext))
            {
                albumInfo.BmsFiles.Add(filePath);
            }
            else if (ImageExtensions.Contains(ext))
            {
                albumInfo.ImageFiles.Add(filePath);
            }
            else if (string.Equals(ext, ".mp4", StringComparison.OrdinalIgnoreCase))
            {
                albumInfo.BgaFiles.Add(filePath);
            }
            else if (AudioExtensions.Contains(ext))
            {
                albumInfo.BgmFiles.Add(filePath);
            }
            else if (string.Equals(ext, ".txt", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(albumInfo.TxtFile) || IsBetterInfoFile(filePath, albumInfo.TxtFile))
                    albumInfo.TxtFile = filePath;
            }
            else if (UnsupportedSongFileKinds.ContainsKey(ext))
            {
                albumInfo.UnsupportedFiles.Add(filePath);
            }
        }

        /// <summary>
        /// 읽지 않는 형식 때문에 템플릿 곡의 것이 나오는 종류마다 "종류 파일이름(권하는 형식)"을 돌려줍니다(129차, G7).
        /// 같은 종류의 읽을 수 있는 파일이 있으면(예: music.ogg와 music.flac) 알리지 않습니다. 종류마다 이름순 첫 파일 하나만 씁니다.
        /// </summary>
        internal static List<string> DescribeUnsupportedFiles(AlbumInfo albumInfo)
        {
            var result = new List<string>();
            if (albumInfo?.UnsupportedFiles == null || albumInfo.UnsupportedFiles.Count == 0)
                return result;

            SortByFileName(albumInfo.UnsupportedFiles);
            var seenKinds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in albumInfo.UnsupportedFiles)
            {
                string kind = UnsupportedSongFileKinds[Path.GetExtension(file)];
                if (!seenKinds.Add(kind) || HasSupportedFileOfKind(albumInfo, kind))
                    continue;
                result.Add($"{kind} {Path.GetFileName(file)}({AdviceFor(kind)})");
            }
            return result;
        }

        private static bool HasSupportedFileOfKind(AlbumInfo albumInfo, string kind)
        {
            switch (kind)
            {
                case ChartKind: return albumInfo.BmsFiles.Count > 0;
                case BgmKind: return ChooseBgmFile(albumInfo.BgmFiles) != null;
                case BgaKind: return albumInfo.BgaFiles.Count > 0;
                default: return albumInfo.ImageFiles.Count > 0;
            }
        }

        private static string AdviceFor(string kind)
        {
            switch (kind)
            {
                case ChartKind: return "BMS(.bms/.bme/.bml)로 변환하세요";
                case BgmKind: return "48kHz .ogg로 변환하세요";
                case BgaKind: return "H.264 .mp4로 변환하세요";
                default: return ".png나 .jpg로 저장하세요";
            }
        }

        private static void WarnIfUnsupportedFiles(string albumFolder, AlbumInfo albumInfo)
        {
            var described = DescribeUnsupportedFiles(albumInfo);
            if (described.Count == 0)
                return;
            string name = Path.GetFileName(albumFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _lastUnsupportedWarnings.Add(name + ": " + string.Join(", ", described.ToArray()));
            SafeLogWarning($"[AlbumManager] '{name}'의 {string.Join(", ", described.ToArray())} — 모드가 읽지 않는 형식이라 " +
                "템플릿 곡의 것이 대신 나옵니다" + (albumInfo.BmsFiles.Count + albumInfo.BgmFiles.Count + albumInfo.BgaFiles.Count + albumInfo.ImageFiles.Count == 0 && string.IsNullOrEmpty(albumInfo.TxtFile)
                    ? "(읽을 수 있는 파일이 하나도 없어 곡 목록에도 나오지 않습니다)." : "."));
        }

        /// <summary>
        /// 곡 정보로 쓸 txt: <c>info.txt</c>가 있으면 그것, 없으면 열거 순서에 기대지 않고 이름순으로 가장 앞선 것(I4).
        /// 예전에는 이름순만 봐서 <c>credits.txt</c>·<c>comment.txt</c> 같은 파일이 <c>info.txt</c>를 가렸습니다(2026-12-12, 106차 감사, G3).
        /// <c>tools/check_songs.ps1</c>의 <c>Select-InfoText</c>와 같은 규칙입니다.
        /// </summary>
        internal static bool IsBetterInfoFile(string candidate, string current)
        {
            bool candidateIsInfo = IsInfoFileName(candidate);
            if (candidateIsInfo != IsInfoFileName(current))
                return candidateIsInfo;
            return string.Compare(candidate, current, StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsInfoFileName(string path) =>
            string.Equals(Path.GetFileName(path), "info.txt", StringComparison.OrdinalIgnoreCase);

        private static bool HasAlbumContent(AlbumInfo albumInfo)
        {
            return albumInfo.BmsFiles.Count > 0 ||
                albumInfo.ImageFiles.Count > 0 ||
                albumInfo.BgaFiles.Count > 0 ||
                albumInfo.BgmFiles.Count > 0 ||
                !string.IsNullOrEmpty(albumInfo.TxtFile);
        }

        /// <summary>
        /// 앨범 폴더 경로에서 앨범 키를 만듭니다. hwa 루트 자신일 때만 <c>"root"</c>를 돌려주고,
        /// <c>hwa/hwa</c>처럼 이름이 <c>hwa</c>인 하위 폴더는 루트와 겹치지 않게 그대로 <c>"hwa"</c>로 둡니다(I4).
        /// </summary>
        internal static string GetAlbumKey(string albumFolderPath, string hwaRootPath = null)
        {
            if (string.IsNullOrEmpty(albumFolderPath))
                return RootAlbumKey;

            string trimmed = albumFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.IsNullOrEmpty(hwaRootPath))
            {
                string trimmedRoot = hwaRootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(trimmed, trimmedRoot, StringComparison.OrdinalIgnoreCase))
                    return RootAlbumKey;
            }

            string albumKey = Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(albumKey))
                return RootAlbumKey;

            // hwaRootPath 없이 호출된 경우에만 예전처럼 폴더 이름 "hwa"를 루트로 봅니다.
            if (string.IsNullOrEmpty(hwaRootPath) && string.Equals(albumKey, "hwa", StringComparison.OrdinalIgnoreCase))
                return RootAlbumKey;

            return albumKey;
        }

        #endregion

        #region 앨범 선택

        /// <summary>
        /// 앨범 폴더 경로로 앨범 선택
        /// </summary>
        public static bool SelectAlbum(string albumFolderPath)
        {
            try
            {
                var album = FindOrScanAlbum(albumFolderPath);
                if (album != null)
                {
                    _currentAlbum = album;
                    SafeLogMsg($"[AlbumManager] 앨범 선택: {album.AlbumName} ({album.AlbumFolderPath})");
                    return true;
                }

                SafeLogWarning($"[AlbumManager] 앨범을 찾을 수 없습니다: {albumFolderPath}");
                return false;
            }
            catch (Exception ex)
            {
                SafeLogError($"[AlbumManager] 앨범 선택 오류: {ex.Message}");
                return false;
            }
        }

        private static AlbumInfo FindOrScanAlbum(string albumFolderPath)
        {
            AlbumInfo album = null;
            foreach (var a in _albums.Values)
            {
                if (string.Equals(a.AlbumFolderPath, albumFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    album = a;
                    break;
                }
            }

            if (album != null)
            {
                return album;
            }

            album = ScanAlbumFolder(albumFolderPath);
            if (album != null)
            {
                _albums[GetAlbumKey(albumFolderPath, _hwaRootPath)] = album;
                AlbumsVersion++;
            }

            return album;
        }

        private static void SafeLogMsg(string message)
        {
            try { MelonLogger.Msg(message); }
            catch { }
        }

        private static void SafeLogWarning(string message)
        {
            try { MelonLogger.Warning(message); }
            catch { }
        }

        private static void SafeLogError(string message)
        {
            try { MelonLogger.Error(message); }
            catch { }
        }

        internal static void ResetForTest()
        {
            _albums.Clear();
            _hwaRootPath = null;
            AlbumsVersion = 0;
            _sortedAlbumsVersion = -1;
            _sortedAlbums.Clear();
            _currentAlbum = null;
            _musicIdToAlbumMap.Clear();
            _musicIdToOriginalTitleMap.Clear();
            _allOriginalTitles.Clear();
            _albumToMusicId.Clear();
            _artistIdToFirstSong.Clear();
        }

        #endregion
    }
}
