using System;
using System.Collections.Generic;
using System.IO;
using GRC2.Helpers;
using GRC2.Harmony;
using GRC2.Injectors;
using GRC2.Parsers;
using MelonLoader;

namespace GRC2.Core
{
    public partial class SceneDetector
    {
        #region 곡 정보 / 아트워크 / BMS 스캔

        /// <summary>
        /// 시작할 때는 현재 선택 앨범의 BMS만 파싱합니다. 다른 곡은 플레이 씬에 들어갈 때
        /// <see cref="ReloadCurrentAlbumAssets"/>가 처음 한 번 파싱해 캐시합니다.
        /// 예전에는 모든 앨범의 BMS를 시작할 때 파싱하고 곡마다 요약을 찍어, 곡 수에 비례해 시작이 느려지고
        /// 쓰지 않는 노트까지 메모리에 들고 있었습니다(곡 상한을 늘리면서 병목이 됨).
        /// </summary>
        private void ScanAndParseBmsFiles()
        {
            try
            {
                var albums = AlbumManager.GetAllAlbums();
                if (albums == null || albums.Count == 0)
                {
                    MelonLogger.Msg("[SceneDetector] 앨범 정보가 없습니다. (BMS 스캔 스킵)");
                    return;
                }

                int albumsWithBms = 0;
                int totalBmsFiles = 0;
                foreach (var album in albums.Values)
                {
                    int bmsCount = album?.BmsFiles?.Count ?? 0;
                    if (bmsCount > 0)
                    {
                        albumsWithBms++;
                        totalBmsFiles += bmsCount;
                    }
                }
                MelonLogger.Msg($"[SceneDetector] BMS 파일 {totalBmsFiles}개(앨범 {albumsWithBms}개) 발견 - 현재 곡만 지금 파싱하고 나머지는 플레이할 때 파싱합니다.");

                ClearBmsCache();

                var currentBmsFile = AlbumManager.GetCurrentBmsFile();
                if (string.IsNullOrEmpty(currentBmsFile))
                {
                    ParsedBmsNotes = new List<BmsNote>();
                    _lastParsedBmsFile = null;
                    MelonLogger.Msg("[SceneDetector] 현재 선택된 앨범에 BMS 파일이 없습니다.");
                    return;
                }

                var currentNotes = BmsParser.ParseBmsFile(currentBmsFile, printSummary: false) ?? new List<BmsNote>();
                CacheBms(currentBmsFile, currentNotes, PathHelper.GetLastWriteTimeUtcOrMin(currentBmsFile));
                ParsedBmsNotes = currentNotes;
                _lastParsedBmsFile = currentBmsFile;
                ModLog.Verbose($"[SceneDetector] 현재 선택 BMS 노트 로드 완료: {Path.GetFileName(currentBmsFile)} / {ParsedBmsNotes.Count}개");
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "BMS 파일 스캔/파싱 오류");
            }
        }

        private void ReloadCurrentAlbumAssets()
        {
            try
            {
                var currentSongInfo = AlbumManager.GetCurrentSongInfo();
                if (currentSongInfo != null)
                {
                    SongInfo = currentSongInfo;
                }

                var currentBmsFile = AlbumManager.GetCurrentBmsFile();
                if (string.IsNullOrEmpty(currentBmsFile))
                {
                    // 현재 앨범에 BMS가 없으면 이전 앨범의 차트가 남지 않도록 빈 목록을 넘깁니다(C2).
                    // 빈 목록이면 주입이 건너뛰어져 원본 차트가 나옵니다.
                    ParsedBmsNotes = new List<BmsNote>();
                    _lastParsedBmsFile = null;
                    NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
                    MelonLogger.Msg("[SceneDetector] 현재 앨범에 BMS가 없어 노트 주입 목록을 비웠습니다.");
                }
                else if (!string.Equals(_lastParsedBmsFile, currentBmsFile, StringComparison.OrdinalIgnoreCase) ||
                         ParsedBmsNotes == null || ParsedBmsNotes.Count == 0 ||
                         IsBmsCacheStale(currentBmsFile))
                {
                    ModLog.Verbose($"[SceneDetector] BMS 노트 준비: {Path.GetFileName(currentBmsFile)}");
                    var notes = GetOrParseBms(currentBmsFile);

                    ParsedBmsNotes = notes;
                    _lastParsedBmsFile = currentBmsFile;

                    // 노트가 0개여도 넘깁니다. 예전에는 0개면 넘기지 않아 이전 앨범의 차트가 남았습니다(C2).
                    NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
                    ModLog.Verbose($"[SceneDetector] BMS 노트 업데이트 완료: {ParsedBmsNotes.Count}개 노트");
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "앨범 에셋 다시 로드 오류");
            }
        }

        /// <summary>BMS 파일 → 파싱했을 때의 수정 시각. 차트를 고친 뒤 재시작 없이 다음 플레이에 반영하려고 둡니다(H12).</summary>
        private static readonly Dictionary<string, DateTime> _bmsParsedWriteTimeUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static bool IsBmsCacheStale(string file)
        {
            return !_bmsParsedWriteTimeUtc.TryGetValue(file, out var parsedAt) || parsedAt != PathHelper.GetLastWriteTimeUtcOrMin(file);
        }

        /// <summary>캐시가 있고 파일이 그대로면 캐시를, 아니면 새로 파싱합니다.</summary>
        private static List<BmsNote> GetOrParseBms(string file)
        {
            if (ParsedBmsNotesByFile.TryGetValue(file, out var cached) && !IsBmsCacheStale(file))
            {
                _bmsRecent.Touch(file);
                return cached;
            }

            var writeTime = PathHelper.GetLastWriteTimeUtcOrMin(file);
            var notes = BmsParser.ParseBmsFile(file) ?? new List<BmsNote>();
            CacheBms(file, notes, writeTime);
            return notes;
        }

        /// <summary>마지막 앨범 스캔 때의 hwa 지문. 곡 선택 씬에 들어올 때 비교합니다.</summary>
        private ulong _albumSignature;

        /// <summary>
        /// hwa 폴더가 바뀌었으면 앨범을 다시 스캔합니다. 곡 목록 주입(initializeMusicDataByDefault)은 씬 로드 뒤에
        /// 돌므로 여기서 다시 읽으면 바로 그 목록에 반영됩니다. MusicID는 폴더별로 고정돼 있어 기존 곡의 기록이 옮겨 가지 않습니다(C4).
        /// </summary>
        private void RescanAlbumsIfChanged()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var folderSignatures = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var folderFileNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            ulong signature = AlbumManager.ComputeFolderSignature(_hwaFolderPath, folderSignatures, folderFileNames);
            if (signature == 0)
            {
                // 폴더가 실행 중 삭제된 경우에만 빈 상태로 재스캔해 잔존 앨범을 비웁니다.
                if (Directory.Exists(_hwaFolderPath) || AlbumManager.GetAllAlbums().Count == 0)
                {
                    ModLog.Verbose($"[SceneDetector] hwa 변경 없음 (확인 {sw.ElapsedMilliseconds}ms)");
                    return;
                }
            }
            else if (signature == _albumSignature)
            {
                ModLog.Verbose($"[SceneDetector] hwa 변경 없음 (확인 {sw.ElapsedMilliseconds}ms)");
                return;
            }

            AlbumManager.ScanAlbums(_hwaFolderPath, folderSignatures, folderFileNames);
            _albumSignature = signature;
            // 바뀌지 않은 폴더의 BMS 파싱 결과는 남깁니다(P42). 예전에는 곡 하나만 추가해도 모든 캐시를 비워 지금 곡을 다시 파싱했습니다.
            PruneBmsCacheToReusedFolders();
            ParsedBmsNotes = new List<BmsNote>();
            _lastParsedBmsFile = null;
            NoteArrayHooks.UpdateBmsNotes(ParsedBmsNotes);
            SongInfo = AlbumManager.GetCurrentSongInfo() ?? new SongInfo();
            if (AlbumManager.GetAllAlbums().Count == 0)
            {
                CustomAssetManager.SetCustomChartSelected(false);
                TextPatch.EnableTextReplacement(false);
            }
            MelonLogger.Msg($"[SceneDetector] hwa 폴더 변경 감지 - 앨범 다시 스캔: {AlbumManager.GetAllAlbums().Count}개 ({sw.ElapsedMilliseconds}ms)");
        }

        private void LoadCustomArtwork()
        {
            try
            {
                ModLog.Verbose("[SceneDetector] 커스텀 아트워크 파일 스캔 시작");

                var imageFile = AlbumManager.GetCurrentImageFile();
                if (!string.IsNullOrEmpty(imageFile))
                {
                    ModLog.Verbose($"[SceneDetector] 커스텀 아트워크 파일 발견: {Path.GetFileName(imageFile)}");
                    CustomAssetManager.LoadCustomArtwork(imageFile);
                }
                else
                {
                    ModLog.Verbose("[SceneDetector] 현재 선택된 앨범에 커스텀 아트워크 이미지 파일이 없습니다.");
                }

            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "커스텀 아트워크 로드 오류");
            }
        }

        #endregion

        #region 씬 라우팅

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            MelonLogger.Msg($"[SceneDetector] 씬 로드: {sceneName} (BuildIndex: {buildIndex})");
            SafeNotifyTextPatchSceneLoaded(sceneName);
            if (SmokeTest.Enabled) SmokeTest.OnSceneLoaded(sceneName);

            if (!_isInitialized)
            {
                MelonLogger.Warning("[SceneDetector] 아직 초기화되지 않았습니다.");
                return;
            }

            // 게임 폰트에 없는 글자(간체 한자 등)를 시스템 폰트로 그리게 TMP 전역 fallback을 붙입니다.
            // 처음 한 번만 폰트를 만들고, 이후에는 목록에 붙어 있는지만 확인합니다.
            FontFallback.EnsureInstalled(_gameFolder);

            // 설정 파일을 여기서 다시 읽어 이번 플레이부터 반영합니다. 씬 로드는 곡이 진행 중이
            // 아닌 게 확실한 경계이고 createAllNote보다 확실히 먼저이므로, AutoPlay/판정조작처럼
            // 곡 시작 시점에 확정되는 값도 한 판 늦지 않고 제때 적용됩니다. 리트라이도 실제
            // 씬 전환(gui_requestRetry -> changeNextScene)이라 여기로 들어옵니다.
            if (sceneName != ResultSceneName)
            {
                CustomKeySettings.Reload();
            }

            if (sceneName != GameSceneNames.FairyMode &&
                sceneName != GameSceneNames.PlayMovie &&
                sceneName != GameSceneNames.RenderCutin)
            {
                SafeClearJudgmentBarReferences();
                SafeClearNoteSpeedCache();
            }

            try
            {
                RouteSceneLoaded(sceneName);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", "씬 처리 중 오류");
            }
        }

        private void RouteSceneLoaded(string sceneName)
        {
            if (sceneName == GameSceneNames.FairyMode)
            {
                RouteFairyModeScene(sceneName);
                return;
            }

            if (sceneName == GameSceneNames.PlayMovie)
            {
                RoutePlayMovieScene(sceneName);
                return;
            }

            if (sceneName == GameSceneNames.RenderCutin)
            {
                RouteRenderCutinScene();
                return;
            }

            if (sceneName == ResultSceneName)
            {
                MelonLogger.Msg($"[SceneDetector] 결과 씬 감지: {sceneName} - BGM 주입 중지");
                StopInjectionAndResetPlayScene();
                return;
            }

            if (GameSceneNames.IsMusicSelect(sceneName))
            {
                RouteMusicSelectScene(sceneName);
                return;
            }

            if (GameSceneNames.IsInjectionDisallowed(sceneName))
            {
                RouteDisallowedScene(sceneName);
                return;
            }

            RouteDefaultScene(sceneName);
        }

        private void RouteFairyModeScene(string sceneName)
        {
            GameHud.Reset();
            HandlePlayScene(sceneName);
            BgmBgaInjector.StartInjection(isPlayScene: true);
            BgmGameEndMonitor.AdjustMusicDataOnSceneLoad();
        }

        private void RoutePlayMovieScene(string sceneName)
        {
            // PlayMovieScene은 플레이 중 BGA(부가 로드)와 MoviePlayer_MovieSelect의 단독 MV 재생 양쪽에서 씁니다.
            // 플레이 씬 상태가 이미 켜져 있을 때만(FairyMode 동반 로드) 커스텀 주입을 유지합니다.
            if (BgmBgaInjector.IsPlayScene())
            {
                HandlePlayScene(sceneName);
                BgmBgaInjector.StartInjection(isPlayScene: true);
                BgmGameEndMonitor.AdjustMusicDataOnSceneLoad();
            }
            else
            {
                ModLog.Verbose("[SceneDetector] 단독 PlayMovieScene 감지 (무비 플레이어) - 커스텀 주입 건너뜀");
            }
        }

        private void RouteRenderCutinScene()
        {
            ModLog.Verbose("[SceneDetector] RenderCutinScene 로드 처리 시작 (플레이 씬 로딩)");
            CustomBgmPlayer.Cleanup();
            ModLog.Verbose("[SceneDetector] ✅ 로딩 씬 진입 - 커스텀 프리뷰 BGM 중지");
            BgmBgaInjector.StartInjection(isPlayScene: true);
            InjectCurrentAlbumIfCustomSelected();
        }

        private void RouteMusicSelectScene(string sceneName)
        {
            // 실제 씬 파일명은 "MusicSelectScene_Hasegawa"처럼 접미사가 붙어있어
            // 정확히 일치하는 이름("MusicSelectScene")만 확인하면 이 분기가 절대
            // 실행되지 않습니다. 그 결과 플레이 씬에서 일시정지 메뉴로 곡 선택
            // 화면으로 돌아와도 _isPlayScene이 꺼지지 않아, 방금 플레이하던 곡의
            // 제목/아트워크 강제 치환이 곡 선택 화면에서도 계속 적용됩니다.
            MelonLogger.Msg($"[SceneDetector] 곡 선택 씬 감지: {sceneName} - 플레이 씬 상태 해제");
            StopInjectionAndResetPlayScene();
            SafeResetAudioClipSelection();
            RescanAlbumsIfChanged();
            FontFallback.LogCoverageDiagnostics();
        }

        private void RouteDisallowedScene(string sceneName)
        {
            MelonLogger.Msg($"[SceneDetector] 씬 감지: {sceneName} - 커스텀 주입 비활성화 (플레이 씬 아님)");
            StopInjectionAndResetPlayScene();
            SafeResetAudioClipSelection();
            SafeDisableTextReplacement();
            CustomAssetManager.SetCustomChartSelected(false);
        }

        private void RouteDefaultScene(string sceneName)
        {
            ModLog.Verbose($"[SceneDetector] 씬 확인: {sceneName} (일반 씬)");
            if (BgmBgaInjector.IsPlayScene())
            {
                ModLog.Verbose($"[SceneDetector] 플레이 씬 상태 감지: {sceneName}");
                if (CustomAssetManager.ShouldInjectCustomContent())
                    InjectCurrentAlbumIfCustomSelected();
            }
        }

        private static void StopInjectionAndResetPlayScene()
        {
            PlaySceneArtworkInjector.StopInjection();
            BgmBgaInjector.StopInjection();
            BgmBgaInjector.ResetPlaySceneState();
        }

        private void InjectCurrentAlbumIfCustomSelected()
        {
            if (CustomAssetManager.IsCustomChartSelected())
            {
                ReloadCurrentAlbumAssets();
                PlaySceneArtworkInjector.StartArtworkInjection();
            }
        }

        private void HandlePlayScene(string sceneName)
        {
            ModLog.Verbose($"[SceneDetector] {sceneName} 로드 처리 시작");

            try
            {
                CustomBgmPlayer.Cleanup();
                ModLog.Verbose("[SceneDetector] ✅ 플레이 씬 진입 - 커스텀 프리뷰 BGM 중지");
                InjectCurrentAlbumIfCustomSelected();
            }
            catch (Exception ex)
            {
                ErrorLogger.LogException(ex, "[SceneDetector]", $"{sceneName} 처리 실패");
            }
        }

        private void SafeNotifyTextPatchSceneLoaded(string sceneName)
        {
            if (_textPatchDisabled) return;
            try
            {
                InvokeTextPatchOnSceneLoaded(sceneName);
            }
            catch (Exception ex)
            {
                _textPatchDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "TextPatch 씬 전환 알림 실패(이후 비활성화)");
            }
        }

        private void SafeDisableTextReplacement()
        {
            if (_textPatchDisabled) return;
            try
            {
                InvokeTextPatchDisable();
            }
            catch (Exception ex)
            {
                _textPatchDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "TextPatch 비활성화 실패(이후 비활성화)");
            }
        }

        private void SafeClearJudgmentBarReferences()
        {
            if (_judgmentBarDisabled) return;
            try
            {
                InvokeJudgmentBarClear();
            }
            catch (Exception ex)
            {
                _judgmentBarDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "JudgmentBarPatch 참조 정리 실패(이후 비활성화)");
            }
        }

        private void SafeClearNoteSpeedCache()
        {
            if (_noteSpeedDisabled) return;
            try
            {
                InvokeNoteSpeedClear();
            }
            catch (Exception ex)
            {
                _noteSpeedDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "NoteSpeedChaosPatch 캐시 정리 실패(이후 비활성화)");
            }
        }

        private void SafeResetAudioClipSelection()
        {
            if (_audioClipResetDisabled) return;
            try
            {
                InvokeAudioClipReset();
            }
            catch (Exception ex)
            {
                _audioClipResetDisabled = true;
                ErrorLogger.LogException(ex, "[SceneDetector]", "AudioClipPatch 선택 상태 초기화 실패(이후 비활성화)");
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeTextPatchOnSceneLoaded(string sceneName) => TextPatch.OnSceneLoaded(sceneName);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeTextPatchDisable() => TextPatch.EnableTextReplacement(false);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeJudgmentBarClear() => JudgmentBarPatch.ClearSceneReferences();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeNoteSpeedClear() => NoteSpeedChaosPatch.ClearSceneCache();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeAudioClipReset() => AudioClipPatch.ResetHandledSelection();

        #endregion
    }
}
