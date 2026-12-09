using System;
using System.Text;
using MelonLoader;

namespace GRC2.Helpers
{
    /// <summary>
    /// 일관된 에러 로깅을 위한 헬퍼 클래스
    /// </summary>
    public static class ErrorLogger
    {
        /// <summary>
        /// 사라진 게임 멤버 예외(<see cref="MissingMemberException"/>·<see cref="TypeLoadException"/>)를 호환성 보고서의 <c>[실행 중]</c> 절에도 남깁니다
        /// (53차 감사, R30). 예전에는 훅 안에서 잡힌 이런 예외가 로그에만 있어 보고서는 통과로 보였습니다. 기록 쪽이 무엇을 던져도 로깅은 계속합니다.
        /// </summary>
        private static void RecordUpdateSignal(string context, Exception ex)
        {
            try { InvokeRecordUpdateSignal(context, ex); }
            catch { }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InvokeRecordUpdateSignal(string context, Exception ex) =>
            Core.GameCompatibility.RecordExceptionIfUpdateSignal(context, ex);

        /// <summary>
        /// 예외를 표준 형식으로 로깅합니다.
        /// </summary>
        /// <param name="ex">로깅할 예외</param>
        /// <param name="context">컨텍스트 정보 (예: "[ClassName] MethodName")</param>
        /// <param name="additionalMessage">추가 메시지 (선택사항)</param>
        public static void LogException(Exception ex, string context, string additionalMessage = null)
        {
            if (ex == null)
            {
                string nullMsg = string.IsNullOrEmpty(context) ? "예외가 null입니다." : context + " 예외가 null입니다.";
                try { MelonLogger.Error(nullMsg); }
                catch { Console.Error.WriteLine(nullMsg); }
                return;
            }

            var messageBuilder = new StringBuilder();

            if (!string.IsNullOrEmpty(context))
                messageBuilder.Append(context).Append(' ');

            if (!string.IsNullOrEmpty(additionalMessage))
                messageBuilder.Append(additionalMessage).Append(": ");

            messageBuilder.Append("오류: ").Append(ex.Message);

            if (ex.InnerException != null)
                messageBuilder.Append(" (내부 예외: ").Append(ex.InnerException.Message).Append(')');

            string message = messageBuilder.ToString();
            RecordUpdateSignal(context, ex);
            try
            {
                MelonLogger.Error(message);
                if (!string.IsNullOrEmpty(ex.StackTrace))
                    MelonLogger.Error(ex.StackTrace);
            }
            catch
            {
                Console.Error.WriteLine(message);
                if (!string.IsNullOrEmpty(ex.StackTrace))
                    Console.Error.WriteLine(ex.StackTrace);
            }
        }

        /// <summary>
        /// 예외를 경고 레벨로 로깅합니다 (치명적이지 않은 오류용).
        /// </summary>
        /// <param name="ex">로깅할 예외</param>
        /// <param name="context">컨텍스트 정보 (예: "[ClassName] MethodName")</param>
        /// <param name="additionalMessage">추가 메시지 (선택사항)</param>
        public static void LogWarning(Exception ex, string context, string additionalMessage = null)
        {
            if (ex == null)
            {
                string nullMsg = string.IsNullOrEmpty(context) ? "예외가 null입니다." : context + " 예외가 null입니다.";
                try { MelonLogger.Warning(nullMsg); }
                catch { Console.Error.WriteLine(nullMsg); }
                return;
            }

            var messageBuilder = new StringBuilder();

            if (!string.IsNullOrEmpty(context))
                messageBuilder.Append(context).Append(' ');

            if (!string.IsNullOrEmpty(additionalMessage))
                messageBuilder.Append(additionalMessage).Append(": ");

            messageBuilder.Append("경고: ").Append(ex.Message);

            if (ex.InnerException != null)
                messageBuilder.Append(" (내부 예외: ").Append(ex.InnerException.Message).Append(')');

            string message = messageBuilder.ToString();
            RecordUpdateSignal(context, ex);
            try
            {
                MelonLogger.Warning(message);
            }
            catch
            {
                Console.Error.WriteLine(message);
            }
        }
    }
}
