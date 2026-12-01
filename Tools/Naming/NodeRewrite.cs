using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace AstralOath.Tools.Naming;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--self-test") return FixtureTests.Run();
            var report = Runner.Run(Options.Parse(args));
            Console.WriteLine($"NodeRewrite: {report.Files.Count} files, {report.Files.Sum(f => f.Edits.Count)} edits, {report.Warnings.Count} warnings; applied={report.Applied}.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}
internal sealed record Options(string Workspace, string? ReferenceDirectory, string Report, bool Apply)
{
    internal static Options Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal); bool apply = false;
        for (int index = 0; index < args.Length; index++)
        {
            if (args[index] == "--apply") { apply = true; continue; }
            if (args[index] is not ("--workspace" or "--references" or "--report") || index + 1 == args.Length)
                throw new ArgumentException("Usage: --workspace ROOT --references ScriptAssemblies --report JSON [--apply], or --self-test");
            values.Add(args[index], args[++index]);
        }
        if (!values.TryGetValue("--workspace", out var root) || !values.TryGetValue("--report", out var report))
            throw new ArgumentException("--workspace and --report are required; omission of --apply is read-only.");
        root = Path.GetFullPath(root);
        if (!Directory.Exists(Path.Combine(root, "Assets", "Game"))) throw new DirectoryNotFoundException("Workspace needs Assets/Game.");
        report = Path.GetFullPath(Path.IsPathRooted(report) ? report : Path.Combine(root, report)); Guard.Inside(root, report);
        if (!string.Equals(Path.GetExtension(report), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("--report must name a JSON report, never a source file.");
        string? references = values.GetValueOrDefault("--references");
        if (references != null) references = Path.GetFullPath(Path.IsPathRooted(references) ? references : Path.Combine(root, references));
        return new(root, references, report, apply);
    }
}
internal sealed record Issue(string Path, int Line, int Column, string Rule, string Note);
internal sealed record TextEdit(int Start, int Length, int Line, int Column, string Before, string After, string[] Rules);
internal sealed record FileEdits(string Path, string BeforeSha256, string AfterSha256, bool Utf8Bom, List<TextEdit> Edits);
internal sealed class ReviewReport
{
    public string Schema { get; init; } = "AstralOathSemanticNodeRewrite1";
    public required string Workspace { get; init; }
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public bool Applied { get; set; }
    public int ParsedFiles { get; set; }
    public int MetadataReferences { get; set; }
    public List<FileEdits> Files { get; } = [];
    public List<Issue> Warnings { get; } = [];
    public List<string> AppliedFiles { get; } = [];
}
internal static class Guard
{
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
        { "ThirdParty", "Generated", ".artifacts", ".git", ".tools", "obj", "bin" };
    internal static readonly HashSet<string> Helpers = new(StringComparer.Ordinal)
        { "NodeLabel.cs", "SourceAssetKey.cs", "AssetNamePaths.cs" };
    internal static void Inside(string root, string path)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Path leaves the requested workspace: " + path);
        var cursor = new FileInfo(Path.GetFullPath(path)).Directory;
        while (cursor != null)
        {
            if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                string? physical = cursor.ResolveLinkTarget(true)?.FullName;
                if (physical == null) throw new InvalidOperationException("Cannot resolve directory link: " + cursor.FullName);
                string mapped = Path.GetRelativePath(Path.GetFullPath(root), physical);
                if (Path.IsPathRooted(mapped) || mapped == ".." || mapped.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidOperationException("Directory link leaves the workspace: " + cursor.FullName);
            }
            if (string.Equals(cursor.FullName, Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) break;
            cursor = cursor.Parent;
        }
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Linked source/report files are not writable by this tool: " + path);
    }
    internal static bool Source(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return relative.StartsWith("Assets/Game/", StringComparison.Ordinal) && relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
            !relative.Split('/').Any(Excluded.Contains) && !relative.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) &&
            !relative.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase);
    }
    internal static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
internal static class References
{
    internal static IEnumerable<MetadataReference> Framework() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator)
            .Where(File.Exists).Select(path => MetadataReference.CreateFromFile(path));
    internal static List<MetadataReference> Load(Options options, List<Issue> warnings)
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Framework().OfType<PortableExecutableReference>())
            if (item.FilePath != null) paths.TryAdd(Path.GetFileName(item.FilePath), item.FilePath);
        if (options.ReferenceDirectory != null)
        {
            if (!Directory.Exists(options.ReferenceDirectory)) throw new DirectoryNotFoundException(options.ReferenceDirectory);
            foreach (var path in Directory.EnumerateFiles(options.ReferenceDirectory, "*.dll")) paths.TryAdd(Path.GetFileName(path), path);
        }
        // Unity-generated csproj files are metadata inventories, never edit targets.
        foreach (var project in Directory.EnumerateFiles(options.Workspace, "*.csproj"))
            try
            {
                foreach (var hint in XDocument.Load(project).Descendants().Where(node => node.Name.LocalName == "HintPath"))
                {
                    string value = hint.Value.Trim(); if (value.Contains("$(", StringComparison.Ordinal)) continue;
                    string path = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(options.Workspace, value));
                    if (File.Exists(path)) paths.TryAdd(Path.GetFileName(path), path);
                }
            }
            catch (Exception error) when (error is System.Xml.XmlException or IOException or ArgumentException)
            { warnings.Add(new(project, 0, 0, "ReferenceInventory", error.Message)); }
        var result = new List<MetadataReference>();
        foreach (var path in paths.Values)
            try { result.Add(MetadataReference.CreateFromFile(path)); }
            catch (Exception error) when (error is BadImageFormatException or IOException)
            { warnings.Add(new(path, 0, 0, "UnreadableReference", error.Message)); }
        return result;
    }
}
internal static class Runner
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static ReviewReport Run(Options options)
    {
        var report = new ReviewReport { Workspace = options.Workspace };
        var references = References.Load(options, report.Warnings); report.MetadataReferences = references.Count;
        var parse = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols:
            ["UNITY_EDITOR", "UNITY_2022_3_OR_NEWER", "UNITY_2021_3_OR_NEWER", "UNITY_INCLUDE_TESTS", "DEVELOPMENT_BUILD"]);
        var documents = new List<(SyntaxTree Tree, byte[] Bytes, bool Bom, bool Rewrite)>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(options.Workspace, "Assets", "Game"), "*.cs",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            if (!Guard.Source(options.Workspace, path)) continue; Guard.Inside(options.Workspace, path);
            byte[] raw = File.ReadAllBytes(path); bool bom = raw.AsSpan().StartsWith(new byte[] { 239, 187, 191 });
            string text;
            try { text = Utf8.GetString(raw, bom ? 3 : 0, raw.Length - (bom ? 3 : 0)); }
            catch (DecoderFallbackException)
            { report.Warnings.Add(new(path, 0, 0, "Encoding", "Only valid UTF-8 sources are rewritten; file left unchanged.")); continue; }
            bool generated = text[..Math.Min(text.Length, 1200)].Contains("<auto-generated", StringComparison.OrdinalIgnoreCase);
            var tree = CSharpSyntaxTree.ParseText(text, parse, path);
            bool syntaxErrors = tree.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            if (syntaxErrors) report.Warnings.Add(new(path, 0, 0, "SourceParseErrors", "Source has parse errors; semantic declarations are loaded but this file receives no edits."));
            documents.Add((tree, raw, bom, !Guard.Helpers.Contains(Path.GetFileName(path)) && !generated && !syntaxErrors));
        }
        report.ParsedFiles = documents.Count;
        var compilation = CSharpCompilation.Create("NodeRewriteReview", documents.Select(item => item.Tree), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        if (compilation.GetTypeByMetadataName("UnityEngine.GameObject") == null || compilation.GetTypeByMetadataName("UnityEngine.Component") == null)
            throw new InvalidOperationException("Unity node metadata did not resolve. Supply ScriptAssemblies plus readable Unity HintPath references; no guessed edits were written.");
        foreach (var document in documents.Where(item => item.Rewrite))
        {
            string relative = Path.GetRelativePath(options.Workspace, document.Tree.FilePath).Replace('\\', '/');
            var result = NodeRewriter.Transform(compilation, document.Tree, relative.Split('/').Any(part => part is "Tests" or "Test"));
            report.Warnings.AddRange(result.Warnings);
            if (result.Edits.Count != 0)
                report.Files.Add(new(relative, Guard.Hash(document.Bytes), Guard.Hash(Encode(result.Text, document.Bom)), document.Bom, result.Edits));
        }
        report.Files.Sort((a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path)); SaveReport(options.Report, report);
        if (options.Apply)
            try { Apply(options.Workspace, report); report.Applied = true; }
            finally { SaveReport(options.Report, report); }
        return report;
    }
    internal static void Apply(string root, ReviewReport report)
    {
        foreach (var file in report.Files) Validate(root, file);
        foreach (var file in report.Files)
        {
            string path = Validate(root, file); byte[] raw = File.ReadAllBytes(path);
            string text = Utf8.GetString(raw, file.Utf8Bom ? 3 : 0, raw.Length - (file.Utf8Bom ? 3 : 0));
            foreach (var edit in file.Edits.OrderByDescending(item => item.Start))
            {
                if (text.Substring(edit.Start, edit.Length) != edit.Before) throw new InvalidOperationException("Edit span changed: " + file.Path);
                text = text.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.After);
            }
            byte[] replacement = Encode(text, file.Utf8Bom);
            if (Guard.Hash(replacement) != file.AfterSha256) throw new InvalidOperationException("Plan output hash mismatch: " + file.Path);
            string temporary = path + ".NodeRewrite.tmp";
            if (File.Exists(temporary)) throw new IOException("Refusing to replace an existing temporary file: " + temporary);
            try
            {
                File.WriteAllBytes(temporary, replacement); Validate(root, file);
                File.Move(temporary, path, true); report.AppliedFiles.Add(file.Path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    private static string Validate(string root, FileEdits file)
    {
        string path = Path.GetFullPath(Path.Combine(root, file.Path)); Guard.Inside(root, path);
        if (!Guard.Source(root, path) || Guard.Helpers.Contains(Path.GetFileName(path))) throw new InvalidOperationException("Excluded source target: " + file.Path);
        if (!File.Exists(path) || Guard.Hash(File.ReadAllBytes(path)) != file.BeforeSha256) throw new InvalidOperationException("Source SHA256 changed: " + file.Path);
        return path;
    }
    private static byte[] Encode(string text, bool bom)
    {
        byte[] data = Utf8.GetBytes(text); return bom ? new byte[] { 239, 187, 191 }.Concat(data).ToArray() : data;
    }
    private static void SaveReport(string path, ReviewReport report)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n", Utf8);
    }
}
internal sealed record RewriteResult(string Text, List<TextEdit> Edits, List<Issue> Warnings)
{
    internal List<string> Rules => Edits.SelectMany(edit => edit.Rules).Distinct().ToList();
}
internal static class NodeRewriter
{
    private const string Labels = "global::AstralOath.Client.Core.NodeLabel.";
    private const string Assets = "global::AstralOath.Client.Common.SourceAssetKey.";
    private enum Kind { Other, Node, Asset, Unknown }
    private sealed record NameUse(Kind Kind, ExpressionSyntax? Receiver, string Type);
    private sealed record Change(string Rule, string Helper, ExpressionSyntax? Receiver = null);
    internal static RewriteResult Transform(CSharpCompilation compilation, SyntaxTree tree, bool tests)
    {
        var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true); var root = tree.GetRoot();
        var plans = new Dictionary<SyntaxNode, List<Change>>(); var warnings = new List<Issue>();
        var warned = new HashSet<(int, string)>(); var names = new Dictionary<ExpressionSyntax, NameUse>();
        var handled = new HashSet<ExpressionSyntax>();
        void Warn(SyntaxNode node, string rule, string note)
        {
            if (!warned.Add((node.SpanStart, rule))) return;
            var location = tree.GetLineSpan(node.Span).StartLinePosition;
            warnings.Add(new(tree.FilePath, location.Line + 1, location.Character + 1, rule, note));
        }
        bool Helper(InvocationExpressionSyntax invocation)
        {
            var method = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            string type = method?.ContainingType.ToDisplayString() ?? "";
            if (type == "AstralOath.Client.Core.NodeLabel" && method!.Name is "Format" or "Path" or "Original") return true;
            if (type == "AstralOath.Client.Common.SourceAssetKey" && method!.Name == "Of") return true;
            string spelling = invocation.Expression.ToString().Replace("global::", "", StringComparison.Ordinal);
            return spelling is "AstralOath.Client.Core.NodeLabel.Format" or "AstralOath.Client.Core.NodeLabel.Path" or
                "AstralOath.Client.Core.NodeLabel.Original" or "AstralOath.Client.Common.SourceAssetKey.Of";
        }
        bool Protected(SyntaxNode node) => node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().Any(invocation =>
            Helper(invocation) || invocation.Expression is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == "nameof");
        bool String(ExpressionSyntax expression) => model.GetTypeInfo(expression).Type?.SpecialType == SpecialType.System_String;
        void Wrap(ExpressionSyntax expression, string rule, string helper)
        {
            if (Protected(expression) || expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression)) return;
            if (expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "nameof"))
            { Warn(expression, "NameofPreserved", "The nameof expression is preserved; review this naming boundary manually."); return; }
            if (!String(expression)) { Warn(expression, "UnknownString", "Naming argument is not a confirmed System.String; no guessed rewrite."); return; }
            if (!plans.TryGetValue(expression, out var list)) plans.Add(expression, list = []);
            if (!list.Any(item => item.Helper == helper)) list.Add(new(rule, helper));
        }
        NameUse Name(ExpressionSyntax expression)
        {
            if (names.TryGetValue(expression, out var cached)) return cached;
            ExpressionSyntax value = expression;
            while (value is ParenthesizedExpressionSyntax parentheses) value = parentheses.Expression;
            bool spelling = value is MemberAccessExpressionSyntax member && member.Name.Identifier.ValueText == "name" ||
                value is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == "name";
            if (!spelling) return names[expression] = new(Kind.Other, null, "");
            var operation = model.GetOperation(value) as IPropertyReferenceOperation; var symbol = model.GetSymbolInfo(value).Symbol;
            ExpressionSyntax? receiver = value is MemberAccessExpressionSyntax access ? access.Expression : null;
            var type = operation?.Instance?.Type ?? (receiver == null ? null : model.GetTypeInfo(receiver).Type);
            string typeName = type?.ToDisplayString() ?? "unresolved";
            if (symbol is not IPropertySymbol property || property.ContainingType.ToDisplayString() != "UnityEngine.Object")
                return names[expression] = type?.TypeKind is TypeKind.Error or TypeKind.Dynamic || symbol == null
                    ? new(Kind.Unknown, receiver, typeName) : new(Kind.Other, receiver, typeName);
            if (HasBase(type, "UnityEngine.GameObject") || HasBase(type, "UnityEngine.Component"))
                return names[expression] = new(Kind.Node, receiver, typeName);
            if (new[] { "UnityEngine.Sprite", "UnityEngine.Texture", "UnityEngine.TextAsset", "UnityEngine.AudioClip" }.Any(name => HasBase(type, name)))
                return names[expression] = new(Kind.Asset, receiver, typeName);
            return names[expression] = new(Kind.Unknown, receiver, typeName);
        }
        bool IsWrite(ExpressionSyntax expression)
        {
            SyntaxNode node = expression;
            while (node.Parent is ParenthesizedExpressionSyntax parenthesized) node = parenthesized;
            return node.Parent is AssignmentExpressionSyntax assignment && assignment.Left == node;
        }
        foreach (var creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var createdType = model.GetTypeInfo(creation).Type;
            if (createdType?.TypeKind == TypeKind.Error && createdType.Name == "GameObject")
                Warn(creation, "UnknownGameObjectConstructor", "GameObject constructor type did not resolve; no naming guess.");
            if (createdType?.ToDisplayString() != "UnityEngine.GameObject" || creation.ArgumentList == null) continue;
            var argument = creation.ArgumentList.Arguments.FirstOrDefault(item =>
                (model.GetOperation(item) as IArgumentOperation)?.Parameter is { Ordinal: 0, Type.SpecialType: SpecialType.System_String });
            if (argument != null) Wrap(argument.Expression, "GameObjectConstructor", Labels + "Format");
            else if (creation.ArgumentList.Arguments.Count > 0 && model.GetSymbolInfo(creation).Symbol == null)
                Warn(creation, "UnknownConstructorParameter", "Constructor argument binding is unresolved or dynamic; left unchanged.");
        }
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (Name(assignment.Left).Kind != Kind.Node) continue;
            handled.Add(assignment.Left);
            if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) Wrap(assignment.Right, "NodeNameAssignment", Labels + "Format");
            else Warn(assignment, "CompoundNameAssignment", "Compound node-name assignment needs a reviewed whole-result normalization.");
        }
        foreach (var binary in root.DescendantNodes().OfType<BinaryExpressionSyntax>().Where(b => b.IsKind(SyntaxKind.EqualsExpression) || b.IsKind(SyntaxKind.NotEqualsExpression)))
        {
            bool left = Name(binary.Left).Kind == Kind.Node, right = Name(binary.Right).Kind == Kind.Node;
            if (left) handled.Add(binary.Left); if (right) handled.Add(binary.Right);
            if (left != right) { var other = left ? binary.Right : binary.Left; if (String(other)) Wrap(other, "NodeNameComparison", Labels + "Format"); }
        }
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (Protected(invocation)) continue;
            var method = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol; string type = method?.ContainingType.ToDisplayString() ?? "";
            if (method == null && invocation.Expression is MemberAccessExpressionSyntax unresolved && unresolved.Name.Identifier.ValueText == "Find")
                Warn(invocation, "UnknownFindCall", "Find did not bind to a confirmed Unity method; left unchanged.");
            if (method?.Name == "Find" && (type is "UnityEngine.Transform" or "UnityEngine.GameObject") && invocation.ArgumentList.Arguments.Count > 0)
                Wrap(invocation.ArgumentList.Arguments[0].Expression, "UnityFindPath", Labels + "Path");
            if (type == "System.Enum" && method?.Name is "Parse" or "TryParse")
                foreach (var argument in invocation.ArgumentList.Arguments)
                    if (Name(argument.Expression).Kind == Kind.Node)
                        Warn(argument.Expression, "ManualEnumName", "Node display name is used as an enum identity; review this lookup manually.");
            if (method?.Name == "That" && type == "NUnit.Framework.Assert" && invocation.ArgumentList.Arguments.Count >= 2 && Name(invocation.ArgumentList.Arguments[0].Expression).Kind == Kind.Node)
            {
                handled.Add(invocation.ArgumentList.Arguments[0].Expression);
                foreach (var equal in invocation.ArgumentList.Arguments[1].DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                {
                    var equality = model.GetSymbolInfo(equal).Symbol as IMethodSymbol;
                    if (equality?.Name == "EqualTo" && equality.ContainingType.ToDisplayString() == "NUnit.Framework.Is" && equal.ArgumentList.Arguments.Count > 0)
                        Wrap(equal.ArgumentList.Arguments[0].Expression, "NodeNameAssertion", Labels + "Format");
                }
            }
            if (invocation.Expression is not MemberAccessExpressionSyntax call || Name(call.Expression).Kind != Kind.Node) continue;
            handled.Add(call.Expression); string operation = call.Name.Identifier.ValueText;
            if ((operation is "StartsWith" or "Contains" or "EndsWith") && invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax text && text.IsKind(SyntaxKind.StringLiteralExpression))
            {
                if (!Regex.IsMatch(text.Token.ValueText, "^[A-Z][A-Za-z0-9]{0,19}$", RegexOptions.CultureInvariant))
                    Wrap(call.Expression, "LegacyNamePredicate", Labels + "Original");
            }
            else Warn(call.Expression, "ManualNameStringOperation", "Node name used by " + operation + "; preserve source-label semantics manually.");
        }
        foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>())
        {
            if (expression is not (MemberAccessExpressionSyntax or IdentifierNameSyntax)) continue;
            if (expression is IdentifierNameSyntax && expression.Parent is MemberAccessExpressionSyntax parentAccess && parentAccess.Name == expression) continue;
            var name = Name(expression);
            if (name.Kind == Kind.Other || Protected(expression)) continue;
            if (name.Kind == Kind.Unknown)
            { Warn(expression, "UnknownNameReceiver", "Receiver type " + name.Type + " is not a confirmed node or supported resource; left unchanged."); continue; }
            if (name.Kind == Kind.Asset)
            {
                if (tests && IsWrite(expression))
                    Warn(expression, "TestResourceNameWrite", "Resource name assignment is not a read and must never become a SourceAssetKey.Of left-hand side.");
                else if (tests && name.Receiver != null)
                {
                    if (!plans.TryGetValue(expression, out var list)) plans.Add(expression, list = []);
                    list.Add(new("TestResourceIdentity", Assets + "Of", name.Receiver));
                }
                else if (!tests) Warn(expression, "ProductionResourceIdentity", "Resource identity " + name.Type + ".name is not rewritten by this tool.");
            }
            else if (!handled.Contains(expression)) Warn(expression, "ManualNodeNameRead", "Node name read outside a supported comparison, assertion or literal predicate; review enum parsing, slicing and business identity use.");
        }
        foreach (var binding in root.DescendantNodes().OfType<MemberBindingExpressionSyntax>().Where(binding => binding.Name.Identifier.ValueText == "name"))
            if (!Protected(binding)) Warn(binding, "ConditionalNameAccess", "Conditional name access is left unchanged to preserve its null semantics; review manually.");
        var rewriter = new PlannedRewriter(plans); var edits = new List<TextEdit>();
        var targets = plans.Keys.OrderBy(node => node.SpanStart).ThenByDescending(node => node.Span.Length).ToArray();
        int covered = -1; string original = tree.GetText().ToString();
        foreach (var target in targets)
        {
            if (target.SpanStart < covered) continue;
            string before = original.Substring(target.SpanStart, target.Span.Length);
            string after = rewriter.Visit(target)!.WithoutLeadingTrivia().WithoutTrailingTrivia().ToFullString();
            if (before == after) continue;
            var position = tree.GetLineSpan(target.Span).StartLinePosition;
            string[] rules = plans.Where(item => target.Span.Contains(item.Key.Span)).SelectMany(item => item.Value).Select(item => item.Rule).Distinct().Order().ToArray();
            edits.Add(new(target.SpanStart, target.Span.Length, position.Line + 1, position.Character + 1, before, after, rules)); covered = target.Span.End;
        }
        string rewritten = original;
        foreach (var edit in edits.OrderByDescending(item => item.Start)) rewritten = rewritten.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.After);
        return new(rewritten, edits, warnings);
    }
    private static bool HasBase(ITypeSymbol? type, string name)
    {
        for (var current = type as INamedTypeSymbol; current != null; current = current.BaseType)
            if (current.ToDisplayString().TrimEnd('?') == name) return true;
        return false;
    }
    private sealed class PlannedRewriter(Dictionary<SyntaxNode, List<Change>> changes) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? Visit(SyntaxNode? node)
        {
            if (node == null) return null; var result = base.Visit(node)!;
            if (!changes.TryGetValue(node, out var operations)) return result;
            foreach (var operation in operations)
            {
                ExpressionSyntax argument = (ExpressionSyntax)result;
                if (operation.Receiver != null) argument = result is MemberAccessExpressionSyntax member ? member.Expression : operation.Receiver;
                result = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression(operation.Helper),
                    SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(argument.WithoutLeadingTrivia().WithoutTrailingTrivia()))))
                    .WithTriviaFrom(result);
            }
            return result;
        }
    }
}
