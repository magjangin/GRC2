using UnityEngine.Networking;

namespace GRC2.Helpers
{
    /// <summary>
    /// 웹 요청(곡·그림 파일 읽기) 정리. 이미 끝났거나 다른 쪽에서 먼저 해제한 요청은 예외를 던질 수 있는데,
    /// 그때는 더 할 일이 없고 다음 곡을 읽는 흐름을 멈추면 안 되므로 예외를 무시합니다.
    /// </summary>
    internal static class WebRequests
    {
        public static void Abort(UnityWebRequest request)
        {
            try { request?.Abort(); }
            catch { /* 이미 끝났거나 해제된 요청 */ }
        }

        public static void Dispose(UnityWebRequest request)
        {
            try { request?.Dispose(); }
            catch { /* 이미 해제된 요청 */ }
        }
    }
}
