using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Reflection;
using Microsoft.CSharp;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>149차 감사에서 추가한 시험.</summary>
    public class ToolsSongCheckGuardsTests
    {
        private static bool IsMonoRuntime => Type.GetType("Mono.Runtime") != null;

        private static Assembly CompileCSharp5(params string[] relativePaths)
        {
            string root = TestSourceHelper.FindRepoRoot();
            string[] sources = new string[relativePaths.Length];
            for (int i = 0; i < relativePaths.Length; i++)
                sources[i] = File.ReadAllText(Path.Combine(root, relativePaths[i]));

            using (var provider = new CSharpCodeProvider())
            {
                var parameters = new CompilerParameters
                {
                    GenerateInMemory = true,
                    GenerateExecutable = false,
                    TreatWarningsAsErrors = false,
                };
                CompilerResults results = provider.CompileAssemblyFromSource(parameters, sources);
                string errors = string.Empty;
                foreach (CompilerError err in results.Errors)
                {
                    if (!err.IsWarning)
                        errors += err.ToString() + Environment.NewLine;
                }
                Assert.True(string.IsNullOrEmpty(errors), "C# 5 컴파일 오류:\n" + errors);
                return results.CompiledAssembly;
            }
        }

        [Fact]
        public void ChartCheck_And_TextFileDecoder_CompileCleanlyUnderCSharp5()
        {
            if (IsMonoRuntime)
                return;
            Assembly asm = CompileCSharp5(@"tools\ChartCheck.cs", @"GRC2\Helpers\TextFileDecoder.cs");
            Assert.NotNull(asm.GetType("GRC2.Tools.ChartCheck"));
            Assert.NotNull(asm.GetType("GRC2.Tools.MediaInfo"));
            Assert.NotNull(asm.GetType("GRC2.Helpers.TextFileDecoder"));
        }

        [Fact]
        public void ChartCheck_MediaInfo_NullOrMissingPaths_ReturnDefaultsSafely()
        {
            if (IsMonoRuntime)
                return;
            Assembly asm = CompileCSharp5(@"tools\ChartCheck.cs");
            Type mediaInfo = asm.GetType("GRC2.Tools.MediaInfo", true);
            MethodInfo audioSeconds = mediaInfo.GetMethod("AudioSeconds", BindingFlags.Public | BindingFlags.Static);
            MethodInfo videoCodec = mediaInfo.GetMethod("VideoCodec", BindingFlags.Public | BindingFlags.Static);

            Assert.Equal(0.0, (double)audioSeconds.Invoke(null, new object[] { null }));
            Assert.Equal(0.0, (double)audioSeconds.Invoke(null, new object[] { "" }));
            Assert.Equal(0.0, (double)audioSeconds.Invoke(null, new object[] { @"Z:\does_not_exist_149.ogg" }));

            Assert.Equal("", (string)videoCodec.Invoke(null, new object[] { null }));
            Assert.Equal("", (string)videoCodec.Invoke(null, new object[] { "" }));
            Assert.Equal("", (string)videoCodec.Invoke(null, new object[] { @"Z:\does_not_exist_149.mp4" }));
        }

        [Fact]
        public void ChartCheck_Clean_HandlesNullAndEmptyInputs()
        {
            if (IsMonoRuntime)
                return;
            Assembly asm = CompileCSharp5(@"tools\ChartCheck.cs");
            Type chartCheck = asm.GetType("GRC2.Tools.ChartCheck", true);
            MethodInfo clean = chartCheck.GetMethod("Clean", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(clean);

            Assert.Equal(string.Empty, (string)clean.Invoke(null, new object[] { null, null }));
            Assert.Equal(string.Empty, (string)clean.Invoke(null, new object[] { "   ", "" }));
            Assert.Equal("경고 내용", (string)clean.Invoke(null, new object[] { "[BmsParser] test.bms: 경고 내용", "test.bms" }));
            Assert.Equal("경고 내용", (string)clean.Invoke(null, new object[] { "[BmsParser] 경고 내용", null }));
        }

        [Fact]
        public void PowerShellTools_ExistAndAreNonEmpty()
        {
            string root = TestSourceHelper.FindRepoRoot();
            foreach (string rel in new[] { @"tools\check_game_version.ps1", @"tools\check_songs.ps1", @"tools\release.ps1" })
            {
                string full = Path.Combine(root, rel);
                Assert.True(File.Exists(full), "도구 스크립트 누락: " + rel);
                Assert.True(new FileInfo(full).Length > 0, "도구 스크립트 비어 있음: " + rel);
            }
        }
    }
}
