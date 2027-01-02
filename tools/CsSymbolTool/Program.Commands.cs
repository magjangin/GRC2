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

        bool isLine = int.TryParse(target, out int lineNo);
        var found = isLine ? FindAtLine(tree, lineNo) : FindByName(root, target);
        if (found.Count == 0)
        {
            Console.Error.WriteLine(isLine
                ? $"No symbol found enclosing line {lineNo}."
                : $"Symbol '{target}' not found in {file}.");
            return 1;
        }

        foreach (var node in found)
            PrintExtractedNode(node, tree, file);
        return 0;
    }

    /// <summary>그 줄을 감싸는 선언 가운데 가장 작은 것 하나.</summary>
    private static List<SyntaxNode> FindAtLine(SyntaxTree tree, int line)
        => tree.GetRoot().DescendantNodes()
            .Where(n => n is MethodDeclarationSyntax or BaseTypeDeclarationSyntax or PropertyDeclarationSyntax or ConstructorDeclarationSyntax)
            .Where(n => LinesOf(tree, n).Contains(line))
            .OrderBy(n => n.Span.Length)
            .Take(1)
            .ToList();

    private static List<SyntaxNode> FindByName(SyntaxNode root, string name)
        => root.DescendantNodes()
            .Where(n => string.Equals(name, n switch
            {
                MethodDeclarationSyntax m => m.Identifier.Text,
                BaseTypeDeclarationSyntax t => t.Identifier.Text,
                PropertyDeclarationSyntax p => p.Identifier.Text,
                _ => null
            }, StringComparison.OrdinalIgnoreCase))
            .ToList();

    private static void PrintExtractedNode(SyntaxNode node, SyntaxTree tree, string file)
    {
        Console.WriteLine($"// === [Extract] {GetRelative(file)} ({LinesOf(tree, node).Tag.Trim('[', ']')}) ===");
        Console.WriteLine(node.ToFullString().Trim());
        Console.WriteLine("// === [End of Extract] ===\n");
    }

    #endregion

    #region Scan Command

    private record MethodMetric(LineRange Lines, string Signature, string FilePath);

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

        var ranked = GetFiles(targetPath, "*.cs")
            .SelectMany(MeasureMethods)
            .Where(m => m.Lines.Count >= minLines)
            .OrderByDescending(m => m.Lines.Count)
            .Take(topN)
            .ToList();

        Console.WriteLine($"=== Longest Methods Scan (Top {ranked.Count}) ===");
        Console.WriteLine(" Lines  Location                Method Signature");
        Console.WriteLine("--------------------------------------------------------------------------------");
        foreach (var m in ranked)
        {
            string loc = $"{GetRelative(m.FilePath)}:L{m.Lines.Start}-L{m.Lines.End}";
            Console.WriteLine($"{m.Lines.Count,6}  {loc,-30}  {m.Signature}");
        }

        return 0;
    }

    private static IEnumerable<MethodMetric> MeasureMethods(string file)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file, Encoding.UTF8));
        foreach (var node in tree.GetRoot().DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
        {
            string? name = node switch
            {
                MethodDeclarationSyntax method => method.Identifier.Text,
                ConstructorDeclarationSyntax => "ctor",
                _ => null
            };
            if (name != null)
                yield return new MethodMetric(LinesOf(tree, node), $"{GetParentTypeName(node)}.{name}{node.ParameterList}", file);
        }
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
        string fullOut = TrimSeparators(Path.GetFullPath(outDir));
        if (IsUnsafeOutput(fullOut, TrimSeparators(baseSrc)))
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
            string sourceText = File.ReadAllText(file, Encoding.UTF8);
            string skeletonCode = rewriter.Visit(CSharpSyntaxTree.ParseText(sourceText).GetRoot()).NormalizeWhitespace().ToFullString();

            string targetPath = Path.Combine(fullOut, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.WriteAllText(targetPath, skeletonCode, Encoding.UTF8);

            totalOriginalBytes += Encoding.UTF8.GetByteCount(sourceText);
            totalSkeletonBytes += Encoding.UTF8.GetByteCount(skeletonCode);
            string relForward = rel.Replace('\\', '/');
            string escapedRel = string.Join("/", relForward.Split('/').Select(Uri.EscapeDataString));
            summarySb.AppendLine($"- [`{relForward}`]({escapedRel}) : {sourceText.Split('\n').Length}L -> {skeletonCode.Split('\n').Length}L");
        }

        double compressionRate = totalOriginalBytes > 0 
            ? (1.0 - (double)totalSkeletonBytes / totalOriginalBytes) * 100.0 
            : 0;

        summarySb.AppendLine();
        summarySb.AppendLine("## Compression Summary");
        summarySb.AppendLine($"- Total files: {files.Count}");
        summarySb.AppendLine($"- Original bytes: {totalOriginalBytes:N0} bytes");
        summarySb.AppendLine($"- Skeleton bytes: {totalSkeletonBytes:N0} bytes");
        summarySb.AppendLine($"- Token reduction: {compressionRate:F1}%");

        File.WriteAllText(Path.Combine(fullOut, "README.md"), summarySb.ToString(), Encoding.UTF8);

        Console.WriteLine($"[Success] Exported {files.Count} skeleton files to '{outDir}'.");
        Console.WriteLine($"Original size: {totalOriginalBytes:N0} bytes -> Skeleton size: {totalSkeletonBytes:N0} bytes (Token savings: {compressionRate:F1}%)");
        return 0;
    }

    private static string TrimSeparators(string path) => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>출력 폴더는 통째로 지우고 다시 만듭니다. 원본·현재 폴더·드라이브 루트이거나 그것을 품은 폴더면 거절합니다.</summary>
    private static bool IsUnsafeOutput(string output, string source)
    {
        bool IsOrHolds(string folder)
            => string.Equals(output, folder, StringComparison.OrdinalIgnoreCase) ||
               folder.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        return output.Length == 0
            || string.Equals(output, TrimSeparators(Path.GetPathRoot(output) ?? ""), StringComparison.OrdinalIgnoreCase)
            || IsOrHolds(source)
            || IsOrHolds(TrimSeparators(Directory.GetCurrentDirectory()));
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
                return updated.WithExpressionBody(null).WithSemicolonToken(default).WithAccessorList(ThrowingGetter());

            return updated.AccessorList != null
                ? updated.WithAccessorList(StripAccessorBodies(updated.AccessorList))
                : updated;
        }

        public override SyntaxNode? VisitIndexerDeclaration(IndexerDeclarationSyntax node)
        {
            var updated = (IndexerDeclarationSyntax)base.VisitIndexerDeclaration(node)!;

            if (updated.ExpressionBody != null)
                return updated.WithExpressionBody(null).WithSemicolonToken(default).WithAccessorList(ThrowingGetter());

            return updated.AccessorList != null
                ? updated.WithAccessorList(StripAccessorBodies(updated.AccessorList))
                : updated;
        }

        /// <summary><c>=&gt; 식</c>이던 속성·인덱서에 넣을 <c>get { throw null; }</c>.</summary>
        private static AccessorListSyntax ThrowingGetter() =>
            SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(SyntaxFactory.AccessorDeclaration(
                SyntaxKind.GetAccessorDeclaration,
                SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;")))));

        private static AccessorListSyntax StripAccessorBodies(AccessorListSyntax list) =>
            SyntaxFactory.AccessorList(SyntaxFactory.List(list.Accessors.Select(a =>
            {
                if (a.Body == null && a.ExpressionBody == null)
                    return a;
                var body = a.Kind() == SyntaxKind.GetAccessorDeclaration
                    ? SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;"))
                    : SyntaxFactory.Block();
                return a.WithExpressionBody(null).WithBody(body).WithSemicolonToken(default);
            })));
    }

    #endregion
}
