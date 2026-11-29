using System.Collections.Generic;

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
        /// 노트 데이터 파싱 (마디 길이 축소/확장 배율 지원)
        /// </summary>
        public static List<BmsNote> ParseNoteData(
            int measure,
            int channel,
            string data,
            int valueWidth = 2,
            float measureStartTick = -1f,
            float measureLengthMultiplier = 1.0f)
        {
            var notes = new List<BmsNote>();
            
            if (!ChannelToLaneMap.ContainsKey(channel))
                return notes;

            var (lane, isLeft) = ChannelToLaneMap[channel];
            var hexValues = ParseHexData(data, valueWidth);
            var measureLength = hexValues.Count;
            float startTick = measureStartTick >= 0f ? measureStartTick : measure;

            for (int i = 0; i < hexValues.Count; i++)
            {
                var value = hexValues[i];
                if (value == 0) continue;

                // measure 내 위치 계산 (0.0 ~ 1.0)
                var positionInMeasure = (float)i / measureLength;
                var tick = startTick + positionInMeasure * measureLengthMultiplier;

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
        /// 16진수 데이터 파싱 (Substring 할당 없이 직접 파싱, 홀수 자릿수 패딩 안전성 보장)
        /// </summary>
        public static List<int> ParseHexData(string data, int valueWidth = 2)
        {
            var values = new List<int>();
            if (string.IsNullOrWhiteSpace(data) || valueWidth <= 0)
                return values;

            var trimmed = data.Trim();
            int remainder = trimmed.Length % valueWidth;
            int fullTokens = trimmed.Length / valueWidth;
            int capacity = fullTokens + (remainder > 0 ? 1 : 0);
            if (capacity > 0)
                values.Capacity = capacity;

            // WAV 키 폭에 맞춰 2자리 또는 3자리 단위로 16진수 파싱.
            // 읽지 못한 조각은 버리지 않고 0(빈 슬롯)으로 둡니다. 버리면 뒤의 슬롯이 앞으로 밀려 노트 시각이 틀어집니다.
            for (int i = 0; i + valueWidth <= trimmed.Length; i += valueWidth)
            {
                values.Add(ParseHexTokenOrZero(trimmed, i, valueWidth));
            }

            if (remainder > 0)
            {
                // 홀수 자릿수/불완전한 마지막 토큰은 0을 패딩해 슬롯 정렬을 유지합니다(P28).
                // 단, 정상 토큰(ParseHexTokenOrZero)과 마찬가지로 비16진 문자가 섞이면 0(빈 슬롯)으로 처리합니다.
                int start = fullTokens * valueWidth;
                int acc = 0;
                bool valid = true;
                for (int j = 0; j < remainder; j++)
                {
                    int digit = HexCharToInt(trimmed[start + j]);
                    if (digit < 0)
                    {
                        valid = false;
                        break;
                    }
                    acc = (acc << 4) | digit;
                }
                values.Add(valid ? (acc << (4 * (valueWidth - remainder))) : 0);
            }

            return values;
        }

        private static int ParseHexTokenOrZero(string text, int start, int length)
        {
            int acc = 0;
            for (int j = 0; j < length; j++)
            {
                int digit = HexCharToInt(text[start + j]);
                if (digit < 0)
                    return 0;
                acc = (acc << 4) | digit;
            }
            return acc;
        }

        private static int HexCharToInt(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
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

























