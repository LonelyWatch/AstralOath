using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Battle;

internal sealed class FrenzyCatalog
{
    private FrenzyCatalog(BattleFrenzyRules rules, JsonElement snapshot, string hash)
    {
        Rules = rules;
        Snapshot = snapshot;
        Hash = hash;
    }

    internal BattleFrenzyRules Rules { get; }
    internal JsonElement Snapshot { get; }
    internal string Hash { get; }

    internal static FrenzyCatalog ReadEmbedded()
    {
        using Stream stream = typeof(FrenzyCatalog).Assembly.GetManifestResourceStream("AstralOath.FrenzyCatalog")
            ?? throw new InvalidDataException("The frozen arena Frenzy profile is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    internal static FrenzyCatalog Parse(string json)
    {
        try
        {
            string canonical = json.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
            using JsonDocument document = JsonDocument.Parse(canonical);
            JsonElement root = document.RootElement;
            Require(root.GetProperty("schemaVersion").GetInt32() == 1, "Unsupported Frenzy profile schema.");
            Require(root.GetProperty("countPolicyId").GetString() == "completed-actor-opportunity-v1" &&
                root.GetProperty("mathPolicyId").GetString() == "final-panel-frenzy-v1", "Unsupported Frenzy execution policy.");
            JsonElement source = root.GetProperty("source");
            Require(!string.IsNullOrWhiteSpace(source.GetProperty("packageRevision").GetString()) &&
                !string.IsNullOrWhiteSpace(source.GetProperty("groupId").GetString()), "Missing Frenzy source identity.");
            string? sourceHash = source.GetProperty("tableSha256").GetString();
            Require(sourceHash is { Length: 64 } && sourceHash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
                "Invalid Frenzy source hash.");
            int[] sourceRows = source.GetProperty("rowIds").EnumerateArray().Select(row => row.GetInt32()).ToArray();
            BattleFrenzyStage[] stages = root.GetProperty("stages").EnumerateArray().Select(stage =>
                new BattleFrenzyStage(stage.GetProperty("stage").GetInt32(), stage.GetProperty("completedTurnThreshold").GetInt32(),
                    stage.GetProperty("attackBonusBp").GetInt32(), stage.GetProperty("effectivenessBonusBp").GetInt32(),
                    stage.GetProperty("maximumHealthReductionBp").GetInt32(), stage.GetProperty("healingReductionBp").GetInt32(),
                    stage.GetProperty("barrierReductionBp").GetInt32())).ToArray();
            Require(sourceRows.Length == stages.Length && sourceRows.All(row => row > 0) &&
                sourceRows.Distinct().Count() == sourceRows.Length, "Invalid Frenzy source row references.");
            var rules = new BattleFrenzyRules(root.GetProperty("id").GetString()!, stages);
            // Replay JSON removes authoring whitespace. Hash the same compact token stream, not file formatting.
            return new FrenzyCatalog(rules, root.Clone(), Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(root))));
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or OverflowException)
        {
            throw new InvalidDataException("The Frenzy profile is invalid.", error);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
