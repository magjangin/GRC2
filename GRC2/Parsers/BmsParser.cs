using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using GRC2.Processors;
using MelonLoader;
using GRC2.Helpers;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 파일 파서 - 메인 파싱 로직
    /// </summary>
    public static partial class BmsParser
    {
        // 정규식 캐싱 (성능 최적화)
        // 헤더 명령(#BPM, #WAV)은 대소문자를 구분하지 않습니다(#wav001도 같은 키로 봅니다).
        // #BPM: 140 및 #BPM : 140 콜론 표기를 허용하고, 원자 그룹으로 구분자 백트래킹을 막습니다.
        private static readonly Regex BpmRegex = new Regex(@"^#BPM(?>\s*:\s*|\s+)(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // #BPMxx 뒤의 콜론은 있어도 되고 없어도 됩니다(표준은 공백 구분, E1).
        // 인덱스 xx는 표준대로 36진수(01~ZZ)입니다. 예전에는 16진수만 받아 #BPM0G~#BPMZZ 정의가 조용히 버려졌습니다(E6).
        private static readonly Regex BpmIndexRegex = new Regex(@"^#BPM([0-9A-Za-z]{2,3})(?>\s*:\s*|\s+)(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex WavKeyRegex = new Regex(@"^#WAV([0-9A-Fa-f]{2,3})(?:\s|:)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // 36진 3자리 키(#WAV0GZ)도 3자리로 봅니다(2026-12-06, 30차 감사, E6b). #WAVCMD처럼 같은 모양의 다른 명령과 구분하려고
        // 값이 오디오 파일 이름(.wav/.ogg/.mp3/.flac)일 때만 셉니다. 16진 3자리 키는 위 정규식이 값과 상관없이 잡습니다(예전 동작 그대로).
        private static readonly Regex WavKey3Base36Regex = new Regex(@"^#WAV[0-9A-Za-z]{3}(?>\s*:\s*|\s+)\S.*\.(?:wav|ogg|mp3|flac)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex TitleHeaderRegex = new Regex(@"^#TITLE(?>\s*:\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ArtistHeaderRegex = new Regex(@"^#ARTIST(?>\s*:\s*|\s+)(.+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Comparison<BmsNote> CompareByTick = (a, b) => a.Tick.CompareTo(b.Tick);
        private static readonly string[] LineSeparators = { "\r\n", "\r", "\n" };

        /// <summary>
        /// BMS 파일의 앞부분 헤더 구간(최대 32KB)만 읽어 #TITLE과 #ARTIST를 추출합니다(F1, P40).
        /// 수백 KB에 달하는 본문 데이터를 통째로 메모리에 올리지 않습니다.
        /// </summary>
        public static (string Title, string Artist) ExtractHeaderMetadataFromFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return (null, null);

            const int MaxHeaderBytes = 32 * 1024;
            byte[] buffer;
            int bytesRead;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int toRead = (int)Math.Min(fs.Length, MaxHeaderBytes);
                if (toRead <= 0)
                    return (null, null);

                buffer = new byte[toRead];
                bytesRead = 0;
                while (bytesRead < toRead)
                {
                    int n = fs.Read(buffer, bytesRead, toRead - bytesRead);
                    if (n <= 0) break;
                    bytesRead += n;
                }

                // 파일 전체를 다 읽지 못한 경우 멀티바이트 문자 중간 절단을 피하기 위해 마지막 개행까지만 디코딩합니다.
                if (fs.Length > bytesRead)
                    bytesRead = TrimToLastCompleteLine(buffer, bytesRead);
            }

            if (bytesRead <= 0)
                return (null, null);

            if (bytesRead < buffer.Length)
                Array.Resize(ref buffer, bytesRead);

            string text = Helpers.TextFileDecoder.Decode(buffer, out _);
            return ExtractHeaderMetadata(text);
        }

        private static int TrimToLastCompleteLine(byte[] buffer, int bytesRead)
        {
            bool isUtf32Le = bytesRead >= 4 && buffer[0] == 0xFF && buffer[1] == 0xFE && buffer[2] == 0x00 && buffer[3] == 0x00;
            bool isUtf32Be = bytesRead >= 4 && buffer[0] == 0x00 && buffer[1] == 0x00 && buffer[2] == 0xFE && buffer[3] == 0xFF;
            if (isUtf32Le || isUtf32Be)
            {
                bytesRead &= ~3;
                int lastUtf32Newline = FindLastUtf32NewlineByteEnd(buffer, bytesRead, isUtf32Le);
                return lastUtf32Newline > 4 ? lastUtf32Newline : bytesRead;
            }

            bool isUtf16Le = bytesRead >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE;
            bool isUtf16Be = bytesRead >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF;
            if (isUtf16Le || isUtf16Be)
            {
                bytesRead &= ~1;
                int lastUtf16Newline = FindLastUtf16NewlineByteEnd(buffer, bytesRead, isUtf16Le);
                return lastUtf16Newline > 2 ? lastUtf16Newline : bytesRead;
            }

            int lastNewline = Math.Max(
                Array.LastIndexOf(buffer, (byte)'\n', bytesRead - 1),
                Array.LastIndexOf(buffer, (byte)'\r', bytesRead - 1));
            return lastNewline > 0 ? lastNewline + 1 : bytesRead;
        }

        private static int FindLastUtf16NewlineByteEnd(byte[] buffer, int evenLength, bool isLittleEndian)
        {
            byte lfLo = isLittleEndian ? (byte)'\n' : (byte)0;
            byte lfHi = isLittleEndian ? (byte)0 : (byte)'\n';
            byte crLo = isLittleEndian ? (byte)'\r' : (byte)0;
            byte crHi = isLittleEndian ? (byte)0 : (byte)'\r';
            for (int i = evenLength - 2; i >= 2; i -= 2)
            {
                if ((buffer[i] == lfLo && buffer[i + 1] == lfHi) ||
                    (buffer[i] == crLo && buffer[i + 1] == crHi))
                    return i + 2;
            }
            return -1;
        }

        private static int FindLastUtf32NewlineByteEnd(byte[] buffer, int alignedLength, bool isLittleEndian)
        {
            for (int i = alignedLength - 4; i >= 4; i -= 4)
            {
                bool isNewline = isLittleEndian
                    ? (buffer[i] == (byte)'\n' || buffer[i] == (byte)'\r') && buffer[i + 1] == 0 && buffer[i + 2] == 0 && buffer[i + 3] == 0
                    : buffer[i] == 0 && buffer[i + 1] == 0 && buffer[i + 2] == 0 && (buffer[i + 3] == (byte)'\n' || buffer[i + 3] == (byte)'\r');
                if (isNewline)
                    return i + 4;
            }
            return -1;
        }

        public static (string Title, string Artist) ExtractHeaderMetadata(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return (null, null);

            string title = null;
            string artist = null;

            using (var reader = new StringReader(text))
            {
                string line;
                int linesRead = 0;
                // #WAV 정의가 200줄을 넘는 차트도 #TITLE/#ARTIST까지 읽을 수 있도록 마디 데이터 전까지 최대 2000줄을 스캔합니다.
                while ((line = reader.ReadLine()) != null && linesRead++ < 2000)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var trimmed = line.TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)) continue;

                    if (title == null)
                    {
                        var m = TitleHeaderRegex.Match(trimmed);
                        if (m.Success)
                        {
                            string val = TextFileDecoder.Compose(m.Groups[1].Value.Trim());
                            if (!string.IsNullOrEmpty(val))
                            {
                                title = val;
                                if (artist != null) break;
                            }
                            continue;
                        }
                    }

                    if (artist == null)
                    {
                        var m = ArtistHeaderRegex.Match(trimmed);
                        if (m.Success)
                        {
                            string val = TextFileDecoder.Compose(m.Groups[1].Value.Trim());
                            if (!string.IsNullOrEmpty(val))
                            {
                                artist = val;
                                if (title != null) break;
                            }
                            continue;
                        }
                    }

                    // 마디 데이터(#xxx01: 등)가 나오기 시작하면 헤더 영역이 끝난 것이므로 중단
                    if (IsMeasureDataLine(trimmed))
                    {
                        break;
                    }
                }
            }

            return (title, artist);
        }

        /// <summary>
        /// BPM·정지 채널(03·08·09)의 기본 칸 폭. 3자리 모드(<c>#WAV</c> 키가 3자리)에서도 2자리입니다(알려진_문제 H5, 120차에 결정).
        /// 채널 03은 16진 BPM 값(00~FF)이라 언제나 2자리이고, 08·09는 정의 줄이 3자리일 때만 3자리입니다(<see cref="DetectIndexWidth"/>).
        /// </summary>
        internal const int BpmChannelValueWidth = 2;

        /// <summary>
        /// 채널 08·09의 칸 폭(160차 감사, 알려진_문제 H5c). <c>#BPM001 180</c>·<c>#STOP001 48</c>처럼 정의가 3자리로만 적힌 차트는 3,
        /// 그 밖에는(정의가 없거나 2자리 정의가 하나라도 있으면) 2입니다. <c>#WAV</c> 폭과는 따로 봅니다.
        /// 예전에는 3자리 정의를 통째로 무시해, 같은 차트를 다른 모드에서는 맞게 읽는데 여기서는 변속·정지가 모두 빠졌습니다.
        /// </summary>
        internal static int DetectIndexWidth(string[] lines, string command)
        {
            bool threeDigits = false;
            if (lines == null)
                return BpmChannelValueWidth;
            foreach (var line in lines)
            {
                if (string.IsNullOrEmpty(line))
                    continue;
                string trimmed = line.TrimStart();
                if (!trimmed.StartsWith(command, StringComparison.OrdinalIgnoreCase))
                    continue;
                int end = command.Length;
                while (end < trimmed.Length && IsAsciiLetterOrDigit(trimmed[end]))
                    end++;
                int keyLength = end - command.Length;
                if (keyLength != 2 && keyLength != 3 || end == trimmed.Length)
                    continue;
                // #BPMMAX·#BPMMIN은 표시용 명령입니다.
                if (IsDisplayBpmKey(trimmed, command.Length, keyLength))
                    continue;
                string value = trimmed.Substring(end).TrimStart(IndexSeparators);
                int stop = value.IndexOfAny(IndexSeparators);
                string token = stop < 0 ? value : value.Substring(0, stop);
                if (!IsValidIndexDefinitionValue(command, token))
                    continue;
                if (keyLength == 2)
                    return 2;
                threeDigits = true;
            }
            return threeDigits ? 3 : BpmChannelValueWidth;
        }

        private static bool IsValidIndexDefinitionValue(string command, string token)
        {
            if (string.Equals(command, "#BPM", StringComparison.OrdinalIgnoreCase))
                return TryParseBpm(token, out _);

            if (string.Equals(command, "#STOP", StringComparison.OrdinalIgnoreCase))
            {
                return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float stopLength) &&
                       stopLength >= 0f && !float.IsInfinity(stopLength) && !float.IsNaN(stopLength);
            }

            return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
                   !float.IsInfinity(parsed) && !float.IsNaN(parsed);
        }

        private static readonly char[] IndexSeparators = { ' ', '\t', ':' };

        private static bool IsDisplayBpmKey(string key) =>
            key != null && IsDisplayBpmKey(key, 0, key.Length);

        private static bool IsDisplayBpmKey(string text, int start, int length) =>
            length == 3 &&
            (string.Compare(text, start, "MAX", 0, 3, StringComparison.OrdinalIgnoreCase) == 0 ||
             string.Compare(text, start, "MIN", 0, 3, StringComparison.OrdinalIgnoreCase) == 0);

        private static bool IsAsciiLetterOrDigit(char c) =>
            (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        /// <summary>
        /// 마디 길이 배율(채널 02)의 상한(123차 감사, 알려진_문제 E13). 표준에는 상한이 없지만, <c>#00102:1e38</c>처럼 큰 값은
        /// 그 뒤 마디의 시작 위치·시각이 무한대로 넘쳐 노트가 게임에 <c>int.MaxValue</c> 샘플로 들어갔습니다. 1000(4/4박자 마디 1000개)을 넘는 값은
        /// 실수로 보고 다른 잘못된 값처럼 1로 읽고 경고합니다.
        /// </summary>
        internal const float MaxMeasureLength = 1000f;

        /// <summary>마디 줄 머리 <c>#mmmcc:</c>의 길이(<see cref="TryReadMeasureHeader"/>).</summary>
        internal const int MeasureHeaderLength = 7;

        /// <summary>
        /// 마디 줄 머리 <c>#mmmcc:</c>(마디 3자리·채널 2자리, ASCII 숫자)를 읽습니다. 맞으면 데이터는 <see cref="MeasureHeaderLength"/>부터입니다.
        /// 117차 감사(P46): 예전에는 줄마다 정규식(<c>^#([0-9]{3})([0-9]{2}):</c>)을 돌리고 그룹 문자열을 <c>int.Parse</c>해, 큰 차트에서
        /// 파싱 시간의 큰 몫이 이 머리 읽기였습니다. 받는 모양은 정규식과 같습니다(전각·아랍 숫자는 아님, R5).
        /// </summary>
        internal static bool TryReadMeasureHeader(string trimmed, out int measure, out int channel)
        {
            measure = 0;
            channel = 0;
            if (trimmed == null || trimmed.Length < MeasureHeaderLength || trimmed[0] != '#' || trimmed[6] != ':')
                return false;
            int value = 0;
            for (int i = 1; i <= 5; i++)
            {
                char c = trimmed[i];
                if (c < '0' || c > '9')
                    return false;
                value = value * 10 + (c - '0');
            }
            measure = value / 100;
            channel = value % 100;
            return true;
        }

        private static bool IsMeasureDataLine(string trimmed)
        {
            return trimmed.Length >= 6 && trimmed[0] == '#' &&
                   trimmed[1] >= '0' && trimmed[1] <= '9' &&
                   trimmed[2] >= '0' && trimmed[2] <= '9' &&
                   trimmed[3] >= '0' && trimmed[3] <= '9';
        }

        /// <summary>
        /// BMS 파일 파싱 메인 메서드
        /// </summary>
        public static List<BmsNote> ParseBmsFile(string filePath, bool printSummary = true)
        {
            if (!File.Exists(filePath))
            {
                MelonLogger.Error($"[BmsParser] 파일을 찾을 수 없습니다: {filePath}");
                return new List<BmsNote>();
            }

            try
            {
                ModLog.Verbose($"[BmsParser] BMS 파일 파싱 시작: {filePath}");

                byte[] bytes = TextFileDecoder.ReadAllBytesShared(filePath);
                // 노트 줄은 ASCII라 인코딩과 무관합니다. Shift-JIS BMS는 흔하므로 제대로 읽었으면 알리지 않습니다(G2).
                string text = TextFileDecoder.DecodeWithName(bytes, out string encodingName);
                if (!TextFileDecoder.IsReadable(encodingName))
                    MelonLogger.Warning($"[BmsParser] {Path.GetFileName(filePath)}의 글자가 깨져 있습니다(UTF-8·CP949·Shift-JIS 모두 아님). 노트에는 영향이 없습니다.");

                return ParseBmsText(text, filePath, printSummary);
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsParser]", "파싱 오류 (이 파일의 노트를 모두 버립니다)");
                return new List<BmsNote>();
            }
        }

        /// <summary>
        /// 텍스트 내용에서 BMS 노트를 파싱합니다.
        /// </summary>
        public static List<BmsNote> ParseBmsText(string text, string sourceName = "text", bool printSummary = false)
        {
            var notes = new List<BmsNote>();
            if (string.IsNullOrWhiteSpace(text))
                return notes;

            try
            {
                var lines = text.Split(LineSeparators, StringSplitOptions.None);

                // #RANDOM/#IF 분기를 풀어 고른 분기만 남깁니다. 예전에는 모든 분기의 노트가 겹쳐 들어갔습니다(E4).
                lines = BmsControlFlow.Apply(lines, out var controlFlow);
                ReportControlFlow(controlFlow, sourceName);

                var bpmChanges = new List<BpmChange>();
                var bpmIndexTable = new Dictionary<int, float>(); // #BPM01: 140 등 인덱스→BPM 값
                float baseBpm = 120f;  // 기본 BPM
                float baseFreq = 60f / baseBpm;
                int noteValueWidth = DetectNoteDataValueWidth(lines);
                int bpmIndexWidth = DetectIndexWidth(lines, "#BPM");
                int stopIndexWidth = DetectIndexWidth(lines, "#STOP");

                // 1단계: BPM 정보 수집 (기본 BPM + #BPMXX: value 인덱스 테이블)
                CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable, bpmIndexWidth);

                // 1-1단계: 마디 길이 배율 채널 02 (#xxx02:factor) 수집 (E1 완전 수정)
                var measureLengths = CollectMeasureLengthsWithWarning(lines, sourceName, out var measureStartTicks);

                // 2단계: 노트 데이터 파싱
                ParseNotesAndReport(lines, notes, baseBpm, bpmIndexTable, bpmChanges, noteValueWidth, measureLengths, measureStartTicks, sourceName, bpmIndexWidth, stopIndexWidth, out var lnObj, out var rejectedLnObj);

                FinalizeAndComputeNoteTimes(notes, baseFreq, bpmChanges, lines, measureLengths, measureStartTicks, sourceName, stopIndexWidth, lnObj, rejectedLnObj);

                // 파싱 결과 요약 출력 (옵션)
                if (printSummary)
                {
                    BmsSummaryPrinter.PrintParseSummary(notes, sourceName);
                }

                try
                {
                    MelonLogger.Msg($"[BmsParser] 파싱 완료: {notes.Count}개 노트");
                }
                catch { }
                return notes;
            }
            catch (Exception ex)
            {
                Helpers.ErrorLogger.LogException(ex, "[BmsParser]", "텍스트 파싱 오류");
                return new List<BmsNote>();
            }
        }

        private static void FinalizeAndComputeNoteTimes(
            List<BmsNote> notes,
            float baseFreq,
            List<BpmChange> bpmChanges,
            string[] lines,
            Dictionary<int, float> measureLengths,
            float[] measureStartTicks,
            string sourceName,
            int stopIndexWidth,
            BmsLnObj.Marker lnObj,
            List<string> rejectedLnObj)
        {
            // 노트 순서 무결성 보장: 마디 정의가 뒤섞인 파일이라도 Tick 순으로 정렬 (P30).
            // 같은 Tick의 노트(동시 노트)는 파일 순서를 지켜야 하므로 안정 정렬을 씁니다(P34: List.Sort는 순서를 뒤섞음).
            StableSort.SortInPlace(notes, CompareByTick);

            // 같은 칸·같은 시각에 겹친 노트는 뒤에 적힌 것만 남깁니다(E10). 짝짓기보다 먼저 해야 홀드 끝이 엉키지 않습니다.
            ReportOverlaps(BmsOverlaps.Remove(notes, out var firstOverlap), firstOverlap, measureStartTicks, sourceName);

            // 2-1단계: #LNOBJ 끝 칸을 같은 채널 바로 앞 노트와 짝지어 홀드로 (E9). 홀드 매칭보다 먼저 해야 합니다.
            ApplyLnObj(lnObj, rejectedLnObj, notes, sourceName);

            // 3단계: 홀드 노트 매칭 (02-19 쌍)
            HoldNoteProcessor.MatchHoldNotes(notes);

            // 4단계: 페어리 노트 매칭 (11-18과 1A-1B 쌍)
            FairyNoteProcessor.MatchFairyNotes(notes);

            // 5단계: 시간 계산
            CalculateNoteTimes(notes, baseFreq, bpmChanges, lines, measureLengths, measureStartTicks, sourceName, stopIndexWidth);

            // 6단계: 페어리 노트 2차 보정 (시간 기반)
            FairyNoteProcessor.ReconcileFairyNotes(notes);
        }

        private static Dictionary<int, float> CollectMeasureLengthsWithWarning(
            string[] lines,
            string sourceName,
            out float[] measureStartTicks)
        {
            var rejectedLengths = new List<string>();
            var measureLengths = CollectMeasureLengths(lines, rejectedLengths);
            if (rejectedLengths.Count > 0)
                ModLog.SafeWarning($"[BmsParser] {sourceName}: 마디 길이 {rejectedLengths.Count}개를 읽지 못해 1로 봅니다. 그 뒤 노트가 밀릴 수 있습니다(첫 줄 {rejectedLengths[0]}). 0보다 크고 1000 이하인 소수로 적으세요(예: #00102:0.75).");
            measureStartTicks = measureLengths.Count > 0 ? BuildMeasureStartTicks(measureLengths, 1000) : null;
            return measureLengths;
        }

        private static void ParseNotesAndReport(
            string[] lines,
            List<BmsNote> notes,
            float baseBpm,
            Dictionary<int, float> bpmIndexTable,
            List<BpmChange> bpmChanges,
            int noteValueWidth,
            Dictionary<int, float> measureLengths,
            float[] measureStartTicks,
            string sourceName,
            int bpmIndexWidth,
            int stopIndexWidth,
            out BmsLnObj.Marker lnObj,
            out List<string> rejectedLnObj)
        {
            var unmappedNoteValues = new BmsNoteDataParser.UnmappedNoteValues();
            var ignoredChannelNotes = new BmsNoteDataParser.IgnoredChannelNotes();
            // 롱노트 채널(51·52·54·55·56·58)은 모아 두었다가 LNTYPE 1일 때만 홀드로 바꿉니다(E8).
            int lnType = BmsLongNoteChannels.DetectLnType(lines);
            var longNotes = new BmsLongNoteChannels.Collector();
            // #LNOBJ 값(레인 채널 안의 롱노트 끝 표시)은 끝 칸으로 표시해 두고 정렬 뒤 앞 노트와 짝짓습니다(E9).
            var lnObjValues = BmsLnObj.DetectValues(lines, out rejectedLnObj);
            lnObj = lnObjValues.Count > 0 ? new BmsLnObj.Marker(lnObjValues) : null;
            var misaligned = new BmsNoteDataParser.MisalignedLines();
            ParseNotes(lines, notes, baseBpm, bpmIndexTable, bpmChanges, noteValueWidth, measureLengths, measureStartTicks, unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj, misaligned, bpmIndexWidth, stopIndexWidth);
            ReportMisalignedLines(misaligned, noteValueWidth, sourceName);
            AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);
            ReportUnmappedNoteValues(unmappedNoteValues, sourceName);
            ReportIgnoredChannelNotes(ignoredChannelNotes, sourceName);
        }

        /// <summary>
        /// #WAV001, #WAV00A, #WAV010 같은 3자리 WAV 키가 있으면 노트 데이터도 3자리 단위로 읽는다.
        /// </summary>
        public static int DetectNoteDataValueWidth(IEnumerable<string> lines)
        {
            if (lines == null) return 2;

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal))
                    continue;
                if (!trimmed.StartsWith("#WAV", StringComparison.OrdinalIgnoreCase))
                    continue;

                var wavMatch = WavKeyRegex.Match(trimmed);
                if (wavMatch.Success && wavMatch.Groups[1].Value.Length == 3)
                    return 3;
                if (WavKey3Base36Regex.IsMatch(trimmed))
                    return 3;
            }

            return 2;
        }

        /// <summary>
        /// BPM 숫자를 읽습니다. 소수점은 시스템 문화권과 무관하게 항상 '.'로 읽고,
        /// 숫자가 아니거나(예: "1.2.3") 0 이하·무한대·NaN이면 false입니다.
        /// BPM이 0이면 박 길이(60 / BPM)가 무한대가 되어 모든 노트 시간이 망가지므로 값으로 받지 않습니다.
        /// </summary>
        public static bool TryParseBpm(string text, out float bpm)
        {
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out bpm) ||
                bpm <= 0f || float.IsInfinity(bpm) || float.IsNaN(bpm))
            {
                return false;
            }

            // 1e-39 같은 극소 양수 BPM은 240f / bpm이 Infinity로 넘쳐 이후 시간 계산이 NaN이 됩니다.
            float measureSec = 240f / bpm;
            return measureSec > 0f && !float.IsInfinity(measureSec) && !float.IsNaN(measureSec);
        }

        /// <summary>
        /// BPM 정보 수집: 기본 BPM + #BPMXX: value 인덱스 테이블 (채널 03-08 데이터에서 인덱스로 참조)
        /// </summary>
        private static void CollectBpmInfo(string[] lines, ref float baseBpm, ref float baseFreq,
            Dictionary<int, float> bpmIndexTable, int indexWidth = -1)
        {
            if (bpmIndexTable == null) return;
            if (indexWidth < 0)
                indexWidth = DetectIndexWidth(lines, "#BPM");

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal))
                    continue;

                // 기본 BPM 설정 (#BPM) 및 인덱스 테이블 (#BPMXX: value)
                if (trimmed.StartsWith("#BPM", StringComparison.OrdinalIgnoreCase))
                {
                    var match = BpmRegex.Match(trimmed);
                    if (match.Success)
                    {
                        if (TryParseBpm(match.Groups[1].Value, out var parsedBaseBpm))
                        {
                            baseBpm = parsedBaseBpm;
                            baseFreq = 60f / baseBpm;
                        }
                        else
                        {
                            ModLog.SafeWarning($"[BmsParser] BPM 값을 읽지 못해 이 줄을 무시합니다: {trimmed}");
                        }
                    }

                    // BPM 인덱스 테이블 (#BPMXX: value) — measure 데이터에서 hexValue로 참조됨
                    var bpmMatch = BpmIndexRegex.Match(trimmed);
                    if (bpmMatch.Success && bpmMatch.Groups[1].Length == indexWidth && !IsDisplayBpmKey(bpmMatch.Groups[1].Value))
                    {
                        var bpmIndex = BmsNoteDataParser.ParseBase36Index(bpmMatch.Groups[1].Value);
                        if (TryParseBpm(bpmMatch.Groups[2].Value, out var bpmValue))
                        {
                            bpmIndexTable[bpmIndex] = bpmValue;
                        }
                        else
                        {
                            ModLog.SafeWarning($"[BmsParser] BPM 값을 읽지 못해 이 줄을 무시합니다: {trimmed}");
                        }
                    }
                }
            }
        }
    }
}
