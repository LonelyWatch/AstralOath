using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        // Persist direct references once per surface. Cloning a reward row never clones the palette.
        static Sprite MaterialFrame(int grade) => Load<Sprite>(Common + "Textures/ItemCard/ItembgStuff" + grade + ".png");

        static void ConfigureItemFrames(BindingMap map)
        {
            var root = (RectTransform)map.transform;
            var art = (RectTransform)root.Find("ItemGrades") ?? Area(root, "ItemGrades", 0, 0, 1, 1);
            art.gameObject.SetActive(false);
            for (int grade = 1; grade <= 5; grade++)
            {
                var child = art.Find("Grade" + grade);
                var tile = child ? child.GetComponent<Image>() :
                    Picture(art, "Grade" + grade, null, 0, 0, 1, 1);
                tile.sprite = MaterialFrame(grade);
                AddRoomBinding(map, "rewardGrade" + grade, tile);
            }
            map.Validate();
        }

        public static void RefreshItemFrames()
        {
            foreach (var path in new[] {ItemTooltipPrefabPath, RewardNoticePath})
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    ConfigureItemFrames(root.GetComponent<BindingMap>());
                    if (!PrefabUtility.SaveAsPrefabAsset(root, path))
                        throw new System.IO.InvalidDataException("Failed to save " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            RefreshTowerRanks();
            HeroUiCollect.Synchronize();
        }
    }
}
