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
    public static partial class AlbumManager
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

        private static readonly Comparison<KeyValuePair<string, AlbumInfo>> CompareAlbumByKey =
            (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);

        /// <summary>앨범을 키 이름순(서수, 대소문자 무시)으로. 목록이 바뀌지 않았으면 같은 목록을 돌려줍니다. 바꾸지 말 것.</summary>
        public static IReadOnlyList<KeyValuePair<string, AlbumInfo>> GetAlbumsSortedByKey()
        {
            if (_sortedAlbumsVersion != AlbumsVersion)
            {
                var sorted = new List<KeyValuePair<string, AlbumInfo>>(_albums);
                sorted.Sort(CompareAlbumByKey);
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

        /// <summary>info.txt의 캐릭터(없으면 아티스트) 값을 돌려줍니다. 앨범이 없으면 null.</summary>
        internal static string ResolveArtistKey(AlbumInfo album)
        {
            string artistId = album?.SongInfo?.Character;
            return string.IsNullOrWhiteSpace(artistId) ? album?.SongInfo?.Artist : artistId;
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

                ModLog.SafeInfo($"[AlbumManager] MusicID로 앨범을 찾을 수 없습니다: {musicID}");
                return false;
            }
            catch (Exception ex)
            {
                ModLog.SafeError($"[AlbumManager] MusicID로 앨범 선택 오류: {ex.Message}", ex);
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
    }
}
