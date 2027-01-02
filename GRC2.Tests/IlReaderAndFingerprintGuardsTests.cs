using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>146차 감사에서 추가한 시험.</summary>
    [Collection("ModLog 전역 상태")]
    public class IlReaderAndFingerprintGuardsTests
    {
        [Fact]
        public void IlReader_TryRead_NullOrNegativePos_ReturnsFalseSafely()
        {
            int pos = 0;
            Assert.False(IlReader.TryRead(null, ref pos, out OpCode op, out int operand, out bool unknown));
            Assert.False(unknown);

            int negPos = -1;
            Assert.False(IlReader.TryRead(new byte[] { 0x00 }, ref negPos, out op, out operand, out unknown));
            Assert.False(unknown);
            Assert.Equal(-1, negPos);
        }

        [Fact]
        public void MethodFingerprint_NullGuards_DoNotThrow()
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            Assert.Empty(MethodFingerprint.FindChanged(null, dict));
            Assert.Empty(MethodFingerprint.FindChanged(new MethodBase[] { null }, dict));
            Assert.Empty(MethodFingerprint.FindChanged(new MethodBase[] { typeof(IlReaderAndFingerprintGuardsTests).GetMethod(nameof(MethodFingerprint_NullGuards_DoNotThrow)) }, null));

            Assert.Null(MethodFingerprint.DropCompilerNumbers(null));
            Assert.Equal(string.Empty, MethodFingerprint.DropCompilerNumbers(string.Empty));
            Assert.Equal("<Foo>d__", MethodFingerprint.DropCompilerNumbers("<Foo>d__42"));
        }

        [Fact]
        public void TextFileDecoder_Compose_AsciiFastPathAndNfdStillCompose()
        {
            Assert.Null(TextFileDecoder.Compose(null));
            Assert.Equal(string.Empty, TextFileDecoder.Compose(string.Empty));

            string ascii = "Plain ASCII Title 123";
            Assert.Same(ascii, TextFileDecoder.Compose(ascii));

            // NFD 한글 자모 분리("가" = U+1100 U+1161)는 NFC(U+AC00)로 합쳐져야 함
            string nfd = "\u1100\u1161";
            Assert.Equal("\uAC00", TextFileDecoder.Compose(nfd));
        }

        [Fact]
        public void VerboseLogHandler_IntMinValueAlignment_DoesNotOverflow()
        {
            bool? prev = ModLog.VerboseOverride;
            try
            {
                ModLog.VerboseOverride = true;
                var handler = new VerboseLogHandler(4, 1, out bool enabled);
                Assert.True(enabled);
                handler.AppendFormatted("abc", int.MinValue, null);
                Assert.Equal("abc", handler.ToString());

                var padded = new VerboseLogHandler(4, 1, out bool enabled2);
                Assert.True(enabled2);
                padded.AppendFormatted("x", 3, null);
                Assert.Equal("  x", padded.ToString());
            }
            finally
            {
                ModLog.VerboseOverride = prev;
            }
        }
    }
}
