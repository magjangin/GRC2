using System.Collections.Generic;
using UnityEngine;

namespace GRC2.Core
{
    /// <summary>
    /// 판정바를 MelonLoader의 OnGUI(IMGUI)에서 직접 그립니다. 게임의 UI 캔버스/오브젝트 트리를
    /// 전혀 만들지 않고 화면 위에 얹어 그리기만 하므로, 게임 원본 UI에는 영향이 없습니다.
    ///
    /// 구성은 sxtg2 판정바와 같습니다: 게임에서 읽은 실제 판정 범위 박스, 등급 색으로 찍혀
    /// HitFadeSeconds 동안 서서히 사라지는 틱, 마지막 판정의 오차(ms)·등급·FAST/LATE 라벨.
    /// </summary>
    public static class GameHud
    {
        private struct HitTick
        {
            public float OffsetMs;
            public float TimeAdded;
            public Color Color;
        }

        /// <summary>틱과 라벨이 서서히 사라지는 시간(초).</summary>
        private const float HitFadeSeconds = 1.5f;

        // JudgeType(PERFECT/GREAT/GOOD/BAD/MISS)과 같은 인덱스를 씁니다.
        private static readonly string[] JudgeNames = { "PERFECT", "GREAT", "GOOD", "BAD", "MISS" };
        private const int MissIndex = 4;

        private static readonly Color[] JudgeColors =
        {
            new Color(0.35f, 0.80f, 1.00f), // PERFECT
            new Color(0.45f, 0.90f, 0.45f), // GREAT
            new Color(1.00f, 0.85f, 0.25f), // GOOD
            new Color(1.00f, 0.55f, 0.20f), // BAD
            new Color(0.95f, 0.25f, 0.25f)  // MISS
        };

        // 탭 노트 판정 범위(ms, PERFECT/GREAT/GOOD/BAD 경계). 게임에서 읽기 전에는
        // 원본 기본값(cFairyModeNotesManager.tap_*JudgeRange)을 씁니다.
        private static readonly float[] RangeMs = { 33f, 66f, 99f, 132f };

        private static readonly List<HitTick> HitHistory = new List<HitTick>();
        private static OffsetTrend _trend;
        private static SteadyGlow _glow;
        private static float _lastHitTime = -999f;
        private static string _lastHitText;
        private static Color _lastHitColor = Color.white;

        private static Texture2D _whiteTex;
        private static GUIStyle _labelStyle;

        /// <summary>판정 라벨에 나올 수 있는 글자 전부. <see cref="WarmUpLabel"/>이 미리 그립니다.</summary>
        internal static readonly string LabelGlyphs = string.Join(" ", JudgeNames) + " (FAST) (LATE) +-.0123456789 ms ·";
        private static bool _labelWarm;

        private static string _warningText;
        private static float _warningUntil = -1f;
        private static GUIStyle _warningStyle;
        private static readonly Dictionary<long, Texture2D> CapsuleTexCache = new Dictionary<long, Texture2D>();

        /// <summary>SceneDetector.OnGUI()에서 매 프레임 호출합니다. 플레이 씬이 아니면 아무것도 그리지 않습니다.</summary>
        public static void Draw(bool isPlayScene)
        {
            if (!isPlayScene)
            {
                // 다음 곡에 이전 곡의 틱/라벨/경고가 남지 않도록 플레이 씬을 벗어나면 비웁니다.
                if (HitHistory.Count > 0 || _lastHitTime > -999f)
                    ClearHits();
                if (_warningText != null)
                    ClearWarning();
                return;
            }

            // OnGUI는 프레임당 Layout/Repaint 등 여러 이벤트로 불립니다. 실제로 그려지는 건 Repaint뿐입니다.
            Event guiEvent = Event.current;
            if (guiEvent == null || guiEvent.type != EventType.Repaint)
                return;

            try
            {
                // 경고는 판정바 설정과 관계없이 보입니다. 주입이 취소됐는데 아무 표시가 없으면 원인을 알 수 없습니다(H2).
                DrawWarning();

                if (CustomKeySettings.EnableJudgmentBar)
                {
                    EnsureWhiteTexture();
                    WarmUpLabel();
                    DrawJudgmentBar();
                }
            }
            catch (System.Exception ex)
            {
                GRC2.Helpers.ModLog.WarningThrottled("game-hud-draw", "[GameHud] OnGUI 드로우 오류: " + ex.Message, ex);
            }
        }

        /// <summary>게임의 실제 탭 판정 범위(ms)를 반영합니다. 값이 이상하면 기존 값을 유지합니다.</summary>
        public static void SetJudgeRanges(float perfectMs, float greatMs, float goodMs, float badMs)
        {
            if (!AreValidJudgeRanges(perfectMs, greatMs, goodMs, badMs))
                return;

            RangeMs[0] = perfectMs;
            RangeMs[1] = greatMs;
            RangeMs[2] = goodMs;
            RangeMs[3] = badMs;
        }

        internal static bool AreValidJudgeRanges(float perfectMs, float greatMs, float goodMs, float badMs)
        {
            if (!IsFinitePositive(perfectMs) || !IsFinitePositive(greatMs) ||
                !IsFinitePositive(goodMs) || !IsFinitePositive(badMs))
                return false;

            return greatMs >= perfectMs && goodMs >= greatMs && badMs >= goodMs;
        }

        private static bool IsFinitePositive(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f;
        }

        /// <summary>
        /// 판정 하나를 등록합니다. subSample은 원본 OnJudgeParam.subSample(perfectSample - 입력 시점)이라
        /// 양수가 FAST, 음수가 LATE입니다. showTick이 false면 라벨만 갱신하고 막대에 틱은 찍지 않습니다.
        /// </summary>
        public static void ReportHit(int judgeIndex, int subSample, float samplesPerSecond, bool showTick)
        {
            if (!CustomKeySettings.EnableJudgmentBar || judgeIndex < 0 || judgeIndex >= MissIndex)
                return;

            float ms = IsFinitePositive(samplesPerSecond) ? subSample / samplesPerSecond * 1000f : 0f;
            Color color = JudgeColors[judgeIndex];
            float now = Time.unscaledTime;

            if (showTick)
            {
                if (HitHistory.Count >= 256)
                    HitHistory.RemoveAt(0);
                HitHistory.Add(new HitTick { OffsetMs = ms, TimeAdded = now, Color = color });
                double hitAt = HudMotion.Now();
                _trend.Add(ms, hitAt);
                _glow.Add(judgeIndex == 0, hitAt);
            }

            SetLabel(HitText(judgeIndex, ms), color, now);
        }

        internal static string HitText(int judgeIndex, float ms)
        {
            float displayMs = Mathf.Abs(ms) < 0.05f ? 0f : ms;
            string sign = displayMs > 0f ? "+" : "";
            string tag = displayMs > 0f ? " (FAST)" : (displayMs < 0f ? " (LATE)" : "");
            return sign + displayMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ms · " + JudgeNames[judgeIndex] + tag;
        }

        /// <summary>MISS는 원본이 오차를 0으로 넘기므로 틱 없이 라벨만 띄웁니다.</summary>
        public static void ReportMiss()
        {
            if (!CustomKeySettings.EnableJudgmentBar)
                return;

            _glow.Add(false, HudMotion.Now());
            SetLabel(JudgeNames[MissIndex], JudgeColors[MissIndex], Time.unscaledTime);
        }

        /// <summary>플레이 화면 위쪽에 경고 문구를 seconds초 동안 보입니다. 로그에만 남으면 플레이 중에는 알 수 없습니다(H2).</summary>
        public static void ShowWarning(string text, float seconds)
        {
            if (string.IsNullOrEmpty(text) || !IsFinitePositive(seconds))
                return;

            _warningText = text;
            _warningUntil = Time.unscaledTime + seconds;
        }

        /// <summary>플레이 씬 재시작(Retry) 또는 이탈 시 이전 판정의 틱·라벨·경고를 비웁니다.</summary>
        public static void Reset()
        {
            ClearHits();
            _lastHitText = null;
            _labelWarm = false;
            ClearWarning();
        }

        private static void ClearWarning()
        {
            _warningText = null;
            _warningUntil = -1f;
        }

        private static void DrawWarning()
        {
            if (string.IsNullOrEmpty(_warningText))
                return;
            if (Time.unscaledTime >= _warningUntil)
            {
                ClearWarning();
                return;
            }

            if (_warningStyle == null)
                _warningStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 20, alignment = TextAnchor.UpperCenter };

            _warningStyle.normal.textColor = new Color(1f, 0.35f, 0.35f, 1f);
            GUI.Label(new Rect(0f, 40f, Screen.width, 40f), _warningText, _warningStyle);
        }

        private static void ClearHits()
        {
            if (HitHistory.Count > 0)
                HitHistory.Clear();
            // 평균과 빛도 비웁니다. 남겨 두면 다음 곡의 첫 판정에 이전 곡의 치우침이 그대로 나타납니다.
            _trend.Reset();
            _glow.Reset();
            _lastHitTime = -999f;
        }

        private static void SetLabel(string text, Color color, float now)
        {
            _lastHitText = text;
            _lastHitColor = color;
            _lastHitTime = now;
        }

        private static void EnsureWhiteTexture()
        {
            if (_whiteTex != null)
                return;

            _whiteTex = new Texture2D(1, 1)
            {
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
        }

        private static void DrawJudgmentBar()
        {
            float now = Time.unscaledTime;
            PruneExpiredHits(now);

            bool vertical = CustomKeySettings.JudgmentBarVertical;
            bool capsule = CustomKeySettings.JudgmentBarCapsule;
            Rect bar = ComputeJudgmentBarRect(vertical);

            // 막대 끝 = BAD 경계. 그보다 큰 오차는 끝에 붙여 그립니다.
            float maxMs = RangeMs[3];
            float scale = (vertical ? bar.height : bar.width) / 2f / maxMs;
            Vector2 center = bar.center;

            DrawBarTrackAndCenterLine(bar, center, vertical, capsule, scale);
            DrawHitTicks(bar, center, vertical, maxMs, scale, now);
            DrawTrendMarker(bar, center, vertical, maxMs, scale);
            DrawHitLabel(bar, vertical, now);
        }

        private static void PruneExpiredHits(float now)
        {
            int expiredCount = 0;
            while (expiredCount < HitHistory.Count && now - HitHistory[expiredCount].TimeAdded > HitFadeSeconds)
                expiredCount++;
            if (expiredCount > 0)
                HitHistory.RemoveRange(0, expiredCount);
        }

        private static Rect ComputeJudgmentBarRect(bool vertical)
        {
            Vector2 barSize = vertical ? new Vector2(28f, 320f) : new Vector2(320f, 28f);
            const float edgeMargin = 24f;
            return vertical
                ? new Rect(
                    CustomKeySettings.JudgmentBarLeft ? edgeMargin : Screen.width - edgeMargin - barSize.x,
                    (Screen.height - barSize.y) / 2f,
                    barSize.x, barSize.y)
                : new Rect((Screen.width - barSize.x) / 2f, Screen.height / 2f - barSize.y / 2f, barSize.x, barSize.y);
        }

        private static void DrawBarTrackAndCenterLine(Rect bar, Vector2 center, bool vertical, bool capsule, float scale)
        {
            // 배경 트랙(±BAD)과 넓은 등급부터 겹쳐 그리는 판정 범위 박스.
            DrawShape(bar, new Color(0.08f, 0.08f, 0.10f, 0.70f), capsule);
            DrawRangeBox(bar, center, vertical, RangeMs[2] * scale, Tint(JudgeColors[2], 0.22f), capsule); // GOOD
            DrawRangeBox(bar, center, vertical, RangeMs[1] * scale, Tint(JudgeColors[1], 0.24f), capsule); // GREAT
            DrawRangeBox(bar, center, vertical, RangeMs[0] * scale, Tint(JudgeColors[0], 0.36f), capsule); // PERFECT

            // 정확한 판정이 이어지면 기준선 뒤가 은은하게 밝아집니다.
            float glowAlpha = _glow.Step(HudMotion.Now());
            if (glowAlpha > 0f)
                DrawColorRect(vertical
                    ? new Rect(bar.x, center.y - SteadyGlow.Width / 2f, bar.width, SteadyGlow.Width)
                    : new Rect(center.x - SteadyGlow.Width / 2f, bar.y, SteadyGlow.Width, bar.height), Highlight(JudgeColors[0], glowAlpha, 0.5f));

            // 0ms 기준선.
            if (vertical)
                DrawColorRect(new Rect(bar.x - 2f, center.y - 1f, bar.width + 4f, 2f), Color.white);
            else
                DrawColorRect(new Rect(center.x - 1f, bar.y - 2f, 2f, bar.height + 4f), Color.white);
        }

        private static void DrawHitTicks(Rect bar, Vector2 center, bool vertical, float maxMs, float scale, float now)
        {
            // 틱: 세로는 위쪽 = FAST, 가로는 오른쪽 = FAST.
            foreach (HitTick tick in HitHistory)
            {
                float ms = Mathf.Clamp(tick.OffsetMs, -maxMs, maxMs);
                float alpha = Mathf.Clamp01(1f - (now - tick.TimeAdded) / HitFadeSeconds);
                // 방금 난 판정은 잠깐 밝고 길게 보입니다. 위치(오차)는 그대로입니다.
                float pop = HudMotion.Pop(now - tick.TimeAdded);
                float extend = 1f + HudMotion.PopLength * pop;
                Color color = Highlight(tick.Color, alpha * 0.9f, pop);

                if (vertical)
                    DrawColorRect(new Rect(bar.x - extend, center.y - ms * scale - 1.5f, bar.width + extend * 2f, 3f), color);
                else
                    DrawColorRect(new Rect(center.x + ms * scale - 1.5f, bar.y - extend, 3f, bar.height + extend * 2f), color);
            }
        }

        private static void DrawTrendMarker(Rect bar, Vector2 center, bool vertical, float maxMs, float scale)
        {
            // 최근 판정 평균: 라벨 반대쪽 가장자리에서 부드럽게 따라갑니다.
            float trendAlpha = _trend.Step(HudMotion.Now(), out float trendMs);
            if (trendAlpha <= 0f)
                return;

            float along = Mathf.Clamp(trendMs, -maxMs, maxMs) * scale;
            float outer = OffsetTrend.MarkGap + OffsetTrend.MarkLength;
            Rect mark = vertical
                ? new Rect(CustomKeySettings.JudgmentBarLeft ? bar.x - outer : bar.xMax + OffsetTrend.MarkGap, center.y - along - OffsetTrend.MarkWidth / 2f, OffsetTrend.MarkLength, OffsetTrend.MarkWidth)
                : new Rect(center.x + along - OffsetTrend.MarkWidth / 2f, bar.yMax + OffsetTrend.MarkGap, OffsetTrend.MarkWidth, OffsetTrend.MarkLength);
            float markAlpha = trendAlpha * (0.72f + 0.28f * _trend.Tightness);
            DrawColorRect(new Rect(mark.x - OffsetTrend.MarkEdge, mark.y - OffsetTrend.MarkEdge, mark.width + 2f * OffsetTrend.MarkEdge, mark.height + 2f * OffsetTrend.MarkEdge), new Color(0f, 0f, 0f, trendAlpha * 0.6f));
            DrawColorRect(mark, new Color(1f, 1f, 1f, markAlpha));
        }

        private static void EnsureLabelStyle()
        {
            if (_labelStyle == null)
                _labelStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 16 };
        }

        /// <summary>
        /// 플레이 화면에 들어오면 곡이 시작되기 전에 라벨 글자를 투명하게 한 번 그려 둡니다.
        /// 글꼴은 처음 그릴 때 읽히는데, 그대로 두면 첫 판정 순간에 게임 전체가 70ms쯤(오랜만에 켰을 때는 더 길게)
        /// 멈춰 바로 뒤 노트를 놓칩니다(2026-12-30, 멈춘 순간의 스택으로 확인).
        /// </summary>
        private static void WarmUpLabel()
        {
            if (_labelWarm)
                return;

            _labelWarm = true;
            EnsureLabelStyle();
            _labelStyle.normal.textColor = Color.clear;
            GUI.Label(new Rect(0f, 0f, Screen.width, Screen.height), LabelGlyphs, _labelStyle);
        }

        /// <summary>마지막 판정의 오차(ms)·등급 텍스트. 그림자 4방향 + 메인 텍스트.</summary>
        private static void DrawHitLabel(Rect bar, bool vertical, float now)
        {
            float elapsed = now - _lastHitTime;
            if (elapsed >= HitFadeSeconds || string.IsNullOrEmpty(_lastHitText))
                return;

            EnsureLabelStyle();

            const float labelWidth = 260f;
            const float labelHeight = 24f;
            Rect labelRect;
            if (!vertical)
            {
                _labelStyle.alignment = TextAnchor.LowerCenter;
                labelRect = new Rect(bar.center.x - labelWidth / 2f, bar.y - labelHeight - 6f, labelWidth, labelHeight);
            }
            else if (CustomKeySettings.JudgmentBarLeft)
            {
                _labelStyle.alignment = TextAnchor.MiddleLeft;
                labelRect = new Rect(bar.xMax + 10f, bar.center.y - labelHeight / 2f, labelWidth, labelHeight);
            }
            else
            {
                // 오른쪽 세로 막대는 라벨이 화면 밖으로 나가지 않게 막대 왼쪽에 붙입니다.
                _labelStyle.alignment = TextAnchor.MiddleRight;
                labelRect = new Rect(bar.x - 10f - labelWidth, bar.center.y - labelHeight / 2f, labelWidth, labelHeight);
            }

            float alpha = Mathf.Clamp01(1f - elapsed / HitFadeSeconds);
            const float shadow = 1.5f;
            _labelStyle.normal.textColor = new Color(0f, 0f, 0f, alpha * 0.8f);
            GUI.Label(new Rect(labelRect.x - shadow, labelRect.y - shadow, labelRect.width, labelRect.height), _lastHitText, _labelStyle);
            GUI.Label(new Rect(labelRect.x + shadow, labelRect.y - shadow, labelRect.width, labelRect.height), _lastHitText, _labelStyle);
            GUI.Label(new Rect(labelRect.x - shadow, labelRect.y + shadow, labelRect.width, labelRect.height), _lastHitText, _labelStyle);
            GUI.Label(new Rect(labelRect.x + shadow, labelRect.y + shadow, labelRect.width, labelRect.height), _lastHitText, _labelStyle);

            _labelStyle.normal.textColor = Highlight(_lastHitColor, alpha, HudMotion.Pop(elapsed));
            GUI.Label(labelRect, _lastHitText, _labelStyle);
        }

        /// <summary>막대 중심에서 ±halfLength(px)만큼의 판정 범위 박스.</summary>
        private static void DrawRangeBox(Rect bar, Vector2 center, bool vertical, float halfLength, Color color, bool capsule)
        {
            Rect rect = vertical
                ? new Rect(bar.x + 1f, center.y - halfLength, bar.width - 2f, halfLength * 2f)
                : new Rect(center.x - halfLength, bar.y + 1f, halfLength * 2f, bar.height - 2f);

            DrawShape(rect, color, capsule);
        }

        /// <summary>등급 색에 pop(1 → 0)만큼 흰빛을 섞습니다.</summary>
        private static Color Highlight(Color color, float alpha, float pop)
        {
            return new Color(HudMotion.Whiten(color.r, pop), HudMotion.Whiten(color.g, pop), HudMotion.Whiten(color.b, pop), alpha);
        }

        private static Color Tint(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        private static void DrawColorRect(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = Color.white;
        }

        /// <summary>사각 또는 알약(캡슐) 모양으로 rect를 칠합니다.</summary>
        private static void DrawShape(Rect rect, Color color, bool capsule)
        {
            int w = Mathf.RoundToInt(rect.width);
            int h = Mathf.RoundToInt(rect.height);
            if (!capsule || w < 2 || h < 2)
            {
                DrawColorRect(rect, color);
                return;
            }

            GUI.color = color;
            GUI.DrawTexture(rect, GetCapsuleTexture(w, h));
            GUI.color = Color.white;
        }

        /// <summary>양끝이 반원인 알약 모양의 알파 마스크 텍스처를 만들어 크기별로 캐시합니다.</summary>
        private static Texture2D GetCapsuleTexture(int w, int h)
        {
            long key = ((long)w << 32) | (uint)h;
            Texture2D cached;
            if (CapsuleTexCache.TryGetValue(key, out cached) && cached != null)
                return cached;

            // 판정 범위가 바뀔 때마다 크기가 달라지므로 캐시가 끝없이 쌓이지 않게 막습니다.
            if (CapsuleTexCache.Count > 32)
            {
                foreach (Texture2D tex in CapsuleTexCache.Values)
                    if (tex != null)
                        Object.Destroy(tex);
                CapsuleTexCache.Clear();
            }

            var texture = new Texture2D(w, h, TextureFormat.ARGB32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };

            float radius = Mathf.Min(w, h) / 2f;
            Vector2 a = w >= h ? new Vector2(radius, h / 2f) : new Vector2(w / 2f, radius);
            Vector2 b = w >= h ? new Vector2(w - radius, h / 2f) : new Vector2(w / 2f, h - radius);

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float signedDist = DistanceToSegment(new Vector2(x + 0.5f, y + 0.5f), a, b) - radius;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - signedDist) * 255f);
                    pixels[y * w + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            CapsuleTexCache[key] = texture;
            return texture;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            return Vector2.Distance(p, a + t * ab);
        }
    }
}
