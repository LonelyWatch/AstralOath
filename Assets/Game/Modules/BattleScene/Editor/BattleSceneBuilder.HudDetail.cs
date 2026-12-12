using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using PrefabUtility=global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.BattleScene.Editor
{
    public static partial class BattleSceneBuilder
    {
        private const string AutoLabelFontPath=Module+"/Res/Fonts/BattleAutoLabel.asset";

        private static TMP_FontAsset AutoLabelFont()
        {
            var existing=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AutoLabelFontPath);
            if(existing)
            {
                existing.atlasTexture.name="AutoLabelAtlas";existing.material.name="AutoLabelMaterial";
                EditorUtility.SetDirty(existing.atlasTexture);EditorUtility.SetDirty(existing.material);
                return existing;
            }
            var source=Asset<Font>("Assets/Game/Common/Res/Fonts/MailCount.ttf");
            var label=TMP_FontAsset.CreateFontAsset(source,72,6,GlyphRenderMode.SDFAA,128,128,AtlasPopulationMode.Dynamic,false);
            if(!label||!label.TryAddCharacters("A_ "))throw new InvalidDataException("Unable to bake the original Dinmed auto label.");
            label.name="BattleAutoLabel";label.atlasPopulationMode=AtlasPopulationMode.Static;
            label.atlasTexture.name="AutoLabelAtlas";label.material.name="AutoLabelMaterial";
            AssetDatabase.CreateAsset(label,AutoLabelFontPath);
            AssetDatabase.AddObjectToAsset(label.atlasTexture,label);AssetDatabase.AddObjectToAsset(label.material,label);
            return label;
        }

        private static void ConfigureHudDetails(BindingMap map)
        {
            // inbattle_hud_0.csb: n_soul is at source X490; the source has no amount/capacity caption.
            map.Require<GameText>("soulCount").gameObject.SetActive(false);
            var soul=map.Require<Image>("soulFill").transform.parent;
            void Geometry(RectTransform rect,float x,float y,float width,float height)
            {
                rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=Vector2.one*.5f;
                rect.anchoredPosition3D=new Vector3(x,y,0)*PixelScale;
                rect.sizeDelta=new Vector2(width,height)*PixelScale;rect.localScale=Vector3.one;
            }
            var ornament=soul.Find(NodeLabel.Path("Ornament")).GetComponent<Image>();
            ornament.sprite=Asset<Sprite>(HudTextures+"game_hud_soulbg1.png");
            Geometry(ornament.rectTransform,490f+236.911f,55.381f,471f,114f);
            Geometry((RectTransform)soul.Find(NodeLabel.Path("Track")),490f+208.605f,29.088f,390f,37f);
            Geometry(map.Require<Image>("soulFill").rectTransform,490f+194.008f,25.119f,350f,10f);

            // inbattle_topbar.csb: n_top_auto/A is a separate Dinmed text over the arrow PNG.
            var button=map.Require<GameButton>("auto");
            var node=button.transform.Find(NodeLabel.Path("AutoLabel"));
            GameText letter;
            if(node)
            {
                letter=node.GetComponent<GameText>();
                if(!letter)throw new InvalidDataException("AutoLabel must remain a GameText.");
            }
            else
            {
                var item=new GameObject(NodeLabel.Format("AutoLabel"),typeof(RectTransform));
                item.transform.SetParent(button.transform,false);letter=item.AddComponent<GameText>();
            }
            var labelRect=letter.rectTransform;
            labelRect.anchorMin=labelRect.anchorMax=labelRect.pivot=Vector2.one*.5f;
            labelRect.anchoredPosition3D=Vector3.zero;labelRect.localScale=Vector3.one;
            labelRect.sizeDelta=new Vector2(19,31)*(.68f*PixelScale);
            letter.font=AutoLabelFont();letter.fontSharedMaterial=letter.font.material;
            letter.fontSize=24f*.68f*PixelScale;letter.fontStyle=FontStyles.Normal;
            letter.alignment=TextAlignmentOptions.Center;letter.margin=Vector4.zero;
            letter.text="A";letter.richText=false;letter.enableWordWrapping=false;letter.enableAutoSizing=false;
            letter.overflowMode=TextOverflowModes.Overflow;letter.color=Color.white;
            letter.raycastTarget=false;letter.enabled=true;letter.gameObject.SetActive(true);
        }

        [MenuItem("Tools/战斗场景/修正原版HUD细节")]
        public static void InstallHudDetails()
        {
            var path=Prefabs+"BattleHud.prefab";
            var prefab=PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureHudDetails(prefab.GetComponent<BindingMap>());
                if(!PrefabUtility.SaveAsPrefabAsset(prefab,path))throw new IOException("Unable to save "+path);
            }
            finally{PrefabUtility.UnloadPrefabContents(prefab);}
            AssetDatabase.SaveAssets();
            Debug.Log("ASTRAL_BATTLE_HUD_DETAILS_READY");
        }
    }
}
