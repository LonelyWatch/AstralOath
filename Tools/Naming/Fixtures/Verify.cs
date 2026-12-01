using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace AstralOath.Tools.Naming;

internal static class FixtureTests
{
    internal static int Run()
    {
        string root = FindRoot();
        string source = File.ReadAllText(Path.Combine(root, "Tools/Naming/Fixtures/Nodes.cs"));
        string stub = File.ReadAllText(Path.Combine(root, "Tools/Naming/Fixtures/Stubs.cs"));
        var tree = CSharpSyntaxTree.ParseText(source, path: "Assets/Game/Tests/Fixtures/Nodes.cs");
        var compilation = CSharpCompilation.Create("NamingFixtures", [tree, CSharpSyntaxTree.ParseText(stub)],
            References.Framework(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
        Check(errors.Length == 0, "Fixture semantic setup: " + string.Join("; ", errors.Select(item => item.ToString())));
        var result = NodeRewriter.Transform(compilation, tree, true);
        Has(result.Text, "new GO(global::AstralOath.Client.Core.NodeLabel.Format(\"Hero icon\")");
        Has(result.Text, "a.name = global::AstralOath.Client.Core.NodeLabel.Format(\"Hero label\")");
        Has(result.Text, "GameObject second = new(global::AstralOath.Client.Core.NodeLabel.Format(\"Hero frame\"))");
        Has(result.Text, "name = global::AstralOath.Client.Core.NodeLabel.Format(\"Implicit node\")");
        Has(result.Text, "a.name == global::AstralOath.Client.Core.NodeLabel.Format(\"Hero icon\")");
        Has(result.Text, "global::AstralOath.Client.Core.NodeLabel.Format(\"Other label\") != b.name");
        Has(result.Text, "a.name == b.name");
        Has(result.Text, "a.name == null");
        Has(result.Text, "a.name == nameof(Cases)");
        Has(result.Text, "Shader.Find(\"UI/Default\")");
        Has(result.Text, "map.Require<Transform>(\"class icon\")");
        Has(result.Text, "map.FindProperty(\"m_Sprite\")");
        Has(result.Text, "dto.name = \"Protocol key\"");
        Has(result.Text, "sprite.name = \"Asset write stays\"");
        Has(result.Text, "texture.name += \" suffix\"");
        Has(result.Text, "new Texture2D { name = \"Asset initializer stays\" }");
        Has(result.Text, "global::AstralOath.Client.Common.SourceAssetKey.Of(sprite)");
        Has(result.Text, "global::AstralOath.Client.Core.NodeLabel.Original(a.name).StartsWith(\"Hero icon \")");
        Has(result.Text, "Assert.That(a.name, Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format(expected)))");
        Has(result.Text, "a.name = global::AstralOath.Client.Core.NodeLabel.Format(global::AstralOath.Client.Common.SourceAssetKey.Of(sprite) + \" level\")");
        Has(result.Text, "global::AstralOath.Client.Core.NodeLabel.Path(new GO(global::AstralOath.Client.Core.NodeLabel.Format(\"Nested child\")).name)");
        Has(result.Text, "name: global::AstralOath.Client.Core.NodeLabel.Format(\"Named child\")");
        Has(result.Text, "var unknown = opaque.name;");
        Has(result.Text, "var conditional = maybe?.name;");
        Check(result.Warnings.Any(issue => issue.Rule == "ManualNameStringOperation"), "Substring must require manual review.");
        Check(result.Warnings.Any(issue => issue.Rule == "UnknownNameReceiver"), "Ambiguous Object/dynamic receivers must be warnings.");
        var next = CSharpSyntaxTree.ParseText(result.Text, path: tree.FilePath);
        var rewrittenCompilation = compilation.ReplaceSyntaxTree(tree, next);
        var rewrittenErrors = rewrittenCompilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
        Check(rewrittenErrors.Length == 0, "Rewritten fixture must compile: " + string.Join("; ", rewrittenErrors.Select(item => item.ToString())));
        var again = NodeRewriter.Transform(rewrittenCompilation, next, true);
        Check(again.Text == result.Text && again.Rules.Count == 0, "Second pass must be idempotent.");
        var production = NodeRewriter.Transform(compilation, tree, false);
        Has(production.Text, "string[] sources = { sprite.name, texture.name, text.name, clip.name }");
        VerifyWorkspace(root, source, stub);
        Console.WriteLine("NodeRewrite semantic fixtures passed.");
        return 0;
    }

    private static void VerifyWorkspace(string root, string source, string stubs)
    {
        string workspace = Path.Combine(root, ".artifacts/naming-audit", "Fixture" + Guid.NewGuid().ToString("N")[..8]);
        string game = Path.Combine(workspace, "Assets/Game");
        Directory.CreateDirectory(Path.Combine(game, "Tests"));
        Directory.CreateDirectory(Path.Combine(game, "ThirdParty"));
        Directory.CreateDirectory(Path.Combine(game, "Generated"));
        string test = Path.Combine(game, "Tests/Nodes.cs");
        File.WriteAllText(Path.Combine(game, "NodeLabel.cs"), stubs);
        File.WriteAllText(test, source.Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));
        string third = Path.Combine(game, "ThirdParty/Skip.cs"), generated = Path.Combine(game, "Generated/Skip.cs");
        const string excluded = "class Skip { void Test() { var x = new UnityEngine.GameObject(\"Excluded name\"); } }";
        File.WriteAllText(third, excluded); File.WriteAllText(generated, excluded);
        var options = new Options(workspace, null, Path.Combine(workspace, "Review.json"), false);
        byte[] before = File.ReadAllBytes(test);
        var plan = Runner.Run(options);
        Check(plan.Files.Count == 1 && plan.Files[0].Path == "Assets/Game/Tests/Nodes.cs", "Only the owned fixture source is an edit target.");
        Check(before.SequenceEqual(File.ReadAllBytes(test)), "Default review must never change a source file.");
        File.AppendAllText(test, "// Concurrent change\r\n");
        Throws(() => Runner.Apply(workspace, plan), "Concurrent SHA change must block apply.");
        File.WriteAllBytes(test, before);
        Throws(() => Guard.Inside(workspace, Path.Combine(workspace, "../Outside.cs")), "Workspace traversal must fail.");
        var applied = Runner.Run(options with { Apply = true });
        Check(applied.Applied && applied.AppliedFiles.Count == 1, "Explicit fixture apply must update the one reviewed source.");
        byte[] once = File.ReadAllBytes(test);
        Check(once.AsSpan().StartsWith(new byte[] { 239, 187, 191 }), "UTF8 BOM must survive.");
        Check(System.Text.Encoding.UTF8.GetString(once).Contains("\r\n"), "CRLF must survive.");
        var repeated = Runner.Run(options with { Apply = true });
        Check(repeated.Files.Count == 0 && once.SequenceEqual(File.ReadAllBytes(test)), "Repeated fixture apply must have zero edits and unchanged bytes.");
        Check(File.ReadAllText(third) == excluded && File.ReadAllText(generated) == excluded, "ThirdParty/Generated must remain untouched.");
        Console.WriteLine("Fixture workspace/default/hash/exclusions/BOM/CRLF/double-apply passed: " + workspace);
    }

    private static void Throws(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException(message);
    }

    private static string FindRoot()
    {
        for (var item = new DirectoryInfo(Directory.GetCurrentDirectory()); item != null; item = item.Parent)
            if (File.Exists(Path.Combine(item.FullName, "Tools/Naming/NodeRewrite.csproj"))) return item.FullName;
        throw new InvalidOperationException("Run the fixture test from this workspace.");
    }

    private static void Has(string actual, string expected) => Check(actual.Contains(expected, StringComparison.Ordinal), "Missing expected fixture behavior: " + expected);
    private static void Check(bool pass, string note) { if (!pass) throw new InvalidOperationException(note); }
}
