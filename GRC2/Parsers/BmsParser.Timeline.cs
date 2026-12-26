using System;
using System.Collections.Generic;
using System.Globalization;
using GRC2.Helpers;
using MelonLoader;

namespace GRC2.Parsers
{
    public static partial class BmsParser
    {
        private static readonly Comparison<BpmChange> CompareBpmChangeByTick = (a, b) => a.Tick.CompareTo(b.Tick);
        private static readonly Predicate<BmsNote> IsNonFiniteNote = n => !IsFiniteTime(n.Time) || !IsFiniteTime(n.Duration);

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
            BmsNoteDataParser.MisalignedLines misaligned = null,
            int bpmIndexWidth = -1,
            int stopIndexWidth = -1)
        {
            int currentMeasure = 0;
            if (bpmIndexWidth < 0)
                bpmIndexWidth = DetectIndexWidth(lines, "#BPM");
            if (stopIndexWidth < 0)
                stopIndexWidth = DetectIndexWidth(lines, "#STOP");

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
                            string lnData = trimmed.Substring(MeasureHeaderLength).Trim();
                            misaligned?.Check(currentMeasure, channel, lnData, noteValueWidth);
                            float lnStartTick = TickOf(currentMeasure, 0f, measureLengths, measureStartTicks);
                            float lnLength = measureLengths != null && measureLengths.TryGetValue(currentMeasure, out float lnLen) ? lnLen : 1.0f;
                            longNotes.AddLine(channel, lnData, noteValueWidth, lnStartTick, lnLength);
                        }
                        else if (ignoredChannelNotes != null && BmsNoteDataParser.IsIgnoredPlayableChannel(channel))
                        {
                            ignoredChannelNotes.AddLine(channel, trimmed.Substring(MeasureHeaderLength), noteValueWidth);
                        }
                        else if (channel == 0x09)
                        {
                            // 정지 채널은 BmsStops가 읽습니다. 여기서는 길이만 봅니다.
                            misaligned?.Check(currentMeasure, channel, trimmed.Substring(MeasureHeaderLength).Trim(), stopIndexWidth);
                        }
                        continue;
                    }

                    var data = trimmed.Substring(MeasureHeaderLength).Trim();
                    // BPM 채널의 폭은 #WAV 폭과 따로입니다(H5): 03은 16진 2자리, 08은 #BPM 정의가 3자리일 때만 3자리(H5c).
                    int bpmValueWidth = channel == 0x08 ? bpmIndexWidth : BpmChannelValueWidth;
                    misaligned?.Check(currentMeasure, channel, data, isBpmChannel ? bpmValueWidth : noteValueWidth);

                    float startTick = (measureStartTicks != null && currentMeasure >= 0 && currentMeasure < measureStartTicks.Length)
                        ? measureStartTicks[currentMeasure]
                        : currentMeasure;
                    float lengthMultiplier = (measureLengths != null && measureLengths.TryGetValue(currentMeasure, out float len))
                        ? len
                        : 1.0f;

                    // BPM 변화 처리 (채널 03은 직접 BPM 값, 채널 08은 #BPMxx 인덱스. 04~07 BGA 채널은 건너뜁니다)
                    if (isBpmChannel)
                    {
                        ProcessBpmChange(channel, data, currentMeasure, bpmIndexTable, bpmChanges, startTick, lengthMultiplier, bpmValueWidth);
                    }
                    else
                    {
                        // 노트 채널 처리 (11-12, 14-16, 18)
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
            float measureLengthMultiplier = 1.0f,
            int indexWidth = BpmChannelValueWidth)
        {
            if (channel != 0x03 && channel != 0x08) return;

            // 채널 03만 16진수입니다. 채널 08 인덱스는 #BPMxx 정의와 같이 36진수로 읽습니다(E6).
            var values = channel == 0x03
                ? BmsNoteDataParser.ParseHexData(data, BpmChannelValueWidth)
                : BmsNoteDataParser.ParseBase36Data(data, indexWidth);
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
                        SafeLogWarning($"[BmsParser] 마디 {currentMeasure} 채널 08에서 정의되지 않은 #BPM{BmsNoteDataParser.FormatBase36(value, indexWidth)} 인덱스를 참조해 건너뜁니다.");
                        continue;
                    }
                }

                if (bpmValue <= 0f || float.IsNaN(bpmValue) || float.IsInfinity(bpmValue))
                    continue;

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
            string sourceName,
            int stopIndexWidth = -1)
        {
            // BPM 변화 리스트를 안정 정렬하고(이미 정렬돼 있거나 비어 있으면 할당 0),
            // 변화마다의 누적 시간을 미리 계산해 노트마다 이분 탐색합니다(P8).
            StableSort.SortInPlace(bpmChanges, CompareBpmChangeByTick);
            var timeline = new BpmTimeline(baseFreq, bpmChanges);

            // #STOP: 정지 위치보다 뒤의 노트를 정지 시간만큼 늦춥니다(E5). 정지가 없으면 모든 노트에 0을 더해 결과가 그대로입니다.
            var stops = BmsStops.Build(lines,
                (measure, position) => TickOf(measure, position, measureLengths, measureStartTicks),
                timeline.FreqAt,
                stopIndexWidth);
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
            int removed = notes.RemoveAll(IsNonFiniteNote);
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

            if (!BpmTimeline.IsValidFreq(baseFreq))
                baseFreq = 0.5f;

            // 실제 BPM 변화가 없는 경우(목록이 비어 있거나 기본 BPM과 동일한 값만 반복) → 기존 고정 공식 직행
            if (!BpmTimeline.HasEffectiveBpmChange(baseFreq, sortedBpmChanges))
            {
                // tick은 measure 단위이므로 1 measure = 4 beats를 곱해야 함 (tick * 240 / baseBpm)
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
                if (BpmTimeline.IsValidFreq(change.Freq))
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
