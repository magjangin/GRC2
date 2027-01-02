using System;
using System.Collections.Generic;
using System.Globalization;
using GRC2.Core;
using GRC2.Helpers;
using GRC2.Parsers;
using HarmonyLib;
using IntiCreates;
using IntiCreates.RythmGame;
using MelonLoader;

namespace GRC2.Harmony
{
    using MusicSelectData = cMusicSelectScrollViewDataGetter.MusicSelectData;
    using MusicID = soRythmGameMusicDataMap.MusicID;

    /// <summary>
    /// 원본 곡 목록이 다시 만들어진 직후 커스텀 곡을 추가합니다.
    /// 필터/정렬보다 앞에서 실행되므로 커스텀 곡도 원본과 같은 목록 규칙을 따릅니다.
    /// </summary>
    public static class MusicScrollViewHooks
    {
        private static readonly LazyFieldRef<cMusicSelectScrollView, List<MusicSelectScrollItemData>> CellListRef =
            new LazyFieldRef<cMusicSelectScrollView, List<MusicSelectScrollItemData>>("mCellHaviableMusicDataList");

        // 커스텀 MusicID 범위·배정은 CustomMusicIdRegistry가 정합니다(54~7999, 예약 값 제외, 폴더별 고정 ID).

        private static readonly Dictionary<MusicID, TemplateSong> TemplateSongs =
            new Dictionary<MusicID, TemplateSong>();

        [HarmonyPatch(typeof(cMusicSelectScrollView), "initializeMusicDataByDefault")]
        private static class InitializeMusicDataByDefaultPatch
        {
            [HarmonyPostfix]
            private static void Postfix(cMusicSelectScrollView __instance)
            {
                InitializeMusicDataByDefaultPostfix(__instance);
            }
        }

        private static void InitializeMusicDataByDefaultPostfix(cMusicSelectScrollView __instance)
        {
            try
            {
                if (__instance == null || !CellListRef.IsAvailable || CustomAssetManager.IsSceneWhereInjectionDisallowed())
                    return;

                var cellList = CellListRef[__instance];
                if (cellList == null || cellList.Count == 0)
                    return;

                // 이 시점의 목록에는 원본 곡만 있으므로 정렬/필터 상태에 흔들리지 않는 매핑이 됩니다.
                RegisterArtistFirstSongs(cellList);
                TemplateSongs.Clear();
                InjectCustomMusic(cellList);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[MusicScrollViewHooks] 커스텀 곡 목록 주입 오류: {ex.Message}", ex);
            }
        }

        // 예전의 "원본 MusicID가 커스텀 범위와 겹치면 경고"는 필요 없어졌습니다. 시작 번호를 원본 곡 다음 값으로 계산하고
        // 이름 붙은 enum 값은 배정하지 않기 때문입니다(CustomMusicIdRegistry).
        private static bool IsCustomMusicId(MusicID musicId) => CustomMusicIdRegistry.IsCustomRange(musicId);

        private static void RegisterArtistFirstSongs(List<MusicSelectScrollItemData> cellList)
        {
            var seenArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (MusicSelectScrollItemData item in cellList)
            {
                // 재진입 때는 이전에 주입한 커스텀 항목이 목록 끝에 남아 있습니다. 그것을 원본 첫 곡으로 등록하면 안 됩니다.
                if (item == null || IsCustomMusicId(item.mMusicSelectData.musicID))
                    continue;

                MusicSelectData musicData = item.mMusicSelectData;
                string artistKey = musicData.artistID.ToString();
                string title = musicData.songTitle;

                if (string.IsNullOrWhiteSpace(artistKey) ||
                    string.IsNullOrWhiteSpace(title) ||
                    !seenArtists.Add(artistKey))
                {
                    continue;
                }

                AlbumManager.RegisterArtistFirstSong(artistKey, musicData.musicID, title);
            }
        }

        private static void InjectCustomMusic(List<MusicSelectScrollItemData> cellList)
        {
            var albums = AlbumManager.GetAllAlbums();
            if (albums == null || albums.Count == 0)
                return;

            if (cellList[0] == null)
                return;

            // initializeMusicDataByDefault의 postfix인 이 메서드는 씬 진입 한 번에 여러 번
            // 호출될 수 있습니다(직접 initialize()에서 한 번, requestSortAndFilter ->
            // doFilterMusicList에서 또 한 번 등). 원본이 매번 mCellHaviableMusicDataList를
            // 새로 Clear()하지 않는 경우에도 중복 주입되지 않도록, 이전에 주입된 커스텀
            // 항목이 남아있다면 먼저 제거하고 다시 주입합니다. 중복 항목이 하나라도 있으면
            // 뒤쪽 곡의 스크롤 위치 계산(getNeedsScrollCountUntilID)이 어긋나 엉뚱한 곡이
            // 선택된 채로 화면에 표시됩니다.
            RemoveInjectedItems(cellList);
            if (cellList.Count == 0 || cellList[0] == null)
                return;

            MusicSelectData templateData = cellList[0].mMusicSelectData;

            // 메모리에서 앨범 키마다 ID를 배정합니다(외부 맵 파일 없음). 한 실행 안에서는 이미 받은 ID가 유지됩니다.
            // 이 postfix는 씬 진입 한 번에 4번쯤 불리므로, 앨범 목록이 그대로면 직전 배정 결과를 씁니다(P18).
            var ids = GetOrAllocateIds(albums);
            if (ids.Assigned.Count > 0 && _lastMaxAssignedId >= 0)
                CustomMusicIdRegistry.EnsureSaveSlots(_lastMaxAssignedId);

            int injectedCount = InjectSortedAlbums(cellList, templateData, ids);

            // 곡 선택 씬 한 번에 이 postfix가 4번쯤 불리므로 결과가 달라질 때만 남깁니다.
            ModLog.InfoOnChange("MusicScrollViewHooks.inject",
                $"[MusicScrollViewHooks] 커스텀 곡 주입 완료: {injectedCount}개 (총 {cellList.Count}개)");
        }

        private static int InjectSortedAlbums(
            List<MusicSelectScrollItemData> cellList,
            MusicSelectData templateData,
            CustomMusicIdAllocator.Result ids)
        {
            var saveDirector = SingletonMonoBehaviour<sSaveDataDirector>.Instance;
            var saveData = saveDirector != null ? saveDirector.getCurrentActiveGameData()?.playerMusicData : null;

            int injectedCount = 0;
            foreach (var pair in AlbumManager.GetAlbumsSortedByKey())
            {
                if (!ids.Assigned.TryGetValue(pair.Key, out int customIdValue))
                    continue;

                var savedSlot = saveData != null && customIdValue >= 0 && customIdValue < saveData.Length
                    ? saveData[customIdValue]
                    : null;

                if (TryCreateCustomItem(templateData, pair.Value, customIdValue, cellList.Count, savedSlot, out var newItem))
                {
                    cellList.Add(newItem);
                    injectedCount++;
                }
            }

            return injectedCount;
        }

        private static void RemoveInjectedItems(List<MusicSelectScrollItemData> cellList)
        {
            int writeIdx = 0;
            for (int readIdx = 0; readIdx < cellList.Count; readIdx++)
            {
                var item = cellList[readIdx];
                if (item == null || !IsCustomMusicId(item.mMusicSelectData.musicID))
                    cellList[writeIdx++] = item;
            }
            if (writeIdx < cellList.Count)
                cellList.RemoveRange(writeIdx, cellList.Count - writeIdx);
        }

        private static int _lastAllocatedAlbumsVersion = -1;
        private static CustomMusicIdAllocator.Result _lastAllocation;
        private static int _lastMaxAssignedId;

        private static CustomMusicIdAllocator.Result GetOrAllocateIds(IReadOnlyDictionary<string, AlbumInfo> albums)
        {
            int version = AlbumManager.AlbumsVersion;
            if (_lastAllocation == null || _lastAllocatedAlbumsVersion != version)
            {
                _lastAllocation = CustomMusicIdRegistry.Allocate(albums.Keys);
                _lastAllocatedAlbumsVersion = version;
                int maxId = -1;
                foreach (int id in _lastAllocation.Assigned.Values)
                {
                    if (id > maxId)
                        maxId = id;
                }
                _lastMaxAssignedId = maxId;
            }
            return _lastAllocation;
        }

        private static bool TryCreateCustomItem(
            MusicSelectData templateData,
            AlbumInfo album,
            int customIdValue,
            int newIndex,
            sSaveDataDirector.PlayerMusicPlayData savedSlot,
            out MusicSelectScrollItemData newItem)
        {
            newItem = null;
            if (album == null)
                return false;

            // MusicSelectData는 struct이므로 대입만으로 템플릿 복사가 됩니다.
            MusicSelectData musicData = templateData;

            string title = album.SongInfo?.Title ?? album.AlbumName ?? "커스텀 곡";
            var customMusicId = (MusicID)customIdValue;

            musicData.musicID = customMusicId;
            ApplyTitleFields(ref musicData, title);
            ApplyDifficultyLevels(ref musicData, album);
            ApplyAlbumMetadata(ref musicData, album, customIdValue);
            ApplyPerSongProgress(ref musicData, savedSlot);

            newItem = new MusicSelectScrollItemData(newIndex, musicData);

            AlbumManager.RegisterMusicIDToAlbum(customMusicId, album);
            RegisterTemplateSong(templateData, album, customMusicId);
            return true;
        }

        internal static bool TryGetTemplateSong(
            MusicID customMusicId,
            out MusicID? templateMusicId,
            out string templateTitle)
        {
            templateMusicId = null;
            templateTitle = null;

            if (!TemplateSongs.TryGetValue(customMusicId, out TemplateSong song))
            {
                return false;
            }

            templateMusicId = song.MusicId;
            templateTitle = song.Title;
            return true;
        }

        private static void RegisterTemplateSong(
            MusicSelectData templateData,
            AlbumInfo album,
            MusicID customMusicId)
        {
            MusicID templateMusicId = templateData.musicID;
            string templateTitle = templateData.songTitle;

            string artistId = AlbumManager.ResolveArtistKey(album);

            var artistSong = AlbumManager.GetArtistFirstSong(artistId);
            if (artistSong != null)
            {
                templateMusicId = artistSong.Value.musicId;
                templateTitle = artistSong.Value.title;
            }

            RememberTemplateSong(customMusicId, templateMusicId, templateTitle);
        }

        private static void ApplyTitleFields(ref MusicSelectData data, string title)
        {
            data.songTitle = title;
            data.songTitleForSort = title;
            // 루비는 일본어 제목의 읽기 표기용이며 목록에서 제목 위에 작게 노출됩니다.
            // 커스텀 곡에는 별도 읽기 표기를 사용하지 않으므로 표시용은 비워 두고,
            // 일본어 로케일 곡명 정렬(SortMethod.MusicName)이 사용하는 songTitleRubyDirect에는 제목을 넣습니다.
            data.songTitleRuby = string.Empty;
            data.songTitleRubyDirect = title;
        }

        private static void ApplyDifficultyLevels(ref MusicSelectData data, AlbumInfo album)
        {
            int length = Math.Max(data.musicLVArray?.Length ?? SongInfo.DifficultyKeys.Length, SongInfo.DifficultyKeys.Length);
            var levels = new int[length];

            for (int i = 0; i < SongInfo.DifficultyKeys.Length; i++)
            {
                if (album.SongInfo?.DifficultyNumbers != null &&
                    album.SongInfo.DifficultyNumbers.TryGetValue(SongInfo.DifficultyKeys[i], out int level))
                {
                    levels[i] = level;
                }
            }

            data.musicLVArray = levels;
        }

        private static void ApplyAlbumMetadata(ref MusicSelectData data, AlbumInfo album, int customIdValue)
        {
            data.isFull = false;
            data.isCurrentLock = false;
            data.isNeedDispNew = false;
            data.haveMV = album.BgaFiles != null && album.BgaFiles.Count > 0;
            data.defaultSortPrio = 10000f + customIdValue;
            data.sorceTitle = soRythmGameMusicDataMap.SorceTitleID.OTHER;

            string character = album.SongInfo?.Character;
            if (string.IsNullOrWhiteSpace(character))
                return;

            // 알려지지 않은 캐릭터는 안정적인 템플릿 값을 유지합니다.
            if (TryResolveCharacter(character, out PCD.MainCharactor artist))
            {
                data.artistID = artist;
            }
            else if (WarnedCharacters.Add(album.AlbumFolderPath + "\n" + character))
            {
                // 곡 목록 postfix는 씬마다 여러 번 돌므로 앨범·값마다 한 번만 알립니다(R20).
                MelonLogger.Warning($"[MusicScrollViewHooks] '{album.AlbumName}'의 캐릭터 '{character}'을(를) 알 수 없어 템플릿 곡의 캐릭터를 씁니다. " +
                    "쓸 수 있는 값: Morpho(르호·모르포·モルフォ), Roro(로로·ロロ), Luxair(룩시아·ルクシア)");
            }
        }

        private static readonly HashSet<string> WarnedCharacters = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// info.txt 캐릭터 값을 게임 캐릭터로 바꿉니다. <c>Enum.TryParse</c>는 "7" 같은 숫자도 받아 게임에 없는 캐릭터 번호를
        /// 만들므로(R20), 숫자와 범위 밖 값(Num/Invalid 포함)은 거부합니다. 범위 끝은 런타임에 이름으로 읽습니다.
        /// </summary>
        private static bool TryResolveCharacter(string character, out PCD.MainCharactor artist)
        {
            artist = default(PCD.MainCharactor);
            string normalized = CharacterNames.Normalize(character);
            if (string.IsNullOrWhiteSpace(normalized) || CharacterNames.IsNumericToken(normalized))
                return false;
            if (!Enum.TryParse(normalized, ignoreCase: true, result: out artist))
                return false;

            int count = GameCompatibility.RuntimeEnumValueOr(typeof(PCD.MainCharactor), "Num", 3);
            int value = Convert.ToInt32(artist, CultureInfo.InvariantCulture);
            return value >= 0 && value < count;
        }

        /// <summary>
        /// 세이브 슬롯(<c>playerMusicData[customIdValue]</c>)이 있으면 그 하이스코어·클리어 뱃지 배열을 연결하고,
        /// 없으면 빈 배열로 초기화합니다. 예전에는 무조건 빈 배열을 넣어 BlockSave=0으로 저장한 기록이
        /// 곡 선택 목록에는 표시되지 않았습니다.
        /// </summary>
        private static void ApplyPerSongProgress(ref MusicSelectData data, sSaveDataDirector.PlayerMusicPlayData savedSlot)
        {
            int len = SongInfo.DifficultyKeys.Length;
            data.highScoreArray = savedSlot?.highScoreArray != null && savedSlot.highScoreArray.Length >= len
                ? savedSlot.highScoreArray
                : new int[data.highScoreArray?.Length ?? len];
            data.clearBadgeArray = savedSlot?.playFlagArray != null && savedSlot.playFlagArray.Length >= len
                ? savedSlot.playFlagArray
                : new ResultClearBadge[data.clearBadgeArray?.Length ?? len];
        }

        /// <summary>커스텀 곡이 자리를 빌린 원본 곡을 기억합니다.</summary>
        internal static void RememberTemplateSong(MusicID customMusicId, MusicID templateMusicId, string templateTitle)
        {
            TemplateSongs[customMusicId] = new TemplateSong
            {
                MusicId = templateMusicId,
                Title = templateTitle
            };
            if (!string.IsNullOrWhiteSpace(templateTitle))
                AlbumManager.RegisterOriginalTitle(templateMusicId, templateTitle);
        }

        internal static void ResetForTest()
        {
            TemplateSongs.Clear();
            _lastAllocatedAlbumsVersion = -1;
            _lastAllocation = null;
            _lastMaxAssignedId = 0;
            WarnedCharacters.Clear();
        }

        private sealed class TemplateSong
        {
            public MusicID MusicId;
            public string Title;
        }
    }
}
