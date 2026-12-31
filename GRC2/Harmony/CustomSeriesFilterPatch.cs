using System;
using System.Collections.Generic;
using System.Globalization;
using GRC2.Core;
using GRC2.Helpers;
using HarmonyLib;
using IntiCreates;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;

namespace GRC2.Harmony
{
    using FilterMethodMap = cMusicSelectScrollView.FilterMethodMap;

    /// <summary>
    /// 곡 선택 정렬·필터 창의 "시리즈" 줄 끝에 "커스텀" 버튼을 붙이고, 고르면 커스텀 곡만 남깁니다.
    ///
    /// 원본 필터는 줄마다 토글 목록(<see cref="cUICommonToggleUIManager"/>의 레이어)을 두고, 토글의 mIndex가 곧
    /// FilterMethodMap 값입니다(시리즈: 0=미지정, 1=GV, 2=iX; 3=VARAETY는 enum에만 있고 버튼이 없음).
    /// 커스텀 값은 FilterMethod_Series의 최댓값 + 1(현재 4)을 씁니다. 원본 시리즈 필터는 모르는 값을 "걸러내지 않음"으로
    /// 처리하므로, 이 값이 세이브에 남은 채 모드를 빼도 목록이 비거나 멈추지 않습니다(필터 창의 시리즈 줄만 아무것도 켜지지 않음).
    ///
    /// 버튼은 "미지정" 버튼을 복제해 만듭니다. 부모 없이 복제해 Awake(방향 이동 맵·토글 표시 연결)를 바로 돌린 뒤 줄로 옮기고,
    /// 다른 줄의 오른쪽 끝을 넘지 않게 폭을 줄입니다. 클릭 연결은 복제된 영구 리스너 중 필터 값을 바꾸는 호출만 끄고
    /// 커스텀 값을 넣는 리스너를 더합니다. 갤러리 화면은 같은 창을 필터 없이(null) 열므로 건드리지 않습니다.
    /// </summary>
    public static class CustomSeriesFilterPatch
    {
        private const string CloneName = "GRC2_CustomSeriesFilter";

        /// <summary>복제 버튼의 최대 폭(줄 로컬 단위). "미지정" 버튼은 192이고, 오른쪽 여백에 맞춰 이보다 작아질 수 있습니다.</summary>
        private const float MaxButtonWidth = 160f;

        /// <summary>여백이 이보다 좁으면 줄 끝을 조금 넘더라도 이 폭은 지킵니다(라벨이 잘리지 않게).</summary>
        private const float MinButtonWidth = 120f;

        private static readonly LazyFieldRef<cMusicSelectScrollView, List<MusicSelectScrollItemData>> CellListRef =
            new LazyFieldRef<cMusicSelectScrollView, List<MusicSelectScrollItemData>>("mCellHaviableMusicDataList");

        private static int? _seriesKind;
        private static int? _customValue;

        /// <summary>FilterMethodMap에서 시리즈 칸의 위치(=토글 레이어 번호). 게임 enum에서 이름으로 읽습니다.</summary>
        internal static int SeriesKind =>
            _seriesKind ?? (_seriesKind = GameCompatibility.RuntimeEnumValue(typeof(cMusicSelectScrollView.FilterMethodKind), "Sorce_Series") ?? 1).Value;

        /// <summary>커스텀 필터 값. 게임이 시리즈 값을 늘려도 겹치지 않게 enum 최댓값 + 1로 정합니다.</summary>
        internal static int CustomValue =>
            _customValue ?? (_customValue = ComputeCustomValue(typeof(cMusicSelectScrollView.FilterMethod_Series))).Value;

        internal static int ComputeCustomValue(Type seriesEnum)
        {
            if (seriesEnum == null || !seriesEnum.IsEnum)
                return 4;
            int max = 0;
            foreach (var value in Enum.GetValues(seriesEnum))
                max = Math.Max(max, Convert.ToInt32(value, CultureInfo.InvariantCulture));
            return max + 1;
        }

        internal static bool IsCustomFilterSelected(FilterMethodMap map)
        {
            var values = map?.mFilterValueArray;
            int kind = SeriesKind;
            return values != null && kind >= 0 && kind < values.Length && values[kind] == CustomValue;
        }

        /// <summary>
        /// 언어 코드(ko, ja, zh-Hans/zh-CN, zh-Hant/zh-TW 등)에 맞는 버튼 라벨.
        /// 게임 글꼴은 정적 아틀라스라 없는 글자는 모드 fallback 글꼴로 그려집니다(Build 13530823 번들 실측).
        /// 한국어 FOTK-YDBackjaeM에는 "텀"이 없지만, 모양이 닮은 내장 글꼴 Sunflower Light(<see cref="Core.BundledFonts"/>)가 대신 그려
        /// 튀지 않습니다. 번체 FTTC-ARYenRoundExtraBold에는 "訂"이 없어 글꼴에 있는 "自定義"를 씁니다.
        /// </summary>
        internal static string LabelFor(string localeCode)
        {
            string code = localeCode ?? string.Empty;
            if (code.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                return "커스텀 곡";
            if (code.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
                return "カスタム";
            if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                bool traditional = code.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   code.IndexOf("TW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   code.IndexOf("HK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   code.IndexOf("MO", StringComparison.OrdinalIgnoreCase) >= 0;
                return traditional ? "自定義" : "自定义";
            }
            return "Custom";
        }

        private static string CurrentLabel()
        {
            try
            {
                return LabelFor(LocalizationSettings.SelectedLocale?.Identifier.Code);
            }
            catch (Exception ex)
            {
                ModLog.RecordUpdateSignal("[CustomSeriesFilter]", ex);
                return LabelFor(null);
            }
        }

        [HarmonyPatch(typeof(cMusicSelectSortAndFilterUIWindowManager), "requestOpenWindow")]
        private static class RequestOpenWindowPatch
        {
            /// <summary>
            /// 원본은 열 때 FilterMethodMap 값으로 토글을 켭니다(requestSetOnDirect). 저장된 값이 커스텀이면 그 전에 버튼이 있어야 하므로 Prefix입니다.
            /// </summary>
            [HarmonyPrefix]
            private static void Prefix(cMusicSelectSortAndFilterUIWindowManager __instance, FilterMethodMap firstFilterMap)
            {
                try
                {
                    if (__instance == null || firstFilterMap == null)
                        return;

                    EnsureCustomButton(__instance);
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("custom-series-filter-ui", $"[CustomSeriesFilter] 커스텀 필터 버튼 추가 실패: {ex.Message}", ex);
                }
            }
        }

        [HarmonyPatch(typeof(cMusicSelectScrollView), "doFilterMusicList")]
        private static class DoFilterMusicListPatch
        {
            /// <summary>
            /// 원본이 목록을 새로 만들고(커스텀 곡은 MusicScrollViewHooks가 이때 넣음) 필터를 다 적용한 뒤, 커스텀 값이면 원본 곡을 뺍니다.
            /// 원본이 false를 돌려주면(같은 필터라 다시 거르지 않음) 목록이 그대로이므로 손대지 않습니다.
            /// </summary>
            [HarmonyPostfix]
            private static void Postfix(cMusicSelectScrollView __instance, FilterMethodMap filterMethodMap, bool __result)
            {
                try
                {
                    if (!__result || __instance == null || !IsCustomFilterSelected(filterMethodMap) || !CellListRef.IsAvailable)
                        return;

                    var cells = CellListRef[__instance];
                    if (cells == null)
                        return;

                    int writeIdx = 0;
                    for (int readIdx = 0; readIdx < cells.Count; readIdx++)
                    {
                        var cell = cells[readIdx];
                        if (IsCustomCell(cell))
                            cells[writeIdx++] = cell;
                    }
                    int removed = cells.Count - writeIdx;
                    if (removed > 0)
                        cells.RemoveRange(writeIdx, removed);
                    ModLog.Verbose($"[CustomSeriesFilter] 커스텀 필터: 원본 곡 {removed}개 제외, 남은 곡 {cells.Count}개");
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("custom-series-filter-list", $"[CustomSeriesFilter] 커스텀 필터 적용 실패: {ex.Message}", ex);
                }
            }
        }

        private static bool IsCustomCell(MusicSelectScrollItemData cell)
        {
            if (cell == null)
                return false;
            return CustomMusicIdRegistry.IsCustomRange(cell.getMusicSelectData().musicID);
        }

        private static void EnsureCustomButton(cMusicSelectSortAndFilterUIWindowManager window)
        {
            var toggleManager = window.GetComponent<cUICommonToggleUIManager>();
            var seriesToggles = toggleManager != null ? toggleManager.getListFromlayer(SeriesKind) : null;
            if (seriesToggles == null || seriesToggles.Count < 2)
                return;

            int customValue = CustomValue;
            int existingIndex = FindToggleIndex(seriesToggles, customValue);
            if (existingIndex >= 0)
            {
                // 언어를 바꾼 뒤 다시 열 수 있으므로 라벨만 갱신합니다.
                var existingButton = seriesToggles[existingIndex].GetComponentInParent<cUICommonButton>();
                if (existingButton != null && existingButton.mLabelText != null)
                    existingButton.mLabelText.text = CurrentLabel();
                return;
            }

            if (!TryGetSeriesLayout(seriesToggles, out var templateButton, out var secondButton, out var lastButton, out var row))
            {
                const string message = "[CustomSeriesFilter] 시리즈 줄 버튼 구조가 예상과 달라 커스텀 버튼을 붙이지 않습니다(게임 필터 창 구성 변경 의심).";
                ModLog.WarningThrottled("custom-series-filter-layout", message);
                // 게임 UI 오브젝트 구성에 기대는 기능이라 시작 점검이 모릅니다. 보고서에도 남깁니다(54차 감사, R30b).
                GRC2.Core.GameCompatibility.RecordRuntimeIssue("custom-series-filter-layout", message);
                return;
            }

            // 부모 없이 복제하면 원본이 활성일 때 복제본도 활성이라 Awake가 즉시 돕니다(방향 이동 맵, 토글 표시 연결).
            // 필터 탭이 닫힌(비활성) 줄 아래로 바로 복제하면 Awake가 미뤄져 이동 목록을 고칠 수 없습니다.
            var clone = UnityEngine.Object.Instantiate(templateButton.gameObject);
            clone.name = CloneName;
            clone.transform.SetParent(row, false);
            clone.transform.SetSiblingIndex(lastButton.transform.GetSiblingIndex() + 1);

            LayoutClone((RectTransform)clone.transform, (RectTransform)templateButton.transform,
                (RectTransform)secondButton.transform, (RectTransform)lastButton.transform, row, toggleManager);

            if (!InitializeClonedButton(window, clone, lastButton, seriesToggles, toggleManager, customValue))
                return;

            MelonLogger.Msg($"[CustomSeriesFilter] 필터 창 시리즈 줄에 커스텀 버튼 추가 (값 {customValue})");
        }

        private static int FindToggleIndex(List<cUICommonToggleUI> toggles, int targetValue)
        {
            for (int i = 0; i < toggles.Count; i++)
            {
                var toggle = toggles[i];
                if (toggle != null && toggle.mIndex == targetValue)
                    return i;
            }
            return -1;
        }

        private static bool TryGetSeriesLayout(
            List<cUICommonToggleUI> seriesToggles,
            out cUICommonButton templateButton,
            out cUICommonButton secondButton,
            out cUICommonButton lastButton,
            out RectTransform row)
        {
            templateButton = seriesToggles[0] != null ? seriesToggles[0].GetComponentInParent<cUICommonButton>() : null;
            secondButton = seriesToggles[1] != null ? seriesToggles[1].GetComponentInParent<cUICommonButton>() : null;
            var lastToggle = seriesToggles[seriesToggles.Count - 1];
            lastButton = lastToggle != null ? lastToggle.GetComponentInParent<cUICommonButton>() : null;
            row = templateButton != null ? templateButton.transform.parent as RectTransform : null;
            return templateButton != null && secondButton != null && lastButton != null && row != null;
        }

        private static bool InitializeClonedButton(
            cMusicSelectSortAndFilterUIWindowManager window,
            GameObject clone,
            cUICommonButton lastButton,
            List<cUICommonToggleUI> seriesToggles,
            cUICommonToggleUIManager toggleManager,
            int customValue)
        {
            var cloneButton = clone.GetComponent<cUICommonButton>();
            var cloneToggle = clone.GetComponentInChildren<cUICommonToggleUI>(true);
            if (cloneButton == null || cloneToggle == null)
            {
                UnityEngine.Object.Destroy(clone);
                return false;
            }

            SetLabel(clone, cloneButton);

            cloneToggle.initialize(customValue, SeriesKind, toggleManager);
            seriesToggles.Add(cloneToggle);
            // "미지정"을 복제했으므로 켜진 상태(mIsON)까지 따라왔습니다. 끈 상태로 시작합니다.
            cloneToggle.setOffByManager(null);

            ConnectSelection(window, clone, lastButton);
            ConnectPush(window, cloneButton, cloneToggle, customValue);
            return true;
        }

        private static void SetLabel(GameObject clone, cUICommonButton cloneButton)
        {
            // 라벨의 현지화 이벤트가 켜지면 "미지정"으로 되돌아가므로 복제본에서는 지웁니다(원본에서도 꺼져 있음).
            foreach (var localize in clone.GetComponentsInChildren<LocalizeStringEvent>(true))
                UnityEngine.Object.Destroy(localize);

            if (cloneButton.mLabelText != null)
                cloneButton.mLabelText.text = CurrentLabel();
        }

        private static void ConnectSelection(cMusicSelectSortAndFilterUIWindowManager window, GameObject clone, cUICommonButton lastButton)
        {
            var selectManager = window.GetComponent<cUICommonSelectableUIManager>();
            var cloneSelect = clone.GetComponent<cUICommonSelectableUI>();
            var lastSelect = lastButton.GetComponent<cUICommonSelectableUI>();
            if (selectManager == null || cloneSelect == null || lastSelect == null)
                return;

            foreach (var entry in selectManager.getAllUIMap())
            {
                if (entry.selectableUIList == null || !entry.selectableUIList.Contains(lastSelect))
                    continue;

                cloneSelect.initialize(entry.selectableUIList.Count, selectManager);
                entry.selectableUIList.Add(cloneSelect);
                break;
            }

            // 키보드/패드 이동: 마지막 버튼 오른쪽 → 커스텀, 커스텀 왼쪽 → 마지막 버튼, 위·아래는 마지막 버튼과 같게.
            var lastRight = lastSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Right);
            ReplaceWith(cloneSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Right), lastRight);
            ReplaceWith(cloneSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Left), new[] { lastSelect });
            ReplaceWith(cloneSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Up),
                lastSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Up));
            ReplaceWith(cloneSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Bottom),
                lastSelect.getSelectableUIListByDirection(cUICommonSelectableUIManager.SelectMoveDirection.Bottom));
            ReplaceWith(lastRight, new[] { cloneSelect });
        }

        private static void ReplaceWith(List<cUICommonSelectableUI> target, IEnumerable<cUICommonSelectableUI> items)
        {
            if (target == null || items == null)
                return;
            if (ReferenceEquals(target, items))
                return;

            var copy = new List<cUICommonSelectableUI>(items);
            target.Clear();
            target.AddRange(copy);
        }

        private static void ConnectPush(cMusicSelectSortAndFilterUIWindowManager window, cUICommonButton cloneButton,
            cUICommonToggleUI cloneToggle, int customValue)
        {
            var pushed = cloneButton.mPushdEvent;
            if (pushed == null)
            {
                pushed = new UnityEvent();
                cloneButton.mPushdEvent = pushed;
            }

            // "미지정"의 영구 리스너는 필터 값을 0으로 바꾸므로 그 호출만 끕니다. 복제본 안을 가리키던 리스너(토글 켜기 등)는
            // Instantiate가 복제본 쪽으로 다시 연결해 두었으므로 그대로 씁니다.
            for (int i = 0; i < pushed.GetPersistentEventCount(); i++)
            {
                string method = pushed.GetPersistentMethodName(i);
                ModLog.Verbose($"[CustomSeriesFilter] 복제 버튼 영구 리스너 {i}: {pushed.GetPersistentTarget(i)?.GetType().Name}.{method}");
                if (method != null && method.StartsWith("gui_changeFilterEnable", StringComparison.Ordinal))
                    pushed.SetPersistentListenerState(i, UnityEventCallState.Off);
            }

            pushed.AddListener(() =>
            {
                try
                {
                    if (!cloneToggle.mIsON)
                        cloneToggle.requestSetOn();
                    window.gui_changeFilterEnable_Sorce(customValue);
                }
                catch (Exception ex)
                {
                    ModLog.WarningThrottled("custom-series-filter-push", $"[CustomSeriesFilter] 커스텀 필터 선택 실패: {ex.Message}", ex);
                }
            });
        }

        private static void LayoutClone(RectTransform clone, RectTransform template, RectTransform second, RectTransform last,
            RectTransform row, cUICommonToggleUIManager toggleManager)
        {
            float templateWidth = template.rect.width;
            float gap = Mathf.Clamp(Left(second) - Right(template), 4f, 40f);
            float left = Right(last) + gap;

            float width = Mathf.Min(MaxButtonWidth, templateWidth);
            float? rightBound = FindRowsRightEdge(row, toggleManager);
            if (rightBound.HasValue)
                width = Mathf.Clamp(rightBound.Value - left, MinButtonWidth, width);

            ShrinkButton(clone, templateWidth - width);

            var lastPosition = last.localPosition;
            clone.localPosition = new Vector3(left + width * clone.pivot.x, lastPosition.y, lastPosition.z);
            ModLog.Verbose($"[CustomSeriesFilter] 커스텀 버튼 배치: 왼쪽 {left:0.#}, 폭 {width:0.#}, 다른 줄 오른쪽 끝 {rightBound?.ToString("0.#") ?? "?"}");
        }

        /// <summary>
        /// 버튼 폭을 줄입니다. 자식은 모두 가운데 고정이라 따로 맞춥니다: 넓은 자식(라벨, 터치 영역, 눌림 연출)은 같은 만큼 줄이고,
        /// 좁은 자식(라디오 동그라미)은 가운데 쪽으로 절반만큼 옮깁니다.
        /// </summary>
        internal static void ShrinkButton(RectTransform button, float shrink)
        {
            if (shrink <= 0f)
                return;

            float originalWidth = button.sizeDelta.x;
            button.sizeDelta = new Vector2(originalWidth - shrink, button.sizeDelta.y);

            for (int i = 0; i < button.childCount; i++)
            {
                if (!(button.GetChild(i) is RectTransform child))
                    continue;

                if (child.sizeDelta.x >= originalWidth * 0.5f)
                {
                    child.sizeDelta = new Vector2(Mathf.Max(0f, child.sizeDelta.x - shrink), child.sizeDelta.y);
                }
                else
                {
                    var position = child.anchoredPosition;
                    position.x -= Mathf.Sign(position.x) * shrink * 0.5f;
                    child.anchoredPosition = position;
                }
            }
        }

        /// <summary>필터 창 다른 줄 버튼들의 오른쪽 끝을 시리즈 줄 로컬 좌표로 구합니다. 커스텀 버튼이 창 밖으로 나가지 않게 씁니다.</summary>
        private static float? FindRowsRightEdge(RectTransform row, cUICommonToggleUIManager toggleManager)
        {
            float? best = null;
            var corners = new Vector3[4];
            for (int layer = 0; layer < 8; layer++)
            {
                if (layer == SeriesKind)
                    continue;

                var toggles = toggleManager.getListFromlayer(layer);
                if (toggles == null)
                    continue;

                foreach (var toggle in toggles)
                {
                    var button = toggle != null ? toggle.GetComponentInParent<cUICommonButton>() : null;
                    // 필터 탭의 다른 줄(시리즈 줄과 같은 부모 아래의 줄)만 봅니다.
                    if (button == null || !(button.transform is RectTransform rect) || rect.parent == null || rect.parent.parent != row.parent)
                        continue;

                    rect.GetWorldCorners(corners);
                    float right = row.InverseTransformPoint(corners[2]).x;
                    best = best.HasValue ? Mathf.Max(best.Value, right) : right;
                }
            }

            return best;
        }

        private static float Left(RectTransform rect) => rect.localPosition.x + rect.rect.xMin * rect.localScale.x;

        private static float Right(RectTransform rect) => rect.localPosition.x + rect.rect.xMax * rect.localScale.x;
    }
}
