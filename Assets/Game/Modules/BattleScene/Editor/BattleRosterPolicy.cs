using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene.Editor
{
    // Source data only. No AssetDatabase, scene/output reads, writes, or Unity object loading.
    public static class BattleRosterPolicy
    {
        internal const string Module = "Assets/Game/Modules/BattleScene";
        internal const string Manifest = "Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json";
        internal const string Lab = "Assets/Game/Modules/CharacterLab/Configs/Catalog.json";
        internal const string Catalog = Module + "/Configs/BattleCatalog.json";
        internal const string Feedback = Module + "/Res/Effects/ActionFeedback/";
        internal const string Packs = Module + "/Res/Roster";
        internal const string Index = Module + "/Configs/BattleRoster.json";
        private const string Hud = Module + "/Res/Textures/Hud/";
        private const string BlackShader = "Assets/Game/Modules/CharacterLab/Resources/CharacterCutinBlack.shader";

        internal sealed class Row
        {
            internal string Source, Document, Atlas, Texture, Shader;
            internal string[] PageNames = Array.Empty<string>(), Pages = Array.Empty<string>();
            // Fresh BattleSkillPresentationAsset / SerializedProperty values. Never inherit a
            // previous array slot's unrelated skeleton settings for document/texture/cutin rows.
            internal bool Pma;
            internal float Scale;
        }

        internal static Dictionary<string, string> AddressMap(Func<string, string> read) =>
            Paths(JObject.Parse(read(Manifest))["entries"]);

        private static Dictionary<string, string> Paths(IEnumerable<JToken> entries) =>
            entries.ToDictionary(row => (string)row["address"], row => (string)row["path"], StringComparer.Ordinal);

        // Status gain CFX run outside the authored stage graphs. Resolve their transitive
        // dependencies by manifest address, regardless of which hero originally imported them.
        private static IEnumerable<JToken> StatusAssets(IEnumerable<string> roots, IReadOnlyDictionary<string, JToken> entries)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(roots);
            while (pending.Count != 0)
            {
                string address = pending.Pop();
                if (!seen.Add(address)) continue;
                if (!entries.TryGetValue(address, out var entry))
                    throw new InvalidDataException("Missing battle status asset: " + address);
                yield return entry;
                foreach (var dependency in entry["dependencies"]) pending.Push((string)dependency);
            }
        }

        internal static Row Skeleton(string address, string source, IReadOnlyDictionary<string, string> paths, Func<string, string> read)
        {
            var descriptor = JObject.Parse(read(paths[address]));
            return new Row
            {
                Source = source, Document = paths[(string)descriptor["jsonAddress"]],
                Atlas = string.IsNullOrWhiteSpace((string)descriptor["atlasAddress"]) ? null : paths[(string)descriptor["atlasAddress"]],
                PageNames = descriptor["pages"].Select(page => (string)page["name"]).ToArray(),
                Pages = descriptor["pages"].Select(page => paths[(string)page["address"]]).ToArray(),
                Pma = (bool)descriptor["premultipliedAlpha"], Scale = (float)descriptor["scale"]
            };
        }

        internal static Row[] Assets(IEnumerable<JObject> graphs, IReadOnlyDictionary<string, string> paths,
            Func<string, string> read, IEnumerable<JToken> statusAssets = null) =>
            graphs.SelectMany(graph => graph["assets"]).Concat(statusAssets ?? Enumerable.Empty<JToken>()).Where(IsBattleAsset)
                .GroupBy(row => (string)row["source"], StringComparer.Ordinal).Select(group => group.First())
                .OrderBy(row => (string)row["source"], StringComparer.Ordinal).Select(item =>
                {
                    string source = (string)item["source"], address = (string)item["address"], type = (string)item["type"];
                    if (type == "skeleton") return Skeleton(address, source, paths, read);
                    var row = new Row { Source = source };
                    if (type == "texture") row.Texture = paths[address];
                    else row.Document = paths[address];
                    if (type == "cutin")
                    {
                        row.Pages = JObject.Parse(read(paths[address]))["frames"].Select(frame => paths[(string)frame["address"]]).ToArray();
                        row.Shader = BlackShader;
                    }
                    return row;
                }).ToArray();

        internal static Row[] FeedbackRows(Func<string, string> read) =>
            JObject.Parse(read(Feedback + "Source.json"))["files"].Where(row => !((string)row["source"]).EndsWith(".atlas", StringComparison.Ordinal))
                .Select(item =>
                {
                    const string prefix = "SevenEpicRaw/";
                    string identity = (string)item["source"];
                    if (identity == null || !identity.StartsWith(prefix, StringComparison.Ordinal))
                        throw new InvalidDataException("Feedback source must belong to SevenEpicRaw.");
                    string source = string.Join("/", identity.Substring(prefix.Length).Split('/').Select(part =>
                    {
                        string decoded = Uri.UnescapeDataString(part);
                        if (decoded.Length == 0 || decoded is "." or ".." ||
                            decoded.Any(value => value < 32 || "/\\:".IndexOf(value) >= 0) || Uri.EscapeDataString(decoded) != part)
                            throw new InvalidDataException("Feedback source has an unsafe source segment.");
                        return decoded;
                    }));
                    string suffix = Path.GetExtension(source);
                    string path = Feedback + (string)item["asset"];
                    // Explicit original BattleActionFeedbackAssets.Load/AppendTo policy.
                    var row = new Row { Source = source, Pma = true, Scale = .01f };
                    if (suffix == ".scsp")
                    {
                        row.Document = path; row.Atlas = Feedback + (string)item["dependencies"][0];
                        row.PageNames = item["pages"].Select(page => (string)page["pageName"]).ToArray();
                        row.Pages = item["pages"].Select(page => Feedback + (string)page["asset"]).ToArray();
                    }
                    else if (suffix == ".cfx" || suffix == ".particle") row.Document = path;
                    else row.Texture = path;
                    return row;
                }).OrderBy(row => row.Source, StringComparer.Ordinal).ToArray();

        internal static Row[] CinematicRows() => Enumerable.Range(1, 3).Select(index => new Row
        {
            Source = "effect/bg_hatch_" + index + ".png",
            Texture = Module + "/Res/Effects/Cinematic/bg_hatch_" + index + ".png"
        }).ToArray();

        internal static string[] HeroSprites(JObject battle, string id) => battle["skills"].Where(row => (string)row["heroId"] == id)
            .SelectMany(row => new[] { (string)row["iconAsset"], (string)row["speedUpIconAsset"], (string)row["alternateIconAsset"] })
            .Where(value => !string.IsNullOrEmpty(value)).Select(value => Hud + "Skills/" + Path.GetFileName(value))
            .Concat(new[] { Hud + "Faces/" + id + "_su.png", Hud + "Faces/" + id + "_s.png" }).Distinct(StringComparer.Ordinal).ToArray();

        internal static string[] SpritePaths(JObject battle, Func<string, string, string[]> files)
        {
            var roles = battle["heroes"].Select(row => (string)row["heroClass"]).Distinct(StringComparer.Ordinal)
                .Select(role => "cm_icon_role_" + (role == "soul_weaver" ? "manauser" : role == "thief" ? "assassin" : role));
            var elements = battle["heroes"].Select(row => "cm_icon_prom" + (string)row["element"]).Distinct(StringComparer.Ordinal);
            return roles.Concat(elements).Concat(new[] { "fire", "ice", "wind", "light", "dark" }.Select(element => "game_hud_bar_" + element))
                .Concat(new[] { "_hero_s_bg_ally", "_hero_s_bg_enemy", "_hero_s_frame_ally", "_hero_s_frame_enemy", "cm_hero_circool1", "game_hud_arrow", "game_hud_target1", "game_hud_target2", "game_hud_soul_dot", "Faces/pet_slime1_n_grade1_1_s" })
                .Select(name => Hud + name + ".png")
                .Append(Module + "/Res/Effects/TurnEntry/focus.png")
                .Concat(files(Hud + "Readiness", "*.png")).Concat(files(Hud + "Skills", "pa_*.png"))
                .Concat(new[] { "_frame_passive", "cm_cool_skill", "cm_cool_skill_passive" }.Select(name => Hud + "Skills/" + name + ".png"))
                .Concat(new[] { "game_eff_dmg_hits", "ef_blood03" }.Select(name => Hud + "Damage/" + name + ".png"))
                .Concat(battle["heroes"].SelectMany(row => HeroSprites(battle, (string)row["id"])))
                .Select(path => path.Replace('\\', '/')).Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        }

        public static IReadOnlyDictionary<string, string> BuildPlan(Func<string, string> readText,
            Func<string, string> assetGuid, Func<string, string, string[]> files)
        {
            if (readText == null || assetGuid == null || files == null) throw new ArgumentNullException("Source readers are required.");
            var cache = new Dictionary<string, string>(StringComparer.Ordinal);
            string Read(string path)
            {
                if (!cache.TryGetValue(path, out string text)) cache.Add(path, text = readText(path));
                return text;
            }
            var entries = JObject.Parse(Read(Manifest))["entries"].ToDictionary(row => (string)row["address"], StringComparer.Ordinal);
            var paths = Paths(entries.Values);
            var characters = JObject.Parse(Read(Lab))["characters"].ToDictionary(row => (string)row["id"], StringComparer.Ordinal);
            var battle = JObject.Parse(Read(Catalog));
            var statusEffects = battle["effects"].Where(row => (string)row["operation"] == "apply_status")
                .Select(row => (Skill: (string)row["skillId"], Source: ((string)row["status"]) switch
                {
                    "Curse" => "stse_bleed",
                    "HitChanceUp" => "stse_accuracy_up",
                    "Fear" => "stse_fear",
                    "RedirectedProvoke" => "taunt_angry",
                    "Seal" => "stse_dizzy",
                    _ => null
                }))
                .Where(row => row.Source != null)
                .ToLookup(row => row.Skill, row => "characterlab/source/effect/" + row.Source + ".cfx", StringComparer.Ordinal);
            var statusRoots = battle["skills"].SelectMany(row => statusEffects[(string)row["id"]],
                    (row, source) => (Hero: (string)row["heroId"], Source: source))
                .ToLookup(item => item.Hero, item => item.Source, StringComparer.Ordinal);
            var feedback = FeedbackRows(Read);
            var commonNames = feedback.Select(row => row.Source).ToHashSet(StringComparer.Ordinal);
            var documents = new Dictionary<string, string>(StringComparer.Ordinal);
            var index = new JArray();
            var heroSprites = new HashSet<string>(StringComparer.Ordinal);
            string script = RequiredGuid(Module + "/Scripts/BattleHeroAssets.cs");
            foreach (var hero in battle["heroes"].OrderBy(row => (string)row["id"], StringComparer.Ordinal))
            {
                string id = (string)hero["id"], name = char.ToUpperInvariant(id[0]) + id.Substring(1);
                var character = characters[id];
                var output = Header(name, id, script);
                string label = id == "c1001" ? "Ras" : id == "c1062" ? "Angelica" : id == "c1005" ? "Mercedes" : (string)character["name"];
                output.AppendLine("  label: " + Scalar(label)); output.AppendLine("  skin: " + Scalar((string)character["battleSkin"]));
                RenderRow(output, "  model:", Skeleton((string)character["battleSkeletonAddress"], (string)character["battleSkeletonAddress"], paths, Read), Ref);
                var forms = (character["statusForms"] ?? new JArray()).ToArray();
                output.AppendLine(forms.Length == 0 ? "  forms: []" : "  forms:");
                foreach (var form in forms)
                {
                    string model = (string)form["modelAddress"];
                    output.AppendLine("  - status: " + Scalar((string)form["status"])); output.AppendLine("    skin: " + Scalar((string)form["skin"]));
                    Refs(output, "    graphs", character["skills"].Where(row => (string)row["modelAddress"] == model).Select(row => Scalar((string)row["id"])));
                    RenderRow(output, "    skeleton:", Skeleton(model, model, paths, Read), Ref);
                }
                var graphAddresses = character["skills"].Select(row => (string)row["graphAddress"]).Distinct(StringComparer.Ordinal).ToArray();
                var graphs = graphAddresses.Select(address => JObject.Parse(Read(paths[address]))).ToArray();
                var graphIds = graphs.Select(graph => (string)graph["id"]).ToHashSet(StringComparer.Ordinal);
                foreach (var skill in battle["skills"].Where(row => (string)row["heroId"] == id))
                    foreach (string field in new[] { "presentationId", "speedUpPresentationId", "burnPresentationId", "counterPresentationId", "alternatePresentationId" })
                    {
                        if (field == "presentationId" && (string)skill["target"] == "passive") continue;
                        string presentation = (string)skill[field];
                        if (!string.IsNullOrWhiteSpace(presentation) && !graphIds.Contains(presentation)) throw new InvalidOperationException("Missing hero presentation graph: " + id + "/" + presentation);
                    }
                Refs(output, "  graphs", graphAddresses.Select(address => Ref(paths[address], 4900000)));
                var assets = Assets(graphs, paths, Read, StatusAssets(statusRoots[id], entries))
                    .Where(row => !commonNames.Contains(row.Source)).ToArray();
                output.AppendLine(assets.Length == 0 ? "  skillAssets: []" : "  skillAssets:");
                foreach (var row in assets) RenderRow(output, "  -", row, Ref);
                var sprites = HeroSprites(battle, id).Select(path => Ref(path, 21300000)).Distinct(StringComparer.Ordinal).ToArray();
                Refs(output, "  sprites", sprites); heroSprites.UnionWith(sprites);
                string path = Packs + "/" + name + ".asset";
                documents.Add(path, output.ToString());
                index.Add(new JObject { ["id"] = id, ["address"] = "battle/roster/" + id, ["path"] = path });
            }
            var shared = Header("Shared", "shared", script);
            shared.AppendLine("  label: Shared\n  skin: default");
            RenderRow(shared, "  model:", new Row { Pma = true, Scale = .01f }, Ref);
            shared.AppendLine("  forms: []\n  graphs: []\n  skillAssets:");
            // Dispel and cleanse can occur without the hero that first supplied this
            // effect. Reuse its registered documents and textures, including identical
            // orb references in existing packs. Keep the shared flash texture canonical.
            var removal = StatusAssets(new[] { "characterlab/source/effect/stse_del_buff.cfx" }, entries);
            var removalRows = Assets(Array.Empty<JObject>(), paths, Read, removal)
                .Where(row => !commonNames.Contains(row.Source));
            foreach (var row in feedback.Concat(removalRows).Concat(CinematicRows())) RenderRow(shared, "  -", row, Ref);
            Refs(shared, "  sprites", SpritePaths(battle, files).Select(path => Ref(path, 21300000))
                .Distinct(StringComparer.Ordinal).Except(heroSprites).OrderBy(value => value, StringComparer.Ordinal));
            string sharedPath = Packs + "/Shared.asset";
            documents.Add(sharedPath, shared.ToString());
            documents.Add(Index, new JObject { ["schemaVersion"] = 1, ["sharedAddress"] = "battle/roster/shared", ["sharedPath"] = sharedPath, ["heroes"] = index }.ToString(Formatting.Indented) + "\n");
            return documents;

            string RequiredGuid(string path)
            {
                string value = assetGuid(path.Replace('\\', '/'));
                return !string.IsNullOrEmpty(value) ? value : throw new InvalidOperationException("Missing roster source GUID: " + path);
            }
            string Ref(string path, long id) => string.IsNullOrEmpty(path) ? "{fileID: 0}" : "{fileID: " + id + ", guid: " + RequiredGuid(path) + ", type: 3}";
        }

        private static string Scalar(string value) => value == null ? "" : Regex.IsMatch(value, @"^[A-Za-z0-9_./-]*$") ? value : JsonConvert.SerializeObject(value);
        private static StringBuilder Header(string name, string id, string script) => new StringBuilder("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 0}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: " + script + ", type: 3}\n  m_Name: " + name + "\n  m_EditorClassIdentifier:\n  heroId: " + id + "\n");
        private static void RenderRow(StringBuilder output, string prefix, Row row, Func<string, long, string> reference)
        {
            string indent = new string(' ', prefix.EndsWith(":", StringComparison.Ordinal) ? prefix.Length - prefix.TrimStart().Length + 2 : prefix.Length + 1);
            if (prefix.EndsWith(":", StringComparison.Ordinal)) { output.AppendLine(prefix); output.AppendLine(indent + "source: " + Scalar(row.Source)); }
            else output.AppendLine(prefix + " source: " + Scalar(row.Source));
            output.AppendLine(indent + "document: " + reference(row.Document, 4900000)); output.AppendLine(indent + "atlas: " + reference(row.Atlas, 4900000));
            Refs(output, indent + "pageNames", row.PageNames.Select(Scalar)); Refs(output, indent + "pages", row.Pages.Select(path => reference(path, 2800000)));
            output.AppendLine(indent + "texture: " + reference(row.Texture, 2800000)); output.AppendLine(indent + "blackCurtainShader: " + reference(row.Shader, 4800000));
            output.AppendLine(indent + "premultipliedAlpha: " + (row.Pma ? "1" : "0")); output.AppendLine(indent + "scale: " + row.Scale.ToString("R", CultureInfo.InvariantCulture));
        }
        private static void Refs(StringBuilder output, string field, IEnumerable<string> values)
        {
            string[] rows = values.ToArray(); output.AppendLine(field + (rows.Length == 0 ? ": []" : ":"));
            string indent = new string(' ', field.Length - field.TrimStart().Length);
            foreach (string row in rows) output.AppendLine(indent + "- " + row);
        }
        private static bool IsBattleAsset(JToken row)
        {
            string source = (string)row["source"], type = (string)row["type"];
            return type == "effect" || type == "particle" || type == "timeline" || type == "cutin" ||
                (type == "skeleton" && new[] { "model/", "effect/", "camera/", "spani/" }.Any(prefix => source.StartsWith(prefix, StringComparison.Ordinal))) ||
                (type == "texture" && source.StartsWith("particle/", StringComparison.Ordinal));
        }
    }
}
