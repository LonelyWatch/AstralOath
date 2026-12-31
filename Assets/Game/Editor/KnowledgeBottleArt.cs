using System;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.UI;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    // 同一张项目原图提供商品和通用物品两种图框。只调整精灵区域，不改动原图像素或资源 GUID。
    public static class KnowledgeBottleArt
    {
        internal const string Path = "Assets/Game/Common/Res/Textures/ItemIcon/ShopProductEf500B.png";
        private const string SourceGuid = "621fb8c90d3e446093188e89d53600f1";
        private const string ProductName = "ShopProductEf500B";
        private const string ItemName = "KnowledgeBottle";

        internal static Sprite Item => Read(ItemName);
        internal static Sprite Product => Read(ProductName);

        // name 为精灵名，返回同一张纹理中的唯一 Sprite。资源缺失时阻止作者继续保存。
        private static Sprite Read(string name) => AssetDatabase.LoadAllAssetsAtPath(Path)
            .OfType<Sprite>().Single(image => image.name == name);

        // 无参数，返回 void。商品图沿用原边距，物品格与相邻三档神器材料均采用 116 × 128。
        private static void Slice()
        {
            if (AssetDatabase.AssetPathToGUID(Path) != SourceGuid) throw new InvalidDataException(Path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (width != 167 || height != 158) throw new InvalidDataException("Knowledge bottle artwork dimensions changed.");
            var frames = new[]
            {
                new SpriteRect { name = ProductName, spriteID = new GUID("71c39f952d0a407fb525c3f4bc433edf"),
                    rect = new Rect(0, 0, width, height), alignment = SpriteAlignment.Center, pivot = Vector2.one * .5f },
                new SpriteRect { name = ItemName, spriteID = new GUID("67a2d03d6e9149efb721765a3fa7f9bd"),
                    rect = new Rect(25, 13, 116, 128), alignment = SpriteAlignment.Center, pivot = Vector2.one * .5f }
            };
            var factories = new SpriteDataProviderFactories();
            factories.Init();
            importer.spriteImportMode = SpriteImportMode.Multiple;
            var data = factories.GetSpriteEditorDataProviderFromObject(importer);
            data.InitSpriteEditorDataProvider();
            data.SetSpriteRects(frames);
            data.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(
                frames.Select(frame => new SpriteNameFileIdPair(frame.name, frame.spriteID)).ToArray());
            data.Apply();
            importer.SaveAndReimport();
        }

        // path 为现有预制，set 只更新指定图像引用。返回 void，离开前卸载编辑场景。
        private static void UpdatePrefab(string path, Action<GameObject> set)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                set(root);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) throw new IOException(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // 无参数，返回 void。按图集目录重新计算知识罐的收集归属，不碰其他资源。
        private static void SyncCollector()
        {
            var setting = AssetBundleCollectorSettingData.Setting;
            var current = setting.Packages.Single(x => x.PackageName == "Foundation").Groups
                .Single(x => x.GroupName == "UiAtlasDependencies").Collectors;
            var next = UiAtlasPackRule.CreateGroup().Collectors;
            var item = next.Single(x => x.CollectorGUID == SourceGuid);
            current.RemoveAll(x => x.CollectorGUID == SourceGuid);
            int position = current.FindLastIndex(x => x.UserData == item.UserData &&
                string.CompareOrdinal(x.CollectPath, Path) < 0);
            if (position < 0) throw new InvalidDataException("Shared item atlas missing.");
            current.Insert(position + 1, item);
            EditorUtility.SetDirty(setting);
            AssetDatabase.SaveAssetIfDirty(setting);
        }

        // 无参数，返回 void。仅同步知识罐的图框和引用，其他既有奖励按各自作者维护。
        [MenuItem("Tools/UI/同步知识罐图标")]
        public static void Synchronize()
        {
            Slice();
            var item = Item;
            var product = Product;
            const string home = "Assets/Game/Modules/Home/Res/";
            var art = AssetDatabase.LoadAssetAtPath<RookieRewardArt>(home + "Attendance/RookieRewardArt.asset");
            art.items.Single(x => x.key == "bottle").icon = item;
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssetIfDirty(art);
            UpdatePrefab(ArenaUiBuilder.MailWindowPath, root =>
                root.GetComponent<BindingMap>().Require<Image>("art_bottle").sprite = item);
            UpdatePrefab(home + "Prefab/HeroInventory.prefab", root =>
                root.GetComponentsInChildren<Image>(true).Single(x => x.name == "Bottle").sprite = item);
            UpdatePrefab("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab", root =>
            {
                var icons = root.GetComponentsInChildren<Image>(true);
                icons.Single(x => x.name == "ShopProductEf500B").sprite = product;
                icons.Single(x => x.name == "RewardBottle").sprite = item;
            });
            SyncCollector();
        }
    }
}
