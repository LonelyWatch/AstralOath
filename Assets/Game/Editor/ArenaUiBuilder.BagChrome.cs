using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        [MenuItem("Tools/游戏主页/刷新装备背包工具栏与信息板")]
        public static void RefreshBagEquipment()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(row => row.key, row => row.text);
            var slot = PrefabUtility.LoadPrefabContents(SingleSlotPath);
            try
            {
                ConfigureEquipmentTools(slot.GetComponent<BindingMap>().Require<BindingMap>("popupItem"), false);
                if (!PrefabUtility.SaveAsPrefabAsset(slot, SingleSlotPath))
                    throw new IOException(SingleSlotPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(slot); }

            var root = PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var gear = root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                ConfigureBagEquipment(gear.Require<BindingMap>("bagPane"));
                if (!PrefabUtility.SaveAsPrefabAsset(root, HeroInventoryPrefabPath))
                    throw new IOException(HeroInventoryPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void ConfigureEquipmentTools(BindingMap bag, bool includeToolbar)
        {
            var entries = new SerializedObject(bag).FindProperty("entries");
            var keys = new List<(string Key, Object Target)>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                var row = entries.GetArrayElementAtIndex(i);
                keys.Add((row.FindPropertyRelative("key").stringValue, row.FindPropertyRelative("component").objectReferenceValue));
            }

            var panel = (RectTransform)bag.Require<GameObject>("detail").transform;
            var bar = (RectTransform)bag.transform;
            Sprite Art(string path) => Load<Sprite>(Home + "Res/Textures/Inventory/" + path + ".png");
            void Tool(RectTransform parent, string key, string node, Sprite art)
            {
                var button = keys.FirstOrDefault(pair => pair.Key == key).Target as GameButton;
                if (!button)
                {
                    var rect = Area(parent, node, 0, 0, 0, 0);
                    button = Button(rect, BagArt("_btn_small_black"), BagPlateTint);
                    Picture(rect, "Icon", art, .15f, .1f, .7f, .8f, true);
                    keys.Add((key, button));
                }
                var image = button.GetComponent<Image>();
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 2f / 3;
                var icon = button.transform.Find("Icon").GetComponent<Image>();
                icon.sprite = art;
                icon.raycastTarget = false;
                button.interactable = parent == bar;
            }
            Tool(panel, "share", "EquipShare", Art("Growth/IconMenuShareChat"));
            Tool(panel, "lock", "EquipLock", Art("Bag/CmIconEtclockun"));
            Tool(panel, "delete", "EquipDelete", Art("Bag/CmIconEtcbin"));
            Tool(panel, "extract", "EquipExtract", Art("Bag/IconMenuExtract"));
            Tool(panel, "keep", "EquipKeep", Art("Bag/IconMenuEquipstorage"));
            Tool(panel, "setInfo", "EquipSetInfo", Art("Equipment/Management/IconMenuInfo2"));
            if (includeToolbar)
                Tool(bar, "cleanup", "EquipCleanup", UnityEditor.AssetDatabase.LoadAllAssetsAtPath(GearCardImporter.PathName)
                .OfType<Sprite>().Single(sprite => sprite.name == "icon_alarm_equipguide"));
            Bind(bar, keys.ToArray());
        }

        private static void ConfigureBagEquipment(BindingMap bag)
        {
            ConfigureEquipmentTools(bag, true);
            var titleStyle = Load<Material>(Home + "Res/Materials/HelpDarkInk.mat");
            foreach (string key in new[] { "quality", "name" })
                bag.Require<GameText>(key).fontSharedMaterial = titleStyle;
            var caption = bag.Require<GameButton>("review").GetComponent<BindingMap>().Require<GameText>("label");
            caption.text = labels["home.gear.review.open"];
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption);
            var remove = bag.Require<GameButton>("remove").GetComponent<BindingMap>().Require<GameText>("label");
            remove.text = labels["home.gear.singleRemove"];
            PrefabUtility.RecordPrefabInstancePropertyModifications(remove);
            EquipmentBagLayout.Apply(bag);
        }
    }
}
