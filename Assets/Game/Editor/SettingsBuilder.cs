using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using YooAsset.Editor;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string SettingsPath = Home + "Res/Prefab/GameSettings.prefab";
        private const string SettingsTextures = Home + "Res/Textures/Settings/";

        [MenuItem("Tools/游戏主页/生成设置")]
        public static void GenerateGameSettings()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(NameFiles.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row => row.key, row => row.text);
            BuildSettingsPage();
            var settings = AssetBundleCollectorSettingData.Setting;
            var group = settings.Packages.Single(p => p.PackageName == "Foundation").Groups.Single(g => g.GroupName == "HomeArena");
            if (!group.Collectors.Any(c => c.CollectPath == SettingsPath))
            {
                AssetBundleCollectorSettingData.CreateCollector(group, new AssetBundleCollector
                {
                    CollectPath = SettingsPath, CollectorGUID = AssetDatabase.AssetPathToGUID(SettingsPath),
                    AddressRuleName = nameof(HomeArenaAddressRule), PackRuleName = nameof(PackDirectory)
                });
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
            UIViewRegistry.ValidatePrefab<GameSettings>(Load<GameObject>(SettingsPath));
        }

        private static void BuildSettingsPage()
        {
            foreach (string name in new[] { "Sound", "Display", "Language", "Account", "Track", "Progress", "Mute", "Speaker", "Glint" })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(SettingsTextures + name + ".png");
                if (importer.textureType == TextureImporterType.Sprite && !importer.mipmapEnabled &&
                    importer.textureCompression == TextureImporterCompression.Uncompressed) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            Sprite ArtFor(string name) => Load<Sprite>(SettingsTextures + name + ".png");
            var black = Load<Sprite>(Common + "Textures/Buttons/BtnSmallBlack.png");
            var white = Load<Sprite>(Common + "Textures/Buttons/BtnSmallWhite.png");
            var panel = Load<Sprite>(Home + "Res/Textures/Inventory/Equipment/Management/BtnSmallBlack5.png");
            var selected = Load<Sprite>(Common + "Textures/Formation/Controls/TapSelectBlue.png");
            var handle = Load<Sprite>(Common + "Textures/Quantity/SliderHandle.png");
            var root = Root("GameSettings");
            var keys = new List<(string, Object)>();
            var backdrop = Paint(root, Load<Sprite>("Assets/Game/Modules/Mail/Res/Textures/Panels/BaseMenu.png"), Color.white, true);
            backdrop.material = Load<Material>(Common + "Materials/ReferenceBackdrop.mat");
            keys.Add(("back", SharedHeaderBack(root)));

            // Coordinates are normalized to the recorded 16:9 menu, independent of GameView resolution.
            RectTransform Box(RectTransform parent, string name, float x, float y, float w, float h) =>
                Area(parent, name, x / 914, y / 514, w / 914, h / 514);
            GameText Label(RectTransform parent, string key, float x, float y, float w, float size, bool centered = false) =>
                Text(parent, key ?? "Value", key == null ? null : "settings." + key, size, x / 914, (y - 16) / 514,
                    w / 914, 32f / 514, size > 30 ? Color.white : new Color32(209, 211, 214, 255),
                    centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);

            Label(root, "title", 49, 23, 250, 39);
            Paint(Box(root, "Tab divider", 76, 56, .5f, 444), null, new Color(1, 1, 1, .02f));
            RectTransform Page(int index, string id, string icon)
            {
                float top = 58 + index * 57;
                var tab = Button(Box(root, icon, 0, top, 77, 44), null, Color.clear);
                keys.Add((id + ".tab", tab));
                var selection = Paint(Box(root, "Selection", 0, top, 103, 44), selected, Color.white);
                keys.Add((id + ".selected", selection));
                selection.enabled = index == 0;
                var glyph = Paint(Box(root, "Tab icon", 20, top + 6, 31, 31), ArtFor(icon), Color.white);
                glyph.preserveAspect = true;
                keys.Add((id + ".icon", glyph));
                var page = Area(root, id, 0, 0, 1, 1);
                page.gameObject.SetActive(index == 0);
                keys.Add((id + ".page", page));
                return page;
            }

            void Heading(RectTransform parent, string key, float y)
            {
                Paint(Box(parent, "Glint", 94, y - 8, 16, 16), ArtFor("Glint"), Color.white);
                Label(parent, key, 114, y, 330, 35);
            }
            void Row(RectTransform parent, string key, float y)
            {
                Paint(Box(parent, "Row", 99, y - 22, 792, 45), panel, new Color(.32f, .37f, .46f, .57f), false, true);
                Label(parent, key, 113, y, 166, 28);
            }
            var volume = Page(0, "volume", "Sound");
            Heading(volume, "volume", 82);
            int i = 0;
            foreach (string id in new[] { "master", "music", "battle", "ui", "voice" })
            {
                float y = 139 + i++ * 57;
                Row(volume, id, y);
                var input = Box(volume, id + " volume", 282, y - 20, 415, 40);
                Paint(input, null, Color.clear, true);
                var track = Area(input, "Track", 0, .4f, 1, .2f);
                Paint(track, ArtFor("Track"), Color.white);
                var fill = Area(track, "Progress", 0, 0, 1, 1);
                Paint(fill, ArtFor("Progress"), Color.white);
                var thumb = Area(input, "Handle", 0, .14f, 0, .72f);
                thumb.sizeDelta = Vector2.right * 60;
                var knob = Paint(thumb, handle, Color.white, true);
                knob.preserveAspect = true;
                var slider = input.gameObject.AddComponent<Slider>();
                slider.transition = Selectable.Transition.None;
                slider.navigation = new Navigation { mode = Navigation.Mode.None };
                slider.wholeNumbers = true;
                slider.maxValue = 100;
                slider.fillRect = fill;
                slider.handleRect = thumb;
                slider.targetGraphic = knob;
                keys.Add((id, slider));
                var percent = Label(volume, null, 732, y, 82, 29, true);
                percent.color = new Color32(158, 160, 161, 255);
                keys.Add((id + ".percent", percent));
                keys.Add((id + ".mute", Button(Box(volume, "Mute", 840, y - 16, 37, 32), black, Color.white)));
                keys.Add((id + ".sound", Paint(Box(volume, "Speaker", 846, y - 13, 26, 26), ArtFor("Speaker"), new Color(.58f, .58f, .58f))));
                keys.Add((id + ".silent", Paint(Box(volume, "Muted", 846, y - 13, 26, 26), ArtFor("Mute"), Color.white)));
            }
            // 参数 parent 为页面，id 为选项标识，y 为中心纵坐标，left 和 right 为两个选项。无返回值。
            void Choice(RectTransform parent, string id, float y, string left = "on", string right = "off")
            {
                Row(parent, id, y);
                foreach (var state in new[] { left, right })
                {
                    string key = id + "." + state;
                    float x = state == left ? 550 : 719;
                    var button = Button(Box(parent, key, x, y - 16, 158, 32), black, Color.white);
                    keys.Add((key, button));
                    keys.Add((key + ".selected", Paint(Area((RectTransform)button.transform, "Selected", 0, 0, 1, 1), white, Color.white, false, true)));
                    keys.Add((key + ".text", Label(parent, id == "fps" ? key : state, x, y, 158, 28, true)));
                }
            }
            var display = Page(1, "display", "Display");
            Heading(display, "effects", 82);
            Choice(display, "click", 139);
            Choice(display, "fps", 196, "60", "120");
            Label(display, "fps.hint", 289, 196, 252, 22);
            var resolution = Area(display, "Resolution", 0, 0, 1, 1);
            keys.Add(("resolution", resolution));
            Heading(resolution, "resolution", 253);
            Choice(resolution, "fullscreen", 310);
            void Info(RectTransform parent, string id, float y)
            {
                Row(parent, id, y);
                var value = Label(parent, null, 310, y, 552, 30);
                value.richText = false;
                value.alignment = TextAlignmentOptions.MidlineRight;
                keys.Add((id + ".value", value));
            }
            var language = Page(2, "language", "Language");
            Heading(language, "language", 82);
            Info(language, "interface", 139);
            Info(language, "dubbing", 196);
            var account = Page(3, "account", "Account");
            Heading(account, "account", 82);
            Info(account, "name", 139);
            Info(account, "version", 196);
            Bind(root, keys.ToArray());
            Save(root.gameObject, SettingsPath);
        }
    }
}
