using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string EquipmentItemCardPath = Common + "Prefab/EquipmentItemCard.prefab";

        [MenuItem("Tools/游戏主页/生成通用装备卡")]
        public static void BuildEquipmentItemCard()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(EquipmentItemCardPath))
            {
                GenerateEquipmentCardLayout();
                return;
            }
            var numberFont = Load<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            var card = Root("EquipmentItemCard");
            PlaceHeroControl(card, .5f, .5f, 86, 111);
            var button = Button(card, Load<Sprite>(Common + "Textures/cm_item_slot.png"), Color.white);
            button.transition = Selectable.Transition.None;
            var selected = Picture(card, "Selected shell", Load<Sprite>(Common + "Textures/cm_item_slot_select.png"), 0, 0, 1, 1);
            selected.type = Image.Type.Sliced;
            selected.color = new Color32(49, 53, 58, 255);
            selected.enabled = false;
            var highlight = Picture(card, "Selection outline", Load<Sprite>(Common + "Textures/_select.png"),
                -.033f, -.025f, 1.066f, 1.05f);
            highlight.type = Image.Type.Sliced;
            highlight.pixelsPerUnitMultiplier = 1.25f;
            highlight.enabled = false;

            // A 96px grade sprite has a visible 84px plate. Keep the source 84px item inside it.
            var art = Area(card, "Square illustration", 0, 0, 1, 86f / 111f);
            var grade = Picture(art, "Quality", null, 0, 0, 1, 1, true);
            var icon = Picture(art, "Equipment", null, 6f/96, 6f/96, 84f/96, 84f/96, true);
            var set = Picture(art, "Equipment set", null, .628f, .578f, 44f/96, 44f/96, true);
            var wearer = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(CommonUiPrefabs.AvatarPath), art);
            var wearerRect = (RectTransform)wearer.transform;
            Place(wearerRect, -.055f, .55f, .50f, .50f);
            var avatar = wearer.GetComponent<BindingMap>();
            var rim = avatar.Require<Image>("frame");
            rim.sprite = CommonArt("_hero_s_frame_ally");
            wearer.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rim);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearerRect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearer);
            var level = EquipmentCardNumber(Area(art, "Item level", .14f, .094f, .55f, .223f),
                EquipmentLevelDigits(), 22,
                new Color32(255, 221, 128, 255), TextAlignmentOptions.MidlineLeft);
            level.fontStyle = FontStyles.Normal;
            level.overflowMode = TextOverflowModes.Overflow;

            var badgeInstance = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(BadgePrefabPath), art);
            var badgeRect = (RectTransform)badgeInstance.transform;
            Place(badgeRect, .67f, -.055f, .405f, .29f);
            badgeInstance.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(badgeRect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(badgeInstance);
            var badge = badgeInstance.GetComponent<BindingMap>();

            var footer = Area(card, "Main stat", .03f, .75f, .94f, .215f);
            var layout = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            layout.spacing = 4;
            var statIcon = Picture(footer, "Stat icon", null, 0, 0, 1, 1, true);
            var glyphSize = statIcon.gameObject.AddComponent<LayoutElement>();
            glyphSize.preferredWidth = glyphSize.preferredHeight = 26;
            var stat = EquipmentCardNumber(Area(footer, "Stat value", 0, 0, 1, 1), numberFont, 21,
                Color.white, TextAlignmentOptions.Center);
            Bind(card, ("select", button), ("art", art), ("icon", icon), ("gradeFrame", grade), ("setIcon", set),
                ("wearer", avatar), ("wearerIcon", avatar.Require<Image>("portrait")), ("statIcon", statIcon), ("stat", stat), ("level", level),
                ("badge", badge), ("enhancement", badge.Require<GameText>("label")),
                ("selectedPlate", selected), ("highlight", highlight));
            card.gameObject.AddComponent<EquipmentCardLayout>().Configure(card.GetComponent<BindingMap>(),false,false);
            Save(card.gameObject, EquipmentItemCardPath);
            UIViewRegistry.ValidatePrefab<EquipmentItemCard>(Load<GameObject>(EquipmentItemCardPath));
        }

        public static void RefreshEquipmentDigits() => EquipmentLevelDigits();

        private static TMP_FontAsset EquipmentLevelDigits()
        {
            const string path = Common + "Fonts/EquipmentItemLevelDigits.asset";
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (!font)
            {
                font = TMP_FontAsset.CreateFontAsset(Load<Font>(Common + "Fonts/EpicSeven.ttf"),
                    64, 8, GlyphRenderMode.SDFAA, 256, 256, AtlasPopulationMode.Dynamic, false);
                if (!font || !font.TryAddCharacters("0123456789_"))
                    throw new System.IO.InvalidDataException("Equipment level glyphs could not be baked.");
                font.name = "EquipmentItemLevelDigits";
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                font.atlasTexture.name = font.name + " Atlas";
                font.material.name = font.name + " Material";
                AssetDatabase.CreateAsset(font, path);
                AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
                AssetDatabase.AddObjectToAsset(font.material, font);
                EditorUtility.SetDirty(font);
            }
            else if (!font.HasCharacter('_'))
            {
                // TMP initializes its underline glyph even on number-only labels.
                // Extend the existing atlas in place to keep digit UVs and references.
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                try
                {
                    if (!font.TryAddCharacters("_"))
                        throw new System.IO.InvalidDataException("Could not add the equipment underline glyph.");
                }
                finally { font.atlasPopulationMode = AtlasPopulationMode.Static; }
                EditorUtility.SetDirty(font.atlasTexture);
                EditorUtility.SetDirty(font);
            }
            var material = font.material;
            material.EnableKeyword("OUTLINE_ON");
            material.EnableKeyword("UNDERLAY_ON");
            material.SetFloat("_FaceDilate", .21f);
            material.SetFloat("_OutlineWidth", .25f);
            material.SetColor("_OutlineColor", new Color32(3, 2, 1, 255));
            material.SetFloat("_UnderlayOffsetX", .12f);
            material.SetFloat("_UnderlayOffsetY", -.54f);
            material.SetColor("_UnderlayColor", new Color32(14, 7, 3, 230));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(font);
            AssetDatabase.SaveAssetIfDirty(material);
            return font;
        }

        private static GameText EquipmentCardNumber(RectTransform rect, TMP_FontAsset numberFont, int size,
            Color color, TextAlignmentOptions alignment)
        {
            var text = rect.gameObject.AddComponent<GameText>();
            text.font = numberFont;
            text.fontSharedMaterial = numberFont.material;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.text = string.Empty;
            return text;
        }

        private static BindingMap SingleSlotThumbnail(RectTransform parent, float x, float y, float w, float h)
        {
            var holder = Area(parent,"Square equipment art",x,y,w,h);
            var square = Area(holder,"Square",0,0,1,1);
            square.gameObject.SetActive(false);
            var aspect = square.gameObject.AddComponent<AspectRatioFitter>();
            // In edit-mode None measures width/height, both zero before the prefab is on a canvas.
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = 1;
            square.gameObject.SetActive(true);
            var card = InstantiateEquipmentItemCard(square,"Equipment thumbnail");
            var rect = (RectTransform)card.transform;
            Place(rect,0,0,1,1);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            // Single-slot rows carry the value beside the artwork, so use the square portion of the common card.
            var select = card.Require<GameButton>("select");
            select.interactable = false;
            select.targetGraphic.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(select);
            PrefabUtility.RecordPrefabInstancePropertyModifications(select.targetGraphic);
            var layout = card.GetComponent<EquipmentCardLayout>();
            layout.SetSquareArtwork(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
            var footer = card.Require<GameText>("stat").transform.parent.gameObject;
            footer.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(footer);
            return card;
        }

        private static BindingMap InstantiateEquipmentItemCard(RectTransform parent, string name)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(EquipmentItemCardPath), parent);
            instance.name = global::AstralOath.Client.Core.NodeLabel.Format(name);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            return instance.GetComponent<BindingMap>();
        }

        private sealed class EquipmentCardProfile
        {
            public string Path;
            public bool Square, Stack;
        }

        [MenuItem("Tools/游戏主页/更新通用装备卡布局")]
        public static void GenerateEquipmentCardLayout()
        {
            string[] assets = { EquipmentItemCardPath,SingleSlotPath,EquipmentEnhancementPath,EquipmentReviewPath,HeroInventoryPrefabPath };
            var original = assets.SelectMany(path => new[] { path,path+".meta" }).ToDictionary(
                AssetNamePaths.ResolveAsset,path => System.IO.File.ReadAllBytes(AssetNamePaths.ResolveAsset(path)));
            var committed = new Dictionary<string,byte[]>();
            var errors = new List<string>();
            Application.LogCallback observe = (message,stack,type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                GenerateEquipmentCardAssets(original,committed);
                if (errors.Count != 0) throw new InvalidOperationException("装备卡事务出现Unity错误："+errors[0]);
            }
            catch
            {
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key,file.Value);
                try { foreach (string path in assets) AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport); }
                finally { foreach (var file in original) System.IO.File.WriteAllBytes(file.Key,file.Value); }
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }

        private static void GenerateEquipmentCardAssets(Dictionary<string,byte[]> original,Dictionary<string,byte[]> committed)
        {
            // Capture variants before adding the ExecuteAlways owner to the shared source.
            // Loading an old consumer after that point can already invoke the new layout.
            string[] paths = { SingleSlotPath, EquipmentEnhancementPath, EquipmentReviewPath, HeroInventoryPrefabPath };
            int[] expected = { 4,2,3,37 };
            var source = Load<GameObject>(EquipmentItemCardPath);
            string commonPath = AssetNamePaths.ResolveAsset(EquipmentItemCardPath);
            var scope = CaptureEquipmentCardRawScope(source,original[commonPath]);
            var knownGuids = original.Where(pair => pair.Key.EndsWith(".meta",StringComparison.Ordinal)).Select(pair =>
                Regex.Match(Encoding.UTF8.GetString(pair.Value),@"(?m)^guid: ([a-f0-9]{32})\r?$").Groups[1].Value).ToHashSet();
            var policies = new List<EquipmentCardProfile[]>();
            var targets = new List<HashSet<string>>();
            for (int i = 0; i < paths.Length; i++)
            {
                var root = Load<GameObject>(paths[i]);
                var cards = root.GetComponentsInChildren<BindingMap>(true).Where(map =>
                    PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
                if (cards.Length != expected[i]) throw new InvalidOperationException("装备卡入口数量变化：" + paths[i] + "/" + cards.Length);
                var refs = new HashSet<string>(scope.RectIds.Select(id => scope.CommonGuid+":"+id));
                foreach (var map in cards) foreach (var rect in EquipmentCardRects(map))
                    foreach (string key in EquipmentCardSourceRefs(rect)) if (knownGuids.Contains(key.Split(':')[0])) refs.Add(key);
                targets.Add(refs);
                policies.Add(cards.Select(map => {
                    var layout = map.GetComponent<EquipmentCardLayout>();
                    var art = map.Require<RectTransform>("art");
                    var outline = map.Require<Image>("highlight").rectTransform;
                    return new EquipmentCardProfile { Path = EquipmentCardOwnerPath(map.transform,root.transform),
                        Square = layout ? layout.SquareArtwork : art.anchorMin == Vector2.zero && art.anchorMax == Vector2.one,
                        Stack = layout ? layout.StackOutline : outline.anchorMin.x < -.05f };
                }).ToArray());
            }
            if (policies.Sum(rows => rows.Count(row => row.Square)) != 32 || policies.Sum(rows => rows.Count(row => row.Stack)) != 1)
                throw new InvalidOperationException("装备卡32个方形/1个材料外框变体不完整，停止生成。");
            UpdateEquipmentCardAsset(EquipmentItemCardPath,null);
            var script = MonoScript.FromMonoBehaviour(Load<GameObject>(EquipmentItemCardPath).GetComponent<EquipmentCardLayout>());
            scope.ScriptGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            CommitEquipmentCardRaw(EquipmentItemCardPath,scope,true,original,committed);
            for (int i = 0; i < paths.Length; i++)
            {
                UpdateEquipmentCardAsset(paths[i],policies[i]);
                var consumer = new EquipmentCardRawScope { CommonGuid = scope.CommonGuid,ScriptGuid = scope.ScriptGuid,LayoutId = scope.LayoutId,Targets = targets[i] };
                CommitEquipmentCardRaw(paths[i],consumer,false,original,committed);
            }
            foreach (var file in original.Where(pair => pair.Key.EndsWith(".meta",StringComparison.Ordinal)))
                if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("装备卡生成更改meta："+file.Key);
            foreach (var file in committed)
                if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("装备卡导入改写事务结果："+file.Key);
        }

        private static void CommitEquipmentCardRaw(string asset,EquipmentCardRawScope scope,bool common,
            Dictionary<string,byte[]> original,Dictionary<string,byte[]> committed)
        {
            string path = AssetNamePaths.ResolveAsset(asset);
            byte[] merged = MergeEquipmentCardRaw(original[path],System.IO.File.ReadAllBytes(path),scope,common);
            System.IO.File.WriteAllBytes(path,merged); committed.Add(path,merged);
            foreach (var file in original.Where(pair => pair.Key.EndsWith(".meta",StringComparison.Ordinal)))
                if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("装备卡生成更改meta："+file.Key);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            if (!System.IO.File.ReadAllBytes(path).SequenceEqual(merged)) throw new InvalidOperationException("装备卡导入改写原文："+asset);
        }

        private static EquipmentCardRawScope CaptureEquipmentCardRawScope(GameObject source,byte[] bytes)
        {
            var scope = new EquipmentCardRawScope { CommonGuid = AssetDatabase.AssetPathToGUID(EquipmentItemCardPath) };
            var docs = EquipmentCardDocuments(Encoding.UTF8.GetString(bytes),out _);
            if (!global::UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long go) || guid != scope.CommonGuid)
                throw new InvalidOperationException("装备卡原根缺少持久身份。");
            scope.RootGoId = go.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var map = source.GetComponent<BindingMap>();
            foreach (var rect in EquipmentCardRects(map))
            {
                var refs = EquipmentCardSourceRefs(rect).ToArray();
                foreach (string key in refs) scope.Targets.Add(key);
                string id = refs.Where(key => key.StartsWith(scope.CommonGuid+":",StringComparison.Ordinal)).Select(key => key.Split(':')[1])
                    .FirstOrDefault(key => docs.ContainsKey(key) && EquipmentCardDocHeader.Match(docs[key]).Groups[1].Value == "224");
                if (id == null)
                {
                    var aliases = docs.Where(pair => EquipmentCardDocHeader.Match(pair.Value).Groups[1].Value == "224" &&
                        refs.Contains(EquipmentCardAliasSource(pair.Value))).Select(pair => pair.Key).ToArray();
                    if (aliases.Length != 1) throw new InvalidOperationException("装备卡Rect别名不唯一："+rect.name);
                    id = aliases[0];
                }
                scope.RectIds.Add(id);
            }
            if (scope.RectIds.Count != 12) throw new InvalidOperationException("装备卡12个内部Rect身份不完整。");
            var roles = new Dictionary<string,RectTransform> { { "artwork",map.Require<RectTransform>("art") },{ "icon",map.Require<Image>("icon").rectTransform },
                { "set",map.Require<Image>("setIcon").rectTransform },{ "level",map.Require<GameText>("level").rectTransform },
                { "wearer",(RectTransform)map.Require<BindingMap>("wearer").transform },{ "badge",(RectTransform)map.Require<BindingMap>("badge").transform },
                { "outline",map.Require<Image>("highlight").rectTransform },{ "footer",(RectTransform)map.Require<GameText>("stat").transform.parent } };
            foreach (var role in roles)
            {
                var refs = EquipmentCardSourceRefs(role.Value).ToArray();
                scope.LayoutRefs.Add(role.Key,scope.RectIds.Single(id => refs.Contains(scope.CommonGuid+":"+id) || refs.Contains(EquipmentCardAliasSource(docs[id]))));
            }
            return scope;
        }

        private static IEnumerable<string> EquipmentCardSourceRefs(UnityEngine.Object value)
        {
            var seen = new HashSet<string>();
            while (value && global::UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id))
            {
                string key = guid+":"+id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!seen.Add(key)) yield break;
                yield return key; value = PrefabUtility.GetCorrespondingObjectFromSource(value);
            }
        }

        // Card raw merge: pure text/identity operations. No Unity callbacks or artifact input tables.
        private sealed class EquipmentCardRawScope
        {
            public string CommonGuid,ScriptGuid,RootGoId,LayoutId;
            public HashSet<string> RectIds = new HashSet<string>(), Targets = new HashSet<string>();
            public Dictionary<string,string> LayoutRefs = new Dictionary<string,string>();
        }
        private static readonly Regex EquipmentCardDocHeader = new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        private static readonly Regex EquipmentCardMod = new Regex(@"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n      value: ?([^\r\n]*)\r?\n      objectReference: \{([^\r\n]*)\}\r?\n",RegexOptions.Multiline);
        private static readonly Regex EquipmentCardGeometry = new Regex(@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta|Pivot)\.[xy]$");

        private static Dictionary<string,string> EquipmentCardDocuments(string text,out string[] order)
        {
            var parts = Regex.Split(text,@"(?=^---)",RegexOptions.Multiline);
            if (!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z")) throw new InvalidOperationException("装备卡YAML头无效。");
            var docs = new Dictionary<string,string> { { "Header",parts[0] } }; var ids = new List<string> { "Header" };
            foreach (string part in parts.Skip(1))
            {
                var match = EquipmentCardDocHeader.Match(part);
                if (!match.Success || docs.ContainsKey(match.Groups[2].Value)) throw new InvalidOperationException("装备卡YAML文档身份无效或重复。");
                docs.Add(match.Groups[2].Value,part); ids.Add(match.Groups[2].Value);
            }
            order = ids.ToArray(); return docs;
        }
        private static string EquipmentCardAliasSource(string doc)
        {
            var match = Regex.Match(doc,@"(?m)^  m_CorrespondingSourceObject: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?$");
            return match.Success ? match.Groups[2].Value+":"+match.Groups[1].Value : "";
        }
        private static string EquipmentCardModKey(Match entry) => entry.Groups[2].Value+":"+entry.Groups[1].Value+"|"+entry.Groups[3].Value;
        private static bool EquipmentCardConfig(Match entry,EquipmentCardRawScope scope) => entry.Groups[2].Value == scope.CommonGuid &&
            entry.Groups[1].Value == scope.LayoutId && (entry.Groups[3].Value == "squareArtwork" || entry.Groups[3].Value == "stackOutline");

        private static string MergeEquipmentCardMods(string old,string candidate,EquipmentCardRawScope scope,bool common)
        {
            bool Geometry(Match entry) => scope.Targets.Contains(entry.Groups[2].Value+":"+entry.Groups[1].Value) && EquipmentCardGeometry.IsMatch(entry.Groups[3].Value);
            bool Allowed(Match entry) => common ? Geometry(entry) : Geometry(entry) || EquipmentCardConfig(entry,scope);
            var additions = new Dictionary<string,string>();
            foreach (Match entry in EquipmentCardMod.Matches(candidate))
            {
                if (!(common ? Geometry(entry) : EquipmentCardConfig(entry,scope))) continue;
                if (entry.Groups[5].Value != "fileID: 0" || !common && entry.Groups[4].Value != "0" && entry.Groups[4].Value != "1")
                    throw new InvalidOperationException("装备卡覆盖值超出布局边界。");
                if (additions.ContainsKey(EquipmentCardModKey(entry))) throw new InvalidOperationException("装备卡布局覆盖重复。");
                additions.Add(EquipmentCardModKey(entry),entry.Value);
            }
            string merged = EquipmentCardMod.Replace(old,entry => {
                if (!Allowed(entry)) return entry.Value;
                string key = EquipmentCardModKey(entry);
                if (!additions.TryGetValue(key,out string value)) return "";
                additions.Remove(key); return value;
            });
            if (additions.Count != 0)
            {
                var header = Regex.Match(merged,@"(?m)^    m_Modifications:(?: \[\])?\r?\n");
                if (!header.Success) throw new InvalidOperationException("装备卡实例缺少覆盖列表。");
                string newline = header.Value.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                merged = merged.Remove(header.Index,header.Length).Insert(header.Index,"    m_Modifications:"+newline+string.Concat(additions.Values));
            }
            if (merged != old && !Regex.IsMatch(merged,@"(?m)^    - target:"))
                merged = Regex.Replace(merged,@"(?m)^    m_Modifications:(?: \[\])?(\r?\n)","    m_Modifications: []$1");
            return merged;
        }

        private static byte[] MergeEquipmentCardRaw(byte[] original,byte[] generated,EquipmentCardRawScope scope,bool common)
        {
            var utf8 = new UTF8Encoding(false,true);
            var before = EquipmentCardDocuments(utf8.GetString(original),out var order);
            var after = EquipmentCardDocuments(utf8.GetString(generated),out _);
            string extra = "";
            if (common)
            {
                var layouts = after.Where(pair => EquipmentCardDocHeader.Match(pair.Value).Groups[1].Value == "114" &&
                    Regex.IsMatch(pair.Value,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(scope.RootGoId)+@"\}\r?$") &&
                    Regex.IsMatch(pair.Value,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(scope.ScriptGuid)+@", type: 3\}\r?$")).ToArray();
                if (layouts.Length != 1) throw new InvalidOperationException("装备卡新布局组件不唯一。");
                scope.LayoutId = layouts[0].Key; string layout = layouts[0].Value;
                var oldLayouts = before.Where(pair => EquipmentCardDocHeader.Match(pair.Value).Groups[1].Value == "114" &&
                    Regex.IsMatch(pair.Value,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(scope.RootGoId)+@"\}\r?$") &&
                    Regex.IsMatch(pair.Value,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(scope.ScriptGuid)+@", type: 3\}\r?$")).ToArray();
                if (oldLayouts.Length > 1 || oldLayouts.Length == 1 && oldLayouts[0].Key != scope.LayoutId) throw new InvalidOperationException("装备卡既有布局组件身份改变。");
                foreach (var role in scope.LayoutRefs)
                {
                    var reference = Regex.Match(layout,@"(?m)^  "+Regex.Escape(role.Key)+@": \{fileID: (-?\d+)\}\r?$");
                    if (!reference.Success) throw new InvalidOperationException("装备卡布局缺少角色引用："+role.Key);
                    string id = reference.Groups[1].Value;
                    if (id != role.Value)
                    {
                        if (!after.ContainsKey(id) || !before.ContainsKey(role.Value) || EquipmentCardDocHeader.Match(after[id]).Groups[1].Value != "224" ||
                            !EquipmentCardDocHeader.Match(after[id]).Groups[3].Success || !EquipmentCardDocHeader.Match(before[role.Value]).Groups[3].Success || EquipmentCardAliasSource(after[id]) == "" ||
                            EquipmentCardAliasSource(after[id]) != EquipmentCardAliasSource(before[role.Value]) ||
                            Regex.Match(after[id],@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value !=
                            Regex.Match(before[role.Value],@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value)
                            throw new InvalidOperationException("装备卡布局角色引用改变："+role.Key);
                        layout = layout.Remove(reference.Groups[1].Index,reference.Groups[1].Length).Insert(reference.Groups[1].Index,role.Value);
                    }
                }
                foreach (string field in new[] { "squareArtwork","stackOutline" })
                    if (!Regex.IsMatch(layout,@"(?m)^  "+field+@": 0\r?$")) throw new InvalidOperationException("装备卡原源变体配置异常。");
                if (before.ContainsKey(scope.LayoutId))
                {
                    if (!Regex.IsMatch(before[scope.LayoutId],@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(scope.ScriptGuid)+@", type: 3\}\r?$"))
                        throw new InvalidOperationException("装备卡新组件覆盖了旧文档身份。");
                    before[scope.LayoutId] = layout;
                }
                else extra = layout;
                if (!after.TryGetValue(scope.RootGoId,out string root)) throw new InvalidOperationException("装备卡原根身份改变。");
                var oldList = Regex.Match(before[scope.RootGoId],@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
                var newList = Regex.Match(root,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
                if (!oldList.Success || !newList.Success || !newList.Value.Contains("{fileID: "+scope.LayoutId+"}")) throw new InvalidOperationException("装备卡根组件引用不完整。");
                if (!oldList.Value.Contains("{fileID: "+scope.LayoutId+"}"))
                {
                    string newline = oldList.Value.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                    before[scope.RootGoId] = before[scope.RootGoId].Remove(oldList.Index,oldList.Length).Insert(oldList.Index,
                        oldList.Value+"  - component: {fileID: "+scope.LayoutId+"}"+newline);
                }
                foreach (string id in scope.RectIds.Where(id => !EquipmentCardDocHeader.Match(before[id]).Groups[3].Success))
                {
                    if (!after.ContainsKey(id) || EquipmentCardDocHeader.Match(after[id]).Groups[1].Value != "224") throw new InvalidOperationException("装备卡原Rect身份改变。");
                    foreach (string field in new[] { "m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta","m_Pivot" })
                    {
                        var oldField = Regex.Match(before[id],@"(?m)^  "+field+@": [^\r\n]*(\r?\n|$)");
                        var newField = Regex.Match(after[id],@"(?m)^  "+field+@": ([^\r\n]*)(?:\r?\n|$)");
                        if (!oldField.Success || !newField.Success) throw new InvalidOperationException("装备卡Rect缺少布局字段。");
                        string newline = oldField.Value.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                        before[id] = before[id].Remove(oldField.Index,oldField.Length).Insert(oldField.Index,"  "+field+": "+newField.Groups[1].Value+newline);
                    }
                }
            }
            foreach (string id in order.Where(id => EquipmentCardDocHeader.Match(before[id]).Groups[1].Value == "1001"))
            {
                if (!after.ContainsKey(id)) throw new InvalidOperationException("装备卡原实例身份改变。");
                before[id] = MergeEquipmentCardMods(before[id],after[id],scope,common);
            }
            foreach (var doc in after.Where(pair => !before.ContainsKey(pair.Key) && EquipmentCardDocHeader.Match(pair.Value).Groups[1].Value == "1001"))
                if (EquipmentCardMod.Matches(doc.Value).Cast<Match>().Any(entry => EquipmentCardConfig(entry,scope))) throw new InvalidOperationException("装备卡配置落在新实例身份上。");
            return utf8.GetBytes(string.Concat(order.Select(id => before[id]))+extra);
        }
        // End card raw merge.

        private static void UpdateEquipmentCardAsset(string path,EquipmentCardProfile[] profiles)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                // Unity's layout callbacks can update TMP's style cache while editing the loaded prefab.
                var texts = root.GetComponentsInChildren<GameText>(true);
                var hashes = texts.Select(text => new SerializedObject(text).FindProperty("m_TextStyleHashCode").intValue).ToArray();
                if (profiles == null)
                {
                    var layout = root.GetComponent<EquipmentCardLayout>();
                    if (!layout) layout = root.AddComponent<EquipmentCardLayout>();
                    layout.Configure(root.GetComponent<BindingMap>(),false,false);
                    RecordEquipmentCardRects(root.GetComponent<BindingMap>());
                }
                else foreach (var profile in profiles)
                {
                    var node = root.transform.Find(profile.Path);
                    if (!node) throw new InvalidOperationException("装备卡原入口消失：" + path + "/" + profile.Path);
                    var map = node.GetComponent<BindingMap>();
                    foreach (var rect in EquipmentCardRects(map)) RevertEquipmentCardRect(rect);
                    var layout = map.GetComponent<EquipmentCardLayout>();
                    if (!layout) throw new InvalidOperationException("装备卡原源布局未继承：" + profile.Path);
                    layout.Configure(map,profile.Square,profile.Stack);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
                }
                for (int i = 0; i < texts.Length; i++)
                {
                    var serialized = new SerializedObject(texts[i]);
                    serialized.FindProperty("m_TextStyleHashCode").intValue = hashes[i]; serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                if (!PrefabUtility.SaveAsPrefabAsset(root,path)) throw new System.IO.IOException("无法保存装备卡布局：" + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static string EquipmentCardOwnerPath(Transform node,Transform root)
        {
            var names = new List<string>();
            while (node != root) { names.Add(node.name); node = node.parent; }
            names.Reverse(); return string.Join("/",names);
        }
        private static IEnumerable<RectTransform> EquipmentCardRects(BindingMap map)
        {
            yield return map.Require<RectTransform>("art");
            foreach (string key in new[] { "icon","gradeFrame","setIcon","statIcon","selectedPlate","highlight" }) yield return map.Require<Image>(key).rectTransform;
            foreach (string key in new[] { "level","stat" }) yield return map.Require<GameText>(key).rectTransform;
            yield return (RectTransform)map.Require<GameText>("stat").transform.parent;
            yield return (RectTransform)map.Require<BindingMap>("wearer").transform;
            yield return (RectTransform)map.Require<BindingMap>("badge").transform;
        }
        private static void RecordEquipmentCardRects(BindingMap map)
        {
            foreach (var rect in EquipmentCardRects(map))
                if (PrefabUtility.IsPartOfPrefabInstance(rect)) PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
        }
        private static void RevertEquipmentCardRect(RectTransform rect)
        {
            foreach (string name in new[] { "m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta","m_Pivot" })
            {
                var property = new SerializedObject(rect).FindProperty(name);
                if (property.prefabOverride) global::UnityEditor.PrefabUtility.RevertPropertyOverride(property,InteractionMode.AutomatedAction);
            }
        }
    }
}
