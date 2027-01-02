using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GRC2.Core
{
    /// <summary>
    /// 시작 호환성 점검 결과를 <c>UserData/GRC2/compat_report.txt</c>에 남깁니다(2026-12-07, 42차 감사, R27).
    ///
    /// 게임이 업데이트되면 지금까지는 <c>MelonLoader/Latest.log</c> 수천 줄에서 <c>[호환성]</c> 줄을 찾아야 했고, 다음 실행이 로그를 덮어쓰면
    /// 직전 결과도 사라졌습니다. 이 파일은 마지막 실행의 판정·설치 버전·계약 수·문제 목록을 한곳에 두고, 직전 실행은
    /// <c>compat_report.prev.txt</c>로 한 번 보관합니다. <c>tools/check_game_version.ps1</c>이 게임을 켜지 않고 이 파일을 읽어
    /// "마지막으로 게임을 켰을 때 점검이 통과했는지"를 보여 줍니다.
    ///
    /// 머리 부분은 <c>키=값</c> 한 줄씩(ASCII 키)이라 스크립트가 정규식 한 줄로 읽습니다. 값의 줄바꿈은 공백으로 바꿉니다.
    /// </summary>
    public sealed class CompatReport
    {
        public const string FileName = "compat_report.txt";
        public const string PreviousFileName = "compat_report.prev.txt";
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public DateTimeOffset Time { get; set; } = DateTimeOffset.Now;
        public string ModVersion { get; set; }
        /// <summary>설치된 Steam Build ID. 읽지 못했으면 null(독립 사본은 정상).</summary>
        public string BuildId { get; set; }
        public string Mvid { get; set; }
        public string UnityVersion { get; set; }
        public string MelonLoaderVersion { get; set; }
        public int FieldCount { get; set; }
        public int ConstantCount { get; set; }
        public int SceneCount { get; set; }
        /// <summary>Harmony가 실제로 패치한 게임 메서드 수. 세지 못했으면 null.</summary>
        public int? PatchedMethods { get; set; }
        public int? GameReferences { get; set; }

        private readonly List<string> _problems = new List<string>();
        private readonly List<string> _notes = new List<string>();

        /// <summary>문제 수(시작 로그의 "문제 n건"과 같은 값). 목록 줄 수보다 클 수 있습니다(생략한 참조 실패).</summary>
        public int ProblemCount { get; private set; }
        public IReadOnlyList<string> Problems => _problems;
        public IReadOnlyList<string> Notes => _notes;

        /// <summary>문제 한 줄을 남깁니다. <paramref name="count"/>는 이 줄이 대표하는 문제 수(생략 줄은 여러 건).</summary>
        public void AddProblem(string line, int count = 1)
        {
            if (count < 0)
                count = 0;
            ProblemCount += count;
            if (!string.IsNullOrEmpty(line))
                _problems.Add(line);
        }

        /// <summary>문제로 세지 않는 참고 한 줄(예: Build ID를 읽지 못함).</summary>
        public void AddNote(string line)
        {
            if (!string.IsNullOrEmpty(line))
                _notes.Add(line);
        }

        /// <summary>보고서에 적는 실행 중 경고의 최대 줄 수. 넘는 것은 개수만 셉니다(같은 키는 한 번만 들어옴).</summary>
        public const int MaxRuntimeIssues = 30;

        private readonly List<string> _runtimeIssues = new List<string>();

        /// <summary>시작 점검 뒤 플레이 중에 드러난 호환성 경고 수(44차 감사, R28). 목록 줄 수보다 클 수 있습니다(상한 초과).</summary>
        public int RuntimeIssueCount { get; private set; }
        public IReadOnlyList<string> RuntimeIssues => _runtimeIssues;

        /// <summary>실행 중 경고 한 줄을 더합니다. 상한을 넘으면 개수만 늘립니다.</summary>
        public void AddRuntimeIssue(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;
            RuntimeIssueCount++;
            if (_runtimeIssues.Count < MaxRuntimeIssues)
                _runtimeIssues.Add(line);
        }

        private readonly List<string> _patchedMethodNames = new List<string>();

        /// <summary>실제로 패치된 게임 메서드 이름(52차 감사, R29). 다음 업데이트 때 직전 보고서와 비교해 어느 훅이 빠졌는지 볼 수 있게 남깁니다.</summary>
        public IReadOnlyList<string> PatchedMethodNames => _patchedMethodNames;

        public void SetPatchedMethodNames(IEnumerable<string> names)
        {
            _patchedMethodNames.Clear();
            if (names == null)
                return;
            foreach (var name in names)
            {
                if (!string.IsNullOrEmpty(name))
                    _patchedMethodNames.Add(name);
            }
        }

        /// <summary>보고서 본문에서 <c>[패치된 메서드]</c> 절의 이름을 읽습니다. 절이 없으면(v0.9.30 이하 보고서) 빈 목록.</summary>
        public static List<string> ParsePatchedMethodNames(string text)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(text))
                return names;
            bool inSection = false;
            using (var reader = new StringReader(text))
            {
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                    {
                        inSection = string.Equals(line, PatchedMethodsHeading, StringComparison.Ordinal);
                        continue;
                    }
                    if (inSection && line.StartsWith("- ", StringComparison.Ordinal) && line != "- 없음")
                        names.Add(line.Substring(2).Trim());
                }
            }
            return names;
        }

        public const string PatchedMethodsHeading = "[패치된 메서드]";

        public string Verdict => ProblemCount == 0 ? "pass" : "problems";

        private static readonly char[] NewlineChars = { '\r', '\n' };

        private static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "-";
            if (value.IndexOfAny(NewlineChars) < 0)
                return value.Trim();
            return value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static string Num(int? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "-";

        /// <summary>파일에 쓸 본문. 줄 끝은 CRLF(메모장으로 열어도 줄이 나뉨).</summary>
        public string Format()
        {
            var sb = new StringBuilder(2048);
            void Line(string text) => sb.Append(text).Append("\r\n");

            AppendHeader(Line);
            Line("");
            AppendListSection(Line, "[문제]", _problems);
            Line("");
            AppendListSection(Line, "[참고]", _notes);
            Line("");
            // 시작 점검이 통과해도 게임 업데이트 뒤에는 플레이 중에야 드러나는 실패가 있습니다(필드를 처음 쓸 때, BGM 매니저 대체 경로 등, R28).
            AppendRuntimeIssuesSection(Line);
            // 실제로 패치된 훅 이름(R29). 업데이트 뒤에 직전 실행의 보고서(.prev)와 비교하면 사라진 훅을 바로 찾습니다. 절은 맨 끝에 둡니다
            // (check_game_version.ps1이 [문제]·[실행 중] 절을 빈 줄까지 읽음).
            Line("");
            AppendListSection(Line, PatchedMethodsHeading, _patchedMethodNames);
            return sb.ToString();
        }

        private void AppendHeader(Action<string> line)
        {
            line("# GRC2 시작 호환성 보고서 - 게임을 켤 때마다 덮어씁니다(직전 실행은 " + PreviousFileName + ").");
            line("# 문제가 있으면 GRC 리드미/maintenance/업데이트_대응_가이드.md 순서를 따르세요. 같은 내용이 MelonLoader/Latest.log의 [호환성] 줄에 있습니다.");
            line("time=" + Time.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture));
            line("mod=" + Clean(ModVersion));
            line("verdict=" + Verdict);
            line("problems=" + ProblemCount.ToString(CultureInfo.InvariantCulture));
            line("build=" + Clean(BuildId));
            line("tested_build=" + GameCompatibility.TestedBuildId);
            line("mvid=" + Clean(Mvid));
            line("tested_mvid=" + GameCompatibility.TestedAssemblyMvid);
            line("unity=" + Clean(UnityVersion));
            line("melonloader=" + Clean(MelonLoaderVersion));
            line("fields=" + FieldCount.ToString(CultureInfo.InvariantCulture));
            line("constants=" + ConstantCount.ToString(CultureInfo.InvariantCulture));
            line("scenes=" + SceneCount.ToString(CultureInfo.InvariantCulture));
            line("patched_methods=" + Num(PatchedMethods));
            line("expected_patched_methods=" + GameCompatibility.ExpectedPatchedMethodCount.ToString(CultureInfo.InvariantCulture));
            line("game_references=" + Num(GameReferences));
            line("runtime_issues=" + RuntimeIssueCount.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendListSection(Action<string> line, string heading, IReadOnlyList<string> items)
        {
            line(heading);
            if (items.Count == 0)
                line("- 없음");
            for (int i = 0; i < items.Count; i++)
                line("- " + Clean(items[i]));
        }

        private void AppendRuntimeIssuesSection(Action<string> line)
        {
            line("[실행 중]");
            if (RuntimeIssueCount == 0)
                line("- 없음");
            for (int i = 0; i < _runtimeIssues.Count; i++)
                line("- " + Clean(_runtimeIssues[i]));
            if (RuntimeIssueCount > _runtimeIssues.Count)
                line("- … " + (RuntimeIssueCount - _runtimeIssues.Count).ToString(CultureInfo.InvariantCulture) + "건 더(생략)");
        }

        /// <summary>이미 쓴 보고서 파일을 같은 자리에 다시 씁니다(실행 중 경고 추가용, 직전 실행 보관본은 건드리지 않음).</summary>
        public static bool TryRewrite(string path, string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path))
            {
                error = "보고서 경로 없음";
                return false;
            }
            try
            {
                // 실행 중에 다시 쓰므로 check_game_version.ps1이 읽는 순간 잘린 파일을 보지 않게 한 번에 바꿉니다(119차, R48).
                Helpers.AtomicFile.WriteAllText(path, text, Utf8NoBom);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// <paramref name="folder"/>에 보고서를 씁니다. 같은 이름의 이전 파일은 <see cref="PreviousFileName"/>으로 옮깁니다.
        /// 실패해도 예외를 내보내지 않고 이유를 돌려줍니다(시작 점검은 진단 전용이라 모드 동작을 막지 않음).
        /// </summary>
        public static bool TryWrite(string folder, string text, out string path, out string error)
        {
            path = null;
            error = null;
            if (string.IsNullOrEmpty(folder))
            {
                error = "UserData 폴더를 정하지 못함";
                return false;
            }

            try
            {
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, FileName);
                string previous = Path.Combine(folder, PreviousFileName);
                // BOM 없는 UTF-8: 스크립트(Get-Content -Encoding UTF8)와 메모장 모두 그대로 읽습니다.
                // 새 보고서를 다 쓴 뒤에 이전 보고서를 .prev로 옮기며 바꿉니다(119차, R48). 예전에는 먼저 옮기고 썼기 때문에,
                // 쓰다가 게임이 꺼지면 보고서가 없거나 잘린 채로 남아 check_game_version.ps1이 "마지막 실행 결과 없음"으로 보였습니다.
                Helpers.AtomicFile.WriteAllText(path, text, Utf8NoBom, previous);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
