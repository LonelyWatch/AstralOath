using System;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    // The pages own their source geometry and contents. Only the original alpha
    // artwork, slicing and composition are shared; this is not a business popup.
    public static class ResultBannerArt
    {
        public const string SpritePath="Assets/Game/Common/Res/RewardNotice/RewardBanner.png";
        public const string MaterialPath="Assets/Game/Common/Res/Materials/ResultBanner.mat";
        public const float SourceScale=1.5f;

        public static void Apply(Image image,byte opacity=255)
        {
            if(!image)throw new ArgumentNullException(nameof(image));
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            if(!sprite)throw new InvalidOperationException("Missing original result banner artwork.");
            image.sprite=sprite;
            image.type=Image.Type.Sliced;
            image.pixelsPerUnitMultiplier=1/SourceScale;
            image.color=new Color32(255,255,255,opacity);
            var shader=Shader.Find("AstralOath/UI/SourceOverlay");
            if(!shader)throw new InvalidOperationException("Missing source result composition shader.");
            var material=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool create=!material;
            if(create)material=new Material(shader){name="ResultBanner"};
            else if(material.shader!=shader)material.shader=shader;
            material.SetFloat("_GammaPremulFilter",1);
            material.SetFloat("_UseOriginalTint",0);
            material.EnableKeyword("RESULT_BANNER_GAMMA_FILTER");
            if(create)AssetDatabase.CreateAsset(material,MaterialPath);
            else EditorUtility.SetDirty(material);
            image.material=material;
        }

        public static void Rule(Image image,byte opacity)
        {
            if(!image)throw new ArgumentNullException(nameof(image));
            image.type=Image.Type.Sliced;
            image.pixelsPerUnitMultiplier=1/SourceScale;
            image.color=new Color32(255,255,255,opacity);
            SourceOverlay.Apply(image);
        }
    }
}
