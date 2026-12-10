using System;
using System.Collections.Generic;
using System.Globalization;

namespace GRC2.Parsers
{
    /// <summary>
    /// BMS 제어 구문(<c>#RANDOM</c>·<c>#SETRANDOM</c>·<c>#IF</c>·<c>#ELSEIF</c>·<c>#ELSE</c>·<c>#ENDIF</c>·<c>#ENDRANDOM</c>)을 풀어
    /// 고른 분기의 줄만 남깁니다(2026-12-06, 26차 감사, 알려진_문제 E4).
    /// <c>#SWITCH</c>·<c>#SETSWITCH</c>·<c>#CASE</c>·<c>#SKIP</c>·<c>#DEF</c>·<c>#ENDSW</c>도 같은 방식으로 풉니다(2026-12-07, 35차 감사, E4b).
    /// C의 switch처럼 맞는 <c>#CASE</c>부터 <c>#SKIP</c>까지(그 사이의 다른 <c>#CASE</c>를 지나) 읽고, 맞는 것이 없으면 <c>#DEF</c>부터 읽습니다.
    /// 값은 <c>#SETSWITCH n</c>이면 n, 아니면 RANDOM과 같은 기본 분기입니다.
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
            /// <summary>만난 <c>#SWITCH</c>/<c>#SETSWITCH</c> 수(E4b).</summary>
            public int SwitchBlocks;

            public bool HasControlFlow => RandomBlocks > 0 || SwitchBlocks > 0 || SkippedLines > 0 || Mismatches > 0;
        }

        /// <summary>열린 <c>#IF</c> 또는 <c>#SWITCH</c> 블록. 안쪽 줄을 읽을지(<see cref="IsActive"/>)는 바깥 블록까지 반영한 값입니다.</summary>
        private abstract class Frame
        {
            public bool ParentActive;
            public abstract bool IsActive { get; }
        }

        private sealed class IfFrame : Frame
        {
            public bool BranchTaken;
            public bool Active;
            public override bool IsActive => Active;
        }

        private sealed class SwitchFrame : Frame
        {
            public int Value;
            /// <summary>이미 어떤 <c>#CASE</c>(또는 <c>#DEF</c>)로 들어갔는지. 들어간 뒤의 <c>#DEF</c>는 새로 시작하지 않습니다.</summary>
            public bool Matched;
            /// <summary>지금 읽는 중인지(맞는 CASE 뒤, SKIP 전).</summary>
            public bool Executing;
            /// <summary><c>#SKIP</c>을 만나 <c>#ENDSW</c>까지 버리는 중인지.</summary>
            public bool Skipped;
            public override bool IsActive => ParentActive && Executing && !Skipped;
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
            var ifFrames = new Stack<Frame>();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line?.TrimStart();
                bool active = ifFrames.Count == 0 || ifFrames.Peek().IsActive;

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
                    if (!(ifFrames.Count > 0 && ifFrames.Peek() is IfFrame frame)) { report.Mismatches++; continue; }
                    bool matches = !frame.BranchTaken && randomValues.Count > 0 && TryParsePositive(arg, out int value) && value == randomValues.Peek().Value;
                    frame.Active = frame.ParentActive && matches;
                    frame.BranchTaken |= matches;
                    continue;
                }

                if (IsBareCommand(trimmed, "ELSE"))
                {
                    result[i] = string.Empty;
                    if (!(ifFrames.Count > 0 && ifFrames.Peek() is IfFrame frame)) { report.Mismatches++; continue; }
                    frame.Active = frame.ParentActive && !frame.BranchTaken;
                    frame.BranchTaken = true;
                    continue;
                }

                if (IsBareCommand(trimmed, "ENDIF") || IsBareCommand(trimmed, "IFEND"))
                {
                    result[i] = string.Empty;
                    if (ifFrames.Count > 0 && ifFrames.Peek() is IfFrame) ifFrames.Pop();
                    else report.Mismatches++;
                    continue;
                }

                if (TryCommand(trimmed, "SWITCH", out arg) || TryCommand(trimmed, "SETSWITCH", out arg))
                {
                    result[i] = string.Empty;
                    if (active)
                        report.SwitchBlocks++;
                    bool isSet = trimmed.StartsWith("#SETSWITCH", StringComparison.OrdinalIgnoreCase);
                    ifFrames.Push(new SwitchFrame { ParentActive = active, Value = isSet && TryParsePositive(arg, out int set) ? set : DefaultBranch });
                    continue;
                }

                if (TryCommand(trimmed, "CASE", out arg))
                {
                    result[i] = string.Empty;
                    if (!(ifFrames.Count > 0 && ifFrames.Peek() is SwitchFrame sw)) { report.Mismatches++; continue; }
                    // 이미 읽는 중이면 다음 CASE를 지나 계속 읽습니다(fall-through).
                    if (!sw.Skipped && !sw.Executing && TryParsePositive(arg, out int value) && value == sw.Value)
                    {
                        sw.Executing = true;
                        sw.Matched = true;
                    }
                    continue;
                }

                if (IsBareCommand(trimmed, "SKIP"))
                {
                    result[i] = string.Empty;
                    if (!(ifFrames.Count > 0 && ifFrames.Peek() is SwitchFrame sw)) { report.Mismatches++; continue; }
                    if (sw.Executing)
                        sw.Skipped = true;
                    continue;
                }

                if (IsBareCommand(trimmed, "DEF"))
                {
                    result[i] = string.Empty;
                    if (!(ifFrames.Count > 0 && ifFrames.Peek() is SwitchFrame sw)) { report.Mismatches++; continue; }
                    // 보통 맨 끝에 둡니다. 앞에서 맞는 CASE가 없었을 때만 여기서 시작합니다(뒤쪽 CASE는 미리 보지 않음).
                    if (!sw.Skipped && !sw.Matched)
                    {
                        sw.Executing = true;
                        sw.Matched = true;
                    }
                    continue;
                }

                if (IsBareCommand(trimmed, "ENDSW") || IsBareCommand(trimmed, "ENDSWITCH"))
                {
                    result[i] = string.Empty;
                    if (!ContainsSwitch(ifFrames)) { report.Mismatches++; continue; }
                    // ENDIF를 빠뜨린 IF는 이 SWITCH에 속한 것으로 보고 함께 닫습니다.
                    while (!(ifFrames.Pop() is SwitchFrame))
                        report.Mismatches++;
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

        private static bool ContainsSwitch(Stack<Frame> frames)
        {
            foreach (var frame in frames)
            {
                if (frame is SwitchFrame)
                    return true;
            }
            return false;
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
                if (TryCommand(trimmed, "RANDOM", out _) || TryCommand(trimmed, "SETRANDOM", out _) || TryCommand(trimmed, "IF", out _) ||
                    TryCommand(trimmed, "SWITCH", out _) || TryCommand(trimmed, "SETSWITCH", out _))
                    return true;
            }
            return false;
        }

        private static readonly char[] SpaceOrTab = { ' ', '\t' };

        /// <summary>"#NAME 값" 형식이면 값을 돌려줍니다. "#IFX"처럼 이름 뒤에 다른 글자가 붙으면 아닙니다.</summary>
        private static bool TryCommand(string trimmed, string name, out string argument)
        {
            argument = null;
            int length = name.Length + 1;
            if (trimmed.Length <= length || trimmed[0] != '#' ||
                string.Compare(trimmed, 1, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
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
            if (trimmed.Length < length || trimmed[0] != '#' ||
                string.Compare(trimmed, 1, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                return false;
            return trimmed.Length == length || char.IsWhiteSpace(trimmed[length]);
        }

        private static bool TryParsePositive(string text, out int value)
        {
            string token = text;
            int space = token.IndexOfAny(SpaceOrTab);
            if (space > 0)
                token = token.Substring(0, space);
            return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
        }
    }
}
