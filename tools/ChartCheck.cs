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
            NoteCount = -1;

            if (string.IsNullOrEmpty(bmsPath) || !File.Exists(bmsPath))
            {
                Errors.Add("BMS 파일을 찾을 수 없습니다.");
                return;
            }

            object notes = _parse.Invoke(null, new object[] { bmsPath, false });
            if (notes is IEnumerable)
            {
                foreach (object note in (IEnumerable)notes)
                {
                    if (note != null)
                        LastSeconds = Math.Max(LastSeconds, _time.Read(note) + _duration.Read(note));
                }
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
            Warnings.Clear();   // 인코딩 안내는 check_songs.ps1이 따로 합니다
            Errors.Clear();
            SongSummary = "";

            if (string.IsNullOrEmpty(txtPath) || !File.Exists(txtPath))
                return;

            object info = _parseInfo.Invoke(null, new object[] { txtPath });
            Warnings.Clear();
            Errors.Clear();
            if (info == null)
                return;

            IDictionary levels = Read(info, "DifficultyNumbers") as IDictionary;
            string[] shown = Array.ConvertAll(new[] { "easy", "normal", "hard", "expert" },
                delegate (string key) { return levels != null && levels.Contains(key) ? levels[key].ToString() : "-"; });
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
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            text = text.Trim();
            if (text.StartsWith("[", StringComparison.Ordinal) && text.IndexOf("] ", StringComparison.Ordinal) > 0)
                text = text.Substring(text.IndexOf("] ", StringComparison.Ordinal) + 2);
            if (!string.IsNullOrEmpty(bmsPath))
                text = text.Replace(bmsPath + ": ", "");
            text = text.Replace("\u2550", "").Replace("\u274C", "").Replace("\uD83D\uDD0D", "");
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

    /// <summary>BGM 길이와 BGA 코덱을 파일 구조만 보고 읽습니다(2026-12-12, 114차 감사, T3). 깨진 파일은 예외 없이 "모름"입니다.</summary>
    public static class MediaInfo
    {
        /// <summary>OGG Vorbis·WAV의 길이(초). 모르면 0(MP3는 가변 비트레이트라 머리만으로 알 수 없음).</summary>
        public static double AudioSeconds(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return 0;
            try
            {
                using (FileStream file = File.OpenRead(path))
                {
                    string extension = Path.GetExtension(path).ToLowerInvariant();
                    if (extension == ".ogg") return OggSeconds(file);
                    if (extension == ".wav") return WavSeconds(file);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return 0;
        }

        /// <summary>마지막 OGG 페이지의 샘플 위치 / 샘플레이트.</summary>
        private static double OggSeconds(FileStream file)
        {
            byte[] head = Read(file, 0, 4096);
            int id = IndexOf(head, new byte[] { 0x01, 0x76, 0x6F, 0x72, 0x62, 0x69, 0x73 }, 0);
            if (id < 0 || id + 16 > head.Length) return 0;
            int rate = BitConverter.ToInt32(head, id + 12);

            byte[] tail = Read(file, Math.Max(0, file.Length - 70000), 70000);   // 페이지 하나는 65307바이트를 넘지 않음
            long samples = 0;
            for (int at = IndexOf(tail, new byte[] { 0x4F, 0x67, 0x67, 0x53 }, 0); at >= 0 && at + 14 <= tail.Length;
                 at = IndexOf(tail, new byte[] { 0x4F, 0x67, 0x67, 0x53 }, at + 4))
                samples = Math.Max(samples, BitConverter.ToInt64(tail, at + 6));
            return rate > 0 ? (double)samples / rate : 0;
        }

        private static double WavSeconds(FileStream file)
        {
            long at = 12;
            int bytesPerSecond = 0;
            while (at + 8 <= file.Length)
            {
                byte[] chunk = Read(file, at, 24);
                string name = System.Text.Encoding.ASCII.GetString(chunk, 0, 4);
                long size = BitConverter.ToUInt32(chunk, 4);
                if (name == "fmt " && chunk.Length >= 20) bytesPerSecond = BitConverter.ToInt32(chunk, 16);
                if (name == "data") return bytesPerSecond > 0 ? (double)Math.Min(size, file.Length - at - 8) / bytesPerSecond : 0;
                at += 8 + size + (size & 1);
            }
            return 0;
        }

        /// <summary>
        /// mp4의 첫 영상 트랙 코덱(<c>avc1</c> = H.264, <c>hvc1</c>·<c>hev1</c> = H.265, <c>av01</c> = AV1). H.264가 8비트 4:2:0이 아니면
        /// <c>avc1/프로필 번호</c>. 영상 트랙을 찾지 못하면 빈 문자열입니다.
        /// </summary>
        public static string VideoCodec(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return "";
            try
            {
                using (FileStream file = File.OpenRead(path))
                {
                    long at = 0;
                    while (at + 8 <= file.Length)
                    {
                        byte[] head = Read(file, at, 16);
                        long size = BigEndian(head, 0, 4);
                        int header = 8;
                        if (size == 1 && head.Length == 16) { size = BigEndian(head, 8, 8); header = 16; }
                        if (size == 0) size = file.Length - at;
                        if (size < header) break;
                        if (TypeAt(head, 4) == "moov")
                            return size > 64 * 1024 * 1024 ? "" : CodecIn(Read(file, at + header, (int)(size - header)));
                        at += size;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return "";
        }

        private static string CodecIn(byte[] moov)
        {
            foreach (int[] track in Boxes(moov, 0, moov.Length, "trak"))
            foreach (int[] media in Boxes(moov, track[0], track[1], "mdia"))
            foreach (int[] info in Boxes(moov, media[0], media[1], "minf"))
            {
                if (Boxes(moov, info[0], info[1], "vmhd").Count == 0)
                    continue;   // 소리·시간 코드 트랙
                foreach (int[] table in Boxes(moov, info[0], info[1], "stbl"))
                foreach (int[] description in Boxes(moov, table[0], table[1], "stsd"))
                {
                    int entry = description[0] + 8;   // 버전·플래그(4), 개수(4)
                    if (entry + 8 > description[1])
                        continue;
                    string codec = TypeAt(moov, entry + 4);
                    if (codec == "avc1" || codec == "avc3")
                    {
                        // 영상 항목의 고정 부분은 8 + 78바이트. avcC의 둘째 바이트가 프로필(66·77·88·100 = 8비트 4:2:0).
                        foreach (int[] config in Boxes(moov, entry + 86, description[1], "avcC"))
                        {
                            if (config[0] + 1 < config[1] && moov[config[0] + 1] > 100)
                                return codec + "/" + moov[config[0] + 1];
                        }
                    }
                    return codec;
                }
            }
            return "";
        }

        /// <summary><paramref name="from"/>~<paramref name="to"/>의 자식 상자 중 이름이 같은 것의 내용 범위.</summary>
        private static List<int[]> Boxes(byte[] data, int from, int to, string type)
        {
            List<int[]> found = new List<int[]>();
            int at = from;
            while (at + 8 <= to)
            {
                long size = BigEndian(data, at, 4);
                if (size < 8 || size > to - at)
                    break;
                if (TypeAt(data, at + 4) == type)
                    found.Add(new[] { at + 8, at + (int)size });
                at += (int)size;
            }
            return found;
        }

        private static string TypeAt(byte[] data, int at)
        {
            return at + 4 <= data.Length ? System.Text.Encoding.ASCII.GetString(data, at, 4) : "";
        }

        private static long BigEndian(byte[] data, int at, int count)
        {
            long value = 0;
            for (int i = 0; i < count; i++)
                value = (value << 8) | data[at + i];
            return value;
        }

        private static byte[] Read(FileStream file, long at, int count)
        {
            file.Position = at;
            byte[] buffer = new byte[(int)Math.Max(0, Math.Min(count, file.Length - at))];
            int read = 0;
            while (read < buffer.Length)
            {
                int n = file.Read(buffer, read, buffer.Length - read);
                if (n <= 0) break;
                read += n;
            }
            return buffer;
        }

        private static int IndexOf(byte[] data, byte[] pattern, int from)
        {
            for (int i = from; i <= data.Length - pattern.Length; i++)
            {
                int j = 0;
                while (j < pattern.Length && data[i + j] == pattern[j]) j++;
                if (j == pattern.Length) return i;
            }
            return -1;
        }
    }
}
