using System;
using System.IO;
using System.Text;

namespace GRC2.Helpers
{
    /// <summary>
    /// 사용자가 준 파일 경로를 절대 경로로 정규화합니다. 잘못된 경로는 예외 대신 null입니다.
    /// (<c>CustomAssetManager</c>와 <c>CustomBgmPlayer</c>가 각자 갖고 있던 같은 로직을 모았습니다.)
    /// </summary>
    public static class PathHelper
    {
        /// <summary>비어 있거나 잘못된 경로면 null, 아니면 절대 경로(파일이 없어도 됨).</summary>
        public static string GetFullPathOrNull(string path)
        {
            try
            {
                return string.IsNullOrWhiteSpace(path)
                    ? null
                    : Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>파일이 실제로 있을 때만 절대 경로, 아니면 null.</summary>
        public static string GetExistingFullPathOrNull(string path)
        {
            string fullPath = GetFullPathOrNull(path);
            return fullPath != null && File.Exists(fullPath)
                ? fullPath
                : null;
        }

        /// <summary>파일의 UTC 수정 시각. 경로가 비어 있거나 접근에 실패하면 <see cref="DateTime.MinValue"/>를 돌려줍니다.</summary>
        public static DateTime GetLastWriteTimeUtcOrMin(string path)
        {
            if (string.IsNullOrEmpty(path))
                return DateTime.MinValue;

            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        /// <summary>경로 끝의 디렉터리 구분자(<c>\</c>, <c>/</c>)를 제거합니다. 루트 경로(<c>C:\</c>, <c>/</c>)는 보존합니다.</summary>
        public static string TrimTrailingSeparators(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            int end = path.Length;
            while (end > 0 && (path[end - 1] == '\\' || path[end - 1] == '/'))
                end--;

            // 단일 구분자("/")나 드라이브 루트("C:\")를 빈 문자열이나 드라이브 상대 경로("C:")로 망가뜨리지 않습니다.
            if (end == 0)
                return path.Substring(0, 1);
            if (end == 2 && path[1] == ':' && IsAsciiLetter(path[0]) && path.Length > 2)
                return path.Substring(0, 3);

            return end == path.Length ? path : path.Substring(0, end);
        }

        /// <summary>macOS가 exFAT/네트워크 드라이브에 남기는 AppleDouble 부속 파일(<c>._이름</c>)인지 판별합니다.</summary>
        public static bool IsMacSidecarFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return false;

            int lastSep = filePath.LastIndexOfAny(DirectorySeparators);
            int nameStart = lastSep >= 0 ? lastSep + 1 : 0;
            return filePath.Length - nameStart >= 2 && filePath[nameStart] == '.' && filePath[nameStart + 1] == '_';
        }

        private static readonly char[] DirectorySeparators = { '\\', '/' };

        /// <summary>모드 전용 데이터 폴더 이름(<c>UserData/GRC2</c>).</summary>
        public const string ModDataFolderName = "GRC2";

        /// <summary>
        /// MelonLoader의 <c>UserData</c> 폴더. MelonLoader가 값을 주지 못하면(테스트 호스트, 초기화 전) <c>게임폴더/UserData</c>, 그것도 없으면 null.
        /// (<c>BundledFonts</c>·<c>CustomMusicIdRegistry</c>·<c>ResultScreenDiagnostics</c>가 각자 갖고 있던 같은 로직을 모았습니다, 42차 감사.)
        /// </summary>
        public static string ResolveUserDataFolder(string gameFolder)
        {
            string userData = null;
            try { userData = MelonLoader.Utils.MelonEnvironment.UserDataDirectory; }
            catch { /* 아래 대체 경로 사용 */ }
            if (string.IsNullOrEmpty(userData) && !string.IsNullOrWhiteSpace(gameFolder))
            {
                try { userData = Path.Combine(gameFolder, "UserData"); }
                catch { return null; }
            }
            return string.IsNullOrEmpty(userData) ? null : userData;
        }

        /// <summary><c>UserData/GRC2</c> 경로(폴더를 만들지는 않음). UserData를 정하지 못하면 null.</summary>
        public static string ResolveModDataFolder(string gameFolder)
        {
            string userData = ResolveUserDataFolder(gameFolder);
            return userData == null ? null : Path.Combine(userData, ModDataFolderName);
        }

        /// <summary>
        /// <c>UnityWebRequest</c>용 <c>file://</c> URI를 세그먼트별 퍼센트 인코딩으로 만듭니다.
        /// <c>new Uri(path).AbsoluteUri</c>는 경로 안의 <c>%41</c> 같은 조각을 이스케이프로 풀어 버려 없는 파일을 열 수 있습니다.
        /// 드라이브(<c>C:</c>)와 UNC 호스트는 그대로 두고, 공백·한글·<c>%</c>·<c>#</c>·<c>?</c>는 안전하게 인코딩합니다.
        /// </summary>
        public static string ToFileUri(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
                return string.Empty;

            string normalized = fullPath.Replace('\\', '/');
            var builder = new StringBuilder("file://", normalized.Length + 16);
            int restStart;
            if (normalized.StartsWith("//", StringComparison.Ordinal))
            {
                int hostEnd = normalized.IndexOf('/', 2);
                if (hostEnd < 0)
                    hostEnd = normalized.Length;

                builder.Append(normalized, 2, hostEnd - 2);
                restStart = hostEnd;
            }
            else if (normalized.Length >= 2 && normalized[1] == ':' && IsAsciiLetter(normalized[0]))
            {
                builder.Append('/').Append(normalized, 0, 2);
                restStart = 2;
            }
            else
            {
                restStart = 0;
            }

            int pos = restStart;
            int builderStartLen = builder.Length;
            while (pos < normalized.Length)
            {
                int slash = normalized.IndexOf('/', pos);
                int end = slash >= 0 ? slash : normalized.Length;
                if (end > pos)
                    builder.Append('/').Append(Uri.EscapeDataString(normalized.Substring(pos, end - pos)));

                if (slash < 0)
                    break;

                pos = slash + 1;
            }

            if (builder.Length == builderStartLen &&
                (normalized == "/" || (restStart == 2 && normalized.Length == 3 && normalized[2] == '/')))
            {
                builder.Append('/');
            }

            return builder.ToString();
        }

        private static bool IsAsciiLetter(char c)
            => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }
}
