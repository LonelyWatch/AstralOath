using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Entry = AstralOath.Client.Home.GearCardArt.Entry;

namespace AstralOath.Editor
{
    // The source registry is the authoring file. Only the compiled Sprite references reach the player.
    [ScriptedImporter(4, "gearart")]
    public sealed class GearCardImporter : ScriptedImporter
    {
        public const string Folder = "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/";
        public const string PathName = Folder + "GearCards.gearart";
        public const string AtlasPath = "Assets/Game/Modules/Home/Res/Atlas/Equipment.spriteatlasv2";
        private const string RootHint = ".artifacts/GearCards/SourceRoot.txt";
        private static readonly string[] Slots = { "weapon", "helmet", "armor", "boots", "necklace", "ring" };

        public override void OnImportAsset(AssetImportContext context)
        {
            var json = File.ReadAllText(context.assetPath);
            var table = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if ((int)table["schema"] != 1 || (string)table["source"] != "SevenEpicRaw/item")
                throw new InvalidDataException("Unexpected equipment card schema or image origin.");
            var sources = (JObject)table["sources"];
            var setSources = (JObject)table["setSources"];
            var setIcons = (JObject)table["setIcons"];
            var cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            string root = Environment.GetEnvironmentVariable("ASTRAL_SOURCE_ROOT");
            if (string.IsNullOrWhiteSpace(root) && File.Exists(RootHint)) root = File.ReadAllText(RootHint).Trim();
            Sprite ReadIcon(string key, bool badge, bool tool = false)
            {
                if (string.IsNullOrEmpty(key) || !Regex.IsMatch(key, @"^[a-zA-Z0-9_]+\z"))
                    throw new InvalidDataException("Invalid equipment sprite name: " + key);
                if (cache.TryGetValue(key, out var icon)) return icon;
                if ((tool ? (JObject)table["tools"] : badge ? setSources : sources).TryGetValue(key, out var hash))
                {
                    string file = SourceOrigins.Resolve((tool ? "SevenEpicRaw/img" : (string)table["source"]) + "/" + key + ".png", root);
                    byte[] data = File.ReadAllBytes(file);
                    using var digest = SHA256.Create();
                    if (!string.Equals(BitConverter.ToString(digest.ComputeHash(data)).Replace("-", ""),
                        (string)hash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Equipment sprite hash mismatch: " + key);
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = key + "Texture", wrapMode = TextureWrapMode.Clamp };
                    if (!texture.LoadImage(data, true) || (tool ? texture.width != 64 || texture.height != 64
                            : badge ? texture.height != 44 || texture.width < 43 || texture.width > 44
                            : texture.width != 84 || texture.height != 84))
                        throw new InvalidDataException("Unexpected equipment sprite dimensions: " + key);
                    icon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                    icon.name = key;
                    context.AddObjectToAsset("Texture/" + key, texture);
                    context.AddObjectToAsset("Sprite/" + key, icon);
                }
                else
                {
                    // Project-owned art, including individually authored rewards, stays in the existing V2 folder.
                    string path = (badge ? "Assets/Game/Common/Res/Textures/Formation/Controls/" : Folder) + key + ".png";
                    context.DependsOnArtifact(path);
                    icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (!icon) throw new InvalidDataException("Missing equipment Sprite: " + path);
                }
                cache.Add(key, icon);
                return icon;
            }

            var catalog = ScriptableObject.CreateInstance<GearCardArt>();
            catalog.name = "GearCards";
            catalog.SetEntries(Compile(table, key => ReadIcon(key, false)));
            var badges = EquipmentSets.Ids.Select(id => new GearCardArt.Badge
                { setId = id, sprite = ReadIcon((string)setIcons[id], true) }).ToArray();
            if (setIcons.Count != badges.Length || badges.Select(item => item.sprite).Distinct().Count() != badges.Length)
                throw new InvalidDataException("Each equipment set must have a distinct badge.");
            catalog.SetBadges(badges);
            ReadIcon("icon_alarm_equipguide", false, true);
            foreach (var pair in sources.Properties().Concat(setSources.Properties()))
                if (!cache.ContainsKey(pair.Name)) throw new InvalidDataException("Unused equipment source: " + pair.Name);
            context.AddObjectToAsset("GearCards", catalog);
            context.SetMainObject(catalog);
        }

        public static Entry[] Compile(JObject table, Func<string, Sprite> resolve)
        {
            var rows = new Dictionary<(int, string, string, string), Entry>();
            var grades = table["grades"].ToObject<string[]>();
            var sets = table["sets"].ToObject<string[]>();
            if (!EquipmentSets.Ids.SequenceEqual(sets) || grades.Length == 0)
                throw new InvalidDataException("Equipment sets must match the battle catalog.");
            string TextId(JToken value)
            {
                if (value?.Type != JTokenType.String || !Regex.IsMatch((string)value, @"^[a-zA-Z0-9_-]{1,64}\z"))
                    throw new InvalidDataException("Invalid equipment text ID: " + value);
                return (string)value;
            }
            Entry Row(int level, string set, string slot, string grade, string icon, string textId)
            {
                if (!sets.Contains(set) || !grades.Contains(grade) || !Slots.Contains(slot) || level < 1 || level > 255)
                    throw new InvalidDataException($"Invalid equipment key {level}/{set}/{slot}/{grade}");
                return new Entry { level = level, setId = set, slot = slot, grade = grade, sprite = resolve(icon), textId = textId };
            }
            foreach (var group in table["groups"])
            {
                var slots = (JObject)group["slots"];
                if (slots.Count != Slots.Length || Slots.Any(slot => slots[slot] == null))
                    throw new InvalidDataException("Each equipment group must specify six slots.");
                if (group["texts"] is not JObject texts || texts.Count != Slots.Length)
                    throw new InvalidDataException("Each equipment group needs six name/description IDs.");
                var textIds = Slots.ToDictionary(slot => slot, slot => TextId(texts[slot]));
                var members = group["sets"]?.ToObject<string[]>() ?? sets;
                if (members.Length == 0) throw new InvalidDataException("Empty equipment group.");
                foreach (int level in group["levels"].Values<int>())
                foreach (string set in members)
                foreach (string slot in Slots)
                foreach (string grade in grades)
                    rows.Add((level, set, slot, grade), Row(level, set, slot, grade, (string)slots[slot], textIds[slot]));
            }
            if (rows.Count == 0 || rows.Count != rows.Keys.Select(key => key.Item1).Distinct().Count() * sets.Length * Slots.Length * grades.Length)
                throw new InvalidDataException("Each registered drop level must cover every equipment set.");
            // Art and localized copy can change independently for an existing combination.
            // A new named template (e.g. level 88) may supply its own pair of keys.
            (int, string, string, string) Key(JToken rule) =>
                ((int)rule["level"], (string)rule["setId"], (string)rule["slot"], (string)rule["grade"]);
            var replaced = new HashSet<(int, string, string, string)>();
            foreach (var rule in table["overrides"])
            {
                var key = Key(rule);
                if (!rows.TryGetValue(key, out var item) || !replaced.Add(key))
                    throw new InvalidDataException("Unknown or duplicate equipment override " + key);
                if (rule["icon"] == null && rule["textId"] == null)
                    throw new InvalidDataException("Empty equipment override " + key);
                if (rule["icon"] != null) item.sprite = resolve((string)rule["icon"]);
                if (rule["textId"] != null) item.textId = TextId(rule["textId"]);
                rows[key] = item;
            }
            var result = rows.Values.ToList();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in table["templates"])
            {
                var (level, set, slot, grade) = Key(rule);
                rows.TryGetValue((level, set, slot, grade), out var ordinary);
                var item = Row(level, set, slot, grade, (string)rule["icon"],
                    rule["textId"] != null ? TextId(rule["textId"]) : ordinary.textId);
                item.templateId = (string)rule["templateId"];
                if (string.IsNullOrWhiteSpace(item.templateId) || !Regex.IsMatch(item.templateId, @"^[a-zA-Z0-9_-]{1,48}\z") ||
                    !ids.Add(item.templateId)) throw new InvalidDataException("Invalid or duplicate equipment template " + item.templateId);
                result.Add(item);
            }
            return result.ToArray();
        }

        [MenuItem("AstralOath/Inventory/Refresh equipment art")]
        public static void Refresh()
        {
            AssetDatabase.ImportAsset(PathName, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var cards = AssetDatabase.LoadAssetAtPath<GearCardArt>(PathName);
            var home = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            if (!cards || !home) throw new InvalidDataException("Could not load equipment or home art.");
            if (home.gearCards == cards) return;
            home.gearCards = cards;
            EditorUtility.SetDirty(home);
            AssetDatabase.SaveAssetIfDirty(home);
        }
    }

    internal sealed class GearAtlasRefresh : AssetPostprocessor
    {
        // V2 can scan the folder before a new registry has emitted its Sprite sub-assets.
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (Array.IndexOf(imported, GearCardImporter.PathName) < 0) return;
            AssetDatabase.ImportAsset(GearCardImporter.AtlasPath, ImportAssetOptions.ForceUpdate);
        }
    }
}
