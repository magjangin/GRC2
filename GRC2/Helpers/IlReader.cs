using System;
using System.Reflection;
using System.Reflection.Emit;

namespace GRC2.Helpers
{
    /// <summary>메서드 본문 IL을 명령 하나씩 읽습니다(<see cref="ModReferenceScanner"/>, <see cref="MethodFingerprint"/>).</summary>
    internal static class IlReader
    {
        private static readonly OpCode[] OneByteOpCodes = new OpCode[0x100];
        private static readonly OpCode[] TwoByteOpCodes = new OpCode[0x100];

        static IlReader()
        {
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!(field.GetValue(null) is OpCode op))
                    continue;
                ushort value = unchecked((ushort)op.Value);
                if (op.Size == 1)
                    OneByteOpCodes[value] = op;
                else
                    TwoByteOpCodes[value & 0xFF] = op;
            }
        }

        /// <summary>
        /// <paramref name="pos"/>의 명령을 읽고 다음 명령으로 옮깁니다. 피연산자는 <paramref name="operand"/>부터 새 <paramref name="pos"/> 앞까지입니다.
        /// 끝이거나 잘렸으면 false, 모르는 명령이면 false와 <paramref name="unknown"/>(위치를 잃으면 엉뚱한 바이트를 토큰으로 읽으므로 그만둬야 함).
        /// </summary>
        internal static bool TryRead(byte[] il, ref int pos, out OpCode op, out int operand, out bool unknown)
        {
            op = default;
            operand = pos;
            unknown = false;
            if (il == null || pos < 0 || pos >= il.Length)
                return false;

            byte code = il[pos++];
            if (code == 0xFE)
            {
                if (pos >= il.Length)
                    return false;
                op = TwoByteOpCodes[il[pos++]];
            }
            else
            {
                op = OneByteOpCodes[code];
            }

            operand = pos;
            int fixedSize = op.Size == 0 ? UnknownOperand : OperandSize(op.OperandType);
            if (fixedSize == UnknownOperand)
            {
                unknown = true;
                return false;
            }

            long size = fixedSize;
            if (op.OperandType == OperandType.InlineSwitch)
            {
                if (pos + 4 > il.Length)
                    return false;
                size = 4L + 4L * BitConverter.ToUInt32(il, pos);
            }

            if (pos + size > il.Length)
                return false;
            pos += (int)size;
            return true;
        }

        private const int UnknownOperand = -1;

        /// <summary>피연산자 바이트 수. switch는 갈래 수를 담은 앞 4바이트만 셉니다. 모르는 종류면 <see cref="UnknownOperand"/>.</summary>
        private static int OperandSize(OperandType type)
        {
            switch (type)
            {
                case OperandType.InlineNone:
                    return 0;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    return 1;
                case OperandType.InlineVar:
                    return 2;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    return 8;
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                case OperandType.InlineBrTarget:
                case OperandType.InlineI:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineSwitch:
                case OperandType.ShortInlineR:
                    return 4;
                default:
                    return UnknownOperand;
            }
        }

        /// <summary>피연산자가 필드·메서드·형식 토큰인지(문자열·시그니처 토큰은 아님).</summary>
        internal static bool IsMemberToken(OperandType type) =>
            type == OperandType.InlineField || type == OperandType.InlineMethod || type == OperandType.InlineType || type == OperandType.InlineTok;
    }
}
