using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MelonLoader;
using GRC2.Helpers;

namespace GRC2.Parsers
{
    /// <summary>
    /// hwa 폴더의 txt 파일에서 곡 정보를 파싱하는 클래스
    /// </summary>
    public static class SongInfoParser
    {
        /// <summary>
        /// 크레딧 줄의 키와 저장할 칸입니다. 곡 선택 상세 패널의 칸 순서(아티스트·작사·작곡·편곡·채보·CD·원작 게임)를 따릅니다.
        /// 작곡가/composer는 예전에는 아티스트로 읽었지만, 상세 패널에 작곡 칸이 따로 있어 작곡으로 읽습니다.
        /// "artistid"는 아티스트 키 뒤에 구분자가 아닌 글자가 붙으므로 여기서 걸리지 않고 캐릭터 필드로 갑니다.
        /// 공백도 구분자라서 "원작 게임"보다 "원작"이 먼저 있으면 값이 "게임 : …"으로 읽힙니다. 여러 단어 키를 앞에 둡니다.
        /// </summary>
        private static readonly (string Label, Regex Pattern, Action<SongInfo, string> Assign)[] CreditFields =
        {
            ("아티스트", CreditPattern("아티스트|artist|アーティスト|艺术家|藝術家|曲师|曲師"), (info, value) => info.Artist = value),
            ("작사", CreditPattern("작사가|작사|lyricist|lyrics|作詞|作词"), (info, value) => info.Lyricist = value),
            ("작곡", CreditPattern("작곡가|작곡|composer|作曲"), (info, value) => info.Composer = value),
            ("편곡", CreditPattern("편곡가|편곡|arranger|arrange|編曲|编曲"), (info, value) => info.Arranger = value),
            ("채보", CreditPattern("채보자|채보|charter|譜面制作者|譜面制作|譜面"), (info, value) => info.Charter = value),
            ("수록 CD", CreditPattern(@"수록\s*cd|수록\s*앨범|収録\s*cd|cd\s*title|cd"), (info, value) => info.CdTitle = value),
            ("원작 게임", CreditPattern(@"원작\s*게임|원작|게임|game\s*title|game|原作"), (info, value) => info.GameTitle = value)
        };

        private static readonly char[] DifficultySeparators = { ',', '，', '|', ';' };
        private static readonly char[] KeyValueSeparators = { ':', '=', '：', '＝' };

        private static readonly Regex TitleRegex =
            new Regex(@"^#?(곡\s*제목|곡명|제목|title|name|曲名|歌名|曲目|标题|標題|タイトル)(?>\s*[:=：＝]\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DifficultyRegex =
            new Regex(@"^#?(난이도|difficulty|level|难度|難度|難易度|レベル)(?>\s*[:=：＝]\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex CharacterRegex =
            new Regex(@"^#?(캐릭터|character|artistid)(?>\s*[:=：＝]\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DifficultyNumberRegex =
            new Regex(@"^#?(easy|normal|hard|expert)(?>\s*[:=：＝]\s*|\s+)([0-9]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>구분자 없이 난이도 이름으로 시작하는 줄(<c>expert 하</c>). 숫자가 아니어서 쓰지 못한 것을 알리는 데만 씁니다.</summary>
        private static readonly Regex DifficultyKeyRegex =
            new Regex(@"^#?(easy|normal|hard|expert)\s+\S+$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static Regex CreditPattern(string keys)
        {
            return new Regex(@"^#?(" + keys + @")(?>\s*[:=：＝]\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>
        /// txt 파일에서 곡 정보를 파싱
        /// </summary>
        /// <param name="filePath">txt 파일 경로</param>
        /// <returns>파싱된 곡 정보</returns>
        public static SongInfo ParseTxtFile(string filePath)
        {
            // 예전에는 File.Exists로 먼저 확인했지만, 호출하는 쪽(앨범 스캔)은 방금 열거한 파일을 넘기므로 거의 항상 있고
            // 확인 한 번이 읽기만큼 비쌌습니다(1000곡 측정에서 약 60ms, P43). 없으면 읽기가 던지는 예외로 같은 경고를 남깁니다.
            try
            {
                ModLog.Verbose($"[SongInfoParser] 곡 정보 파일 파싱 시작: {Path.GetFileName(filePath)}");

                string text = ReadFileText(filePath);
                var songInfo = ParseText(text);

                LogIgnoredLines(filePath, songInfo.IgnoredLines);
                LogParsedSummary(songInfo);
                return songInfo;
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is ArgumentException)
            {
                MelonLogger.Warning($"[SongInfoParser] 파일을 찾을 수 없습니다: {filePath}");
                return new SongInfo();
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[SongInfoParser]", "곡 정보 파싱 오류");
                return new SongInfo();
            }
        }

        /// <summary>
        /// 텍스트 내용에서 곡 정보를 파싱합니다.
        /// </summary>
        /// <param name="text">곡 정보 텍스트</param>
        /// <returns>파싱된 곡 정보</returns>
        public static SongInfo ParseText(string text)
        {
            var songInfo = new SongInfo();
            if (string.IsNullOrEmpty(text))
                return songInfo;

            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmedLine = StripInlineComment(line);
                    if (string.IsNullOrWhiteSpace(trimmedLine))
                        continue;

                    ApplyMetadataLine(trimmedLine, songInfo);
                }
            }

            return songInfo;
        }

        private static string ReadFileText(string filePath)
        {
            // BOM이 있으면 그 인코딩을, 없으면 UTF-8·CP949·Shift-JIS 중 맞는 것을 씁니다(TextFileDecoder, G2).
            string text = Helpers.TextFileDecoder.DecodeWithName(Helpers.TextFileDecoder.ReadAllBytesShared(filePath), out string encodingName);
            if (encodingName != Helpers.TextFileDecoder.Utf8Name && encodingName != Helpers.TextFileDecoder.Utf16Name && encodingName != Helpers.TextFileDecoder.Utf32Name)
            {
                string name = Path.GetFileName(Path.GetDirectoryName(filePath)) + "/" + Path.GetFileName(filePath);
                const string advice = "메모장에서 '다른 이름으로 저장 → 인코딩 UTF-8'로 다시 저장하세요.";
                if (Helpers.TextFileDecoder.IsReadable(encodingName))
                    MelonLogger.Msg($"[SongInfoParser] {name}은(는) UTF-8이 아니라 {encodingName}로 읽었습니다. 제목이 이상하면 {advice}");
                else
                    MelonLogger.Warning($"[SongInfoParser] {name}의 글자가 깨져 있습니다(UTF-8·CP949·Shift-JIS 모두 아님). {advice}");
            }
            return text;
        }

        private static string StripInlineComment(string line)
        {
            string trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("//", StringComparison.Ordinal))
                return string.Empty;

            int commentIndex = trimmed.IndexOf("//", StringComparison.Ordinal);
            if (commentIndex >= 0)
            {
                // 키=값 구분자(:, =, ：) 뒤의 값 영역에 등장하는 "//"(예: "Chronomia // Lime", URL)은 보존하고,
                // 구분자가 없거나 구분자 앞의 "//"는 기존 호환성(SongInfoStreamReadingTests)대로 인라인 주석으로 잘라냅니다.
                int sepIndex = trimmed.IndexOfAny(KeyValueSeparators);
                if (sepIndex < 0 || commentIndex < sepIndex)
                    trimmed = trimmed.Substring(0, commentIndex).Trim();
            }

            return trimmed;
        }

        private static void ApplyMetadataLine(string trimmedLine, SongInfo songInfo)
        {
            trimmedLine = Helpers.TextFileDecoder.Compose(trimmedLine);

            var titleMatch = TitleRegex.Match(trimmedLine);
            if (titleMatch.Success)
            {
                songInfo.Title = titleMatch.Groups[2].Value.Trim();
                ModLog.Verbose($"[SongInfoParser] 곡 제목 파싱: '{songInfo.Title}'");
                return;
            }

            if (TryApplyCreditLineCore(trimmedLine, songInfo, out string creditLabel, out string creditValue))
            {
                ModLog.Verbose($"[SongInfoParser] {creditLabel}: {creditValue}");
                return;
            }

            var difficultyMatch = DifficultyRegex.Match(trimmedLine);
            if (difficultyMatch.Success)
            {
                ApplyDifficultyListLine(difficultyMatch.Groups[2].Value.Trim(), trimmedLine, songInfo);
                return;
            }

            var characterMatch = CharacterRegex.Match(trimmedLine);
            if (characterMatch.Success)
            {
                songInfo.Character = characterMatch.Groups[2].Value.Trim();
                ModLog.Verbose($"[SongInfoParser] 캐릭터(ArtistID): {songInfo.Character}");
                return;
            }

            var difficultyNumberMatch = DifficultyNumberRegex.Match(ToAsciiDigits(trimmedLine));
            if (difficultyNumberMatch.Success &&
                int.TryParse(difficultyNumberMatch.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int difficultyNumber))
            {
                var difficultyName = CanonicalDifficultyKey(difficultyNumberMatch.Groups[1].Value);
                songInfo.DifficultyNumbers[difficultyName] = difficultyNumber;
                ModLog.Verbose($"[SongInfoParser] 난이도 숫자 매핑: {difficultyName} = {difficultyNumber}");
                return;
            }

            if (LooksLikeSetting(trimmedLine))
                AddIgnoredLine(songInfo, trimmedLine);
        }

        private static void ApplyDifficultyListLine(string difficultyStr, string trimmedLine, SongInfo songInfo)
        {
            var parts = difficultyStr.Split(DifficultySeparators, StringSplitOptions.RemoveEmptyEntries);
            var difficulties = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                var trimmed = parts[i].Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    difficulties.Add(trimmed);
            }
            songInfo.Difficulties = difficulties;
            ModLog.Verbose($"[SongInfoParser] 난이도 목록: {string.Join(", ", songInfo.Difficulties)}");
            // "난이도 : 10"은 레벨을 적은 것으로 보이지만 이 칸은 난이도 이름 목록이라 화면에 나오지 않습니다.
            if (difficulties.Exists(CharacterNames.IsNumericToken))
                AddIgnoredLine(songInfo, trimmedLine);
        }

        private static void AddIgnoredLine(SongInfo songInfo, string line)
        {
            if (songInfo.IgnoredLines == null)
                songInfo.IgnoredLines = new List<string>();
            songInfo.IgnoredLines.Add(line);
        }

        /// <summary>일본어 입력기로 친 전각 숫자(０~９)를 보통 숫자로 바꿉니다. 없으면 같은 문자열을 돌려줍니다.</summary>
        private static string ToAsciiDigits(string line)
        {
            int at = 0;
            while (at < line.Length && (line[at] < '０' || line[at] > '９'))
                at++;
            if (at == line.Length)
                return line;

            var chars = line.ToCharArray();
            for (int i = at; i < chars.Length; i++)
            {
                if (chars[i] >= '０' && chars[i] <= '９')
                    chars[i] = (char)(chars[i] - '０' + '0');
            }
            return new string(chars);
        }

        /// <summary>
        /// 어떤 규칙에도 걸리지 않은 줄이 "키 = 값"으로 적은 것인지 봅니다(G4). 값이 빈 줄(양식에서 비워 둔 칸), 구분자가 없는 문장,
        /// 주소(<c>https://…</c>)는 일부러 적은 것이 아니므로 알리지 않습니다.
        /// </summary>
        private static bool LooksLikeSetting(string line)
        {
            int separator = line.IndexOfAny(KeyValueSeparators);
            if (separator < 0)
                return DifficultyKeyRegex.IsMatch(line);
            return separator > 0 &&
                   separator < line.Length - 1 &&
                   string.CompareOrdinal(line, separator, "://", 0, 3) != 0;
        }

        internal static string CanonicalDifficultyKey(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;
            for (int i = 0; i < SongInfo.DifficultyKeys.Length; i++)
            {
                string key = SongInfo.DifficultyKeys[i];
                if (string.Equals(raw, key, StringComparison.OrdinalIgnoreCase))
                    return key;
            }
            return raw;
        }

        private static void LogIgnoredLines(string filePath, List<string> ignored)
        {
            if (ignored == null || ignored.Count == 0)
                return;
            string name = Path.GetFileName(Path.GetDirectoryName(filePath)) + "/" + Path.GetFileName(filePath);
            int limit = Math.Min(3, ignored.Count);
            var sb = new StringBuilder();
            for (int i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(ignored[i]);
            }
            MelonLogger.Warning($"[SongInfoParser] {name}에서 쓰지 못한 줄 {ignored.Count}개: {sb}. " +
                "키 이름이 맞는지, 난이도가 숫자인지(예: expert = 10) 확인하세요. 메모라면 줄 앞에 //를 붙이면 됩니다.");
        }

        private static void LogParsedSummary(SongInfo songInfo)
        {
            ModLog.Verbose($"[SongInfoParser] 곡 정보 파싱 완료 - 제목: {songInfo.Title}, 아티스트: {songInfo.Artist}, 난이도: {string.Join(", ", songInfo.Difficulties)}");
            if (songInfo.DifficultyNumbers.Count > 0)
            {
                // 보간 구멍 안에서 포맷해 VerboseLog=0일 때 LINQ·문자열 할당을 건너뜁니다(P39).
                ModLog.Verbose($"[SongInfoParser] 난이도 숫자 매핑: {FormatDifficultyNumbers(songInfo.DifficultyNumbers)}");
            }
        }

        private static string FormatDifficultyNumbers(Dictionary<string, int> difficultyNumbers)
        {
            if (difficultyNumbers == null || difficultyNumbers.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            bool first = true;
            foreach (var kvp in difficultyNumbers)
            {
                if (!first)
                    sb.Append(", ");
                sb.Append(kvp.Key).Append('=').Append(kvp.Value);
                first = false;
            }
            return sb.ToString();
        }

        /// <summary>
        /// 크레딧 줄이면 값을 songInfo의 해당 칸에 넣고 true를 돌려줍니다.
        /// 주석과 앞뒤 공백을 걷어 낸 줄을 받으며, 로그는 남기지 않습니다(호출하는 쪽이 label/value로 남깁니다).
        /// </summary>
        public static bool TryApplyCreditLine(string line, SongInfo songInfo, out string label, out string value)
        {
            label = null;
            value = null;
            if (songInfo == null || string.IsNullOrWhiteSpace(line))
                return false;

            return TryApplyCreditLineCore(Helpers.TextFileDecoder.Compose(line), songInfo, out label, out value);
        }

        private static bool TryApplyCreditLineCore(string composedLine, SongInfo songInfo, out string label, out string value)
        {
            label = null;
            value = null;
            if (songInfo == null || string.IsNullOrWhiteSpace(composedLine))
                return false;

            foreach (var field in CreditFields)
            {
                var match = field.Pattern.Match(composedLine);
                if (!match.Success)
                    continue;

                label = field.Label;
                value = match.Groups[2].Value.Trim();
                field.Assign(songInfo, value);
                return true;
            }

            return false;
        }
    }
}
