using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.BattleScene.Editor
{
    public static partial class BattleSceneBuilder
    {
        private const string SoulFramePath = HudTextures + "General/HeroSFrameAlly.png";

        // The recording uses inbattle_hud.csb's segmented guardian frame. This is
        // its original static frame; an unavailable guardian has no click target.
        private static void ConfigureSoulFrame(BindingMap map)
        {
            // Keep sbg1, sbg2, soul_gauge and n_sinsu together. The alternate
            // inbattle_hud_0 layout uses a different backing and slot spacing.
            var fill = map.Require<Image>("soulFill");
            var parent = fill.transform.parent;
            var backing = parent.Find(NodeLabel.Path("Ornament")).GetComponent<Image>();
            backing.sprite = Asset<Sprite>(HudTextures + "_game_hud_soulbg1.png");
            backing.color = new Color32(255, 255, 255, 153);
            Place(backing.rectTransform, 238.911f, 56.381f, 471f, 114f);
            Place((RectTransform)parent.Find(NodeLabel.Path("Track")), 213f, 29f, 390f, 37f);
            // The source loading bar is bottom-left anchored at (18,20).
            Place(fill.rectTransform, 18f + 368f / 2, 20f + 23f / 2, 368f, 23f);
            var existing = parent.Find(NodeLabel.Path("SoulFrame"));
            var image = existing ? existing.GetComponent<Image>() : null;
            if (existing && !image) throw new InvalidDataException("SoulFrame must be an existing UI Image.");
            if (!image)
            {
                var item = new GameObject(NodeLabel.Format("SoulFrame"), typeof(RectTransform), typeof(Image));
                item.transform.SetParent(parent, false);
                image = item.GetComponent<Image>();
            }
            var rect = image.rectTransform;
            const float diameter = 126f * .68f * 1.2f;
            Place(rect, 415.611f + .781f * 1.2f, 53.706f + 1.2f, diameter, diameter);
            image.sprite = Asset<Sprite>(SoulFramePath);
            image.color = Color.white;
            image.raycastTarget = false;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.enabled = true;
            image.gameObject.SetActive(true);

            void Place(RectTransform part, float x, float y, float width, float height)
            {
                part.anchorMin = part.anchorMax = Vector2.zero;
                part.pivot = Vector2.one * .5f;
                part.anchoredPosition3D = new Vector3(490f + x, y, 0f) * PixelScale;
                part.sizeDelta = new Vector2(width, height) * PixelScale;
                part.localScale = Vector3.one;
            }
        }

        // Updates only the existing HUD prefab. Scene instances inherit the
        // extra child without changing the scene's roster/audio/layout overrides.
        [MenuItem("Tools/战斗场景/补齐灵魂槽圆框")]
        public static void InstallSoulFrame()
        {
            string path = Prefabs + "BattleHud.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureSoulFrame(prefab.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(prefab, path))
                    throw new IOException("Unable to save " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            AssetDatabase.SaveAssets();
            Debug.Log("ASTRAL_BATTLE_SOUL_FRAME_READY");
        }
    }
}
