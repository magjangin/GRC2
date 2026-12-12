using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace GRC2.Tools
{
    /// <summary>
    /// 게임을 켜지 않고 차트와 곡 정보를 모드 DLL로 읽어 봅니다(2026-12-12, 112차 감사, T2). <c>check_songs.ps1</c>이 Add-Type으로 컴파일하므로
    /// C# 5 문법만 쓰고, 모드·게임 형식은 리플렉션으로만 다룹니다.
    ///
    /// 판정을 옮겨 적지 않고 모드의 파서·변환기를 그대로 부릅니다. 결과는 모드가 로그에 남기는 경고·오류입니다.
    /// 게임 밖에서는 MelonLogger가 네이티브 부트스트랩을 찾지 못해 던지므로, 로그 대리자를 빈 함수로 채우고 MelonLogger의 콜백으로 문장을 받습니다.
    /// </summary>
    public sealed class ChartCheck
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private readonly MethodInfo _parse;
        private readonly MethodInfo _convert;
        private readonly MethodInfo _parseInfo;
        private readonly MethodInfo _resolveCharacter;
        private readonly FieldOrProperty _time;
        private readonly FieldOrProperty _duration;

        /// <summary>마지막 <see cref="Run"/>의 경고(파일 경로와 앞머리 태그는 뺌).</summary>
        public List<string> Warnings { get; private set; }

        /// <summary>마지막 <see cref="Run"/>의 오류. 꾸밈 줄과 빈 줄은 뺍니다.</summary>
        public List<string> Errors { get; private set; }

        /// <summary>게임에 들어가는 노트 수(홀드·페어리의 끝은 세지 않음). 모드가 주입을 취소하는 차트면 -1.</summary>
        public int NoteCount { get; private set; }

        /// <summary>마지막 노트(홀드·페어리는 끝)의 시각(초).</summary>
        public double LastSeconds { get; private set; }

        /// <summary>마지막 <see cref="RunSongInfo"/>의 제목과 난이도 숫자(easy/normal/hard/expert, 없으면 -).</summary>
        public string SongSummary { get; private set; }

        /// <param name="modDll">모드 DLL. 파일을 잠그지 않도록 바이트로 읽습니다.</param>
        /// <param name="libraryFolders">게임·MelonLoader DLL이 있는 폴더.</param>
        public ChartCheck(string modDll, string[] libraryFolders)
        {
            Warnings = new List<string>();
            Errors = new List<string>();
            AppDomain.CurrentDomain.AssemblyResolve += delegate (object sender, ResolveEventArgs args)
            {
                string name = new AssemblyName(args.Name).Name + ".dll";
                foreach (string folder in libraryFolders)
                {
                    string path = Path.Combine(folder, name);
                    if (File.Exists(path))
                        return Assembly.LoadFrom(path);
                }
                return null;
            };

            Assembly mod = Assembly.Load(File.ReadAllBytes(modDll));
            CaptureMelonLogger(Assembly.Load("MelonLoader"));

            _parse = mod.GetType("GRC2.Parsers.BmsParser", true).GetMethod("ParseBmsFile", Any);
            _convert = mod.GetType("GRC2.Converters.BmsNoteConverter", true).GetMethod("ConvertBmsNotesToNoteCreateData", Any);
            _parseInfo = mod.GetType("GRC2.Parsers.SongInfoParser", true).GetMethod("ParseTxtFile", Any);
            Type scrollHooks = mod.GetType("GRC2.Harmony.MusicScrollViewHooks");
            _resolveCharacter = scrollHooks == null ? null : scrollHooks.GetMethod("TryResolveCharacter", Any);
            Type note = _parse.ReturnType.GetGenericArguments()[0];
            _time = new FieldOrProperty(note, "Time");
            _duration = new FieldOrProperty(note, "Duration");
        }

        public void Run(string bmsPath)
        {
            Warnings.Clear();
            Errors.Clear();
            LastSeconds = 0;

            object notes = _parse.Invoke(null, new object[] { bmsPath, false });
            foreach (object note in (IEnumerable)notes)
            {
                if (note != null)
                    LastSeconds = Math.Max(LastSeconds, _time.Read(note) + _duration.Read(note));
            }

            Array converted = (Array)_convert.Invoke(null, new object[] { notes });
            NoteCount = converted == null ? -1 : converted.Length;

            for (int i = 0; i < Warnings.Count; i++)
                Warnings[i] = Clean(Warnings[i], bmsPath);
            for (int i = Errors.Count - 1; i >= 0; i--)
            {
                Errors[i] = Clean(Errors[i], bmsPath);
                if (Errors[i].Length == 0)
                    Errors.RemoveAt(i);
            }
        }

        /// <summary>곡 정보 파일을 모드의 파서로 읽어 <see cref="SongSummary"/>와, 쓰지 못한 줄·모르는 캐릭터(<see cref="Warnings"/>)를 채웁니다.</summary>
        public void RunSongInfo(string txtPath)
        {
            object info = _parseInfo.Invoke(null, new object[] { txtPath });
            Warnings.Clear();   // 인코딩 안내는 check_songs.ps1이 따로 합니다
            Errors.Clear();

            IDictionary levels = (IDictionary)Read(info, "DifficultyNumbers");
            string[] shown = Array.ConvertAll(new[] { "easy", "normal", "hard", "expert" },
                delegate (string key) { return levels.Contains(key) ? levels[key].ToString() : "-"; });
            SongSummary = "\"" + Read(info, "Title") + "\", 난이도 " + string.Join("/", shown);

            IEnumerable ignored = (IEnumerable)Read(info, "IgnoredLines");   // v0.9.92 이전 DLL에는 없음
            if (ignored != null)
            {
                foreach (object line in ignored)
                    Warnings.Add("쓰지 못한 줄: " + line);
            }

            string character = Read(info, "Character") as string;
            if (!string.IsNullOrEmpty(character) && _resolveCharacter != null &&
                !(bool)_resolveCharacter.Invoke(null, new object[] { character, null }))
            {
                Warnings.Add("캐릭터 '" + character + "'을(를) 알 수 없어 템플릿 곡의 캐릭터가 나옵니다(쓸 수 있는 값: 르호, 로로, 룩시아)");
            }
        }

        private static object Read(object target, string property)
        {
            PropertyInfo info = target.GetType().GetProperty(property, Any);
            return info == null ? null : info.GetValue(target, null);
        }

        /// <summary>"[BmsParser] 경로: " 앞머리와 콘솔 꾸밈(═, 이모지)을 뺍니다.</summary>
        private static string Clean(string text, string bmsPath)
        {
            text = text.Trim();
            if (text.StartsWith("[", StringComparison.Ordinal) && text.IndexOf("] ", StringComparison.Ordinal) > 0)
                text = text.Substring(text.IndexOf("] ", StringComparison.Ordinal) + 2);
            text = text.Replace(bmsPath + ": ", "").Replace("\u2550", "").Replace("\u274C", "").Replace("\uD83D\uDD0D", "");
            return text.Trim();
        }

        private void CaptureMelonLogger(Assembly melonLoader)
        {
            Type interop = melonLoader.GetType("MelonLoader.InternalUtils.BootstrapInterop", true);
            Type libraryType = melonLoader.GetType("MelonLoader.InternalUtils.BootstrapLibrary", true);
            PropertyInfo library = interop.GetProperty("Library", Any);
            if (library.GetValue(null, null) == null)
            {
                object instance = Activator.CreateInstance(libraryType, true);
                foreach (string name in new[] { "LogMsg", "LogError", "LogMelonInfo" })
                {
                    PropertyInfo property = libraryType.GetProperty(name, Any);
                    property.GetSetMethod(true).Invoke(instance, new object[] { CreateNoOp(property.PropertyType) });
                }
                library.GetSetMethod(true).Invoke(null, new[] { instance });
            }

            Type logger = melonLoader.GetType("MelonLoader.MelonLogger", true);
            Action<string, string> onWarning = delegate (string section, string text) { Warnings.Add(text ?? ""); };
            Action<string, string> onError = delegate (string section, string text) { Errors.Add(text ?? ""); };
            logger.GetEvent("WarningCallbackHandler", Any).GetAddMethod(true).Invoke(null, new object[] { onWarning });
            logger.GetEvent("ErrorCallbackHandler", Any).GetAddMethod(true).Invoke(null, new object[] { onError });
        }

        private static Delegate CreateNoOp(Type delegateType)
        {
            MethodInfo invoke = delegateType.GetMethod("Invoke");
            Type[] parameters = Array.ConvertAll(invoke.GetParameters(), delegate (ParameterInfo p) { return p.ParameterType; });
            DynamicMethod method = new DynamicMethod("NoOp", invoke.ReturnType, parameters, typeof(ChartCheck).Module, true);
            ILGenerator il = method.GetILGenerator();
            if (invoke.ReturnType != typeof(void))
                il.Emit(OpCodes.Ldloc, il.DeclareLocal(invoke.ReturnType));
            il.Emit(OpCodes.Ret);
            return method.CreateDelegate(delegateType);
        }

        private sealed class FieldOrProperty
        {
            private readonly FieldInfo _field;
            private readonly PropertyInfo _property;

            internal FieldOrProperty(Type type, string name)
            {
                _field = type.GetField(name, Any);
                _property = _field == null ? type.GetProperty(name, Any) : null;
                if (_field == null && _property == null)
                    throw new MissingMemberException(type.FullName, name);
            }

            internal double Read(object target)
            {
                return Convert.ToDouble(_field != null ? _field.GetValue(target) : _property.GetValue(target, null));
            }
        }
    }
}
