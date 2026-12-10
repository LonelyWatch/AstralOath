using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AstralOath.Client.CharacterLab;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Shared.Battle;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static partial class HeroUiAuthor
    {
        internal const string Res = "Assets/Game/Modules/CharacterPresentation/Res/";
        internal const string Characters = Res + "Characters/";
        internal const string IndexPath = Res + "Ui/Index.json";
        private const string Hud = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/";
        private const string Cards = "Assets/Game/Modules/Arena/Res/Textures/Draft/Heroes/";
        [Serializable] internal sealed class Index { public int schema = 1; public Hero[] heroes; }
        [Serializable] internal sealed class Hero
        {
            public string id, thumbnailGroupAddress, detailAddress, wideAddress, cardAddress, portraitAddress, modelAddress;
            public Skill[] skills;
        }
        [Serializable] internal sealed class Skill { public string id, variant, address; }
        [Serializable] private sealed class RawManifest { public RawAsset[] entries; }
        [Serializable] private sealed class RawAsset { public string address, path; }

        [MenuItem("Tools/角色资源/同步角色界面美术")]
        public static void Generate()
        {
            var catalog = Json<BattleCatalogData>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var roster = Json<CharacterLabCatalog>("Assets/Game/Modules/CharacterLab/Configs/Catalog.json")
                .characters.ToDictionary(entry => entry.id, StringComparer.Ordinal);
            var sources = Json<RawManifest>("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json")
                .entries.ToDictionary(e => e.address, e => e.path, StringComparer.Ordinal);
            var skills = catalog.skills.ToLookup(s => s.heroId, StringComparer.Ordinal);
            var ids = new HashSet<string>(catalog.heroes.Select(h=>h.id),StringComparer.Ordinal);
            var owners = catalog.skills.Where(s=>ids.Contains(s.heroId))
                .SelectMany(s=>new[] {s.iconAsset,s.speedUpIconAsset,s.alternateIconAsset}
                    .Where(p=>!string.IsNullOrEmpty(p)).Select(p=>(path:p,id:s.heroId)))
                .ToLookup(s=>s.path, s=>s.id, StringComparer.Ordinal);
            var thumbs = new SortedDictionary<int, List<CharacterThumbGroup.Entry>>();
            var result = new List<Hero>();
            foreach (var row in catalog.heroes.OrderBy(h => h.id, StringComparer.Ordinal))
            {
                string id = row.id;
                int bucket = Bucket(id);
                string groupName = "g" + bucket.ToString("D4", CultureInfo.InvariantCulture);
                string root = Characters + id.ToUpperInvariant() + "/Ui/";
                var thumb = Owned(Hud + "Faces/" + id + "_s.png", root + "List");
                if (!thumbs.TryGetValue(bucket, out var members))
                    thumbs.Add(bucket, members = new List<CharacterThumbGroup.Entry>());
                members.Add(new CharacterThumbGroup.Entry { id = id, sprite = thumb });
                string card = Address(Owned(Cards + id + "_l.png",root + "Card"));
                var detail = NameAssetDb.LoadAssetAtPath<Sprite>(Cards + id + "_fu.png");
                if (detail) CheckFolder(detail,root + "Detail");
                var variants = new List<Skill>();
                var exclusive = new HashSet<string>(StringComparer.Ordinal);
                foreach (var skill in skills[id].OrderBy(s => s.id, StringComparer.Ordinal))
                {
                    void Add(string variant, string logical)
                    {
                        if (string.IsNullOrEmpty(logical)) return;
                        bool shared = owners[logical].Any(owner=>owner != id);
                        var sprite = Owned(logical,shared ? Hud + "Skills" : root + "Skills");
                        string spriteAddress = Address(sprite);
                        if (!shared) exclusive.Add(spriteAddress);
                        variants.Add(new Skill { id = skill.id, variant = variant, address = spriteAddress });
                    }
                    Add("normal", skill.iconAsset);
                    Add("speedUp", skill.speedUpIconAsset);
                    Add("alternate", skill.alternateIconAsset);
                }

                var record = roster[id];
                Skeleton(root + "Portrait.asset", record.portraitSkeletonAddress, sources);
                Skeleton(root + "Model.asset", record.battleSkeletonAddress, sources);
                result.Add(new Hero {
                    id = id, thumbnailGroupAddress = "character/ui/thumbs/" + groupName, cardAddress = card,
                    detailAddress = detail ? Address(detail) : card, wideAddress = Address(Owned(Hud + "Faces/" + id + "_su.png",root + "Wide")),
                    portraitAddress = "character/ui/skeleton/" + id + "/portrait", modelAddress = "character/ui/skeleton/" + id + "/model",
                    skills = variants.ToArray()
                });
                var skillFolder = root + "Skills";
                var folderSkills = AssetDatabase.IsValidFolder(skillFolder) ? AssetDatabase.FindAssets("t:Sprite", new[] {skillFolder}) : Array.Empty<string>();
                if (!exclusive.SetEquals(folderSkills.Select(guid=>"character/ui/sprite/" + guid)))
                    throw new InvalidDataException("Unexpected exclusive skill inputs: " + skillFolder);
                if (exclusive.Count >= 2)
                    Atlas(root + "Atlas/Skills.spriteatlasv2", new[] {skillFolder});
            }
            foreach (var pair in thumbs)
            {
                var rows = pair.Value.ToArray();
                string bucket = pair.Key.ToString("D4", CultureInfo.InvariantCulture);
                var group = Asset<CharacterThumbGroup>(Res + "Ui/Thumbs/G" + bucket + ".asset");
                group.heroes = rows;
                Save(group);
                Atlas(Res + "Ui/Atlas/Thumbs/B" + bucket + ".spriteatlasv2",
                    rows.Select(r => Parent(AssetDatabase.GetAssetPath(r.sprite))).ToArray());
            }
            string json = JsonUtility.ToJson(new Index { heroes = result.ToArray() }, true) + "\n";
            CharacterArtIndex.Parse(json);
            if (!File.Exists(IndexPath) || File.ReadAllText(IndexPath) != json)
            {
                File.WriteAllText(IndexPath, json, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(IndexPath, ImportAssetOptions.ForceSynchronousImport);
            }
            ArenaUiBuilder.SyncHomeHeroes();
            ArenaUiBuilder.SyncDraftHeroes();
            HeroUiCollect.Synchronize();
        }

        internal static int Bucket(string id)
        {
            if (id == null || id.Length != 5 || id[0] != 'c' || !int.TryParse(id.Substring(1),
                NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1)
                throw new InvalidDataException("Invalid hero ID: " + id);
            return (number - 1) / 32;
        }

        private static T Json<T>(string path) => JsonUtility.FromJson<T>(File.ReadAllText(path));
        internal static Index ReadIndex() => Json<Index>(IndexPath);
        private static T Required<T>(string path) where T : UnityEngine.Object =>
            NameAssetDb.LoadAssetAtPath<T>(path) ?? throw new InvalidDataException("Missing " + typeof(T).Name + ": " + path);
        private static Sprite Owned(string logical,string folder)
        {
            var sprite = Required<Sprite>(logical);
            CheckFolder(sprite,folder);
            return sprite;
        }
        private static void CheckFolder(Sprite sprite,string folder)
        {
            string path = AssetDatabase.GetAssetPath(sprite);
            if (!Same(Parent(path),folder)) throw new InvalidDataException("Expected sprite in " + folder + ": " + path);
        }
        private static string Address(Sprite sprite) => "character/ui/sprite/" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sprite));

        private static T Asset<T>(string path) where T : ScriptableObject
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (value) return value;
            if (File.Exists(path)) throw new InvalidDataException("Wrong asset type at " + path);
            Folder(Parent(path));
            value = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(value,path);
            return value;
        }
        private static void Save(ScriptableObject asset)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
        private static void Skeleton(string path, string address, IReadOnlyDictionary<string,string> raw)
        {
            var source = JsonUtility.FromJson<SkeletonDescriptor>(Required<TextAsset>(raw[address]).text);
            if (source.pages == null || source.pages.Length == 0 || source.pages.Select(p=>p.name).Distinct().Count() != source.pages.Length)
                throw new InvalidDataException("Missing or duplicate atlas pages at " + address);
            var art = Asset<CharacterSkeletonArt>(path);
            art.skeleton = Required<TextAsset>(raw[source.jsonAddress]);
            art.atlas = Required<TextAsset>(raw[source.atlasAddress]);
            art.pageNames = source.pages.Select(p=>p.name).ToArray();
            art.pages = source.pages.Select(p=>Required<Texture2D>(raw[p.address])).ToArray();
            art.premultipliedAlpha = source.premultipliedAlpha;
            art.scale = source.scale;
            Save(art);
        }
        private static void Atlas(string path,string[] folders)
        {
            Folder(Parent(path));
            CommonAtlases.SetFolders(path, folders.Select(f => AssetDatabase.GUIDToAssetPath(AssetDatabase.AssetPathToGUID(f)))
                .OrderBy(f=>f,StringComparer.Ordinal).ToArray());
        }
    }
}
