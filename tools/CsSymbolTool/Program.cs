using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CsSymbolTool;

internal partial class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        string command = args[0].ToLowerInvariant();
        try
        {
            return command switch
            {
                "outline" => RunOutline(args.Skip(1).ToArray()),
                "find" or "search" => RunFind(args.Skip(1).ToArray()),
                "extract" or "dump" => RunExtract(args.Skip(1).ToArray()),
                "scan" => RunScan(args.Skip(1).ToArray()),
                "skeleton" or "export" => RunSkeleton(args.Skip(1).ToArray()),
                _ => HandleUnknown(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Error] {ex.Message}");
            return 1;
        }
    }

    private static int HandleUnknown(string cmd)
    {
        Console.Error.WriteLine($"Unknown command '{cmd}'.");
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(@"CsSymbolTool - C# Outline & Symbol Token Saver (Roslyn AST Based)
Usage:
  dotnet run --project tools/CsSymbolTool -- <command> [options]

Commands:
  outline <path> [options]
      파일이나 디렉터리의 C# 클래스/메서드 시그니처와 라인 범위만 압축 출력 (바디 생략, 토큰 95% 절약)
      Options:
        --min-lines <N>   : N줄 이상인 메서드/멤버만 표시 (기본: 1)
        --compact         : 필드 생략 및 시그니처 축약
        --pattern <glob>  : 대상 파일 필터 (기본: *.cs)
        --out <dir>       : 지정 폴더에 Roslyn 기반 스켈레톤 .cs 파일 전체 출력

  skeleton [src] [out] [options]
      프로젝트의 모든 .cs 파일에서 메서드 몸체를 비운 C# 스켈레톤 코드를 생성하여 대상 폴더에 내보냄
      (기본값: src=GRC2, out=GRC2-outline)

  find <query> [options]
      디렉터리 내에서 클래스/메서드/프로퍼티 심볼명을 고속 검색 (경로:라인 및 시그니처 반환)
      Options:
        --path <dir>      : 검색 시작 경로 (기본: 현재 경로)
        --kind <filter>   : method | class | property | all (기본: all)
        --regex           : 검색어를 정규식으로 처리

  extract <file> <symbol_or_line>
      특정 파일에서 특정 심볼(메서드명) 또는 라인에 해당하는 코드 블록만 정확히 잘라내서 출력
      (AI에게 줄 핵심 코드 조각만 복사하여 토큰 낭비 방지)
      Examples:
        extract Decompiled/.../Game.cs OnHitNote
        extract GRC2/Core/Chart.cs 120

  scan [path] [options]
      프로젝트 내 가장 긴 메서드 Top N 순위 분석 (Roslyn AST 기반 정밀 측정)
      Options:
        --top <N>         : 출력할 상위 개수 (기본: 30)
        --min-lines <N>   : 최소 라인 수 (기본: 30)
        --path <dir>      : 스캔 대상 경로 (기본: GRC2 또는 현재 폴더)
");
    }

    #region Outline Command

    private static int RunOutline(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Error: path is required for outline.");
            return 1;
        }

        string target = args[0];
        int minLines = 1;
        bool compact = false;
        string pattern = "*.cs";
        string? outDir = null;

        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--min-lines" && i + 1 < args.Length)
                minLines = ParseIntOption(args[++i], "--min-lines");
            else if (args[i] == "--compact")
                compact = true;
            else if (args[i] == "--pattern" && i + 1 < args.Length)
                pattern = args[++i];
            else if ((args[i] == "--out" || args[i] == "--out-dir") && i + 1 < args.Length)
                outDir = args[++i];
        }

        if (!string.IsNullOrEmpty(outDir))
        {
            return ExportSkeleton(target, outDir, pattern);
        }

        var files = GetFiles(target, pattern);
        if (files.Count == 0)
        {
            Console.WriteLine($"No .cs files found in: {target}");
            return 0;
        }

        foreach (var file in files)
        {
            OutlineFile(file, minLines, compact);
        }

        return 0;
    }

    private static void OutlineFile(string filePath, int minLines, bool compact)
    {
        string text = File.ReadAllText(filePath, Encoding.UTF8);
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetRoot();
        int totalLines = tree.GetLineSpan(root.FullSpan).EndLinePosition.Line + 1;

        var typeNodes = root.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .ToList();

        if (typeNodes.Count == 0) return;

        Console.WriteLine($"\n[File] {GetRelative(filePath)} ({totalLines} lines)");

        foreach (var typeNode in typeNodes)
        {
            // 중첩 타입이 아닌 최상위 또는 부모 타입만 순회 (자식은 재귀로)
            if (typeNode.Parent is BaseTypeDeclarationSyntax) continue;
            PrintTypeHierarchy(typeNode, tree, minLines, compact, indent: "  ");
        }
    }

    private static void PrintTypeHierarchy(BaseTypeDeclarationSyntax typeNode, SyntaxTree tree, int minLines, bool compact, string indent)
    {
        var span = tree.GetLineSpan(typeNode.Span);
        int start = span.StartLinePosition.Line + 1;
        int end = span.EndLinePosition.Line + 1;
        int lines = end - start + 1;

        string kind = typeNode switch
        {
            ClassDeclarationSyntax => "class",
            StructDeclarationSyntax => "struct",
            InterfaceDeclarationSyntax => "interface",
            RecordDeclarationSyntax => "record",
            EnumDeclarationSyntax => "enum",
            _ => "type"
        };

        string name = typeNode.Identifier.Text;
        string typeParams = "";
        if (typeNode is TypeDeclarationSyntax td && td.TypeParameterList != null)
        {
            typeParams = td.TypeParameterList.ToString();
        }

        string baseList = typeNode.BaseList != null ? $" : {typeNode.BaseList.Types}" : "";
        string mods = typeNode.Modifiers.ToString();
        if (!string.IsNullOrEmpty(mods)) mods += " ";

        Console.WriteLine($"{indent}{mods}{kind} {name}{typeParams}{baseList} [L{start}-L{end}, {lines} lines]");

        if (typeNode is EnumDeclarationSyntax enumSyntax)
        {
            if (!compact)
            {
                var members = string.Join(", ", enumSyntax.Members.Select(m => m.Identifier.Text));
                if (members.Length > 80) members = members.Substring(0, 77) + "...";
                Console.WriteLine($"{indent}    Values: {members}");
            }
            return;
        }

        if (typeNode is not TypeDeclarationSyntax typeDecl) return;

        // 멤버 순회
        foreach (var member in typeDecl.Members)
        {
            if (member is BaseTypeDeclarationSyntax nestedType)
            {
                PrintTypeHierarchy(nestedType, tree, minLines, compact, indent + "  ");
                continue;
            }

            var mSpan = tree.GetLineSpan(member.Span);
            int mStart = mSpan.StartLinePosition.Line + 1;
            int mEnd = mSpan.EndLinePosition.Line + 1;
            int mLines = mEnd - mStart + 1;

            if (mLines < minLines) continue;

            string memberIndent = indent + "  ";
            switch (member)
            {
                case MethodDeclarationSyntax method:
                    string mSig = $"{method.Modifiers} {method.ReturnType} {method.Identifier}{method.TypeParameterList}{method.ParameterList}".Trim();
                    Console.WriteLine($"{memberIndent}{mSig} [L{mStart}-L{mEnd}, {mLines} lines]");
                    break;

                case ConstructorDeclarationSyntax ctor:
                    string cSig = $"{ctor.Modifiers} {ctor.Identifier}{ctor.ParameterList}".Trim();
                    Console.WriteLine($"{memberIndent}{cSig} [L{mStart}-L{mEnd}, {mLines} lines]");
                    break;

                case PropertyDeclarationSyntax prop:
                    string pSig = $"{prop.Modifiers} {prop.Type} {prop.Identifier}".Trim();
                    string accessors = prop.AccessorList != null 
                        ? $" {{ {string.Join(" ", prop.AccessorList.Accessors.Select(a => a.Keyword.Text + ";"))} }}" 
                        : (prop.ExpressionBody != null ? " => ...;" : ";");
                    Console.WriteLine($"{memberIndent}{pSig}{accessors} [L{mStart}-L{mEnd}, {mLines} lines]");
                    break;

                case FieldDeclarationSyntax field when !compact:
                    string fVars = string.Join(", ", field.Declaration.Variables.Select(v =>
                        field.Modifiers.Any(SyntaxKind.ConstKeyword) && v.Initializer != null
                            ? $"{v.Identifier} = {v.Initializer.Value}"
                            : v.Identifier.Text));
                    string fSig = $"{field.Modifiers} {field.Declaration.Type} {fVars}".Trim();
                    Console.WriteLine($"{memberIndent}{fSig}; [L{mStart}]");
                    break;

                case EventFieldDeclarationSyntax evt:
                    string eVars = string.Join(", ", evt.Declaration.Variables.Select(v => v.Identifier.Text));
                    string eSig = $"{evt.Modifiers} event {evt.Declaration.Type} {eVars}".Trim();
                    Console.WriteLine($"{memberIndent}{eSig}; [L{mStart}]");
                    break;
            }
        }
    }

    #endregion

    #region Find Command

    private static int RunFind(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Error: query is required for find.");
            return 1;
        }

        string query = args[0];
        string targetPath = ".";
        string kindFilter = "all";
        bool isRegex = false;

        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--path" && i + 1 < args.Length)
                targetPath = args[++i];
            else if (args[i] == "--kind" && i + 1 < args.Length)
                kindFilter = args[++i].ToLowerInvariant();
            else if (args[i] == "--regex")
                isRegex = true;
        }

        Regex? rx = isRegex ? new Regex(query, RegexOptions.IgnoreCase | RegexOptions.Compiled) : null;
        bool Matches(string name) => rx != null ? rx.IsMatch(name) : name.Contains(query, StringComparison.OrdinalIgnoreCase);

        var files = GetFiles(targetPath, "*.cs");
        Console.WriteLine($"Searching '{query}' in {files.Count} files...\n");

        int matchCount = 0;
        foreach (var file in files)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            if (!text.Contains(query, StringComparison.OrdinalIgnoreCase) && !isRegex)
                continue;

            var tree = CSharpSyntaxTree.ParseText(text);
            var root = tree.GetRoot();

            // 타입 검사
            if (kindFilter is "all" or "class" or "type")
            {
                foreach (var td in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                {
                    if (Matches(td.Identifier.Text))
                    {
                        var span = tree.GetLineSpan(td.Span);
                        Console.WriteLine($"[Type] {GetRelative(file)}:{span.StartLinePosition.Line + 1}  {td.Modifiers} {td.Identifier}");
                        matchCount++;
                    }
                }
            }

            // 메서드/생성자 검사
            if (kindFilter is "all" or "method")
            {
                foreach (var md in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
                {
                    if (Matches(md.Identifier.Text))
                    {
                        var span = tree.GetLineSpan(md.Span);
                        int start = span.StartLinePosition.Line + 1;
                        int end = span.EndLinePosition.Line + 1;
                        string parentName = GetParentTypeName(md);
                        string sig = $"{md.ReturnType} {parentName}.{md.Identifier}{md.ParameterList}";
                        Console.WriteLine($"[Method] {GetRelative(file)}:L{start}-L{end} ({end - start + 1} lines)  {sig}");
                        matchCount++;
                    }
                }

                foreach (var cd in root.DescendantNodes().OfType<ConstructorDeclarationSyntax>())
                {
                    if (Matches(cd.Identifier.Text))
                    {
                        var span = tree.GetLineSpan(cd.Span);
                        int start = span.StartLinePosition.Line + 1;
                        int end = span.EndLinePosition.Line + 1;
                        string sig = $"{cd.Identifier}{cd.ParameterList}";
                        Console.WriteLine($"[Ctor] {GetRelative(file)}:L{start}-L{end} ({end - start + 1} lines)  {sig}");
                        matchCount++;
                    }
                }
            }

            // 프로퍼티 검사
            if (kindFilter is "all" or "prop" or "property")
            {
                foreach (var pd in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
                {
                    if (Matches(pd.Identifier.Text))
                    {
                        var span = tree.GetLineSpan(pd.Span);
                        string parentName = GetParentTypeName(pd);
                        Console.WriteLine($"[Property] {GetRelative(file)}:{span.StartLinePosition.Line + 1}  {pd.Type} {parentName}.{pd.Identifier}");
                        matchCount++;
                    }
                }
            }
        }

        Console.WriteLine($"\nTotal matches found: {matchCount}");
        return 0;
    }

    #endregion

    #region Helpers

    private static int ParseIntOption(string value, string optionName)
    {
        if (!int.TryParse(value, out int parsed) || parsed < 0)
            throw new ArgumentException($"Invalid integer for {optionName}: '{value}'");
        return parsed;
    }

    private static List<string> GetFiles(string path, string pattern)
    {
        if (File.Exists(path))
            return new List<string> { Path.GetFullPath(path) };

        if (!Directory.Exists(path))
            return new List<string>();

        return Directory.GetFiles(path, pattern, SearchOption.AllDirectories)
            .Where(f => !HasBuildArtifactSegment(f))
            .Select(Path.GetFullPath)
            .ToList();
    }

    private static bool HasBuildArtifactSegment(string filePath)
    {
        string normalized = filePath.Replace('\\', '/');
        return normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
               normalized.EndsWith("/obj", StringComparison.OrdinalIgnoreCase) ||
               normalized.EndsWith("/bin", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRelative(string fullPath)
    {
        try
        {
            return Path.GetRelativePath(Directory.GetCurrentDirectory(), fullPath).Replace('\\', '/');
        }
        catch
        {
            return fullPath.Replace('\\', '/');
        }
    }

    private static string GetParentTypeName(SyntaxNode node)
    {
        var parentType = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
        return parentType != null ? parentType.Identifier.Text : "(Global)";
    }

    #endregion
}
