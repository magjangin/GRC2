using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 정지(<c>#STOPxx n</c> 정의 + 채널 09 이벤트)를 노트 시간에 반영합니다(2026-12-06, 27차 감사, 알려진_문제 E5).
    ///
    /// 정지 길이 n은 온음표(4박)의 n/192 단위이고, 그 위치의 BPM으로 초를 셉니다: 초 = n / 192 × 4박 × (60 / BPM) = n × (60/BPM) / 48.
    /// 정지는 그 위치보다 <b>뒤</b>의 노트만 밉니다. 같은 위치의 노트는 정지 전에 나옵니다(BMS 관례). 같은 위치의 BPM 변화는 정지보다 먼저 적용합니다.
    /// 예전에는 채널 09를 버려 정지 뒤 노트가 정지 시간만큼 일찍 나왔습니다(v0.9.5에서 경고만 추가).
    /// </summary>
    public sealed class BmsStops
    {
        // #STOP01 192 / #STOP01:192 / #stop0a 48.5 / #STOPZZ 96. 인덱스는 채널 08의 #BPMxx와 같이 표준대로 36진 2자리(01~ZZ)로 읽습니다(E6).
        private static readonly Regex StopDefinitionRegex =
            new Regex(@"^#STOP([0-9A-Za-z]{2,3})(?>\s*:\s*|\s+)(\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>두 tick을 같은 위치로 보는 허용 오차(마디 단위). 정지와 같은 위치의 노트를 밀지 않게 씁니다.</summary>
        internal const float TickEpsilon = 1e-6f;

        private static readonly Comparison<(float Tick, float Seconds)> CompareStopByTick = (a, b) => a.Tick.CompareTo(b.Tick);

        private readonly float[] _ticks;
        private readonly float[] _cumulativeSeconds;

        /// <summary>반영한 정지 수.</summary>
        public int Count => _ticks.Length;

        /// <summary>정지 시간 합(초).</summary>
        public float TotalSeconds => _cumulativeSeconds.Length == 0 ? 0f : _cumulativeSeconds[_cumulativeSeconds.Length - 1];

        /// <summary>정의되지 않은 #STOPxx를 가리킨 채널 09 값 수(건너뜀).</summary>
        public int UndefinedReferences { get; private set; }

        /// <summary>같은 위치의 뒤 정지에 밀려 쓰지 않은 정지 수(같은 채널 09 줄이 두 번 적힌 경우 등).</summary>
        public int Overridden { get; private set; }

        public static readonly BmsStops None = new BmsStops(new List<(float, float)>());

        private BmsStops(List<(float Tick, float Seconds)> sortedStops)
        {
            _ticks = new float[sortedStops.Count];
            _cumulativeSeconds = new float[sortedStops.Count];
            float sum = 0f;
            for (int i = 0; i < sortedStops.Count; i++)
            {
                sum += sortedStops[i].Seconds;
                _ticks[i] = sortedStops[i].Tick;
                _cumulativeSeconds[i] = sum;
            }
        }

        /// <summary>tick보다 앞(같은 위치 제외)에 있는 정지 시간의 합(초).</summary>
        public float SecondsBefore(float tick)
        {
            if (_ticks.Length == 0 || float.IsNaN(tick))
                return 0f;

            // _ticks[i] < tick - ε 인 가장 큰 i.
            float limit = tick - TickEpsilon;
            int lo = 0, hi = _ticks.Length - 1, found = -1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (_ticks[mid] < limit)
                {
                    found = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return found >= 0 ? _cumulativeSeconds[found] : 0f;
        }

        /// <summary>#STOPxx 정의(인덱스 → 192분음 길이). 음수·숫자 아님·무한대는 버립니다. 0은 "정지 없음"으로 받습니다.</summary>
        internal static Dictionary<int, float> CollectDefinitions(string[] lines, int indexWidth = -1)
        {
            var table = new Dictionary<int, float>();
            if (lines == null)
                return table;
            if (indexWidth < 0)
                indexWidth = BmsParser.DetectIndexWidth(lines, "#STOP");
            foreach (var line in lines)
            {
                if (string.IsNullOrEmpty(line))
                    continue;
                string trimmed = line.TrimStart();
                if (trimmed.Length < 8 || !trimmed.StartsWith("#STOP", StringComparison.OrdinalIgnoreCase))
                    continue;
                var match = StopDefinitionRegex.Match(trimmed);
                if (!match.Success || match.Groups[1].Length != indexWidth)
                    continue;
                if (float.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float length) &&
                    length >= 0f && !float.IsInfinity(length) && !float.IsNaN(length))
                {
                    table[BmsNoteDataParser.ParseBase36Index(match.Groups[1].Value)] = length;
                }
            }
            return table;
        }

        /// <summary>
        /// 채널 09 이벤트를 모아 정지 시간표를 만듭니다. <paramref name="tickOf"/>는 (마디, 마디 안 위치 0~1) → tick(마디 길이 배율 반영),
        /// <paramref name="freqAt"/>은 tick → 그 위치의 60/BPM입니다.
        /// </summary>
        internal static BmsStops Build(string[] lines, Func<int, float, float> tickOf, Func<float, float> freqAt, int indexWidth = -1)
        {
            if (tickOf == null || freqAt == null)
                return None;

            if (indexWidth < 0)
                indexWidth = BmsParser.DetectIndexWidth(lines, "#STOP");
            var definitions = CollectDefinitions(lines, indexWidth);
            var stops = new List<(float Tick, float Seconds)>();
            int undefined = 0;

            foreach (var line in lines ?? Array.Empty<string>())
            {
                if (!TryReadStopLine(line, out int measure, out string data))
                    continue;

                var values = BmsNoteDataParser.ParseBase36Data(data, indexWidth);
                for (int i = 0; i < values.Count; i++)
                {
                    if (values[i] == 0)
                        continue;
                    if (!definitions.TryGetValue(values[i], out float length))
                    {
                        undefined++;
                        continue;
                    }

                    float tick = tickOf(measure, (float)i / values.Count);
                    float seconds = length * freqAt(tick) / 48f;
                    if (seconds >= 0f && !float.IsInfinity(seconds) && !float.IsNaN(seconds))
                        stops.Add((tick, seconds));
                }
            }

            int overridden = KeepLastPerPosition(stops);
            return new BmsStops(stops) { UndefinedReferences = undefined, Overridden = overridden };
        }

        /// <summary><c>#mmm09:</c> 줄이면 마디와 데이터를 꺼냅니다(다른 채널은 위치 4~5가 09가 아님).</summary>
        private static bool TryReadStopLine(string line, out int measure, out string data)
        {
            measure = 0;
            data = null;
            if (string.IsNullOrEmpty(line))
                return false;
            string trimmed = line.TrimStart();
            if (trimmed.Length < 7 || trimmed[0] != '#' || trimmed[4] != '0' || trimmed[5] != '9' || trimmed[6] != ':' ||
                !IsDigit(trimmed[1]) || !IsDigit(trimmed[2]) || !IsDigit(trimmed[3]))
                return false;

            measure = (trimmed[1] - '0') * 100 + (trimmed[2] - '0') * 10 + (trimmed[3] - '0');
            data = trimmed.Substring(7).Trim();
            return true;
        }

        /// <summary>
        /// 같은 위치에는 정지가 하나뿐입니다. 표준 BMS처럼 뒤에 적힌 것을 씁니다(안정 정렬이라 같은 위치에서는 파일 순서).
        /// 예전에는 모두 더해, 채널 09 줄이 두 번 적히면 그 뒤 노트가 전부 정지 시간만큼 더 늦었습니다(2026-12-12, 109차 감사, E11).
        /// </summary>
        private static int KeepLastPerPosition(List<(float Tick, float Seconds)> stops)
        {
            Helpers.StableSort.SortInPlace(stops, CompareStopByTick);
            int kept = 0, overridden = 0;
            for (int i = 0; i < stops.Count; i++)
            {
                if (i + 1 < stops.Count && stops[i + 1].Tick == stops[i].Tick)
                    overridden++;
                else if (stops[i].Seconds > 0f)
                    stops[kept++] = stops[i];
            }
            stops.RemoveRange(kept, stops.Count - kept);
            return overridden;
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';
    }
}
