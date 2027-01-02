using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Helpers;
using IntiCreates;

namespace GRC2.Core
{
    using MusicID = soRythmGameMusicDataMap.MusicID;

    public static partial class AlbumManager
    {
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
                bool sameRoot = IsSameHwaRoot(hwaFolderPath);
                if (sameRoot)
                    previousSelectedKey = RememberMusicIds(previousIdsByKey);

                ResetScanState(hwaFolderPath, keepCache: sameRoot);
                ModLog.SafeInfo("[AlbumManager] 앨범 폴더 스캔 시작");
                if (!Directory.Exists(hwaFolderPath))
                {
                    _scanCache.Clear();
                    ModLog.SafeWarning($"[AlbumManager] hwa 폴더가 없습니다: {hwaFolderPath}");
                    return;
                }

                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int rescanned = 0, reused = 0;
                foreach (var albumFolder in EnumerateAlbumFolders(hwaFolderPath))
                {
                    string albumKey = GetAlbumKey(albumFolder, hwaFolderPath);
                    seenKeys.Add(albumKey);
                    ulong? signature = folderSignatures != null && folderSignatures.TryGetValue(albumKey, out ulong known) ? known : (ulong?)null;
                    if (TryReuseFolder(albumFolder, albumKey, signature, out var albumInfo))
                    {
                        reused++;
                    }
                    else
                    {
                        albumInfo = RescanFolder(albumFolder, albumKey, signature, folderFileNames);
                        rescanned++;
                    }
                    RegisterAlbumInfo(albumKey, albumInfo);
                }

                ForgetMissingFolders(seenKeys);
                LastScanCounts = (rescanned, reused);
                if (reused > 0)
                    ModLog.SafeInfo($"[AlbumManager] 폴더 {rescanned + reused}개 중 바뀐 {rescanned}개만 다시 읽었습니다(나머지 {reused}개는 이전 결과).");

                RestoreMusicIds(previousIdsByKey, previousSelectedKey);
            }
            catch (Exception ex)
            {
                ModLog.SafeError($"[AlbumManager] 앨범 스캔 오류: {ex.Message}", ex);
                ModLog.SafeError(ex.StackTrace);
            }
        }

        private static bool IsSameHwaRoot(string hwaFolderPath) =>
            !string.IsNullOrEmpty(_hwaRootPath) &&
            !string.IsNullOrEmpty(hwaFolderPath) &&
            string.Equals(_hwaRootPath, hwaFolderPath, StringComparison.OrdinalIgnoreCase);

        /// <summary>파일 이름·크기·수정 시각이 모두 지난번과 같으면 그 결과를 씁니다. info.txt·BMS 헤더를 다시 읽지 않습니다.</summary>
        private static bool TryReuseFolder(string albumFolder, string albumKey, ulong? signature, out AlbumInfo albumInfo)
        {
            albumInfo = null;
            if (signature == null || !_scanCache.TryGetValue(albumKey, out var cached) || cached.Signature != signature.Value)
                return false;
            albumInfo = cached.Info;
            _lastReusedFolders.Add(PathHelper.TrimTrailingSeparators(albumFolder));
            return true;
        }

        private static AlbumInfo RescanFolder(string albumFolder, string albumKey, ulong? signature, IReadOnlyDictionary<string, string[]> folderFileNames)
        {
            string[] knownFileNames = null;
            folderFileNames?.TryGetValue(albumKey, out knownFileNames);
            var albumInfo = ReadAlbumFolder(albumFolder, albumKey, knownFileNames);
            if (signature != null)
                _scanCache[albumKey] = (signature.Value, albumInfo);
            else
                _scanCache.Remove(albumKey);
            return albumInfo;
        }

        /// <summary>지금 등록된 (앨범 키 -> MusicID)를 <paramref name="idsByKey"/>에 담고, 선택된 앨범의 키(없으면 null)를 돌려줍니다.</summary>
        private static string RememberMusicIds(Dictionary<string, MusicID> idsByKey)
        {
            foreach (var kvp in _musicIdToAlbumMap)
            {
                if (kvp.Value != null && !string.IsNullOrEmpty(kvp.Value.AlbumFolderPath))
                    idsByKey[GetAlbumKey(kvp.Value.AlbumFolderPath, _hwaRootPath)] = kvp.Key;
            }

            return _currentAlbum != null && !string.IsNullOrEmpty(_currentAlbum.AlbumFolderPath)
                ? GetAlbumKey(_currentAlbum.AlbumFolderPath, _hwaRootPath)
                : null;
        }

        private static void RestoreMusicIds(Dictionary<string, MusicID> idsByKey, string selectedKey)
        {
            foreach (var kvp in idsByKey)
            {
                if (_albums.TryGetValue(kvp.Key, out var rescannedAlbum))
                    RegisterMusicIDToAlbum(kvp.Value, rescannedAlbum);
            }

            if (!string.IsNullOrEmpty(selectedKey) && _albums.TryGetValue(selectedKey, out var selectedAlbum))
                SelectAlbum(selectedAlbum.AlbumFolderPath);
            else
                SelectDefaultAlbum();
        }

        private static void ResetScanState(string hwaFolderPath, bool keepCache)
        {
            _albums.Clear();
            AlbumsVersion++;
            _currentAlbum = null;
            _musicIdToAlbumMap.Clear();
            _musicIdToOriginalTitleMap.Clear();
            _artistIdToFirstSong.Clear();
            _allOriginalTitles.Clear();
            _albumToMusicId.Clear();

            _hwaRootPath = hwaFolderPath;
            _lastReusedFolders.Clear();
            _lastNestedSongFolders.Clear();
            _lastUnsupportedWarnings.Clear();
            LastScanCounts = (0, 0);
            if (!keepCache)
                _scanCache.Clear();
        }

        /// <summary>폴더 하나를 읽고, 읽지 못하는 파일이나 잘못 놓인 곡이 있으면 알립니다. 곡이 아니면 null.</summary>
        private static AlbumInfo ReadAlbumFolder(string albumFolder, string albumKey, string[] knownFileNames)
        {
            var albumInfo = ScanAlbumFolder(albumFolder, knownFileNames);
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
            return albumInfo;
        }

        /// <summary>사라진 폴더의 결과는 버립니다(같은 이름으로 다시 생기면 새로 읽음).</summary>
        private static void ForgetMissingFolders(HashSet<string> seenKeys)
        {
            if (_scanCache.Count <= seenKeys.Count)
                return;
            foreach (var key in new List<string>(_scanCache.Keys))
            {
                if (!seenKeys.Contains(key))
                    _scanCache.Remove(key);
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
                RecordFolderSignature(RootAlbumKey, rootSignature, rootNames, perFolderSignatures, perFolderFileNames);
                MixInt64(ref hash, (long)rootSignature);

                var dirs = new List<DirectoryInfo>();
                foreach (var d in root.EnumerateDirectories())
                {
                    if (ShouldIncludeAlbumDirectory(d.Name))
                        dirs.Add(d);
                }
                StableSort.SortInPlace(dirs, CompareDirectoryByName);

                for (int i = 0; i < dirs.Count; i++)
                {
                    var dir = dirs[i];
                    try
                    {
                        ulong folderSignature = ComputeSingleFolderSignature(dir, out string[] names, perFolderFileNames != null);
                        RecordFolderSignature(dir.Name, folderSignature, names, perFolderSignatures, perFolderFileNames);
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
                ModLog.SafeWarning($"[AlbumManager] hwa 폴더 지문 계산 실패: {ex.Message}", ex);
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
                    if (PathHelper.IsMacSidecarFile(dirs[i]))
                        continue;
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
            string outer = Path.GetFileName(PathHelper.TrimTrailingSeparators(albumFolder));
            _lastNestedSongFolders.Add(outer + Path.DirectorySeparatorChar + inner);
            ModLog.SafeWarning($"[AlbumManager] '{outer}' 폴더에는 곡 파일이 없고 그 안의 '{inner}' 폴더에 있어 이 곡을 읽지 않았습니다. " +
                $"모드는 hwa 바로 아래 폴더만 곡으로 읽습니다. '{inner}' 안의 파일을 '{outer}'로 한 단계 올려 주세요(zip을 풀 때 폴더가 한 겹 더 생긴 경우).");
        }

        internal static bool ShouldIncludeAlbumDirectory(string dirName) =>
            !PathHelper.IsMacSidecarFile(dirName) &&
            !string.Equals(dirName, FallbackFontCandidates.UserFontFolderName, StringComparison.OrdinalIgnoreCase);

        private static void RecordFolderSignature(
            string key,
            ulong signature,
            string[] fileNames,
            Dictionary<string, ulong> perFolderSignatures,
            Dictionary<string, string[]> perFolderFileNames)
        {
            if (perFolderSignatures != null)
                perFolderSignatures[key] = signature;
            if (perFolderFileNames != null)
                perFolderFileNames[key] = fileNames;
        }

        private static List<string> EnumerateAlbumFolders(string hwaFolderPath)
        {
            // hwa/fonts는 FontFallback이 읽는 사용자 폰트 폴더입니다. 라이선스 txt 등이 있으면 가짜 곡으로 잡히므로 뺍니다.
            var rawDirs = Directory.GetDirectories(hwaFolderPath, "*", SearchOption.TopDirectoryOnly);
            var albumFolders = new List<string>(rawDirs.Length + 1);
            for (int i = 0; i < rawDirs.Length; i++)
            {
                var dir = rawDirs[i];
                if (ShouldIncludeAlbumDirectory(Path.GetFileName(dir)))
                    albumFolders.Add(dir);
            }
            albumFolders.Add(hwaFolderPath);
            ModLog.SafeInfo($"[AlbumManager] {albumFolders.Count}개 앨범 폴더 발견");
            return albumFolders;
        }

        /// <summary>마지막 <see cref="ScanAlbums(string, IReadOnlyDictionary{string, ulong})"/>가 이 폴더의 이전 결과를 그대로 썼는지(바뀌지 않은 폴더).</summary>
        internal static bool WasReusedInLastScan(string albumFolderPath)
        {
            if (string.IsNullOrEmpty(albumFolderPath))
                return false;
            return _lastReusedFolders.Contains(PathHelper.TrimTrailingSeparators(albumFolderPath));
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

        #endregion
    }
}
