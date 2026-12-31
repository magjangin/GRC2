using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Helpers;
using GRC2.Parsers;
using MelonLoader;

namespace GRC2.Core
{
    public static partial class AlbumManager
    {
        #region 폴더 읽기 및 선택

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
                SafeLogError($"[AlbumManager] 앨범 폴더 스캔 오류 ({albumFolderPath}): {ex.Message}", ex);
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
            if (filesInOneFolder == null || filesInOneFolder.Count < 2 || filesInOneFolder[0] == null)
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
                    ModLog.RecordUpdateSignal("[AlbumManager]", ex);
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

        /// <summary>
        /// macOS가 USB(exFAT)·네트워크 폴더에 복사할 때 파일마다 만드는 부속 파일(<c>._이름</c>). 확장자는 진짜와 같고 이름순으로 맨 앞이라,
        /// <c>._hwa2.bms</c>·<c>._cover.png</c>가 진짜 대신 골라져 노트 없는 곡이나 깨진 자켓이 됐습니다(2026-12-27).
        /// </summary>
        internal static bool IsMacSidecarFile(string filePath) =>
            Path.GetFileName(filePath).StartsWith("._", StringComparison.Ordinal);

        private static void AddAlbumFile(AlbumInfo albumInfo, string filePath)
        {
            if (IsMacSidecarFile(filePath))
                return;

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
                if (string.IsNullOrEmpty(file))
                    continue;
                if (!UnsupportedSongFileKinds.TryGetValue(Path.GetExtension(file), out string kind))
                    continue;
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
            string joined = string.Join(", ", described);
            _lastUnsupportedWarnings.Add(name + ": " + joined);
            SafeLogWarning($"[AlbumManager] '{name}'의 {joined} — 모드가 읽지 않는 형식이라 " +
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
                SafeLogError($"[AlbumManager] 앨범 선택 오류: {ex.Message}", ex);
                return false;
            }
        }

        private static AlbumInfo FindOrScanAlbum(string albumFolderPath)
        {
            string normalizedPath = string.IsNullOrEmpty(albumFolderPath)
                ? albumFolderPath
                : albumFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            AlbumInfo album = null;
            foreach (var a in _albums.Values)
            {
                if (string.Equals(a.AlbumFolderPath, normalizedPath, StringComparison.OrdinalIgnoreCase))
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

        /// <summary>
        /// catch에서 쓰는 판: 예외 객체를 <see cref="ModLog"/>에 넘겨, 사라진 게임 멤버(MissingMethodException 등) 같은 업데이트 신호가
        /// compat_report.txt에도 남게 합니다(규칙 3, 153차 감사). 예전에는 <c>ex.Message</c>만 찍어 로그에만 남았습니다.
        /// </summary>
        private static void SafeLogWarning(string message, Exception ex)
        {
            try { ModLog.Warning(message, ex); }
            catch { }
        }

        private static void SafeLogError(string message, Exception ex)
        {
            try { ModLog.Error(message, ex); }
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
