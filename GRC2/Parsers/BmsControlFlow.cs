using System;
using System.Collections.Generic;
using System.Globalization;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 제어 구문(<c>#RANDOM</c>·<c>#SETRANDOM</c>·<c>#IF</c>·<c>#ELSEIF</c>·<c>#ELSE</c>·<c>#ENDIF</c>·<c>#ENDRANDOM</c>)을 풀어
    /// 고른 분기의 줄만 남깁니다(2026-12-06, 26차 감사, 알려진_문제 E4).
    ///
    /// 예전 파서는 제어 구문을 몰라 모든 분기의 마디 줄을 읽었고, 분기가 있는 BMS는 노트가 겹쳐 들어갔습니다(같은 레인·같은 시각의
    /// 중복 노트, 홀드 짝이 엉킴). 무작위 대신 항상 같은 분기를 고릅니다: <c>#SETRANDOM n</c>이 있으면 n, 없으면 1.
    /// 커스텀 곡은 플레이마다 같은 차트가 나와야 기록·연습이 의미 있기 때문입니다. 버린 줄은 빈 문자열로 바꿔 줄 위치는 유지합니다.
    /// 중첩된 분기는 바깥 분기가 버려졌으면 안쪽도 모두 버립니다(beatoraja처럼 마지막 조건만 보면 바깥이 거짓인데 안쪽 줄이 살아남음).
    /// </summary>
    internal static class BmsControlFlow
    {
        internal sealed class Report
        {
            /// <summary>만난 <c>#RANDOM</c>/<c>#SETRANDOM</c> 수.</summary>
            public int RandomBlocks;
            /// <summary>분기가 버려져 지운 줄 수(빈 줄·주석 제외).</summary>
            public int SkippedLines;
            /// <summary>짝이 맞지 않는 <c>#IF</c>/<c>#ENDIF</c> 등(파일 끝까지 열린 블록 포함).</summary>
            public int Mismatches;

            public bool HasControlFlow => RandomBlocks > 0 || SkippedLines > 0 || Mismatches > 0;
        }

        private sealed class IfFrame
        {
            public bool ParentActive;
            public bool BranchTaken;
            public bool Active;
        }

        /// <summary>항상 고르는 분기 번호(<c>#SETRANDOM</c>이 없을 때).</summary>
        internal const int DefaultBranch = 1;

        /// <summary>제어 구문을 풀어 새 줄 배열을 돌려줍니다. 제어 구문이 없으면 입력 배열을 그대로 돌려줍니다(할당 없음).</summary>
        internal static string[] Apply(string[] lines, out Report report)
        {
            report = new Report();
            if (lines == null || !ContainsControlFlow(lines))
                return lines;

            var result = new string[lines.Length];
            // RANDOM 값과, 그 RANDOM이 열릴 때의 IF 깊이(ENDRANDOM에서 ENDIF를 빠뜨린 IF를 함께 닫으려고).
            var randomValues = new Stack<(int Value, int IfDepth)>();
            var ifFrames = new Stack<IfFrame>();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line?.TrimStart();
                bool active = ifFrames.Count == 0 || ifFrames.Peek().Active;

                if (string.IsNullOrEmpty(trimmed) || trimmed[0] != '#')
                {
                    result[i] = active ? line : string.Empty;
                    continue;
                }

                if (TryCommand(trimmed, "RANDOM", out string arg) || TryCommand(trimmed, "SETRANDOM", out arg))
                {
                    result[i] = string.Empty;
                    // 버려진 분기 안의 RANDOM도 짝(ENDRANDOM)이 바깥 값을 꺼내지 않게 똑같이 쌓습니다. 세는 것만 살아 있는 분기에서 합니다.
                    if (active)
                        report.RandomBlocks++;
                    bool isSet = trimmed.StartsWith("#SETRANDOM", StringComparison.OrdinalIgnoreCase);
                    randomValues.Push((isSet && TryParsePositive(arg, out int set) ? set : DefaultBranch, ifFrames.Count));
                    continue;
                }

                if (TryCommand(trimmed, "IF", out arg))
                {
                    result[i] = string.Empty;
                    // RANDOM 없는 IF는 잘못된 파일이지만 beatoraja처럼 내용을 살립니다(버리면 노트가 통째로 사라짐).
                    bool matches = randomValues.Count == 0 ||
                        (TryParsePositive(arg, out int value) && value == randomValues.Peek().Value);
                    if (randomValues.Count == 0)
                        report.Mismatches++;
                    ifFrames.Push(new IfFrame { ParentActive = active, BranchTaken = matches, Active = active && matches });
                    continue;
                }

                if (TryCommand(trimmed, "ELSEIF", out arg))
                {
                    result[i] = string.Empty;
                    if (ifFrames.Count == 0) { report.Mismatches++; continue; }
                    var frame = ifFrames.Peek();
                    bool matches = !frame.BranchTaken && randomValues.Count > 0 && TryParsePositive(arg, out int value) && value == randomValues.Peek().Value;
                    frame.Active = frame.ParentActive && matches;
                    frame.BranchTaken |= matches;
                    continue;
                }

                if (IsBareCommand(trimmed, "ELSE"))
                {
                    result[i] = string.Empty;
                    if (ifFrames.Count == 0) { report.Mismatches++; continue; }
                    var frame = ifFrames.Peek();
                    frame.Active = frame.ParentActive && !frame.BranchTaken;
                    frame.BranchTaken = true;
                    continue;
                }

                if (IsBareCommand(trimmed, "ENDIF") || IsBareCommand(trimmed, "IFEND"))
                {
                    result[i] = string.Empty;
                    if (ifFrames.Count == 0) report.Mismatches++;
                    else ifFrames.Pop();
                    continue;
                }

                if (IsBareCommand(trimmed, "ENDRANDOM"))
                {
                    result[i] = string.Empty;
                    // 열린 IF가 남아 있으면 이 RANDOM에 속한 것으로 보고 함께 닫습니다(ENDIF를 빠뜨린 파일).
                    if (randomValues.Count == 0)
                    {
                        report.Mismatches++;
                        continue;
                    }
                    int depth = randomValues.Pop().IfDepth;
                    while (ifFrames.Count > depth)
                    {
                        ifFrames.Pop();
                        report.Mismatches++;
                    }
                    continue;
                }

                if (active)
                {
                    result[i] = line;
                }
                else
                {
                    result[i] = string.Empty;
                    report.SkippedLines++;
                }
            }

            report.Mismatches += ifFrames.Count;
            return result;
        }

        private static bool ContainsControlFlow(string[] lines)
        {
            foreach (var line in lines)
            {
                if (string.IsNullOrEmpty(line))
                    continue;
                string trimmed = line.TrimStart();
                if (trimmed.Length < 3 || trimmed[0] != '#')
                    continue;
                if (TryCommand(trimmed, "RANDOM", out _) || TryCommand(trimmed, "SETRANDOM", out _) || TryCommand(trimmed, "IF", out _))
                    return true;
            }
            return false;
        }

        /// <summary>"#NAME 값" 형식이면 값을 돌려줍니다. "#IFX"처럼 이름 뒤에 다른 글자가 붙으면 아닙니다.</summary>
        private static bool TryCommand(string trimmed, string name, out string argument)
        {
            argument = null;
            int length = name.Length + 1;
            if (trimmed.Length <= length || !trimmed.StartsWith("#" + name, StringComparison.OrdinalIgnoreCase))
                return false;
            char next = trimmed[length];
            if (next != ' ' && next != '\t')
                return false;
            argument = trimmed.Substring(length).Trim();
            return argument.Length > 0;
        }

        /// <summary>"#ENDIF"처럼 값 없는 명령(뒤에 공백·주석만 허용).</summary>
        private static bool IsBareCommand(string trimmed, string name)
        {
            int length = name.Length + 1;
            if (trimmed.Length < length || !trimmed.StartsWith("#" + name, StringComparison.OrdinalIgnoreCase))
                return false;
            return trimmed.Length == length || char.IsWhiteSpace(trimmed[length]);
        }

        private static bool TryParsePositive(string text, out int value)
        {
            string token = text;
            int space = token.IndexOfAny(new[] { ' ', '\t' });
            if (space > 0)
                token = token.Substring(0, space);
            return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
        }
    }
}
