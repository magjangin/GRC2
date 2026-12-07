using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GRC2.Helpers;
using MelonLoader;

namespace GRC2.Core
{
    /// <summary>
    /// 모드 DLL에 넣어 둔 fallback 글꼴을 <c>UserData/GRC2/fonts</c>에 꺼냅니다.
    ///
    /// 게임 한국어 글꼴(FOTK-YDBackjaeM, 탈네모꼴·얇은 획)은 정적 아틀라스라 942자만 있어 "텀"·"탬"·"블" 같은 글자가 없습니다.
    /// 그런 글자를 맑은 고딕으로 그리면 모양이 튀므로, 생김새가 가장 가까운 무료 글꼴 Sunflower Light(해바라기체, SIL OFL 1.1)를
    /// 시스템 글꼴보다 먼저 씁니다. Unity <c>Font</c>는 파일 경로로만 만들 수 있어 파일로 꺼내 둡니다.
    /// OFL은 글꼴과 함께 라이선스 문서를 배포해야 하므로 라이선스 파일도 같이 꺼냅니다.
    /// </summary>
    internal static class BundledFonts
    {
        private const string LogPrefix = "[폰트]";
        private const string ResourcePrefix = "GRC2.Fonts.";

        /// <summary>꺼낼 내장 파일(리소스 이름 = 접두사 + 파일 이름). 글꼴은 이 순서대로 fallback 검색 순서가 됩니다.</summary>
        internal static readonly string[] FontFileNames = { "Sunflower-Light.ttf" };
        internal static readonly string[] LicenseFileNames = { "Sunflower-OFL.txt" };

        /// <summary>
        /// 내장 글꼴을 폴더에 꺼내고(없거나 크기가 다를 때만 씀) 쓸 수 있는 글꼴 경로를 돌려줍니다. 실패해도 예외를 던지지 않습니다.
        /// </summary>
        public static List<string> Extract(string gameFolder)
        {
            var fonts = new List<string>();
            string folder = ResolveFolder(gameFolder);
            if (string.IsNullOrEmpty(folder))
                return fonts;

            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"{LogPrefix} 내장 글꼴 폴더를 만들지 못했습니다({folder}): {ex.Message}");
                return fonts;
            }

            foreach (var name in LicenseFileNames)
                WriteResource(name, folder);

            foreach (var name in FontFileNames)
            {
                string path = WriteResource(name, folder);
                if (path != null)
                    fonts.Add(path);
            }
            return fonts;
        }

        private static string ResolveFolder(string gameFolder)
        {
            string modData = Helpers.PathHelper.ResolveModDataFolder(gameFolder);
            return modData == null ? null : Path.Combine(modData, "fonts");
        }

        /// <summary>리소스를 파일로 씁니다. 같은 크기의 파일이 이미 있으면 그대로 둡니다. 실패하면 null.</summary>
        private static string WriteResource(string fileName, string folder)
        {
            string path = Path.Combine(folder, fileName);
            string temp = path + ".tmp";
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + fileName))
                {
                    if (stream == null)
                    {
                        MelonLogger.Warning($"{LogPrefix} 모드에 내장 파일이 없습니다: {fileName}");
                        return null;
                    }

                    var existing = new FileInfo(path);
                    if (existing.Exists && existing.Length == stream.Length)
                        return path;

                    // 다른 프로세스가 읽는 중에 반쯤 쓴 파일이 남지 않게 임시 파일에 쓰고 바꿉니다.
                    using (var file = File.Create(temp))
                        stream.CopyTo(file);
                    if (File.Exists(path))
                        File.Delete(path);
                    File.Move(temp, path);
                    ModLog.Verbose($"{LogPrefix} 내장 파일을 꺼냈습니다: {path}");
                    return path;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"{LogPrefix} 내장 파일을 꺼내지 못했습니다({path}): {ex.Message}");
                return File.Exists(path) ? path : null;
            }
            finally
            {
                TryDeleteQuietly(temp);
            }
        }

        private static void TryDeleteQuietly(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
            catch
            {
                // 임시 파일 정리 실패는 무시합니다.
            }
        }
    }
}
