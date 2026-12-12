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
    public static class BmsParser
    {
        // 정규식 캐싱 (성능 최적화)
        // 헤더 명령(#BPM, #WAV)은 대소문자를 구분하지 않습니다(#wav001도 같은 키로 봅니다).
        // #BPM: 140 및 #BPM : 140 콜론 표기를 허용하고, 원자 그룹으로 구분자 백트래킹을 막습니다.
        private static readonly Regex BpmRegex = new Regex(@"^#BPM(?>\s*:\s*|\s+)(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // #BPMxx 뒤의 콜론은 있어도 되고 없어도 됩니다(표준은 공백 구분, E1).
        // 인덱스 xx는 표준대로 36진수(01~ZZ)입니다. 예전에는 16진수만 받아 #BPM0G~#BPMZZ 정의가 조용히 버려졌습니다(E6).
        private static readonly Regex BpmIndexRegex = new Regex(@"^#BPM([0-9A-Za-z]{2})(?>\s*:\s*|\s+)(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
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
                {
                    bool isUtf16Le = bytesRead >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE;
                    bool isUtf16Be = bytesRead >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF;
                    if (isUtf16Le || isUtf16Be)
                    {
                        bytesRead &= ~1;
                        int lastUtf16Newline = FindLastUtf16NewlineByteEnd(buffer, bytesRead, isUtf16Le);
                        if (lastUtf16Newline > 2)
                            bytesRead = lastUtf16Newline;
                    }
                    else
                    {
                        int lastNewline = Math.Max(
                            Array.LastIndexOf(buffer, (byte)'\n', bytesRead - 1),
                            Array.LastIndexOf(buffer, (byte)'\r', bytesRead - 1));
                        if (lastNewline > 0)
                            bytesRead = lastNewline + 1;
                    }
                }
            }

            if (bytesRead <= 0)
                return (null, null);

            if (bytesRead < buffer.Length)
                Array.Resize(ref buffer, bytesRead);

            string text = Helpers.TextFileDecoder.Decode(buffer, out _);
            return ExtractHeaderMetadata(text);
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
        /// BPM·정지 채널(03·08·09)의 칸 폭. 3자리 모드(<c>#WAV</c> 키가 3자리)에서도 2자리입니다(알려진_문제 H5, 120차에 결정).
        /// 표준 BMS에서 채널 03은 16진 BPM 값(00~FF), 08·09는 2자리 <c>#BPMxx</c>/<c>#STOPxx</c> 인덱스이고, 3자리 키는 <c>#WAV</c>에만 씁니다.
        /// </summary>
        internal const int BpmChannelValueWidth = 2;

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

                byte[] bytes = File.ReadAllBytes(filePath);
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

                // 1단계: BPM 정보 수집 (기본 BPM + #BPMXX: value 인덱스 테이블)
                CollectBpmInfo(lines, ref baseBpm, ref baseFreq, bpmIndexTable);

                // 1-1단계: 마디 길이 배율 채널 02 (#xxx02:factor) 수집 (E1 완전 수정)
                var rejectedLengths = new List<string>();
                var measureLengths = CollectMeasureLengths(lines, rejectedLengths);
                if (rejectedLengths.Count > 0)
                    SafeLogWarning($"[BmsParser] {sourceName}: 마디 길이 {rejectedLengths.Count}개를 읽지 못해 1로 봅니다. 그 뒤 노트가 밀릴 수 있습니다(첫 줄 {rejectedLengths[0]}). 0보다 크고 1000 이하인 소수로 적으세요(예: #00102:0.75).");
                var measureStartTicks = measureLengths.Count > 0 ? BuildMeasureStartTicks(measureLengths, 1000) : null;

                // 2단계: 노트 데이터 파싱
                var unmappedNoteValues = new BmsNoteDataParser.UnmappedNoteValues();
                var ignoredChannelNotes = new BmsNoteDataParser.IgnoredChannelNotes();
                // 롱노트 채널(51·52·54·55·56·58)은 모아 두었다가 LNTYPE 1일 때만 홀드로 바꿉니다(E8).
                int lnType = BmsLongNoteChannels.DetectLnType(lines);
                var longNotes = new BmsLongNoteChannels.Collector();
                // #LNOBJ 값(레인 채널 안의 롱노트 끝 표시)은 끝 칸으로 표시해 두고 정렬 뒤 앞 노트와 짝짓습니다(E9).
                var lnObjValues = BmsLnObj.DetectValues(lines, out var rejectedLnObj);
                var lnObj = lnObjValues.Count > 0 ? new BmsLnObj.Marker(lnObjValues) : null;
                var misaligned = new BmsNoteDataParser.MisalignedLines();
                ParseNotes(lines, notes, baseBpm, bpmIndexTable, bpmChanges, noteValueWidth, measureLengths, measureStartTicks, unmappedNoteValues, ignoredChannelNotes, longNotes, lnObj, misaligned);
                ReportMisalignedLines(misaligned, noteValueWidth, sourceName);
                AddLongNotes(longNotes, notes, baseBpm, lnType, sourceName);
                ReportUnmappedNoteValues(unmappedNoteValues, sourceName);
                ReportIgnoredChannelNotes(ignoredChannelNotes, sourceName);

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
                CalculateNoteTimes(notes, baseFreq, bpmChanges, lines, measureLengths, measureStartTicks, sourceName);

                // 6단계: 페어리 노트 2차 보정 (시간 기반)
                FairyNoteProcessor.ReconcileFairyNotes(notes);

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
            Dictionary<int, float> bpmIndexTable)
        {
            if (bpmIndexTable == null) return;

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
                            SafeLogWarning($"[BmsParser] BPM 값을 읽지 못해 이 줄을 무시합니다: {trimmed}");
                        }
                    }

                    // BPM 인덱스 테이블 (#BPMXX: value) — measure 데이터에서 hexValue로 참조됨
                    var bpmMatch = BpmIndexRegex.Match(trimmed);
                    if (bpmMatch.Success)
                    {
                        var bpmIndex = BmsNoteDataParser.ParseBase36Index(bpmMatch.Groups[1].Value);
                        if (TryParseBpm(bpmMatch.Groups[2].Value, out var bpmValue))
                        {
                            bpmIndexTable[bpmIndex] = bpmValue;
                        }
                        else
                        {
                            SafeLogWarning($"[BmsParser] BPM 값을 읽지 못해 이 줄을 무시합니다: {trimmed}");
                        }
                    }
                }
            }
        }

        private static void ReportControlFlow(BmsControlFlow.Report report, string sourceName)
        {
            if (report == null || !report.HasControlFlow)
                return;

            string blocks = report.SwitchBlocks > 0
                ? $"#RANDOM 분기 {report.RandomBlocks}개·#SWITCH {report.SwitchBlocks}개"
                : $"#RANDOM 분기 {report.RandomBlocks}개";
            string message = $"[BmsParser] {sourceName}: {blocks} - 매번 같은 차트가 나오도록 분기 {BmsControlFlow.DefaultBranch}(또는 #SETRANDOM·#SETSWITCH 값)만 씁니다(버린 줄 {report.SkippedLines}개).";
            if (report.Mismatches > 0)
                SafeLogWarning(message + $" #IF/#ENDIF/#ENDRANDOM/#CASE/#ENDSW 짝이 {report.Mismatches}곳 맞지 않습니다. 차트를 확인하세요.");
            else
                SafeLogMsg(message);
        }

        /// <summary>마디·마디 안 위치(0~1)를 tick으로 바꿉니다. ParseNotes·ProcessBpmChange와 같은 식이라 같은 위치면 같은 값이 나옵니다.</summary>
        private static float TickOf(int measure, float positionInMeasure, Dictionary<int, float> measureLengths, float[] measureStartTicks)
        {
            float startTick = measureStartTicks != null && measure >= 0 && measure < measureStartTicks.Length
                ? measureStartTicks[measure]
                : measure;
            float multiplier = measureLengths != null && measureLengths.TryGetValue(measure, out float length) ? length : 1.0f;
            return startTick + positionInMeasure * multiplier;
        }

        /// <summary>
        /// 노트 종류 표(01~0A, 11~1B)에 없는 레인 값은 일반 노트로 읽습니다. 36진 토큰(0G~ZZ)이 v0.9.7부터 노트가 되므로(E6),
        /// 예컨대 BGM용 키(#WAV0I)를 레인에 잘못 찍은 차트는 그 자리에 노트가 생깁니다. 차트를 고칠 수 있게 한 번 알립니다.
        /// </summary>
        private static void ReportUnmappedNoteValues(BmsNoteDataParser.UnmappedNoteValues unmapped, string sourceName)
        {
            if (unmapped == null || unmapped.Count == 0)
                return;
            SafeLogWarning($"[BmsParser] {sourceName}: 레인 채널에 노트 종류 표(01~0A, 11~1B)에 없는 값이 {unmapped.Count}개 있어 일반 노트로 읽었습니다(첫 값 {unmapped.FirstToken}). 의도한 것이 아니면 차트를 확인하세요.");
        }

        private static void ReportOverlaps(int removed, BmsNote first, float[] measureStartTicks, string sourceName)
        {
            if (removed == 0)
                return;
            SafeLogWarning($"[BmsParser] {sourceName}: 같은 칸·같은 시각에 겹친 노트가 {removed}개 있어 뒤에 적힌 것만 남겼습니다(첫 위치 #{MeasureOf(first.Tick, measureStartTicks):D3} 채널 {first.Channel}). 같은 채널 줄이 두 번 적혔는지 확인하세요.");
        }

        /// <summary><see cref="TickOf"/>의 역: tick이 들어 있는 마디 번호.</summary>
        internal static int MeasureOf(float tick, float[] measureStartTicks)
        {
            if (measureStartTicks == null || measureStartTicks.Length == 0)
                return (int)tick;
            int index = Array.BinarySearch(measureStartTicks, tick);
            if (index < 0)
                return Math.Max(0, ~index - 1);
            // 길이 0인 마디가 있으면 시작 tick이 같은 마디가 여럿입니다. 마지막 것이 노트가 들어갈 수 있는 마디입니다.
            while (index + 1 < measureStartTicks.Length && measureStartTicks[index + 1] == tick)
                index++;
            return index;
        }

        /// <summary>
        /// 롱노트 채널(LNTYPE 1)에서 모은 칸을 홀드(또는 페어리) 짝으로 바꿔 노트 목록에 더합니다(E8).
        /// 예전에는 이 채널을 읽지 않아 에디터의 롱노트 모드로 그린 홀드가 사라졌습니다.
        /// </summary>
        private static void AddLongNotes(BmsLongNoteChannels.Collector longNotes, List<BmsNote> notes, float baseBpm, int lnType, string sourceName)
        {
            if (longNotes == null || longNotes.CellCount == 0)
                return;

            if (lnType != 1)
            {
                SafeLogWarning($"[BmsParser] {sourceName}: #LNTYPE {lnType}은(는) 지원하지 않아 롱노트 채널의 {longNotes.CellCount}칸을 버렸습니다. 에디터에서 LNTYPE 1로 저장하세요.");
                return;
            }

            var converted = longNotes.BuildNotes(baseBpm, out int pairs, out int unpaired);
            notes.AddRange(converted);
            SafeLogMsg($"[BmsParser] {sourceName}: 롱노트 채널의 롱노트 {pairs}개를 홀드로 바꿨습니다(LNTYPE 1).");
            if (unpaired > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: 롱노트 채널에 끝이 없는 시작이 {unpaired}개 있어 일반 노트로 넣었습니다. 차트를 확인하세요.");
        }

        /// <summary>
        /// <c>#LNOBJ</c> 끝 칸을 같은 채널 바로 앞 노트와 짝지어 홀드로 바꾸고 결과를 알립니다(E9).
        /// 예전에는 LNOBJ 값이 노트 종류 표에 없어 일반 노트로 들어가, 홀드 하나가 일반 노트 두 개가 됐습니다.
        /// </summary>
        private static void ApplyLnObj(BmsLnObj.Marker lnObj, List<string> rejectedTokens, List<BmsNote> notes, string sourceName)
        {
            if (rejectedTokens != null && rejectedTokens.Count > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: #LNOBJ {string.Join(", ", rejectedTokens)}은(는) 노트 종류 표의 값(01~0A, 11~1B)과 겹쳐 쓰지 않습니다. 표에 없는 값(예: ZZ)으로 바꾸세요.");
            if (lnObj == null || lnObj.EndCount == 0)
                return;

            lnObj.Apply(notes, out int converted, out int dropped);
            if (converted > 0)
                SafeLogMsg($"[BmsParser] {sourceName}: #LNOBJ 롱노트 {converted}개를 홀드로 바꿨습니다.");
            if (dropped > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: #LNOBJ 끝 칸 {dropped}개는 같은 채널 바로 앞에 홀드 시작이 될 노트(일반 노트·02)가 없어 버렸습니다. 플릭·페어리는 홀드 시작이 될 수 없습니다.");
        }

        /// <summary>
        /// 게임 레인이 없는 연주 채널(1P 13·17·19, 2P 21~29, 롱노트 51~59·61~69)의 노트는 버립니다(E7).
        /// 단 LNTYPE 1이면 레인이 있는 롱노트 채널(51·52·54·55·56·58)은 홀드로 바꾸므로(E8) 여기 오지 않습니다.
        /// 예전에는 아무 로그 없이 버려져, 다른 레인에 잘못 찍었거나 롱노트 채널로 배치한 노트가 왜 빠졌는지 알 수 없었습니다.
        /// 노트 종류 표 값(01~0A, 11~1B)만 세므로 2P 채널의 BGM 표시(<c>#00021:0I</c>)로는 경고하지 않습니다.
        /// </summary>
        private static void ReportIgnoredChannelNotes(BmsNoteDataParser.IgnoredChannelNotes ignored, string sourceName)
        {
            if (ignored == null || ignored.Count == 0)
                return;
            SafeLogWarning($"[BmsParser] {sourceName}: 게임 레인이 없는 채널({string.Join(", ", ignored.Channels)})에 노트 값(01~0A, 11~1B)이 {ignored.Count}개 있어 버렸습니다. " +
                "레인 채널은 16·11·12(왼쪽)와 14·15·18(오른쪽)이고, 홀드는 같은 레인에 02(시작)·19(끝)로 찍습니다.");
        }

        private static void ReportMisalignedLines(BmsNoteDataParser.MisalignedLines misaligned, int noteValueWidth, string sourceName)
        {
            if (misaligned == null || misaligned.Count == 0)
                return;
            string hint = noteValueWidth == 3 && misaligned.FirstWidth == 3
                ? " 3자리 #WAV 키가 있어 노트 값도 3자리로 읽습니다. 레인 줄을 2자리로 썼다면 3자리로 맞추세요."
                : string.Empty;
            SafeLogWarning($"[BmsParser] {sourceName}: 데이터 길이가 칸 폭의 배수가 아닌 마디 줄이 {misaligned.Count}개 있습니다(첫 줄 {misaligned.First}, 칸 폭 {misaligned.FirstWidth}자). " +
                "글자가 빠졌거나 남은 줄이라 그 뒤 칸의 노트 값·위치가 틀릴 수 있습니다(마지막 칸은 0을 붙여 읽음)." + hint);
        }

        private static void ReportStops(BmsStops stops, string sourceName)
        {
            if (stops.Count > 0)
                SafeLogMsg($"[BmsParser] {sourceName}: #STOP {stops.Count}개 반영(정지 합계 {stops.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)}초).");
            if (stops.Overridden > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: 같은 위치에 겹친 정지(채널 09)가 {stops.Overridden}개 있어 뒤에 적힌 것만 씁니다. 같은 줄이 두 번 적혔는지 확인하세요.");
            if (stops.UndefinedReferences > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: 채널 09가 정의되지 않은 #STOPxx를 {stops.UndefinedReferences}번 가리켜 그 정지는 건너뜁니다.");
        }

        private static void SafeLogMsg(string message)
        {
            try { MelonLogger.Msg(message); }
            catch { }
        }

        private static void SafeLogWarning(string message)
        {
            try { MelonLogger.Warning(message); }
            catch { }
        }

        /// <summary>
        /// 채널 02(#xxx02:factor)로 지정된 마디 길이 배율을 수집합니다(E1).
        /// </summary>
        /// <param name="rejected">읽지 못한 줄(숫자가 아니거나 0 이하)을 담을 목록. 빈 값은 "없음"으로 보고 담지 않습니다.</param>
        public static Dictionary<int, float> CollectMeasureLengths(string[] lines, List<string> rejected = null)
        {
            var lengths = new Dictionary<int, float>();
            if (lines == null) return lengths;

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                var trimmed = line.TrimStart();
                if (trimmed.Length < 7 || trimmed[0] != '#' || trimmed[4] != '0' || trimmed[5] != '2' || trimmed[6] != ':')
                    continue;

                if (TryReadMeasureHeader(trimmed, out int measure, out int channel))
                {
                    if (channel == 0x02)
                    {
                        var data = trimmed.Substring(MeasureHeaderLength).Trim();
                        if (float.TryParse(data, NumberStyles.Float, CultureInfo.InvariantCulture, out float length) &&
                            length > 0f && length <= MaxMeasureLength && !float.IsNaN(length))
                        {
                            lengths[measure] = length;
                        }
                        else if (data.Length > 0)
                        {
                            rejected?.Add(trimmed.Trim());
                        }
                    }
                }
            }
            return lengths;
        }

        /// <summary>
        /// 마디별 시작 Tick 누적 배열을 계산합니다.
        /// </summary>
        public static float[] BuildMeasureStartTicks(Dictionary<int, float> measureLengths, int maxMeasure = 1000)
        {
            var startTicks = new float[maxMeasure + 1];
            float current = 0f;
            for (int m = 0; m <= maxMeasure; m++)
            {
                startTicks[m] = current;
                float len = (measureLengths != null && measureLengths.TryGetValue(m, out float l)) ? l : 1.0f;
                float next = current + len;
                current = (float.IsInfinity(next) || float.IsNaN(next)) ? float.MaxValue : next;
            }
            return startTicks;
        }

        /// <summary>
        /// 노트 데이터 파싱
        /// </summary>
        private static void ParseNotes(
            string[] lines,
            List<BmsNote> notes,
            float baseBpm,
            Dictionary<int, float> bpmIndexTable,
            List<BpmChange> bpmChanges,
            int noteValueWidth,
            Dictionary<int, float> measureLengths = null,
            float[] measureStartTicks = null,
            BmsNoteDataParser.UnmappedNoteValues unmappedNoteValues = null,
            BmsNoteDataParser.IgnoredChannelNotes ignoredChannelNotes = null,
            BmsLongNoteChannels.Collector longNotes = null,
            BmsLnObj.Marker lnObj = null,
            BmsNoteDataParser.MisalignedLines misaligned = null)
        {
            int currentMeasure = 0;

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || !IsMeasureDataLine(trimmed))
                    continue;

                // Measure 정의 (#XXXYY: ...)
                if (TryReadMeasureHeader(trimmed, out int lineMeasure, out int channel))
                {
                    currentMeasure = lineMeasure;
                    bool isBpmChannel = channel == 0x03 || channel == 0x08;
                    bool isNoteChannel = BmsNoteDataParser.ChannelToLaneMap.ContainsKey(channel);
                    if (!isBpmChannel && !isNoteChannel)
                    {
                        if (longNotes != null && BmsLongNoteChannels.IsLaneLongNoteChannel(channel))
                        {
                            misaligned?.Check(currentMeasure, channel, trimmed.Substring(MeasureHeaderLength).Trim(), noteValueWidth);
                            float lnStartTick = TickOf(currentMeasure, 0f, measureLengths, measureStartTicks);
                            float lnLength = measureLengths != null && measureLengths.TryGetValue(currentMeasure, out float lnLen) ? lnLen : 1.0f;
                            longNotes.AddLine(channel, trimmed.Substring(MeasureHeaderLength).Trim(), noteValueWidth, lnStartTick, lnLength);
                        }
                        else if (ignoredChannelNotes != null && BmsNoteDataParser.IsIgnoredPlayableChannel(channel))
                        {
                            ignoredChannelNotes.AddLine(channel, trimmed.Substring(MeasureHeaderLength), noteValueWidth);
                        }
                        else if (channel == 0x09)
                        {
                            // 정지 채널은 BmsStops가 읽습니다. 여기서는 길이만 봅니다(BPM 채널과 같은 2자리).
                            misaligned?.Check(currentMeasure, channel, trimmed.Substring(MeasureHeaderLength).Trim(), BpmChannelValueWidth);
                        }
                        continue;
                    }

                    var data = trimmed.Substring(MeasureHeaderLength).Trim();
                    // BPM 채널(03·08)은 3자리 모드에서도 표준대로 2자리입니다(H5: #BPMxx 인덱스·16진 BPM 값이 2자리, 채널 09도 같음).
                    misaligned?.Check(currentMeasure, channel, data, isBpmChannel ? BpmChannelValueWidth : noteValueWidth);

                    float startTick = (measureStartTicks != null && currentMeasure >= 0 && currentMeasure < measureStartTicks.Length)
                        ? measureStartTicks[currentMeasure]
                        : currentMeasure;
                    float lengthMultiplier = (measureLengths != null && measureLengths.TryGetValue(currentMeasure, out float len))
                        ? len
                        : 1.0f;

                    // BPM 변화 처리 (채널 03은 직접 BPM 값, 채널 08은 #BPMxx 인덱스. 04~07 BGA 채널은 건너뜁니다)
                    if (isBpmChannel)
                    {
                        ProcessBpmChange(channel, data, currentMeasure, bpmIndexTable, bpmChanges, startTick, lengthMultiplier);
                    }

                    // 노트 채널 처리 (11-12, 14-16, 18)
                    if (isNoteChannel)
                    {
                        var parsedNotes = BmsNoteDataParser.ParseNoteData(currentMeasure, channel, data, noteValueWidth, startTick, lengthMultiplier, unmappedNoteValues, lnObj);
                        // ⚡ 파싱된 노트에 BaseBpm 설정 (매칭 시간 오차 범위 계산용)
                        foreach (var note in parsedNotes)
                        {
                            note.BaseBpm = baseBpm;
                        }
                        notes.AddRange(parsedNotes);
                    }
                }
            }
        }

        /// <summary>
        /// BPM 변화 처리. 채널 03은 값(16진수)이 BPM 자체이고, 채널 08은 값이 #BPMxx 표의 인덱스(36진수, E6)입니다(E1).
        /// 04·05·06·07은 BGA 채널이라 BPM 변화가 아닙니다. 예전에는 이 채널들도 BPM 인덱스로 읽었습니다.
        /// </summary>
        private static void ProcessBpmChange(
            int channel,
            string data,
            int currentMeasure,
            Dictionary<int, float> bpmIndexTable,
            List<BpmChange> bpmChanges,
            float measureStartTick = -1f,
            float measureLengthMultiplier = 1.0f)
        {
            if (channel != 0x03 && channel != 0x08) return;

            // 채널 03만 16진수입니다. 채널 08 인덱스는 #BPMxx 정의와 같이 36진수로 읽습니다(E6).
            var values = channel == 0x03
                ? BmsNoteDataParser.ParseHexData(data, BpmChannelValueWidth)
                : BmsNoteDataParser.ParseBase36Data(data, BpmChannelValueWidth);
            var measureLength = values.Count;
            if (measureLength == 0) return;

            float startTick = measureStartTick >= 0f ? measureStartTick : currentMeasure;

            for (int i = 0; i < values.Count; i++)
            {
                var value = values[i];
                if (value <= 0) continue;

                float bpmValue;
                if (channel == 0x03)
                {
                    bpmValue = value;
                }
                else
                {
                    // 미정의 #BPMxx 인덱스일 때 baseBpm으로 리셋하면 선행 변속 타이밍이 모두 어긋나므로 경고 후 건너뜁니다.
                    if (bpmIndexTable == null || !bpmIndexTable.TryGetValue(value, out bpmValue))
                    {
                        SafeLogWarning($"[BmsParser] 마디 {currentMeasure} 채널 08에서 정의되지 않은 #BPM{BmsNoteDataParser.FormatBase36(value)} 인덱스를 참조해 건너뜁니다.");
                        continue;
                    }
                }

                // measure 내 위치 반영 (0.0~1.0) 및 마디 길이 배율 적용
                var positionInMeasure = (float)i / measureLength;
                var tick = startTick + positionInMeasure * measureLengthMultiplier;

                bpmChanges.Add(new BpmChange
                {
                    Tick = tick,
                    Bpm = bpmValue,
                    Freq = 60f / bpmValue
                });
            }
        }

        /// <summary>
        /// 노트 시간 계산
        /// </summary>
        private static void CalculateNoteTimes(
            List<BmsNote> notes,
            float baseFreq,
            List<BpmChange> bpmChanges,
            string[] lines,
            Dictionary<int, float> measureLengths,
            float[] measureStartTicks,
            string sourceName)
        {
            // BPM 변화 리스트를 안정 정렬하고(이미 정렬돼 있거나 비어 있으면 할당 0),
            // 변화마다의 누적 시간을 미리 계산해 노트마다 이분 탐색합니다(P8).
            StableSort.SortInPlace(bpmChanges, (a, b) => a.Tick.CompareTo(b.Tick));
            var timeline = new BpmTimeline(baseFreq, bpmChanges);

            // #STOP: 정지 위치보다 뒤의 노트를 정지 시간만큼 늦춥니다(E5). 정지가 없으면 모든 노트에 0을 더해 결과가 그대로입니다.
            var stops = BmsStops.Build(lines,
                (measure, position) => TickOf(measure, position, measureLengths, measureStartTicks),
                timeline.FreqAt);
            ReportStops(stops, sourceName);

            foreach (var note in notes)
            {
                note.Time = timeline.ToSeconds(note.Tick) + stops.SecondsBefore(note.Tick);

                // Duration이 Tick 단위로 저장되어 있다면 Time 단위로 변환
                if (note.Duration > 0 && (note.Type == NoteType.Hold || note.Type == NoteType.Fairy))
                {
                    // EndNote가 연결되어 있으면 EndNote.Tick을 직접 사용해 부동소수 왕복 오차를 피합니다.
                    var startTime = note.Time;
                    var endTick = note.EndNote != null ? note.EndNote.Tick : (note.Tick + note.Duration);
                    var endTime = timeline.ToSeconds(endTick) + stops.SecondsBefore(endTick);
                    note.Duration = endTime - startTime;
                }
            }

            // 극단적인 BPM·정지 값이 겹치면 시각이 무한대로 넘칠 수 있습니다. 그런 노트는 게임에 int.MaxValue 샘플로 들어가 끝나지 않는
            // 노트가 되므로 빼고 알립니다(123차, E13). 시각은 Tick 순이라 넘친 노트는 뒤쪽에 모입니다.
            int removed = notes.RemoveAll(n => !IsFiniteTime(n.Time) || !IsFiniteTime(n.Duration));
            if (removed > 0)
                SafeLogWarning($"[BmsParser] {sourceName}: 시각을 계산할 수 없는(무한대로 넘친) 노트 {removed}개를 뺐습니다. 마디 길이(02)·BPM·#STOP 값이 너무 크거나 작지 않은지 보세요.");
        }

        private static bool IsFiniteTime(float seconds) => !float.IsNaN(seconds) && !float.IsInfinity(seconds);

        /// <summary>
        /// Tick을 시간(초)으로 변환합니다. 노트마다 변화 목록을 처음부터 훑는 기준 구현입니다.
        /// 파서는 같은 결과를 내는 <see cref="BpmTimeline"/>을 쓰고, 이 메서드는 그 기준값(테스트)으로 남겨 둡니다.
        /// </summary>
        public static float CalculateTime(float tick, float baseBpm, float baseFreq, List<BpmChange> sortedBpmChanges)
        {
            if (float.IsNaN(tick) || tick <= 0f)
                return 0f;

            // BPM 변화가 없는 경우
            if (sortedBpmChanges == null || sortedBpmChanges.Count == 0)
            {
                // tick은 measure 단위이므로 1 measure = 4 beats를 곱해야 함
                return tick * 4f * baseFreq;
            }

            // BPM 변화가 있는 경우
            float time = 0f;
            float lastTick = 0f;
            float lastFreq = baseFreq;

            // 정렬된 리스트에서 현재 tick보다 작거나 같은 BPM 변화만 찾기 (이미 정렬되어 있음)
            foreach (var change in sortedBpmChanges)
            {
                if (change.Tick > tick)
                    break; // 정렬되어 있으므로 더 이상 찾을 필요 없음

                // 이전 구간 계산
                if (change.Tick > lastTick)
                {
                    var offset = change.Tick - lastTick;
                    time += offset * 4f * lastFreq;  // 1 measure = 4 beats
                    lastTick = change.Tick;
                }
                lastFreq = change.Freq;
            }

            // 마지막 구간 (현재 tick까지)
            if (tick > lastTick)
            {
                var offset = tick - lastTick;
                time += offset * 4f * lastFreq;
            }

            return time;
        }
    }
}
