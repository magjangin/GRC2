using System;
using System.Collections.Generic;
using System.Globalization;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 노트 데이터 파싱 유틸리티
    /// </summary>
    public static class BmsNoteDataParser
    {
        // BMS 채널 → 게임 레인 매핑
        // 16, 11, 12는 왼쪽 레인 1, 2, 3
        // 14, 15, 18은 오른쪽 레인 1, 2, 3
        public static readonly Dictionary<int, (int Lane, bool IsLeft)> ChannelToLaneMap = new Dictionary<int, (int, bool)>
        {
            { 16, (0, true) },   // Left 1 (Lane 0)
            { 11, (1, true) },   // Left 2 (Lane 1)
            { 12, (2, true) },   // Left 3 (Lane 2)
            { 14, (0, false) }, // Right 1 (Lane 0)
            { 15, (1, false) }, // Right 2 (Lane 1)
            { 18, (2, false) }  // Right 3 (Lane 2)
        };

        /// <summary>
        /// G~Z가 든 36진 토큰(예: <c>0I</c>)을 노트 값으로 읽을 때 더하는 값(E6). 16진 토큰(3자리라도 최대 0xFFF)과 겹치지 않으므로
        /// 노트 종류 표(01~0A, 11~1B)에 걸리지 않고 표에 없는 16진 값(예: 0C)과 같이 일반 노트가 됩니다.
        /// </summary>
        public const int Base36NoteValueOffset = 0x10000;

        /// <summary>노트 종류 표(01~0A, 11~1B)에 없는 레인 값의 집계. 그런 값은 일반 노트로 읽습니다(E6).</summary>
        public sealed class UnmappedNoteValues
        {
            public int Count { get; private set; }

            /// <summary>처음 만난 값의 BMS 표기(예: <c>0I</c>).</summary>
            public string FirstToken { get; private set; }

            internal void Add(string token)
            {
                Count++;
                if (FirstToken == null)
                    FirstToken = token;
            }
        }

        /// <summary>
        /// 데이터 길이가 칸 폭의 배수가 아닌 마디 줄 집계(120차 감사, 알려진_문제 E12). 글자가 빠졌거나 남은 줄은 마지막 칸에 0을 붙여 읽어
        /// 줄은 살리지만(P28), 빠진 글자 뒤의 칸이 모두 한 글자씩 밀려 엉뚱한 값·위치의 노트가 됩니다. 예전에는 아무 말 없이 그렇게 읽었습니다.
        /// 3자리 모드(<c>#WAV</c> 키가 3자리)에서 2자리로 쓴 레인 줄도 여기 걸립니다.
        /// </summary>
        public sealed class MisalignedLines
        {
            public int Count { get; private set; }

            /// <summary>처음 걸린 줄(예: <c>마디 012 채널 11, 7자</c>).</summary>
            public string First { get; private set; }

            /// <summary>처음 걸린 줄의 칸 폭(2 또는 3).</summary>
            public int FirstWidth { get; private set; }

            internal void Check(int measure, int channel, string data, int width)
            {
                if (string.IsNullOrEmpty(data) || width <= 0 || data.Length % width == 0)
                    return;
                Count++;
                if (First != null)
                    return;
                First = "마디 " + measure.ToString("000", CultureInfo.InvariantCulture) +
                    " 채널 " + channel.ToString("00", CultureInfo.InvariantCulture) +
                    ", " + data.Length.ToString(CultureInfo.InvariantCulture) + "자";
                FirstWidth = width;
            }
        }

        /// <summary>
        /// 게임 레인이 없는 연주 채널인지(E7). 표준 BMS에서 플레이어가 치는 노트가 들어가는 채널 중
        /// <see cref="ChannelToLaneMap"/>에 없는 것입니다: 1P 13·17·19, 2P 21~29, 롱노트(LNTYPE 1) 51~59·61~69.
        /// 이 채널의 노트는 게임에 들어가지 않으므로, 다른 에디터 배치(7키·DP·롱노트 채널)로 만든 차트의 노트가
        /// 조용히 사라지지 않게 알리는 데만 씁니다. 01(BGM)·04~07(BGA)·03·08·09(BPM·정지) 같은 비연주 채널은 아닙니다.
        /// </summary>
        public static bool IsIgnoredPlayableChannel(int channel)
        {
            if (ChannelToLaneMap.ContainsKey(channel))
                return false;
            return channel == 13 || channel == 17 || channel == 19 ||
                (channel >= 21 && channel <= 29) ||
                (channel >= 51 && channel <= 59) ||
                (channel >= 61 && channel <= 69);
        }

        /// <summary>
        /// 게임 레인이 없는 연주 채널(<see cref="IsIgnoredPlayableChannel"/>)에 있던 노트의 집계(E7).
        /// 노트 종류 표 값(01~0A, 11~1B)만 셉니다. 실제 차트들은 2P 채널 21에 <c>0I</c>(music.ogg)를 찍어 에디터에서 BGM을
        /// 듣는데(2026-12-06 hwa 5곡 확인), 이런 키음 표시는 노트가 아니므로 경고 대상이 아닙니다.
        /// </summary>
        public sealed class IgnoredChannelNotes
        {
            private readonly SortedSet<int> _channels = new SortedSet<int>();

            /// <summary>버린 노트(노트 종류 표 값인 칸) 수.</summary>
            public int Count { get; private set; }

            /// <summary>노트가 있던 채널(오름차순, BMS 표기 두 자리).</summary>
            public IEnumerable<string> Channels
            {
                get
                {
                    foreach (int channel in _channels)
                        yield return channel.ToString("D2", CultureInfo.InvariantCulture);
                }
            }

            /// <summary>마디 줄 하나의 데이터를 세어 더합니다. 노트 종류 표 값(<see cref="IsMappedNoteValue"/>)인 칸만 셉니다.</summary>
            public void AddLine(int channel, string data, int valueWidth = 2)
            {
                if (valueWidth <= 0 || !FindTrimmedBounds(data, out int start, out int end))
                    return;

                int trimmedLen = end - start;
                int fullTokens = trimmedLen / valueWidth;
                int remainder = trimmedLen % valueWidth;
                int notes = 0;

                for (int i = 0; i + valueWidth <= trimmedLen; i += valueWidth)
                {
                    if (IsMappedNoteValue(ReadToken(data, start + i, valueWidth, valueWidth, TokenMode.NoteValue)))
                        notes++;
                }

                if (remainder > 0 &&
                    IsMappedNoteValue(ReadToken(data, start + fullTokens * valueWidth, remainder, valueWidth, TokenMode.NoteValue)))
                {
                    notes++;
                }

                if (notes == 0)
                    return;
                Count += notes;
                _channels.Add(channel);
            }
        }

        /// <summary>
        /// 노트 데이터 파싱 (마디 길이 축소/확장 배율 지원)
        /// </summary>
        public static List<BmsNote> ParseNoteData(
            int measure,
            int channel,
            string data,
            int valueWidth = 2,
            float measureStartTick = -1f,
            float measureLengthMultiplier = 1.0f,
            UnmappedNoteValues unmapped = null,
            BmsLnObj.Marker lnObj = null)
        {
            if (!ChannelToLaneMap.TryGetValue(channel, out var laneInfo))
                return new List<BmsNote>();

            var hexValues = ParseNoteValues(data, valueWidth);
            var measureLength = hexValues.Count;
            if (measureLength == 0)
                return new List<BmsNote>();

            var (lane, isLeft) = laneInfo;
            var notes = new List<BmsNote>(Math.Min(measureLength, 16));
            float startTick = measureStartTick >= 0f ? measureStartTick : measure;

            for (int i = 0; i < hexValues.Count; i++)
            {
                var value = hexValues[i];
                if (value == 0) continue;

                // measure 내 위치 계산 (0.0 ~ 1.0)
                var positionInMeasure = (float)i / measureLength;
                var tick = startTick + positionInMeasure * measureLengthMultiplier;

                // #LNOBJ 값은 같은 채널 바로 앞 노트를 홀드 시작으로 만드는 끝 칸입니다(E9). 짝짓기는 정렬 뒤 BmsLnObj.Marker.Apply가 합니다.
                if (lnObj != null && lnObj.IsEndValue(value))
                {
                    var end = new BmsNote
                    {
                        Channel = channel,
                        Tick = tick,
                        Lane = lane,
                        IsLeft = isLeft,
                        Type = NoteType.HoldEnd
                    };
                    lnObj.AddEnd(end);
                    notes.Add(end);
                    continue;
                }

                if (unmapped != null && !IsMappedNoteValue(value))
                    unmapped.Add(FormatNoteValue(value, valueWidth));

                NoteDirection? direction;
                var noteType = GetNoteType(value, out direction);
                
                var note = new BmsNote
                {
                    Channel = channel,
                    Tick = tick,
                    Lane = lane,
                    IsLeft = isLeft,
                    Type = noteType,
                    Direction = direction
                };

                notes.Add(note);
            }

            return notes;
        }

        /// <summary>
        /// 16진수 데이터 파싱 (Substring 할당 없이 직접 파싱, 홀수 자릿수 패딩 안전성 보장).
        /// 표준 BMS에서 16진수인 것은 채널 03(BPM 값 자체)뿐입니다. 레인 값은 <see cref="ParseNoteValues"/>,
        /// 채널 08·09의 <c>#BPMxx</c>/<c>#STOPxx</c> 인덱스는 <see cref="ParseBase36Data"/>로 읽습니다(E6).
        /// </summary>
        public static List<int> ParseHexData(string data, int valueWidth = 2) => ParseTokens(data, valueWidth, TokenMode.Hex);

        /// <summary>
        /// 36진수(0~9, A~Z, 대소문자 무관) 데이터 파싱. 채널 08·09가 가리키는 <c>#BPMxx</c>/<c>#STOPxx</c> 인덱스용입니다(E6).
        /// 표준 BMS 인덱스는 01~ZZ라 16진수로만 읽으면 <c>0G</c>~<c>ZZ</c> 인덱스의 BPM 변화·정지가 조용히 사라졌습니다.
        /// </summary>
        public static List<int> ParseBase36Data(string data, int valueWidth = 2) => ParseTokens(data, valueWidth, TokenMode.Base36);

        /// <summary>
        /// 레인 채널 값 파싱(E6). 16진수로 읽히는 토큰은 16진 값 그대로(노트 종류 표가 16진 값 기준: 01 터치, 02 홀드, 03~0A 플릭, 11~18 페어리,
        /// 19 홀드 끝, 1A·1B 페어리 끝), G~Z가 든 36진 토큰은 <see cref="Base36NoteValueOffset"/>을 더한 값(일반 노트)입니다.
        /// 예전에는 G~Z 토큰을 빈 슬롯으로 읽어, 표에 없는 16진 값(0C 등)은 일반 노트가 되는데 0G~ZZ만 노트가 조용히 사라졌습니다.
        /// </summary>
        public static List<int> ParseNoteValues(string data, int valueWidth = 2) => ParseTokens(data, valueWidth, TokenMode.NoteValue);

        /// <summary>
        /// <c>#BPMxx</c>/<c>#STOPxx</c> 같은 헤더 인덱스 한 개를 36진수로 읽습니다(E6). 읽을 수 없으면 -1입니다.
        /// 채널 08·09 값(<see cref="ParseBase36Data"/>)과 같은 식이라 같은 표기면 같은 값이 나옵니다.
        /// </summary>
        public static int ParseBase36Index(string token)
        {
            if (string.IsNullOrEmpty(token))
                return -1;
            return TryReadRadix(token, 0, token.Length, token.Length, 36, out int value) ? value : -1;
        }

        /// <summary>노트 종류 표(01~0A, 11~1B)에 있는 값인지.</summary>
        public static bool IsMappedNoteValue(int value) =>
            (value >= 0x01 && value <= 0x0A) || (value >= 0x11 && value <= 0x1B);

        /// <summary><see cref="ParseNoteValues"/> 값을 BMS 표기로 되돌립니다(경고 메시지용).</summary>
        public static string FormatNoteValue(int value, int valueWidth = 2)
        {
            int width = valueWidth > 0 ? valueWidth : 2;
            return value >= Base36NoteValueOffset
                ? FormatBase36(value - Base36NoteValueOffset, width)
                : value.ToString("X" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private const string Base36Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        /// <summary>36진수 값을 대문자 BMS 표기로(예: 18 → <c>0I</c>). 음수는 그대로 10진수로 씁니다.</summary>
        public static string FormatBase36(int value, int width = 2)
        {
            if (value < 0)
                return value.ToString(CultureInfo.InvariantCulture);
            if (width < 1)
                width = 1;
            if (width == 2 && value < 36 * 36)
                return new string(new[] { Base36Digits[value / 36], Base36Digits[value % 36] });

            var chars = new char[width + 7];
            int pos = chars.Length;
            do
            {
                chars[--pos] = Base36Digits[value % 36];
                value /= 36;
            }
            while (value > 0);
            while (chars.Length - pos < width)
                chars[--pos] = '0';
            return new string(chars, pos, chars.Length - pos);
        }

        private enum TokenMode
        {
            Hex,
            Base36,
            NoteValue
        }

        private static List<int> ParseTokens(string data, int valueWidth, TokenMode mode)
        {
            var values = new List<int>();
            if (valueWidth <= 0 || !FindTrimmedBounds(data, out int start, out int end))
                return values;

            int trimmedLen = end - start;
            int remainder = trimmedLen % valueWidth;
            int fullTokens = trimmedLen / valueWidth;
            int capacity = fullTokens + (remainder > 0 ? 1 : 0);
            if (capacity > 0)
                values.Capacity = capacity;

            // WAV 키 폭에 맞춰 2자리 또는 3자리 단위로 파싱.
            // 읽지 못한 조각은 버리지 않고 0(빈 슬롯)으로 둡니다. 버리면 뒤의 슬롯이 앞으로 밀려 노트 시각이 틀어집니다.
            for (int i = 0; i + valueWidth <= trimmedLen; i += valueWidth)
            {
                values.Add(ReadToken(data, start + i, valueWidth, valueWidth, mode));
            }

            if (remainder > 0)
            {
                // 홀수 자릿수/불완전한 마지막 토큰은 0을 패딩해 슬롯 정렬을 유지합니다(P28).
                // 정상 토큰과 마찬가지로 읽을 수 없는 문자가 섞이면 0(빈 슬롯)으로 처리합니다.
                values.Add(ReadToken(data, start + fullTokens * valueWidth, remainder, valueWidth, mode));
            }

            return values;
        }

        private static bool FindTrimmedBounds(string text, out int start, out int end)
        {
            start = 0;
            end = 0;
            if (string.IsNullOrEmpty(text))
                return false;

            int s = 0;
            int e = text.Length;
            while (s < e && char.IsWhiteSpace(text[s]))
                s++;
            while (e > s && char.IsWhiteSpace(text[e - 1]))
                e--;
            if (s >= e)
                return false;

            start = s;
            end = e;
            return true;
        }

        private static int ReadToken(string text, int start, int length, int width, TokenMode mode)
        {
            switch (mode)
            {
                case TokenMode.Hex:
                    return TryReadRadix(text, start, length, width, 16, out int hex) ? hex : 0;
                case TokenMode.Base36:
                    return TryReadRadix(text, start, length, width, 36, out int base36) ? base36 : 0;
                default:
                    if (TryReadRadix(text, start, length, width, 16, out int noteHex))
                        return noteHex;
                    // 16진수가 아니면 G~Z가 든 36진 토큰이므로 0이 아닙니다(00은 위에서 16진수로 읽힘).
                    return TryReadRadix(text, start, length, width, 36, out int noteBase36) && noteBase36 > 0
                        ? Base36NoteValueOffset + noteBase36
                        : 0;
            }
        }

        /// <summary>length 글자를 radix 진수로 읽고, width에 모자란 자리는 0을 붙인 것으로 칩니다(P28 패딩).</summary>
        private static bool TryReadRadix(string text, int start, int length, int width, int radix, out int value)
        {
            int acc = 0;
            for (int j = 0; j < length; j++)
            {
                int digit = Base36CharToInt(text[start + j]);
                if (digit < 0 || digit >= radix)
                {
                    value = 0;
                    return false;
                }
                acc = acc * radix + digit;
            }
            for (int j = length; j < width; j++)
                acc *= radix;
            value = acc;
            return true;
        }

        private static int Base36CharToInt(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'A' && c <= 'Z') return c - 'A' + 10;
            if (c >= 'a' && c <= 'z') return c - 'a' + 10;
            return -1;
        }

        /// <summary>
        /// WAV 인덱스로 노트 타입 결정
        /// </summary>
        public static NoteType GetNoteType(int value, out NoteDirection? direction)
        {
            direction = null;
            
            // WAV 인덱스 기반 노트 타입 구분
            if (value == 0x01) return NoteType.Touch;      // touch
            if (value == 0x02) return NoteType.Hold;       // Hold
            if (value == 0x19) return NoteType.HoldEnd;    // Hold end
            if (value == 0x1A) { direction = NoteDirection.Left; return NoteType.FairyEnd; }  // fairy 끝노트 (1A=Left 턴)
            if (value == 0x1B) { direction = NoteDirection.Right; return NoteType.FairyEnd; } // fairy 끝노트 (1B=Right 턴)
            
            // Flick (03-0A)
            if (value >= 0x03 && value <= 0x0A)
            {
                direction = GetFlickDirection(value);
                return NoteType.Flick;
            }
            
            // Fairy (11-18)
            if (value >= 0x11 && value <= 0x18)
            {
                direction = GetFairyDirection(value);
                return NoteType.Fairy;
            }
            
            return NoteType.Touch;  // 기본값
        }

        /// <summary>
        /// 플릭 방향 결정
        /// </summary>
        public static NoteDirection GetFlickDirection(int value)
        {
            // 03: 왼쪽, 04: 왼쪽위, 05: 위, 06: 오른쪽위, 07: 오른쪽, 08: 오른쪽아래, 09: 아래, 0A: 왼쪽아래
            switch (value)
            {
                case 0x03: return NoteDirection.Left;
                case 0x04: return NoteDirection.LeftUp;
                case 0x05: return NoteDirection.Up;
                case 0x06: return NoteDirection.RightUp;
                case 0x07: return NoteDirection.Right;
                case 0x08: return NoteDirection.RightDown;
                case 0x09: return NoteDirection.Down;
                case 0x0A: return NoteDirection.LeftDown;
                default: return NoteDirection.None;
            }
        }

        /// <summary>
        /// 페어리 방향 결정 (11~18 = 시계 반대 방향: Left→LeftUp→Up→RightUp→Right→RightDown→Down→LeftDown)
        /// </summary>
        public static NoteDirection GetFairyDirection(int value)
        {
            // 11: 왼쪽, 12: 왼쪽위, 13: 위, 14: 오른쪽위, 15: 오른쪽, 16: 오른쪽아래, 17: 아래, 18: 왼쪽아래 (반시계)
            switch (value)
            {
                case 0x11: return NoteDirection.Left;
                case 0x12: return NoteDirection.LeftUp;
                case 0x13: return NoteDirection.Up;
                case 0x14: return NoteDirection.RightUp;
                case 0x15: return NoteDirection.Right;
                case 0x16: return NoteDirection.RightDown;
                case 0x17: return NoteDirection.Down;
                case 0x18: return NoteDirection.LeftDown;
                default: return NoteDirection.None;
            }
        }
    }
}
