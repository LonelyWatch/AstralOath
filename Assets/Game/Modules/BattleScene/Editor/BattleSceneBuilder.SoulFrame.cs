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
            var parent = map.Require<Image>("soulFill").transform.parent;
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
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition3D = new Vector3((490f + 415.611f + .781f * 1.2f) * PixelScale, (53.706f + 1f * 1.2f) * PixelScale, 0f);
            rect.sizeDelta = Vector2.one * (126f * .68f * 1.2f * PixelScale);
            rect.localScale = Vector3.one;
            image.sprite = Asset<Sprite>(SoulFramePath);
            image.color = Color.white;
            image.raycastTarget = false;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.enabled = true;
            image.gameObject.SetActive(true);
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
