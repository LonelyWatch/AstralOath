using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string HeroSkillButtonPath = Common + "Prefab/HeroSkillButton.prefab";

        public static void GeneratePotionAndGrowthPresentation()
        {
            GenerateHeroAvatarControls();
            GenerateSquadRosters();
            GenerateGrowthEntryPages();
            BuildInformationPrefab(true);
            BuildInformationPrefab(false);
            AssetDatabase.SaveAssets();
        }

        private static void BuildHeroSkillButton()
        {
            var root = Root("HeroSkillButton");
            var button = Button(root, null, Color.clear);
            var icon = Picture(root, "Skill icon", null, -.06f, -.018f, 1.12f, 1.12f, true);
            var soul = Picture(root, "Soul burn", CommonArt("cm_icon_star_s"), .84f, .77f, .18f, .29f, true);
            var enhancement = Prefab(root,"NotificationBadge",.645f,-.056f,.412f,.326f);
            enhancement.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement.gameObject);
            Bind(root, ("button",button), ("icon",icon), ("soul",soul), ("enhancement",enhancement.GetComponent<BindingMap>()));
            SkillAnchorAuthor.ConfigureSkill(root.GetComponent<BindingMap>());
            UIViewRegistry.ValidatePrefab<HeroSkillButton>(root.gameObject);
            Save(root.gameObject, HeroSkillButtonPath);
        }

        // Source skill_icon/hud_skill place the painted icon and its frames at
        // different coordinates to account for each PNG's transparent padding.
        // Keep this as an instance override: information and potion cards use
        // the default button layout above.
        private static void PlaceSourceSkillArt(Image image, float rootSize,
            float centerX, float centerY, float width, float height)
        {
            Place(image.rectTransform, (centerX-width*.5f)/rootSize,
                1f-(centerY+height*.5f)/rootSize, width/rootSize, height/rootSize);
            image.preserveAspect=false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(image.rectTransform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(image);
        }

        private static Material CombatPowerInk(TMP_FontAsset font) =>
            FontOutlinePreset(Common+"Materials/DinmedPowerOutline.mat",font,new Color32(191,191,191,255),.19f,.08f);

        private static Material FontOutlinePreset(string path, TMP_FontAsset source, Color color, float width, float faceDilate=0f)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            var material = existing ? existing : new Material(source.material);
            material.name = System.IO.Path.GetFileNameWithoutExtension(path);
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor(ShaderUtilities.ID_OutlineColor, color.linear);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, faceDilate);
            if (existing) EditorUtility.SetDirty(material);
            else AssetDatabase.CreateAsset(material,path);
            return material;
        }
    }
}
