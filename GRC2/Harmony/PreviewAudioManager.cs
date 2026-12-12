using GRC2.Helpers;
using IntiCreates;
using MelonLoader;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GRC2.Harmony
{
    /// <summary>
    /// 곡 선택 화면의 프리뷰/환경음만 음소거합니다.
    /// 씬 전체 AudioSource 검색은 선택 전환 프레임을 멈추게 하므로 사용하지 않습니다.
    /// </summary>
    public static class PreviewAudioManager
    {
        private readonly struct MutedAudioState
        {
            public readonly float Volume;
            public readonly AudioClip Clip;
            public readonly bool WasPlaying;

            public MutedAudioState(float volume, AudioClip clip, bool wasPlaying)
            {
                Volume = volume;
                Clip = clip;
                WasPlaying = wasPlaying;
            }
        }

        private static readonly Dictionary<AudioSource, MutedAudioState> MutedSources =
            new Dictionary<AudioSource, MutedAudioState>();

        private static readonly LazyFieldRef<cMusicSelectSceneUIUpdater, AudioSource> PreviewSourceRef =
            new LazyFieldRef<cMusicSelectSceneUIUpdater, AudioSource>("mPreviewAudioSorce");
        private static readonly LazyFieldRef<cMusicSelectSceneUIUpdater, AudioSource> AmbientSourceRef =
            new LazyFieldRef<cMusicSelectSceneUIUpdater, AudioSource>("mAmbientAudioSorce");
        private static readonly WaitForSeconds MonitorIntervalWait = new WaitForSeconds(0.1f);
        private static int _monitorVersion;

        /// <summary>원본 미리듣기 소스를 음소거하기 직전의 양수 볼륨입니다. 커스텀 미리듣기가 옵션 음량과 크게 어긋나지 않게 맞추는 데 씁니다(I2).</summary>
        public static float LastPreviewVolume { get; private set; } = 1f;

        /// <summary>
        /// 원본 미리듣기 소스가 소리를 보내던 믹서 그룹(116차 감사, 알려진_문제 D3). 게임은 미리듣기를
        /// <c>sSoundManager2D.requestLoopPlay(clip, MixerGroupID.BGM_SUB)</c>로 틀어 마스터(기본 0.23)·BGM 옵션 음량을 믹서에서 적용합니다.
        /// 커스텀 미리듣기 소스도 같은 그룹으로 보내야 그 음량을 따릅니다. 아직 못 봤으면 null(예전처럼 믹서 없이 재생).
        /// </summary>
        public static UnityEngine.Audio.AudioMixerGroup LastPreviewMixerGroup { get; private set; }

        public static void StopPreviewAndAmbient(
            cMusicSelectSceneUIUpdater updater)
        {
            try
            {
                GetUpdaterSources(updater, out AudioSource preview, out AudioSource ambient);
                RememberMixerGroup(preview);
                if (preview != null && TrySanitizePositiveVolume(preview.volume, out float previewVolume))
                {
                    LastPreviewVolume = previewVolume;
                }
                else if (ambient != null && TrySanitizePositiveVolume(ambient.volume, out float ambientVolume))
                {
                    LastPreviewVolume = ambientVolume;
                }

                MuteSource(preview);
                if (ambient != preview)
                    MuteSource(ambient);

                if (updater != null)
                {
                    // 세대 번호를 올려 이전 코루틴이 2초 만료로 새 코루틴을 조기 종료하지 못하게 합니다.
                    int version = ++_monitorVersion;
                    MelonCoroutines.Start(KeepMutedCoroutine(updater, version));
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[PreviewAudioManager] 프리뷰 음소거 실패: {ex.Message}", ex);
            }
        }

        public static void RestoreMutedAudioSources()
        {
            _monitorVersion++;

            try
            {
                foreach (KeyValuePair<AudioSource, MutedAudioState> entry in MutedSources)
                {
                    AudioSource source = entry.Key;
                    if (source == null || source.gameObject == null)
                    {
                        continue;
                    }

                    // 뮤트 중에 풀링된 AudioSource 슬롯을 다른 사운드(커서 효과음 등)가 재사용했다면
                    // 해당 재생을 덮어쓰지 않고 건너뜁니다.
                    if (source.clip != null && source.clip != entry.Value.Clip)
                    {
                        continue;
                    }

                    // 뮤트 시 반납했던 clip을 되돌려야 재생이 재개될 수 있습니다.
                    source.clip = entry.Value.Clip;
                    source.mute = false;
                    source.volume = entry.Value.Volume;
                    if (entry.Value.Clip != null && entry.Value.WasPlaying && !source.isPlaying)
                    {
                        source.Play();
                    }
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning($"[PreviewAudioManager] 프리뷰 복원 실패: {ex.Message}", ex);
            }
            finally
            {
                MutedSources.Clear();
            }
        }

        /// <summary>
        /// 커스텀 프리뷰 무음 중 clip이 null로 남은 AudioSource를 updater 필드에서 분리해
        /// 원본 coChangePreviewBGM이 mPreviewAudioSorce.clip.name에서 NRE를 내지 않도록 막습니다.
        /// </summary>
        internal static void ClearEmptyPreviewSource(cMusicSelectSceneUIUpdater updater)
        {
            if (updater == null || !PreviewSourceRef.IsAvailable)
            {
                return;
            }

            AudioSource preview = PreviewSourceRef[updater];
            if (preview != null && preview.clip == null)
            {
                PreviewSourceRef[updater] = null;
            }
        }

        public static void DiscardMutedSourceState()
        {
            _monitorVersion++;
            MutedSources.Clear();
        }

        private static IEnumerator KeepMutedCoroutine(
            cMusicSelectSceneUIUpdater updater,
            int monitorVersion)
        {
            const float duration = 2f;
            const float interval = 0.1f;
            float elapsed = 0f;

            while (monitorVersion == _monitorVersion &&
                   updater != null &&
                   elapsed < duration &&
                   Core.CustomAssetManager.IsCustomChartSelected())
            {
                try
                {
                    GetUpdaterSources(updater, out AudioSource preview, out AudioSource ambient);
                    MuteSource(preview);
                    if (ambient != preview)
                        MuteSource(ambient);

                    foreach (KeyValuePair<AudioSource, MutedAudioState> entry in MutedSources)
                    {
                        AudioSource source = entry.Key;
                        if (source == null || source.gameObject == null)
                        {
                            continue;
                        }

                        // clip을 비운 뒤로 이 슬롯을 sSoundManager2D 풀의 다른 사운드가
                        // 가져갔을 수 있습니다(clip이 우리가 비운 null이 아닌 값으로 바뀜).
                        // 그런 경우 계속 건드리면 그 무관한 사운드를 우리가 끊어버리게 됩니다.
                        if (source.clip != null && source.clip != entry.Value.Clip)
                        {
                            continue;
                        }

                        MuteSourceWithoutRecording(source);
                    }
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("preview-keep-muted", $"[PreviewAudioManager] 프리뷰 음소거 유지 오류: {ex.Message}", ex);
                    yield break;
                }

                yield return MonitorIntervalWait;
                elapsed += interval;
            }
        }

        private static void MuteSource(AudioSource source)
        {
            if (source == null)
            {
                return;
            }

            if (MutedSources.TryGetValue(source, out MutedAudioState existing))
            {
                // 풀링된 슬롯을 다른 사운드(SE 등)가 재사용한 상태라면 건드리지 않습니다.
                if (source.clip != null && source.clip != existing.Clip)
                {
                    return;
                }
            }
            else
            {
                MutedSources[source] = new MutedAudioState(source.volume, source.clip, source.isPlaying || source.loop);
            }

            MuteSourceWithoutRecording(source);
        }

        private static void MuteSourceWithoutRecording(AudioSource source)
        {
            if (source == null)
            {
                return;
            }

            if (source.isPlaying)
            {
                source.Stop();
            }

            source.volume = 0f;

            // sSoundManager2D는 BGM/환경음/판정 SE가 같은 AudioSource 풀을 공유하고,
            // getPlayableData()는 clip == null인 슬롯만 재사용 가능한 것으로 봅니다. clip을
            // 비우지 않으면 이 슬롯이 계속 "사용 중"으로 남아 풀에서 빠집니다.
            //
            // mute는 절대 true로 설정하지 않습니다. 원본 어셈블리 어디에도 이 풀의
            // AudioSource.mute를 다시 false로 되돌리는 코드가 없어서, 여기서 true를
            // 걸어두면 이 슬롯을 나중에 넘겨받는 무관한 사운드(판정 SE 포함)가
            // volume/clip은 정상인데 영구 무음이 됩니다. Stop() + volume=0 + clip=null
            // 만으로 우리 쪽 무음 처리는 충분합니다.
            source.clip = null;
        }

        /// <summary>미리듣기 소스의 믹서 그룹을 기억합니다. 소스·그룹이 없으면 이전 값을 둡니다(다음 곡 선택에서 다시 봄).</summary>
        private static void RememberMixerGroup(AudioSource preview)
        {
            try
            {
                if (preview == null)
                    return;
                var group = preview.outputAudioMixerGroup;
                if (group != null)
                    LastPreviewMixerGroup = group;
            }
            catch (Exception ex)
            {
                ModLog.WarningThrottled("preview-mixer-group", $"[PreviewAudioManager] 미리듣기 믹서 그룹 읽기 실패: {ex.Message}", ex);
            }
        }

        private static void GetUpdaterSources(
            cMusicSelectSceneUIUpdater updater,
            out AudioSource preview,
            out AudioSource ambient)
        {
            if (updater == null)
            {
                preview = null;
                ambient = null;
                return;
            }

            // 필드가 사라진 업데이트에서는 그 소스만 빼고 진행합니다(예외로 프리뷰 처리 전체가 멈추지 않게).
            preview = PreviewSourceRef.IsAvailable ? PreviewSourceRef[updater] : null;
            ambient = AmbientSourceRef.IsAvailable ? AmbientSourceRef[updater] : null;
        }

        internal static bool TrySanitizePositiveVolume(float volume, out float clamped)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume) || volume <= 0f)
            {
                clamped = 0f;
                return false;
            }
            clamped = volume >= 1f ? 1f : volume;
            return true;
        }
    }
}
