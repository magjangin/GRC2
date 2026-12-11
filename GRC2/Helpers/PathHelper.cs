using System.IO;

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
    }
}
