using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MelonLoader;
using TMPro;
using UnityEngine;

namespace GRC2.Core
{
    /// <summary>
    /// 결과 화면에서 커스텀 곡 제목 한자가 □로 보인다는 보고(2026-11-24, 알려진_문제 L2)를 조사하는 임시 진단입니다.
    /// TMP는 글자를 fallback 폰트(msyh)로 그렸다고 답하는데 화면에는 □가 보여서, 화면에 있는 모든 글자 칸의
    /// 글자별 폰트·머티리얼·아틀라스 상태를 남기고 결과 화면을 캡처합니다. 원인을 고치면 지웁니다.
    ///
    /// 릴리즈에 들어가도 부담이 없도록 게임 실행당 한 번(첫 커스텀 곡 결과 화면)만 돌고, 캡처는 같은 파일
    /// (<c>UserData/GRC2/result_screen_last.png</c>)에 덮어씁니다(2026-11-25). 예전에는 결과 화면마다 새 PNG가 쌓였습니다.
    /// 게임 자료로 확인한 사실: 결과 제목 머티리얼 <c>FOTK-YDBackjaeM SDF_ResultMusicName</c>은 UNDERLAY_ON
    /// (_UnderlayDilate -1, _UnderlaySoftness 1, 오프셋 -0.47), 게임 폰트 _GradientScale 5(패딩 4)이고
    /// 우리 fallback은 샘플 72·패딩 9(_GradientScale 10)입니다(알려진_문제 L2).
    /// </summary>
    internal static class ResultScreenDiagnostics
    {
        private const string Prefix = "[결과 화면 진단]";
        private const string CaptureFileName = "result_screen_last.png";
        private const float ActivateTimeoutSeconds = 5f;
        private const float CaptureDelaySeconds = 3f;
        private static bool _started;

        public static void Run(TextMeshProUGUI title)
        {
            // 일반 플레이에서는 불필요한 FindObjectsOfTypeAll·스크린샷·UserData/GRC2 생성을 피하기 위해
            // VerboseLog=1일 때만 진단을 수행합니다(알려진_문제 L2 조사 시 활성화).
            if (_started || !CustomKeySettings.VerboseLog) return;
            _started = true;
            try
            {
                MelonCoroutines.Start(RunCoroutine(title));
            }
            catch (Exception ex)
            {
                _started = false;
                Helpers.ModLog.Warning($"{Prefix} 진단 코루틴 시작 실패: {ex.Message}", ex);
            }
        }

        private static IEnumerator RunCoroutine(TextMeshProUGUI title)
        {
            // 제목이 페이드 연출 뒤에 켜질 수 있어 최대 5초까지 활성화를 기다린 뒤, 결과 연출이 자리 잡도록 3초 더 기다립니다.
            float deadline = Time.realtimeSinceStartup + ActivateTimeoutSeconds;
            do { yield return null; }
            while (title != null && !title.isActiveAndEnabled && Time.realtimeSinceStartup < deadline);

            if (title == null)
            {
                _started = false;
                yield break;
            }

            float captureAt = Time.realtimeSinceStartup + CaptureDelaySeconds;
            while (title != null && Time.realtimeSinceStartup < captureAt)
                yield return null;

            if (title == null)
            {
                // 기다리는 사이 결과 화면을 벗어났습니다(제목 오브젝트가 파괴됨). 다른 화면을 기록하지 않고 다음 결과 화면에서 다시 합니다.
                _started = false;
                yield break;
            }

            try
            {
                LogAllTexts();
                CaptureScreen();
            }
            catch (Exception ex)
            {
                Helpers.ModLog.Warning($"{Prefix} 실패: {ex.Message}", ex);
            }
        }

        private static void LogAllTexts()
        {
            int scanned = 0;
            foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text == null || !IsScannableActiveText(text, text.isActiveAndEnabled, text.text))
                    continue;

                scanned++;
                LogTmpText(text, text.text);
            }

            foreach (var legacy in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Text>())
            {
                if (legacy == null || !IsScannableActiveText(legacy, legacy.isActiveAndEnabled, legacy.text))
                    continue;

                scanned++;
                LogLegacyText(legacy);
            }

            MelonLogger.Msg($"{Prefix} 비ASCII 글자가 있는 활성 글자 칸 {scanned}개를 기록했습니다.");
        }

        private static bool IsScannableActiveText(Component component, bool isActiveAndEnabled, string value) =>
            component.gameObject != null &&
            component.gameObject.scene.isLoaded &&
            isActiveAndEnabled &&
            !string.IsNullOrEmpty(value) &&
            HasNonAscii(value);

        private static void LogTmpText(TMP_Text text, string s)
        {
            text.ForceMeshUpdate();
            var fontName = text.font != null ? text.font.name : null;
            var matName = text.fontSharedMaterial != null ? text.fontSharedMaterial.name : null;
            MelonLogger.Msg($"{Prefix} 글자 칸 {PathOf(text.transform)}: '{s}' 폰트 {fontName}, 머티리얼 {matName}");

            var info = text.textInfo;
            if (info != null && info.characterInfo != null)
            {
                int limit = Math.Min(info.characterCount, info.characterInfo.Length);
                for (int i = 0; i < limit; i++)
                {
                    var ch = info.characterInfo[i];
                    if (ch.character < 0x80) continue;
                    MelonLogger.Msg($"{Prefix}   {DescribeChar(ch)}");
                }
            }
        }

        private static void LogLegacyText(UnityEngine.UI.Text legacy)
        {
            var legacyFont = legacy.font;
            var legacyFontName = legacyFont != null ? legacyFont.name : null;
            var legacyDynamic = legacyFont != null ? legacyFont.dynamic.ToString() : "";
            MelonLogger.Msg($"{Prefix} 일반 Text {PathOf(legacy.transform)}: '{legacy.text}' 폰트 {legacyFontName}(dynamic {legacyDynamic})");
        }

        private static string DescribeChar(TMP_CharacterInfo ch)
        {
            var sb = new StringBuilder();
            sb.Append(ch.character).Append("(U+").Append(((int)ch.character).ToString("X4")).Append(") ");
            sb.Append("보임 ").Append(ch.isVisible).Append(", 폰트 ").Append(ch.fontAsset != null ? ch.fontAsset.name : "없음");

            AppendGlyphDetails(sb, ch);
            AppendMaterialDetails(sb, ch.material);
            return sb.ToString();
        }

        private static void AppendGlyphDetails(StringBuilder sb, TMP_CharacterInfo ch)
        {
            var glyph = ch.textElement?.glyph;
            if (glyph == null)
                return;

            var r = glyph.glyphRect;
            sb.Append(", 글리프 #").Append(glyph.index).Append(" 아틀라스 ").Append(glyph.atlasIndex)
              .Append(" 칸 ").Append(r.x).Append(',').Append(r.y).Append(' ').Append(r.width).Append('x').Append(r.height);

            var atlas = ch.fontAsset != null && ch.fontAsset.atlasTextures != null &&
                        glyph.atlasIndex >= 0 && glyph.atlasIndex < ch.fontAsset.atlasTextures.Length
                ? ch.fontAsset.atlasTextures[glyph.atlasIndex] : null;
            sb.Append(", 아틀라스 텍스처 ").Append(atlas != null ? $"{atlas.name}#{atlas.GetInstanceID()} {atlas.width}x{atlas.height} {atlas.format}" : "없음");
            sb.Append(", 칸 알파 ").Append(DescribeAlpha(atlas, r));
        }

        private static void AppendMaterialDetails(StringBuilder sb, Material mat)
        {
            if (mat == null)
                return;

            var tex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            var shaderName = mat.shader != null ? mat.shader.name : null;
            sb.Append(", 그린 머티리얼 ").Append(mat.name).Append(" 셰이더 ").Append(shaderName)
              .Append(" _MainTex ").Append(tex != null ? $"{tex.name}#{tex.GetInstanceID()}" : "없음")
              .Append(" _GradientScale ").Append(GetFloat(mat, "_GradientScale"))
              .Append(" _UnderlayDilate ").Append(GetFloat(mat, "_UnderlayDilate"))
              .Append(" _UnderlaySoftness ").Append(GetFloat(mat, "_UnderlaySoftness"))
              .Append(" _ScaleRatioC ").Append(GetFloat(mat, "_ScaleRatioC"))
              .Append(" 키워드 ").Append(string.Join("|", mat.shaderKeywords ?? Array.Empty<string>()));
        }

        private static string GetFloat(Material mat, string name)
            => mat.HasProperty(name) ? mat.GetFloat(name).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "-";

        /// <summary>글리프 칸의 알파 최댓값·평균. 0이면 아틀라스에 글자가 안 그려진 것.</summary>
        private static string DescribeAlpha(Texture2D atlas, UnityEngine.TextCore.GlyphRect r)
        {
            if (atlas == null || r.width <= 0 || r.height <= 0) return "-";
            try
            {
                if (!atlas.isReadable) return "읽기 불가";
                var pixels = atlas.GetPixels(r.x, r.y, r.width, r.height);
                float max = 0f, sum = 0f;
                foreach (var p in pixels)
                {
                    if (p.a > max) max = p.a;
                    sum += p.a;
                }
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "최대 {0:0.00} 평균 {1:0.00}", max, sum / pixels.Length);
            }
            catch (Exception ex)
            {
                return "실패(" + ex.Message + ")";
            }
        }

        private static void CaptureScreen()
        {
            string folder = Helpers.PathHelper.ResolveModDataFolder(null);
            if (folder == null)
                return;
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, CaptureFileName);
            ScreenCapture.CaptureScreenshot(path);
            MelonLogger.Msg($"{Prefix} 결과 화면 캡처: {path}");
        }

        private static bool HasNonAscii(string s)
        {
            foreach (char c in s)
                if (c >= 0x80) return true;
            return false;
        }

        private static string PathOf(Transform t)
        {
            var names = new List<string>();
            for (; t != null && names.Count < 6; t = t.parent)
                names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
