using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Entry = AstralOath.Client.Home.GearCardArt.Entry;

namespace AstralOath.Editor
{
    // The source registry is the authoring file. Only the compiled Sprite references reach the player.
    [ScriptedImporter(1, "gearart")]
    public sealed class GearCardImporter : ScriptedImporter
    {
        public const string Folder = "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/";
        public const string PathName = Folder + "GearCards.gearart";
        internal const string AtlasPath = "Assets/Game/Modules/Home/Res/Atlas/Equipment.spriteatlasv2";
        private const string RootHint = ".artifacts/GearCards/SourceRoot.txt";
        private static readonly string[] Slots = { "weapon", "helmet", "armor", "boots", "necklace", "ring" };

        public override void OnImportAsset(AssetImportContext context)
        {
            var json = File.ReadAllText(context.assetPath);
            var table = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if ((int)table["schema"] != 1 || (string)table["source"] != "SevenEpicRaw/item")
                throw new InvalidDataException("Unexpected equipment card schema or image origin.");
            var sources = (JObject)table["sources"];
            var cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            string root = Environment.GetEnvironmentVariable("ASTRAL_SOURCE_ROOT");
            if (string.IsNullOrWhiteSpace(root) && File.Exists(RootHint)) root = File.ReadAllText(RootHint).Trim();
            Sprite ReadIcon(string key)
            {
                if (string.IsNullOrEmpty(key) || !Regex.IsMatch(key, @"^[a-zA-Z0-9_]+\z"))
                    throw new InvalidDataException("Invalid equipment sprite name: " + key);
                if (cache.TryGetValue(key, out var icon)) return icon;
                if (sources.TryGetValue(key, out var hash))
                {
                    string file = SourceOrigins.Resolve((string)table["source"] + "/" + key + ".png", root);
                    byte[] data = File.ReadAllBytes(file);
                    using var digest = SHA256.Create();
                    if (!string.Equals(BitConverter.ToString(digest.ComputeHash(data)).Replace("-", ""),
                        (string)hash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Equipment sprite hash mismatch: " + key);
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = key + "Texture", wrapMode = TextureWrapMode.Clamp };
                    if (!texture.LoadImage(data, true) || texture.width != 84 || texture.height != 84)
                        throw new InvalidDataException("Expected the registered 84x84 equipment sprite: " + key);
                    icon = Sprite.Create(texture, new Rect(0, 0, 84, 84), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                    icon.name = key;
                    context.AddObjectToAsset("Texture/" + key, texture);
                    context.AddObjectToAsset("Sprite/" + key, icon);
                }
                else
                {
                    // Project-owned art, including individually authored rewards, stays in the existing V2 folder.
                    string path = Folder + key + ".png";
                    context.DependsOnArtifact(path);
                    icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (!icon) throw new InvalidDataException("Missing equipment Sprite: " + path);
                }
                cache.Add(key, icon);
                return icon;
            }

            var catalog = ScriptableObject.CreateInstance<GearCardArt>();
            catalog.name = "GearCards";
            catalog.SetEntries(Compile(table, ReadIcon));
            foreach (var pair in sources)
                if (!cache.ContainsKey(pair.Key)) throw new InvalidDataException("Unused equipment source: " + pair.Key);
            context.AddObjectToAsset("GearCards", catalog);
            context.SetMainObject(catalog);
        }

        public static Entry[] Compile(JObject table, Func<string, Sprite> resolve)
        {
            var rows = new Dictionary<(int, string, string, string), Entry>();
            var grades = table["grades"].ToObject<string[]>();
            var sets = table["sets"].ToObject<string[]>();
            if (sets.Length == 0 || grades.Length == 0) throw new InvalidDataException("Missing equipment sets or grades.");
            Entry Row(int level, string set, string slot, string grade, string icon)
            {
                if (!sets.Contains(set) || !grades.Contains(grade) || !Slots.Contains(slot) || level < 1 || level > 255)
                    throw new InvalidDataException($"Invalid equipment key {level}/{set}/{slot}/{grade}");
                return new Entry { level = level, setId = set, slot = slot, grade = grade, sprite = resolve(icon) };
            }
            foreach (var group in table["groups"])
            {
                var slots = (JObject)group["slots"];
                if (slots.Count != Slots.Length || Slots.Any(slot => slots[slot] == null))
                    throw new InvalidDataException("Each equipment group must specify six slots.");
                foreach (int level in group["levels"].Values<int>())
                foreach (string set in sets)
                foreach (string slot in Slots)
                foreach (string grade in grades)
                    rows.Add((level, set, slot, grade), Row(level, set, slot, grade, (string)slots[slot]));
            }
            Entry Parse(JToken rule) => Row((int)rule["level"], (string)rule["setId"], (string)rule["slot"],
                (string)rule["grade"], (string)rule["icon"]);
            var replaced = new HashSet<(int, string, string, string)>();
            foreach (var rule in table["overrides"])
            {
                var item = Parse(rule);
                var key = (item.level, item.setId, item.slot, item.grade);
                if (!rows.ContainsKey(key) || !replaced.Add(key))
                    throw new InvalidDataException("Unknown or duplicate equipment override " + key);
                rows[key] = item;
            }
            var result = rows.Values.ToList();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in table["templates"])
            {
                var item = Parse(rule);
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
