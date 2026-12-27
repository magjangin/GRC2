using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GRC2.Helpers
{
    /// <summary>
    /// 곡 정보 txt·BMS·설정 파일을 읽습니다. 순서: BOM(UTF-8/UTF-16) → 올바른 UTF-8 → CP949(한국어 ANSI)와 Shift-JIS 중 자연스러운 쪽(2026-12-12, 105차 감사, G2).
    ///
    /// 게임의 Mono에는 <c>I18N.CJK.dll</c>이 없어 <c>Encoding.GetEncoding(949)</c>·<c>(932)</c>가 예외입니다(<c>AuditRound103Tests</c>가 게임 Mono에서 확인).
    /// 대신 Windows의 <c>MultiByteToWideChar</c>를 직접 부릅니다. 예전에는 메모장 "ANSI"로 저장한 info.txt의 제목이 � 투성이가 되고 "UTF-8로 다시 저장하세요"만 알렸습니다.
    ///
    /// <c>tools\check_songs.ps1</c>이 이 파일을 그대로 컴파일해(Windows PowerShell의 C# 5) 같은 판정을 씁니다. <b>C# 6 이상 문법과 다른 모드 코드 참조를 넣지 마세요.</b>
    /// </summary>
    public static class TextFileDecoder
    {
        public const string Utf8Name = "UTF-8";
        public const string Utf16Name = "UTF-16";
        public const string Utf32Name = "UTF-32";
        public const string KoreanName = "CP949";
        public const string JapaneseName = "Shift-JIS";

        /// <summary>어느 쪽으로도 읽지 못해 깨진 글자(�)가 섞인 UTF-8.</summary>
        public const string DamagedName = "깨진 UTF-8";

        private const int KoreanCodePage = 949;
        private const int JapaneseCodePage = 932;
        private const uint ErrorOnInvalidBytes = 8; // MB_ERR_INVALID_CHARS

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        // CharSet을 빼면 char[]가 ANSI로 오가 글자가 모두 깨집니다.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, byte[] bytes, int byteCount, [Out] char[] chars, int charCount);

        /// <summary>
        /// 곡 파일(채보·이미지·info.txt)을 읽습니다. File.ReadAllBytes는 쓰기 공유를 허용하지 않아, 편집기나 변환기가 파일을 열어 둔 동안
        /// 곡을 고르면 "다른 프로세스에서 사용 중"으로 실패했습니다. 설정 파일에는 쓰지 마세요: 저장하는 중에 반쯤 읽으면 값이 기본값으로 돌아갑니다.
        /// </summary>
        public static byte[] ReadAllBytesShared(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var buffer = new MemoryStream((int)Math.Min(stream.Length, int.MaxValue)))
            {
                stream.CopyTo(buffer);
                return buffer.Length == buffer.Capacity ? buffer.GetBuffer() : buffer.ToArray();
            }
        }

        /// <summary><paramref name="isValidUtf8"/>는 파일이 UTF-8/UTF-16이었는지입니다. false여도 CP949·Shift-JIS로 제대로 읽었을 수 있습니다.</summary>
        public static string Decode(byte[] bytes, out bool isValidUtf8)
        {
            string encodingName;
            string text = DecodeWithName(bytes, out encodingName);
            isValidUtf8 = encodingName == Utf8Name || encodingName == Utf16Name || encodingName == Utf32Name;
            return text;
        }

        /// <summary>글자를 잃지 않고 읽었는지. false면 <see cref="DamagedName"/>입니다.</summary>
        public static bool IsReadable(string encodingName)
        {
            return encodingName != DamagedName;
        }

        /// <summary>
        /// 맥에서 만든 글의 자모 분리(NFD)를 합칩니다(NFC). 짝이 안 맞는 서로게이트 같은 잘못된 글자가 있으면 .NET Framework의 <c>Normalize</c>는
        /// ArgumentException을 던지고 게임의 Mono는 던지지 않습니다(<c>AuditRound103Tests</c>). 두 런타임이 같게 움직이도록 원문을 돌려줍니다.
        /// </summary>
        public static string Compose(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            bool hasNonAscii = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= 0x80)
                {
                    hasNonAscii = true;
                    break;
                }
            }
            if (!hasNonAscii)
                return text;
            try
            {
                return text.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                return text;
            }
        }

        public static string DecodeWithName(byte[] bytes, out string encodingName)
        {
            encodingName = Utf8Name;
            if (bytes == null || bytes.Length == 0)
                return string.Empty;

            // UTF-32 BOM이면 StreamReader의 BOM 판별을 그대로 씁니다(UTF-16 LE와 앞 2바이트가 같아 먼저 확인).
            if (bytes.Length >= 4 &&
                ((bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00) ||
                 (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)))
            {
                encodingName = Utf32Name;
                using (var ms = new MemoryStream(bytes))
                using (var reader = new StreamReader(ms, Encoding.UTF8, true))
                    return reader.ReadToEnd();
            }

            // UTF-16 BOM이면 StreamReader의 BOM 판별을 그대로 씁니다(UTF-8 검사 대상 아님).
            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            {
                encodingName = Utf16Name;
                using (var ms = new MemoryStream(bytes))
                using (var reader = new StreamReader(ms, Encoding.UTF8, true))
                    return reader.ReadToEnd();
            }

            bool hasUtf8Bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            int offset = hasUtf8Bom ? 3 : 0;
            try
            {
                return StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                string legacy;
                if (!hasUtf8Bom && !LooksLikeDamagedUtf8(bytes) && TryDecodeLegacy(bytes, out legacy, out encodingName))
                    return legacy;

                encodingName = DamagedName;
                return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
            }
        }

        /// <summary>
        /// CP949와 Shift-JIS는 서로의 바이트를 오류 없이 엉뚱한 글자로 읽는 일이 흔합니다(한국어 → 반각 가타카나, 일본어 → "궠궘귞").
        /// 둘 다 읽히면 그 언어에 거의 안 나오는 글자의 비율이 낮은 쪽을 고르고, 같으면 CP949입니다.
        /// </summary>
        private static bool TryDecodeLegacy(byte[] bytes, out string text, out string encodingName)
        {
            string korean = DecodeCodePage(KoreanCodePage, bytes);
            string japanese = DecodeCodePage(JapaneseCodePage, bytes);
            bool pickJapanese = japanese != null && (korean == null || OddRatioAsShiftJis(bytes) < OddRatioAsCp949(bytes));
            text = pickJapanese ? japanese : korean;
            encodingName = pickJapanese ? JapaneseName : KoreanName;
            return text != null;
        }

        /// <summary>코드 페이지로 읽습니다. 읽을 수 없는 바이트가 하나라도 있거나 변환 함수를 쓸 수 없으면 null입니다.</summary>
        private static string DecodeCodePage(int codePage, byte[] bytes)
        {
            try
            {
                var buffer = new char[bytes.Length]; // 글자 수는 바이트 수를 넘지 않습니다.
                int length = MultiByteToWideChar((uint)codePage, ErrorOnInvalidBytes, bytes, bytes.Length, buffer, buffer.Length);
                return length > 0 ? new string(buffer, 0, length) : null;
            }
            catch (Exception)
            {
                return null; // kernel32가 없는 환경: 예전처럼 깨진 UTF-8로 돌아갑니다.
            }
        }

        /// <summary>
        /// UTF-8 파일의 몇 바이트만 깨진 것인지. 비ASCII 바이트의 4분의 3 넘게가 올바른 3바이트 이상 UTF-8 묶음(한글·가나·한자)이면 그렇게 봅니다.
        /// 이런 파일을 CP949로 읽으면 멀쩡한 글자까지 모두 깨집니다. 2바이트 묶음은 세지 않습니다: CP949의 "킥"(C5 B1)처럼 우연히 맞는 음절이 있습니다.
        /// </summary>
        private static bool LooksLikeDamagedUtf8(byte[] bytes)
        {
            // CP949로 읽어 모두 흔한 글자면 한국어입니다. UTF-8의 이어지는 바이트(80~BF)는 절반쯤이 A1보다 작아 이렇게 되는 일이 거의 없습니다.
            if (OddRatioAsCp949(bytes) == 0.0)
                return false;

            int total = 0, valid = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                if (b < 0x80)
                    continue;
                int length = b >= 0xC2 && b <= 0xDF ? 2 : b >= 0xE0 && b <= 0xEF ? 3 : b >= 0xF0 && b <= 0xF4 ? 4 : 1;
                int matched = 1;
                while (matched < length && i + matched < bytes.Length && (bytes[i + matched] & 0xC0) == 0x80)
                    matched++;
                total += matched;
                if (length > 2 && matched == length)
                    valid += length;
                i += matched - 1;
            }
            return valid * 4 > total * 3;
        }

        /// <summary>
        /// Shift-JIS로 읽을 때 반각 가타카나가 되는 글자의 비율. 실제 일본어는 전각 가나·한자가 대부분이고, 한국어 완성형을 Shift-JIS로 읽으면
        /// 한 음절이 반각 가타카나 두 글자로 바뀝니다.
        /// </summary>
        private static double OddRatioAsShiftJis(byte[] bytes)
        {
            int total = 0, odd = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] < 0x80)
                    continue;
                total++;
                if (bytes[i] >= 0xA1 && bytes[i] <= 0xDF)
                    odd++;
                else
                    i++; // 2바이트 글자
            }
            return total == 0 ? 0.0 : (double)odd / total;
        }

        /// <summary>
        /// CP949로 읽을 때 확장 완성형(KS X 1001에 없는 음절: 똠·뷁·궠…)이 되는 글자의 비율. 실제 한국어에는 거의 없지만
        /// Shift-JIS 가나(82·83 줄)와 한자(88~9F 줄)는 대부분 여기에 떨어집니다.
        /// </summary>
        private static double OddRatioAsCp949(byte[] bytes)
        {
            int total = 0, odd = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] < 0x80)
                    continue;
                total++;
                if (bytes[i] < 0xA1 || (i + 1 < bytes.Length && bytes[i + 1] < 0xA1))
                    odd++;
                i++; // CP949의 비ASCII는 모두 2바이트
            }
            return total == 0 ? 0.0 : (double)odd / total;
        }
    }
}
