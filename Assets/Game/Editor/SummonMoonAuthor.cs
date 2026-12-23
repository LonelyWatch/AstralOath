using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class SummonMoonAuthor
    {
        private const string Page = "Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";

        /// <summary>增量补齐召唤预制体的资源绑定，保留既有子预制体。</summary>
        /// <remarks>无参数。返回 void，仅在绑定发生变化时保存预制体。</remarks>
        public static void Generate()
        {
            var root = PrefabUtility.LoadPrefabContents(Page);
            try
            {
                if (!ConfigureNew(root.GetComponent<BindingMap>())) return;
                if (!PrefabUtility.SaveAsPrefabAsset(root, Page)) throw new IOException(Page);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>为新建及已有窗口配置誓约美术字、月光背景和神秘召唤的选择槽。</summary>
        /// <param name="map">BindingMap，召唤窗口的根绑定表。</param>
        /// <returns>bool，新增绑定时为 true，表示调用方需要保存。</returns>
        internal static bool ConfigureNew(BindingMap map)
        {
            map.Validate();
            var obj = new SerializedObject(map);
            var entries = obj.FindProperty("entries");
            // 按序号读取绑定名。参数 i（int）为从零起算的条目索引，返回 string 键名。
            string Key(int i) => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue;
            // 检查重复绑定。参数 key（string）为待查键名，返回 bool 表示键是否存在。
            bool Has(string key) => Enumerable.Range(0, entries.arraySize).Any(i => Key(i) == key);
            const string art = "Assets/Game/Modules/Summon/Res/Textures/";
            bool changed = false;
            var bar = map.Require<GameButton>("help").transform.parent;
            if (!bar.Find("TopRightFade"))
            {
                ArenaUiBuilder.StyleSummonHeader(bar.Find("NativeTopBarShade").GetComponent<Image>(),
                    bar.Find("NativeTopBarRule").GetComponent<Image>());
                foreach (var name in new[] { "info", "storage", "settings" })
                {
                    var button = map.Require<GameButton>(name);
                    ArenaUiBuilder.StyleSummonFooter(button, button.GetComponentsInChildren<Image>(true)
                        .Single(icon => icon.transform != button.transform));
                }
                changed = true;
            }
            if (!Has("covenantMark"))
            {
                // 与海报共用裁切框，保留原文案供其他语言使用。按选中时的 1.1 倍缩放反算设计尺寸。
                var poster = map.Require<Image>("covenantPoster");
                SourceOverlay.ApplyBackdrop(poster);
                var clip = poster.transform.parent;
                var label = clip.GetComponentInChildren<GameText>(true);
                label.gameObject.SetActive(false);
                Add("covenantLabel", label);
                var mark = new GameObject("CovenantMark", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                mark.transform.SetParent(clip, false);
                mark.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(art + "CovenantMark.png");
                if (!mark.sprite) throw new FileNotFoundException("Missing covenant lettering", art + "CovenantMark.png");
                mark.raycastTarget = false;
                SourceOverlay.ApplyBackdrop(mark);
                const float scale = 1080f / 1200f / 1.1f;
                mark.rectTransform.sizeDelta = mark.sprite.rect.size * scale;
                mark.rectTransform.anchoredPosition = new Vector2(4.69f, -.82f);
                Add("covenantMark", mark);
                changed = true;
            }
            foreach (var (key, path) in new[]
            {
                ("covenantIdle", art + "CovenantIdle.png"),
                ("lunarSky", art + "MoonSky.png"),
                ("lunarTab", art + "Panels/MoonTab.png"),
                ("lunarTitle", art + "LunarTitle.png"),
                ("lunarInfo", art + "LunarInfo.png"),
                ("lunarCount", art + "Panels/MoonCount.png"),
                ("lunarShade", "Assets/Game/Modules/Arena/Res/Textures/LobbyControls/GrowS.png")
            })
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (!sprite) throw new FileNotFoundException("Missing summon sprite", path);
                Image image;
                if (Has(key)) image = map.Require<Image>(key);
                else
                {
                    var item = new GameObject(sprite.name, typeof(RectTransform), typeof(Image));
                    item.SetActive(false);
                    item.transform.SetParent(map.transform, false);
                    image = item.GetComponent<Image>();
                    image.raycastTarget = false;
                    Add(key, image);
                    changed = true;
                }
                if (image.sprite != sprite)
                {
                    image.sprite = sprite;
                    changed = true;
                }
                if (key == "lunarSky" && !image.material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"))
                {
                    SourceOverlay.ApplyBackdrop(image);
                    changed = true;
                }
                if ((key == "lunarShade" || key == "lunarCount") &&
                    AssetDatabase.GetAssetPath(image.material) != SourceOverlay.MaterialPath)
                {
                    SourceOverlay.Apply(image);
                    changed = true;
                }
            }
            if (Has("moonSlot2"))
            {
                map.Require<BindingMap>("moonAvatar").Validate();
                map.Require<BindingMap>("moonAvatar2").Validate();
                map.Require<GameButton>("moonInspect2");
                map.Require<RectTransform>("moonSpin2");
                if (!Has("moonBanner")) ArenaUiBuilder.BuildMoonBanner(map, Add);
                else if (!changed) return false;
                obj.ApplyModifiedPropertiesWithoutUndo();
                map.Validate();
                return true;
            }
            if (Has("moonPanel"))
            {
                // Only replace the first, single-slot draft of this panel. Never remove currency bindings.
                var draft = map.Require<GameObject>("moonPanel");
                string[] draftKeys = { "moonPanel", "moonAvatar", "moonName", "moonTag", "moonElement", "moonInspect" };
                if (!draftKeys.All(Has)) throw new InvalidDataException("Incomplete moon profile.");
                for (int i = entries.arraySize - 1; i >= 0; --i)
                    if (draftKeys.Contains(Key(i))) entries.DeleteArrayElementAtIndex(i);
                obj.ApplyModifiedPropertiesWithoutUndo();
                Object.DestroyImmediate(draft);
                map.Validate();
                obj.Update();
                entries = obj.FindProperty("entries");
            }
            // 追加控件绑定。参数 key（string）是键名，target（Object）是引用对象，返回 void，保存由外层统一执行。
            void Add(string key, Object target)
            {
                int index = entries.arraySize;
                entries.arraySize = index + 1;
                var row = entries.GetArrayElementAtIndex(index);
                row.FindPropertyRelative("key").stringValue = key;
                row.FindPropertyRelative("component").objectReferenceValue = target;
            }
            ArenaUiBuilder.BuildMoonBanner(map, Add);
            ArenaUiBuilder.BuildMoonProfile(map, Add);
            obj.ApplyModifiedPropertiesWithoutUndo();
            map.Validate();
            return true;
        }
    }

    public static partial class ArenaUiBuilder
    {
        internal static void BuildMoonBanner(BindingMap map, Action<string, Object> add)
        {
            // gacha_renew_bar_banner.csb supplies the mask. The generic hero artwork has no background.
            var poster = map.Require<Image>("iseriaPoster").rectTransform;
            var mask = (RectTransform)poster.parent;
            var bg = Picture(mask, "Mystic banner", SummonArt("Panels/MoonBanner"),
                -17f / 319.5f, -20f / 131f, 356f / 319.5f, 174f / 131f);
            bg.transform.SetSiblingIndex(poster.GetSiblingIndex());
            bg.gameObject.SetActive(false);
            add("moonBanner", bg);
        }

        internal static void BuildMoonProfile(BindingMap map, Action<string, Object> add)
        {
            var parent = (RectTransform)map.Require<CanvasGroup>("featuredOfferLayer").transform;
            var panel = Area(parent, "Mystic pickup", 0, 0, 1, 1);
            add("moonPanel", panel.gameObject);
            // gacha_renew_special.csb uses the right centre of its 1280 x 720 scene as the reference.
            RectTransform Right(string name, float x, float y, float width, float height)
            {
                var rect = Area(panel, name, 1, .5f, 0, 0);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(width, height);
                return rect;
            }
            var gradient = Right("Mystic gradient", -956.8125f, -34.5f, 2400, 1173.6f);
            add("moonGradient", Paint(gradient, SummonArt("GachaSpecialBg1"), new Color32(255, 255, 255, 229)));
            var divider = Right("Mystic divider", -383.25f, -72.59f, 42, 384);
            divider.pivot = new Vector2(1, .5f);
            Paint(divider, SummonArt("Panels/MoonDivider"), Color.white);
            add("moonDivider", divider.gameObject);
            foreach (var (key, sprite) in new[] { ("moonTag", "Panels/MoonTag"), ("moonBackdrop", "GachaBgSpecial") })
            {
                var artwork = Picture(panel, key, SummonArt(sprite), 0, 0, 0, 0);
                artwork.gameObject.SetActive(false);
                add(key, artwork);
            }

            var manifest = JObject.Parse(Load<TextAsset>(SummonPath + "Res/Textures/SourceManifest.json").text);
            var layers = (JArray)manifest["assets"].Single(item => (string)item["source"] ==
                "effect/gacha_special_ceiling_select.sct")["layers"];
            var page = Load<Texture2D>(SummonPath + "Res/Textures/MoonRing.png");
            var additive = Load<Material>(Common + "Materials/SourceAdditive.mat");
            var font = map.Require<GameText>("featuredHero").font;
            BuildMoonSlot(Right("First mystic hero", -590, 2.7f, 348, 480), "", add, font, layers, page, additive);
            BuildMoonSlot(Right("Second mystic hero", -233, 2.7f, 348, 480), "2", add, font, layers, page, additive);
            panel.gameObject.SetActive(false);
        }

        private static void BuildMoonSlot(RectTransform profile, string suffix, Action<string, Object> add,
            TMP_FontAsset font, JArray layers, Texture2D page, Material additive)
        {
            void Bind(string key, Object target) => add(key + suffix, target);
            Bind("moonSlot", profile.gameObject.AddComponent<CanvasGroup>());
            RectTransform Slot(string name, float x, float y, float size)
            {
                var rect = Area(profile, name, .5f, .5f, 0, 0);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = Vector2.one * size;
                return rect;
            }

            // Original three additive Spine attachments, including the rotated packed region.
            const float scale = .675f;
            var light = Slot("Moon selection", 0, 0, 0);
            Bind("moonLight", light.gameObject);
            foreach (var layer in layers)
            {
                Vector2 Pair(string key) => new Vector2((float)layer[key][0], (float)layer[key][1]) * scale;
                string layerName = (string)layer["name"];
                var bone = Area(light, layerName, .5f, .5f, 0, 0);
                bone.anchoredPosition = Pair("bone");
                if ((bool)layer["spin"]) Bind("moonSpin", bone);
                var rect = Area(bone, "Moon attachment", .5f, .5f, 0, 0);
                rect.anchoredPosition = Pair("offset");
                var size = Pair("size");
                bool rotated = (bool)layer["rotated"];
                rect.sizeDelta = rotated ? new Vector2(size.y, size.x) : size;
                if (rotated) rect.localRotation = Quaternion.Euler(0, 0, -90);
                var uv = layer["rect"];
                float w = (float)uv[2] / page.width, h = (float)uv[3] / page.height;
                var raw = rect.gameObject.AddComponent<RawImage>();
                raw.texture = page;
                raw.uvRect = new Rect((float)uv[0] / page.width, 1f - (float)uv[1] / page.height - h, w, h);
                raw.material = additive;
                if (!ColorUtility.TryParseHtmlString("#" + (string)layer["color"], out var tint))
                    throw new InvalidDataException(layerName);
                raw.color = tint;
                raw.raycastTarget = false;
            }
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroAvatarPath), profile);
            var avatar = hero.GetComponent<BindingMap>();
            HeroAvatarRect((RectTransform)hero.transform, Vector2.one * 152.145f, Vector2.zero);
            var level = avatar.Require<BindingMap>("level").gameObject;
            level.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(level);
            Bind("moonAvatar", avatar);
            var element = Paint(Slot("Moon hero element", 55, 49, 58), null, Color.white);
            element.preserveAspect = true;
            Bind("moonElement", element);

            var name = Slot("Moon hero name", 0, -124.5f, 0).gameObject.AddComponent<GameText>();
            name.rectTransform.sizeDelta = new Vector2(348f, 50f);
            name.font = font;
            ApplySummonTextOutline(name);
            name.fontSize = 30;
            name.enableWordWrapping = false;
            name.enableAutoSizing = true;
            name.fontSizeMin = 21;
            name.fontSizeMax = 30;
            name.alignment = TextAlignmentOptions.Center;
            name.color = Color.white;
            name.raycastTarget = false;
            Bind("moonName", name);
            Bind("moonSelect", Button(Slot("Select moon hero", 0, 0, 172), null, Color.clear));

            var button = Slot("Inspect moon hero", 0, -214.5f, 70.5f);
            var normal = SummonArt("_btn_small_black");
            var inspect = Button(button, normal, Color.white);
            PressSprites(inspect, normal, SummonArt("_btn_small_black_p"));
            var zoom = Picture(button, "Inspect lens", SummonArt("Panels/MoonZoom"), .5f, .5f, 0, 0, true);
            zoom.rectTransform.sizeDelta = Vector2.one * 40.46f;
            Bind("moonInspect", inspect);
        }
    }
}
