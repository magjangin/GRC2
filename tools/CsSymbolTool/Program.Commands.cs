using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CsSymbolTool;

internal partial class Program
{
    #region Extract Command

    private static int RunExtract(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Error: extract requires <file> and <symbol_or_line>.");
            return 1;
        }

        string file = args[0];
        string target = args[1];

        if (!File.Exists(file))
        {
            Console.Error.WriteLine($"File not found: {file}");
            return 1;
        }

        string text = File.ReadAllText(file, Encoding.UTF8);
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetRoot();

        // 1. 숫자로 라인 번호가 지정된 경우
        if (int.TryParse(target, out int lineNo))
        {
            var targetNode = root.DescendantNodes()
                .Where(n => n is MethodDeclarationSyntax or BaseTypeDeclarationSyntax or PropertyDeclarationSyntax or ConstructorDeclarationSyntax)
                .Where(n =>
                {
                    var span = tree.GetLineSpan(n.Span);
                    return span.StartLinePosition.Line + 1 <= lineNo && lineNo <= span.EndLinePosition.Line + 1;
                })
                .OrderBy(n => n.Span.Length)
                .FirstOrDefault();

            if (targetNode != null)
            {
                PrintExtractedNode(targetNode, tree, file);
                return 0;
            }

            Console.Error.WriteLine($"No symbol found enclosing line {lineNo}.");
            return 1;
        }

        // 2. 심볼 이름으로 지정된 경우
        var matchingNodes = root.DescendantNodes()
            .Where(n =>
            {
                return n switch
                {
                    MethodDeclarationSyntax m => m.Identifier.Text.Equals(target, StringComparison.OrdinalIgnoreCase),
                    BaseTypeDeclarationSyntax t => t.Identifier.Text.Equals(target, StringComparison.OrdinalIgnoreCase),
                    PropertyDeclarationSyntax p => p.Identifier.Text.Equals(target, StringComparison.OrdinalIgnoreCase),
                    _ => false
                };
            })
            .ToList();

        if (matchingNodes.Count == 0)
        {
            Console.Error.WriteLine($"Symbol '{target}' not found in {file}.");
            return 1;
        }

        foreach (var node in matchingNodes)
        {
            PrintExtractedNode(node, tree, file);
        }

        return 0;
    }

    private static void PrintExtractedNode(SyntaxNode node, SyntaxTree tree, string file)
    {
        var span = tree.GetLineSpan(node.Span);
        int start = span.StartLinePosition.Line + 1;
        int end = span.EndLinePosition.Line + 1;
        int lines = end - start + 1;

        Console.WriteLine($"// === [Extract] {GetRelative(file)} (L{start}-L{end}, {lines} lines) ===");
        Console.WriteLine(node.ToFullString().Trim());
        Console.WriteLine("// === [End of Extract] ===\n");
    }

    #endregion

    #region Scan Command

    private record MethodMetric(int SpanLines, int StartLine, int EndLine, string Signature, string FilePath);

    private static int RunScan(string[] args)
    {
        string targetPath = "GRC2";
        int topN = 30;
        int minLines = 30;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--top" && i + 1 < args.Length)
                topN = ParseIntOption(args[++i], "--top");
            else if (args[i] == "--min-lines" && i + 1 < args.Length)
                minLines = ParseIntOption(args[++i], "--min-lines");
            else if (args[i] == "--path" && i + 1 < args.Length)
                targetPath = args[++i];
            else if (!args[i].StartsWith("-"))
                targetPath = args[i];
        }

        var files = GetFiles(targetPath, "*.cs");
        var metrics = new List<MethodMetric>();

        foreach (var file in files)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            var tree = CSharpSyntaxTree.ParseText(text);
            var root = tree.GetRoot();

            foreach (var node in root.DescendantNodes())
            {
                if (node is MethodDeclarationSyntax md)
                {
                    var span = tree.GetLineSpan(md.Span);
                    int start = span.StartLinePosition.Line + 1;
                    int end = span.EndLinePosition.Line + 1;
                    int lines = end - start + 1;

                    if (lines >= minLines)
                    {
                        string parent = GetParentTypeName(md);
                        string sig = $"{parent}.{md.Identifier}{md.ParameterList}";
                        metrics.Add(new MethodMetric(lines, start, end, sig, file));
                    }
                }
                else if (node is ConstructorDeclarationSyntax cd)
                {
                    var span = tree.GetLineSpan(cd.Span);
                    int start = span.StartLinePosition.Line + 1;
                    int end = span.EndLinePosition.Line + 1;
                    int lines = end - start + 1;

                    if (lines >= minLines)
                    {
                        string parent = GetParentTypeName(cd);
                        string sig = $"{parent}.ctor{cd.ParameterList}";
                        metrics.Add(new MethodMetric(lines, start, end, sig, file));
                    }
                }
            }
        }

        var ranked = metrics.OrderByDescending(m => m.SpanLines).Take(topN).ToList();

        Console.WriteLine($"=== Longest Methods Scan (Top {ranked.Count}) ===");
        Console.WriteLine(" Lines  Location                Method Signature");
        Console.WriteLine("--------------------------------------------------------------------------------");
        foreach (var m in ranked)
        {
            string loc = $"{GetRelative(m.FilePath)}:L{m.StartLine}-L{m.EndLine}";
            Console.WriteLine($"{m.SpanLines,6}  {loc,-30}  {m.Signature}");
        }

        return 0;
    }

    #endregion

    #region Skeleton Export Command

    private static int RunSkeleton(string[] args)
    {
        string srcDir = args.Length > 0 ? args[0] : "GRC2";
        string outDir = args.Length > 1 ? args[1] : "GRC2-outline";
        string pattern = "*.cs";

        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--pattern" && i + 1 < args.Length)
                pattern = args[++i];
        }

        return ExportSkeleton(srcDir, outDir, pattern);
    }

    private static int ExportSkeleton(string srcDir, string outDir, string pattern)
    {
        var files = GetFiles(srcDir, pattern);
        if (files.Count == 0)
        {
            Console.Error.WriteLine($"No C# files found in: {srcDir}");
            return 1;
        }

        string fullSrc = Path.GetFullPath(srcDir);
        string baseSrc = File.Exists(fullSrc)
            ? (Path.GetDirectoryName(fullSrc) ?? Directory.GetCurrentDirectory())
            : fullSrc;
        string fullOut = Path.GetFullPath(outDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? rootOut = Path.GetPathRoot(fullOut)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string cwd = Path.GetFullPath(Directory.GetCurrentDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string baseSrcNorm = baseSrc.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.IsNullOrEmpty(fullOut) ||
            string.Equals(fullOut, rootOut, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fullOut, cwd, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fullOut, baseSrcNorm, StringComparison.OrdinalIgnoreCase) ||
            baseSrcNorm.StartsWith(fullOut + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            cwd.StartsWith(fullOut + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"[Error] Refusing unsafe output directory (cannot delete source, working, or root directory): {fullOut}");
            return 1;
        }

        if (Directory.Exists(fullOut))
        {
            Directory.Delete(fullOut, true);
        }
        Directory.CreateDirectory(fullOut);

        Console.WriteLine($"[Roslyn AST] Exporting C# skeleton outline from '{srcDir}' to '{outDir}' ({files.Count} files)...");

        var rewriter = new SkeletonSyntaxRewriter();
        int processedCount = 0;
        long totalOriginalBytes = 0;
        long totalSkeletonBytes = 0;

        var summarySb = new StringBuilder();
        summarySb.AppendLine("# GRC2 Roslyn AST AI Skeleton Outline");
        summarySb.AppendLine($"Generated on: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        summarySb.AppendLine($"Source: `{srcDir}` ({files.Count} files)");
        summarySb.AppendLine($"Output Directory: `{outDir}`");
        summarySb.AppendLine();
        summarySb.AppendLine("## File Index & Line Comparison");

        foreach (var file in files)
        {
            string rel = Path.GetRelativePath(baseSrc, file);
            string targetPath = Path.Combine(fullOut, rel);
            string? targetFolder = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetFolder) && !Directory.Exists(targetFolder))
            {
                Directory.CreateDirectory(targetFolder);
            }

            string sourceText = File.ReadAllText(file, Encoding.UTF8);
            totalOriginalBytes += Encoding.UTF8.GetByteCount(sourceText);

            var tree = CSharpSyntaxTree.ParseText(sourceText);
            var root = tree.GetRoot();
            var transformed = rewriter.Visit(root);
            var normalized = transformed.NormalizeWhitespace();

            string skeletonCode = normalized.ToFullString();
            File.WriteAllText(targetPath, skeletonCode, Encoding.UTF8);
            totalSkeletonBytes += Encoding.UTF8.GetByteCount(skeletonCode);

            int origLines = sourceText.Split('\n').Length;
            int skelLines = skeletonCode.Split('\n').Length;
            string relForward = rel.Replace('\\', '/');
            string escapedRel = string.Join("/", relForward.Split('/').Select(Uri.EscapeDataString));
            summarySb.AppendLine($"- [`{relForward}`]({escapedRel}) : {origLines}L -> {skelLines}L");

            processedCount++;
        }

        double compressionRate = totalOriginalBytes > 0 
            ? (1.0 - (double)totalSkeletonBytes / totalOriginalBytes) * 100.0 
            : 0;

        summarySb.AppendLine();
        summarySb.AppendLine("## Compression Summary");
        summarySb.AppendLine($"- Total files: {processedCount}");
        summarySb.AppendLine($"- Original bytes: {totalOriginalBytes:N0} bytes");
        summarySb.AppendLine($"- Skeleton bytes: {totalSkeletonBytes:N0} bytes");
        summarySb.AppendLine($"- Token reduction: {compressionRate:F1}%");

        File.WriteAllText(Path.Combine(fullOut, "README.md"), summarySb.ToString(), Encoding.UTF8);

        Console.WriteLine($"[Success] Exported {processedCount} skeleton files to '{outDir}'.");
        Console.WriteLine($"Original size: {totalOriginalBytes:N0} bytes -> Skeleton size: {totalSkeletonBytes:N0} bytes (Token savings: {compressionRate:F1}%)");
        return 0;
    }

    private sealed class SkeletonSyntaxRewriter : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            var updated = (MethodDeclarationSyntax)base.VisitMethodDeclaration(node)!;
            if (updated.Body == null && updated.ExpressionBody == null)
                return updated;

            bool isVoid = updated.ReturnType.ToString().Trim() == "void";
            var emptyBody = isVoid
                ? SyntaxFactory.Block()
                : SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;"));

            return updated
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(emptyBody);
        }

        public override SyntaxNode? VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
        {
            var updated = (ConstructorDeclarationSyntax)base.VisitConstructorDeclaration(node)!;
            if (updated.Body == null && updated.ExpressionBody == null)
                return updated;

            return updated
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(SyntaxFactory.Block());
        }

        public override SyntaxNode? VisitDestructorDeclaration(DestructorDeclarationSyntax node)
        {
            var updated = (DestructorDeclarationSyntax)base.VisitDestructorDeclaration(node)!;
            return updated
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(SyntaxFactory.Block());
        }

        public override SyntaxNode? VisitOperatorDeclaration(OperatorDeclarationSyntax node)
        {
            var updated = (OperatorDeclarationSyntax)base.VisitOperatorDeclaration(node)!;
            return updated
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")));
        }

        public override SyntaxNode? VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node)
        {
            var updated = (ConversionOperatorDeclarationSyntax)base.VisitConversionOperatorDeclaration(node)!;
            return updated
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")));
        }

        public override SyntaxNode? VisitFieldDeclaration(FieldDeclarationSyntax node)
        {
            var updated = (FieldDeclarationSyntax)base.VisitFieldDeclaration(node)!;

            // const 필드는 컴파일/시그니처 유지를 위해 리터럴 초기화 유지
            if (updated.Modifiers.Any(SyntaxKind.ConstKeyword))
                return updated;

            // 일반 필드의 초기화 식(= 람다, 익명 델리게이트, 객체 생성 등) 제거
            var strippedVariables = updated.Declaration.Variables.Select(v => v.WithInitializer(null));
            return updated.WithDeclaration(
                updated.Declaration.WithVariables(SyntaxFactory.SeparatedList(strippedVariables))
            );
        }

        public override SyntaxNode? VisitEventFieldDeclaration(EventFieldDeclarationSyntax node)
        {
            var updated = (EventFieldDeclarationSyntax)base.VisitEventFieldDeclaration(node)!;
            var strippedVariables = updated.Declaration.Variables.Select(v => v.WithInitializer(null));
            return updated.WithDeclaration(
                updated.Declaration.WithVariables(SyntaxFactory.SeparatedList(strippedVariables))
            );
        }

        public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
        {
            var updated = (PropertyDeclarationSyntax)base.VisitPropertyDeclaration(node)!;

            if (updated.Initializer != null)
            {
                updated = updated.WithInitializer(null);
                if (updated.AccessorList != null)
                {
                    updated = updated.WithSemicolonToken(default);
                }
            }

            if (updated.ExpressionBody != null)
            {
                var getter = SyntaxFactory.AccessorDeclaration(
                    SyntaxKind.GetAccessorDeclaration,
                    SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")));

                return updated
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(getter)));
            }

            if (updated.AccessorList != null)
            {
                var accessors = updated.AccessorList.Accessors.Select(a =>
                {
                    if (a.Body != null || a.ExpressionBody != null)
                    {
                        if (a.Kind() == SyntaxKind.GetAccessorDeclaration)
                        {
                            return a.WithExpressionBody(null)
                                    .WithBody(SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")))
                                    .WithSemicolonToken(default);
                        }
                        else
                        {
                            return a.WithExpressionBody(null)
                                    .WithBody(SyntaxFactory.Block())
                                    .WithSemicolonToken(default);
                        }
                    }
                    return a;
                });

                return updated.WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.List(accessors)));
            }

            return updated;
        }

        public override SyntaxNode? VisitIndexerDeclaration(IndexerDeclarationSyntax node)
        {
            var updated = (IndexerDeclarationSyntax)base.VisitIndexerDeclaration(node)!;

            if (updated.ExpressionBody != null)
            {
                var getter = SyntaxFactory.AccessorDeclaration(
                    SyntaxKind.GetAccessorDeclaration,
                    SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")));

                return updated
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(getter)));
            }

            if (updated.AccessorList != null)
            {
                var accessors = updated.AccessorList.Accessors.Select(a =>
                {
                    if (a.Body != null || a.ExpressionBody != null)
                    {
                        if (a.Kind() == SyntaxKind.GetAccessorDeclaration)
                        {
                            return a.WithExpressionBody(null)
                                    .WithBody(SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")))
                                    .WithSemicolonToken(default);
                        }
                        else
                        {
                            return a.WithExpressionBody(null)
                                    .WithBody(SyntaxFactory.Block())
                                    .WithSemicolonToken(default);
                        }
                    }
                    return a;
                });

                return updated.WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.List(accessors)));
            }

            return updated;
        }
    }

    #endregion
}
