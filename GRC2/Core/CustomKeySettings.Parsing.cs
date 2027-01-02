using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GRC2.Helpers;

namespace GRC2.Core
{
    public static partial class CustomKeySettings
    {
        /// <summary>
        /// 덧붙일 키: 파일에 없는 아는 키 가운데, 파일의 알 수 없는 키(오타)가 가리키는 키는 뺍니다(118차, H16).
        /// <c>AutoPaly=1</c>이 있을 때 <c>AutoPlay=0</c>을 덧붙이면, 나중에 오타를 고친 줄보다 파일 끝의 덧붙인 줄이 뒤에 있어 이깁니다(같은 키는 마지막 값).
        /// </summary>
        internal static List<string> KeysToAppend(Dictionary<string, string> values)
        {
            var keys = FindMissingKeys(values);
            if (values == null || keys.Count == 0)
                return keys;
            foreach (var key in values.Keys)
            {
                if (KnownKeys.Contains(key))
                    continue;
                string suggested = SuggestKnownKey(key);
                if (suggested != null)
                    keys.Remove(suggested);
            }
            return keys;
        }

        /// <summary>
        /// 덧붙일 글: 새 설정 파일과 같은 설명 주석과 기본값 줄입니다. 줄바꿈은 파일이 쓰던 것(CRLF/LF)을 따르고,
        /// 파일이 줄바꿈 없이 끝났으면 먼저 줄을 바꿉니다.
        /// </summary>
        internal static string BuildMissingKeysBlock(IList<string> keys, string existingText)
        {
            if (keys == null || keys.Count == 0)
                return string.Empty;
            string text = existingText ?? string.Empty;
            string newline = DetectNewline(text);

            var sb = new StringBuilder();
            if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal))
                sb.Append(newline);
            sb.Append(newline);
            sb.Append("# --- 모드가 새 버전에서 생긴 설정을 덧붙였습니다(파일에 없던 키, 기본값이라 동작은 그대로) ---").Append(newline);
            foreach (var key in KnownKeyOrder)
            {
                if (!keys.Contains(key))
                    continue;
                int line = FindDefaultLine(key);
                if (line < 0)
                    continue;
                foreach (var comment in DefaultCommentsFor(line))
                    sb.Append(comment).Append(newline);
                sb.Append(DefaultLines[line]).Append(newline);
            }
            return sb.ToString();
        }

        internal static string DetectNewline(string text)
        {
            if (string.IsNullOrEmpty(text))
                return Environment.NewLine;
            if (text.IndexOf("\r\n", StringComparison.Ordinal) >= 0)
                return "\r\n";
            return text.IndexOf('\n') >= 0 ? "\n" : Environment.NewLine;
        }

        private static int FindDefaultLine(string key)
        {
            string prefix = key + "=";
            for (int i = 0; i < DefaultLines.Length; i++)
            {
                if (DefaultLines[i].StartsWith(prefix, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        /// <summary>키 줄 바로 위의 설명 주석. 바로 위가 다른 키 줄이면(예: NoteSpeedChaosMax) 그 위의 주석을 씁니다.</summary>
        private static List<string> DefaultCommentsFor(int keyLine)
        {
            int i = keyLine - 1;
            while (i >= 0 && DefaultLines[i].Length > 0 && !DefaultLines[i].StartsWith("#", StringComparison.Ordinal))
                i--;
            var comments = new List<string>();
            for (; i >= 0 && DefaultLines[i].StartsWith("#", StringComparison.Ordinal); i--)
                comments.Add(DefaultLines[i]);
            comments.Reverse();
            return comments;
        }

        /// <summary>
        /// 빠진 키를 파일 끝에 덧붙입니다(118차, H16). UTF-8(또는 ASCII)로 읽힌 파일만 고칩니다. CP949·Shift-JIS·UTF-16 파일에 UTF-8 글을 붙이면 깨지기 때문입니다.
        /// 읽은 뒤 파일이 바뀌었으면(에디터가 저장 중) 붙이지 않습니다. 실패해도 설정 값에는 영향이 없습니다.
        /// </summary>
        internal static bool TryAppendMissingKeys(string filePath, string existingText, string encodingName,
            Dictionary<string, string> values, out List<string> appended)
        {
            appended = null;
            try
            {
                var keys = KeysToAppend(values);
                if (keys.Count == 0 || encodingName != Helpers.TextFileDecoder.Utf8Name)
                    return false;

                string current = Helpers.TextFileDecoder.DecodeWithName(File.ReadAllBytes(filePath), out string currentEncoding);
                if (currentEncoding != encodingName || !string.Equals(current, existingText, StringComparison.Ordinal))
                    return false;

                AtomicFile.WriteAllText(filePath, existingText + BuildMissingKeysBlock(keys, existingText), Utf8NoBom);
                appended = keys;
                return true;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogWarning(ex, "[CustomKeySettings]", "빠진 키 덧붙이기 실패(설정 값은 그대로)");
                return false;
            }
        }

        /// <summary>
        /// 파일을 읽고, 읽기 전후의 수정 시각(<paramref name="writeTimeUtc"/>)이 같을 때만 true를 돌려줍니다(2026-12-09, 57차 감사, R33).
        /// 시각을 읽지 못하면(<see cref="DateTime.MinValue"/>) 비교할 수 없으니 읽은 내용을 그대로 씁니다. 읽기 예외는 그대로 던집니다.
        /// </summary>
        internal static bool TryReadStable(string filePath, Func<string, DateTime> writeTimeUtc, out byte[] bytes)
        {
            DateTime before = writeTimeUtc(filePath);
            bytes = File.ReadAllBytes(filePath);
            DateTime after = writeTimeUtc(filePath);
            if (before == DateTime.MinValue || after == DateTime.MinValue)
                return true;
            if (before == after)
                return true;
            bytes = null;
            return false;
        }

        /// <summary>
        /// 알 수 없는 키와 가장 가까운 아는 키를 찾습니다(2026-12-09, 57차 감사, R33). 대소문자·밑줄·하이픈·공백을 무시하고 같으면 그 키,
        /// 아니면 편집 거리(이웃 글자 바꿈 포함) 2 이하에서 가장 가까운 키(같으면 새 설정 파일 순서로 앞선 키)를, 없으면 null을 돌려줍니다.
        /// 예전에는 <c>AutoPaly=1</c>처럼 쓰면 "알 수 없는 키"라고만 해 어느 키를 잘못 썼는지 직접 찾아야 했습니다.
        /// </summary>
        internal static string SuggestKnownKey(string unknownKey)
        {
            string normalized = NormalizeKey(unknownKey);
            if (normalized.Length == 0)
                return null;

            string best = null;
            int bestDistance = int.MaxValue;
            foreach (var known in KnownKeyOrder)
            {
                int distance = EditDistance(normalized, NormalizeKey(known));
                if (distance < bestDistance)
                {
                    best = known;
                    bestDistance = distance;
                }
            }

            return bestDistance <= 2 ? best : null;
        }

        private static string NormalizeKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;
            var sb = new StringBuilder(key.Length);
            foreach (char c in key)
            {
                if (c == '_' || c == '-' || char.IsWhiteSpace(c))
                    continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>최적 문자열 정렬 거리(삽입·삭제·바꿈·이웃 글자 맞바꿈 각 1).</summary>
        private static int EditDistance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int value = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        value = Math.Min(value, d[i - 2, j - 2] + 1);
                    d[i, j] = value;
                }
            }
            return d[a.Length, b.Length];
        }

        /// <summary>
        /// "키=값" 줄을 읽습니다. 빈 줄과 <c>#</c>·<c>//</c>로 시작하는 줄은 주석입니다. 값 뒤의 줄 끝 주석(공백 뒤 <c>#</c>·<c>//</c>)은 떼어 냅니다(H3b).
        /// 예전에는 <c>AutoPlay=1 # 켜기</c>처럼 쓰면 값 전체("1 # 켜기")가 알 수 없는 값이 되어 기본값으로 돌아갔습니다.
        /// 같은 키가 여러 번 있으면 마지막 값을 쓰고 <paramref name="duplicateKeys"/>에 한 번씩 적습니다.
        /// </summary>
        internal static Dictionary<string, string> ParseLines(string text, out List<string> duplicateKeys)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            duplicateKeys = new List<string>();
            if (string.IsNullOrEmpty(text))
                return values;

            var seenDuplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || IsCommentLine(trimmed))
                        continue;

                    var idx = trimmed.IndexOfAny(KeyValueSeparators);
                    if (idx <= 0)
                        continue;

                    var key = trimmed.Substring(0, idx).Trim();
                    if (values.ContainsKey(key) && seenDuplicates.Add(key))
                        duplicateKeys.Add(key);
                    values[key] = StripInlineComment(trimmed.Substring(idx + 1));
                }
            }

            return values;
        }

        /// <summary>값 뒤의 줄 끝 주석을 뗍니다. 공백 뒤의 <c>#</c>·<c>//</c>만 주석으로 봅니다(<c>1#x</c>나 값 맨 앞의 <c>#</c>는 값의 일부라 잘못된 값으로 경고됨).</summary>
        internal static string StripInlineComment(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            for (int i = 0; i < value.Length; i++)
            {
                if (IsInlineCommentStart(value, i))
                    return value.Substring(0, i).Trim();
            }

            return value.Trim();
        }

        private static bool IsCommentLine(string trimmed) =>
            trimmed.StartsWith("#", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal);

        private static bool IsInlineCommentStart(string value, int index)
        {
            if (index <= 0 || !char.IsWhiteSpace(value[index - 1]))
                return false;
            return value[index] == '#' ||
                (value[index] == '/' && index + 1 < value.Length && value[index + 1] == '/');
        }

        /// <summary>파일에 없는 아는 키를 새 설정 파일 순서로 돌려줍니다.</summary>
        internal static List<string> FindMissingKeys(Dictionary<string, string> values)
        {
            var missing = new List<string>();
            foreach (var key in KnownKeyOrder)
            {
                if (values == null || !values.ContainsKey(key))
                    missing.Add(key);
            }
            return missing;
        }

        /// <summary>오타나 옛 키를 조용히 무시하면 설정이 안 먹는 이유를 알 수 없으므로 한 번씩 알리고, 유효한 키가 하나라도 있는지 반환합니다(H3).</summary>
        private static bool WarnUnknownKeysAndCheckKnown(Dictionary<string, string> values)
        {
            bool hasKnownKey = false;
            foreach (var key in values.Keys)
            {
                if (KnownKeys.Contains(key))
                {
                    hasKnownKey = true;
                    continue;
                }

                string suggestion = SuggestKnownKey(key);
                ModLog.SafeWarning(suggestion != null
                    ? $"[CustomKeySettings] 알 수 없는 설정 키를 무시합니다: {key} ({suggestion}을(를) 쓰려던 것이면 이름을 고치세요)"
                    : $"[CustomKeySettings] 알 수 없는 설정 키를 무시합니다: {key}");
            }
            return hasKnownKey;
        }

        /// <summary>
        /// 참: true, 트루, 참, 켜기, 켜짐, 활성화, on, 1, enable, enabled, y, yes
        /// 거짓: false, 폴스, 거짓, 비활성화, 끄기, 꺼짐, off, 0, disable, disabled, n, no
        /// 라벨 표현식 파싱
        /// </summary>
        public static bool ParseBool(Dictionary<string, string> values, string key, bool fallback)
        {
            if (!values.TryGetValue(key, out var raw))
                return fallback;

            if (TryParseBoolKeyword(raw, out bool value))
                return value;

            if (!string.IsNullOrWhiteSpace(raw))
                ModLog.SafeWarning($"[CustomKeySettings] {key}={raw} 은(는) 알 수 없는 값이라 기본값 {fallback}을 씁니다.");

            return fallback;
        }

        public static bool ParseBool(string raw, bool fallback)
        {
            return TryParseBoolKeyword(raw, out bool value) ? value : fallback;
        }

        // info.txt와 같은 구분자. "AutoPlay: 1"은 예전에 조용히 무시됐습니다.
        private static readonly char[] KeyValueSeparators = { '=', ':', '＝', '：' };

        /// <summary>커스텀 모드들이 같은 뜻으로 읽는 낱말. 한 모드의 config.txt에서 되던 낱말이 다른 모드에서 "알 수 없는 값"이 되지 않게 목록을 맞춘다.</summary>
        private static readonly Dictionary<string, bool> BoolKeywords = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "1", true }, { "true", true }, { "t", true }, { "on", true }, { "yes", true },
            { "y", true }, { "enable", true }, { "enabled", true }, { "켜기", true }, { "켜짐", true },
            { "켬", true }, { "사용", true }, { "활성", true }, { "활성화", true }, { "참", true },
            { "트루", true }, { "예", true }, { "是", true }, { "开", true }, { "开启", true },
            { "启用", true }, { "对", true }, { "オン", true }, { "有効", true },
            { "0", false }, { "false", false }, { "f", false }, { "off", false }, { "no", false },
            { "n", false }, { "disable", false }, { "disabled", false }, { "끄기", false }, { "꺼짐", false },
            { "끔", false }, { "미사용", false }, { "사용안함", false }, { "사용 안함", false }, { "사용 안 함", false },
            { "비활성", false }, { "비활성화", false }, { "거짓", false }, { "폴스", false }, { "아니오", false },
            { "아니요", false }, { "否", false }, { "关", false }, { "关闭", false }, { "禁用", false },
            { "错", false }, { "オフ", false }, { "無効", false },
        };

        private static bool TryParseBoolKeyword(string raw, out bool value)
        {
            value = false;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            return BoolKeywords.TryGetValue(NormalizeNumberText(raw.Trim()), out value);
        }

        /// <summary>
        /// 숫자 값을 표준 모양으로 바꿉니다(126차 감사, 알려진_문제 H17). 일본어 입력기의 전각 숫자·기호(<c>１．５</c>, <c>－</c>, <c>＋</c>, <c>，</c>)는 보통 글자로,
        /// 쉼표가 하나뿐이고 마침표가 없으면 그 쉼표를 소수점으로 봅니다(독일어·프랑스어 등 쉼표 소수점 지역의 <c>1,5</c>). 예전에는 둘 다 "숫자가 아님"으로 기본값을 썼습니다.
        /// 천 단위 쉼표(<c>1,000</c>)는 이 설정들의 범위(최대 200)에 맞지 않아 1로 읽힙니다 — 읽은 값을 로그에 남깁니다.
        /// 바꿀 것이 없으면 같은 문자열을 돌려줍니다.
        /// </summary>
        internal static string NormalizeNumberText(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return raw;

            char[] chars = null;
            int commas = 0, dots = 0, commaAt = -1;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                char mapped = NormalizeNumberChar(c);
                if (mapped != c)
                {
                    if (chars == null) chars = raw.ToCharArray();
                    chars[i] = mapped;
                }
                if (mapped == ',') { commas++; commaAt = i; }
                else if (mapped == '.') dots++;
            }

            if (commas == 1 && dots == 0)
            {
                if (chars == null) chars = raw.ToCharArray();
                chars[commaAt] = '.';
            }
            return chars == null ? raw : new string(chars);
        }

        private static char NormalizeNumberChar(char c)
        {
            if (c >= '０' && c <= '９') return (char)(c - '０' + '0');
            switch (c)
            {
                case '．': return '.';
                case '，': return ',';
                case '－':
                case '−': return '-';
                case '＋': return '+';
                default: return c;
            }
        }

        /// <summary>
        /// 실수를 읽고 허용 범위로 맞춥니다. NaN과 무한대는 읽지 않은 것으로 보고 기본값을 씁니다(H3).
        /// 키가 없으면 조용히 기본값을 씁니다.
        /// </summary>
        private static float ParseRangedFloat(Dictionary<string, string> values, string key, float fallback, float min, float max)
        {
            if (!values.TryGetValue(key, out var raw))
                return fallback;

            string text = NormalizeNumberText(raw);
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ||
                float.IsNaN(parsed) || float.IsInfinity(parsed))
            {
                ModLog.SafeWarning($"[CustomKeySettings] {key}={raw} 은(는) 숫자가 아니라 기본값 {Num(fallback)}을 씁니다.");
                return fallback;
            }

            if (!string.Equals(text, raw, StringComparison.Ordinal))
                ModLog.SafeInfo($"[CustomKeySettings] {key}={raw} 을(를) {Num(parsed)}(으)로 읽었습니다. 소수점은 마침표(.)로 적어 주세요.");

            if (parsed < min || parsed > max)
            {
                float clamped = Math.Max(min, Math.Min(max, parsed));
                ModLog.SafeWarning($"[CustomKeySettings] {key}={raw} 은(는) 허용 범위 {Num(min)}~{Num(max)}를 벗어나 {Num(clamped)}로 맞춥니다.");
                return clamped;
            }

            return parsed;
        }
    }
}
