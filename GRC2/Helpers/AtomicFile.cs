using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GRC2.Helpers
{
    /// <summary>
    /// 파일을 통째로 다시 쓸 때 반쯤 쓴 파일이 남지 않게, 옆의 임시 파일에 다 쓴 뒤 한 번에 바꿉니다(119차 감사, 알려진_문제 R48).
    /// 예전에는 <c>File.WriteAllText</c>가 대상 파일을 먼저 비우고 썼습니다. 그 사이에 게임이 꺼지거나(강제 종료·충돌) 다른 프로그램이 읽으면
    /// 빈 파일·잘린 파일이 남았습니다. 특히 <c>compat_report.txt</c>는 실행 중에도 다시 쓰고(<c>CompatReport.TryRewrite</c>),
    /// <c>tools/check_game_version.ps1</c>이 게임이 켜진 채로 읽을 수 있으며, <c>MelonPreferences.cfg</c>는 다른 모드의 설정까지 들어 있습니다.
    ///
    /// 바꾸기는 대상이 있으면 <see cref="File.Replace(string, string, string)"/>(한 번에 바뀜), 그게 안 되는 환경이면 지우고 옮기기입니다.
    /// Unity 없이 테스트되고, 게임의 Mono에서도 같은 테스트를 돌립니다(<c>AuditRound103Tests</c>).
    /// </summary>
    public static class AtomicFile
    {
        /// <summary>임시 파일 이름 끝. 대상 옆에 두어 같은 드라이브 안에서 바꿉니다(드라이브를 넘으면 한 번에 바뀌지 않음).</summary>
        public const string TempSuffix = ".grc2tmp";

        public static void WriteAllText(string path, string text, Encoding encoding)
        {
            WriteAllText(path, text, encoding, null);
        }

        /// <summary>
        /// <paramref name="backupPath"/>가 있으면 바꾸기 전의 <paramref name="path"/>를 그 이름으로 남깁니다(이전 보관본은 지움).
        /// 대상이 없으면 보관본은 건드리지 않습니다(예전 <c>CompatReport.TryWrite</c>와 같음).
        /// </summary>
        public static void WriteAllText(string path, string text, Encoding encoding, string backupPath)
        {
            if (encoding == null)
                throw new ArgumentNullException(nameof(encoding));
            WriteAllBytes(path, encoding.GetPreamble(), encoding.GetBytes(text ?? string.Empty), backupPath);
        }

        /// <summary><see cref="File.WriteAllLines(string, IEnumerable{string})"/>처럼 줄마다 <see cref="Environment.NewLine"/>을 붙입니다.</summary>
        public static void WriteAllLines(string path, IEnumerable<string> lines, Encoding encoding)
        {
            var sb = new StringBuilder();
            if (lines != null)
            {
                foreach (var line in lines)
                    sb.Append(line).Append(Environment.NewLine);
            }
            WriteAllText(path, sb.ToString(), encoding);
        }

        private static void WriteAllBytes(string path, byte[] preamble, byte[] body, string backupPath)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentException("경로가 비었습니다.", nameof(path));

            string temp = path + TempSuffix;
            try
            {
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    if (preamble != null && preamble.Length > 0)
                        stream.Write(preamble, 0, preamble.Length);
                    stream.Write(body, 0, body.Length);
                    stream.Flush(true);
                }
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
            ReplaceWith(temp, path, backupPath);
        }

        /// <summary>
        /// 다 쓴 <paramref name="temp"/>로 <paramref name="path"/>를 바꿉니다. <paramref name="backupPath"/>가 있으면 바뀌기 전 파일을 그 이름으로 남깁니다.
        /// 실패하면 임시 파일을 지우고 예외를 그대로 던집니다.
        /// </summary>
        public static void ReplaceWith(string temp, string path, string backupPath = null)
        {
            if (string.IsNullOrEmpty(temp))
                throw new ArgumentException("임시 파일 경로가 비었습니다.", nameof(temp));
            if (string.IsNullOrEmpty(path))
                throw new ArgumentException("대상 파일 경로가 비었습니다.", nameof(path));

            try
            {
                if (!File.Exists(path))
                {
                    File.Move(temp, path);
                    return;
                }

                // 보관본이 이미 있으면 File.Replace가 실패하는 환경이 있어 먼저 지웁니다.
                if (!string.IsNullOrEmpty(backupPath) && File.Exists(backupPath))
                    File.Delete(backupPath);

                try
                {
                    File.Replace(temp, path, string.IsNullOrEmpty(backupPath) ? null : backupPath);
                }
                catch (Exception ex) when (ex is PlatformNotSupportedException || ex is NotImplementedException || ex is IOException)
                {
                    // File.Replace를 못 쓰는 파일 시스템(일부 네트워크·FAT 드라이브)이나 런타임. 예전 방식(지우고 옮기기)으로 바꿉니다.
                    // 그래도 내용은 이미 다 쓴 뒤라 잘린 파일은 남지 않습니다.
                    if (string.IsNullOrEmpty(backupPath))
                        File.Delete(path);
                    else
                        File.Move(path, backupPath);
                    File.Move(temp, path);
                }
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // 남은 임시 파일은 다음에 같은 파일을 쓸 때 덮어씁니다.
            }
        }
    }
}
