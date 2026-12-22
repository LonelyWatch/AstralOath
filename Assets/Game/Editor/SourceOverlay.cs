using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    // Gamma-authored backdrop art and its faint edge rules use this material.
    // Ordinary white control sprites and text retain their normal composition.
    public static class SourceOverlay
    {
        public const string MaterialPath = "Assets/Game/Common/Res/Materials/SourceOverlay.mat";
        public const string PanelMaterialPath = "Assets/Game/Common/Res/Materials/ReferencePanel.mat";

        // Opt in at authoring time. Never apply a display transfer to an entire canvas,
        // otherwise labels, icons and nested controls receive it a second time.
        public static void ApplyBackdrop(Image image)
        {
            const string path = "Assets/Game/Common/Res/Materials/ReferenceBackdrop.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material || !material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"))
                throw new InvalidOperationException("Missing reference background transfer in " + path);
            image.material = material;
        }

        // The frame and header share one material. Their tint and opacity belong to each Image.
        public static void ApplyPanel(Image image)
        {
            if (!image) throw new ArgumentNullException(nameof(image));
            var shader = Shader.Find("AstralOath/UI/SourceOverlay");
            if (!shader) throw new InvalidOperationException("Missing source overlay shader.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(PanelMaterialPath);
            bool create = !material;
            if (create) material = new Material(shader) { name = "ReferencePanel" };
            else if (material.shader != shader) material.shader = shader;
            material.DisableKeyword("RESULT_BANNER_GAMMA_FILTER");
            material.DisableKeyword("REFERENCE_BLACK_LEVEL");
            material.SetFloat("_GammaPremulFilter", 0);
            material.SetFloat("_ReferenceBlackLevel", 0);
            material.SetFloat("_UseOriginalTint", 0);
            material.SetFloat("_ReferencePanel", 1);
            material.EnableKeyword("REFERENCE_PANEL");
            if (create) AssetDatabase.CreateAsset(material, PanelMaterialPath);
            else EditorUtility.SetDirty(material);
            image.material = material;
        }

        public static void Apply(Image image)
        {
            var shader = Shader.Find("AstralOath/UI/SourceOverlay");
            if (!shader) throw new InvalidOperationException("Missing source overlay shader.");
            var color = (Color32)image.color;
            bool preserveTint = (color.r != 0 && color.r != 255) ||
                                (color.g != 0 && color.g != 255) || (color.b != 0 && color.b != 255);
            string name = color.r == 8 && color.g == 14 && color.b == 23 ? "SourceSkillInk" :
                color.r == 19 && color.g == 27 && color.b == 40 ? "SourceHeaderInk" :
                "SourceInk" + color.r.ToString("X2") + color.g.ToString("X2") + color.b.ToString("X2");
            string path = preserveTint ? "Assets/Game/Common/Res/Materials/" + name + ".mat" : MaterialPath;
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(shader) { name = preserveTint ? name : "SourceOverlay" };
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.shader != shader) { material.shader = shader; EditorUtility.SetDirty(material); }
            material.SetFloat("_UseOriginalTint", preserveTint ? 1 : 0);
            if (preserveTint) material.SetVector("_OriginalTint",new Vector4(color.r/255f,color.g/255f,color.b/255f,1));
            EditorUtility.SetDirty(material);
            image.material = material;
        }
    }
}
