using System;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    // Convert original Cocos text units into the held TMP font's SDF units.
    // Each use owns a persistent profile; the source font and its material stay untouched.
    public static class SourceTextAuthor
    {
        const string Fonts="Assets/Game/Common/Res/Fonts/";
        public static void Apply(GameText text,float sourceSize,float sourceScale,float outlinePixels,
            Color outlineColor,string materialName,float designScale=1.5f)
        {
            if(!text)throw new ArgumentNullException(nameof(text));
            if(sourceSize<=0||sourceScale<=0||designScale<=0||outlinePixels<0)throw new ArgumentOutOfRangeException(nameof(sourceSize));
            if(string.IsNullOrEmpty(materialName)||materialName.Length>20||materialName[0]<'A'||materialName[0]>'Z')throw new ArgumentException("Material profile requires a PascalCase ASCII name.",nameof(materialName));
            foreach(char c in materialName)if(!(c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'))throw new ArgumentException("Material profile requires a PascalCase ASCII name.",nameof(materialName));
            var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Fonts+"EpicSeven.asset");
            if(!font||!font.material)throw new InvalidOperationException("The verified original source font is required.");
            float gradient=font.material.GetFloat("_GradientScale"),ratio=font.material.GetFloat("_ScaleRatioA");
            if(gradient<=0||ratio<=0)throw new InvalidOperationException("The source font SDF gradient and ratio must be positive.");
            string path=Fonts+materialName+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material){material=new Material(font.material){name=materialName};AssetDatabase.CreateAsset(material,path);}
            else material.CopyPropertiesFromMaterial(font.material);
            // The held SDF advances16/255 per atlas pixel at GradientScale8.
            // Cocos strokes extend outside the original face; TMP outlines center
            // on the edge. Split the requested outer width and preserve the face.
            float stroke=font.faceInfo.pointSize*outlinePixels/(2*sourceSize*gradient*ratio);
            material.SetFloat("_OutlineWidth",stroke);
            material.SetFloat("_FaceDilate",stroke);
            // Source UI colors are sRGB; TMP material uniforms follow the project's
            // linear shader contract, matching the existing profile-name author.
            material.SetColor("_OutlineColor",QualitySettings.activeColorSpace==ColorSpace.Linear?outlineColor.linear:outlineColor);
            if(outlinePixels>0)material.EnableKeyword("OUTLINE_ON");else material.DisableKeyword("OUTLINE_ON");
            EditorUtility.SetDirty(material);AssetDatabase.SaveAssetIfDirty(material);
            text.font=font;text.fontSharedMaterial=material;text.fontSize=sourceSize*sourceScale*designScale;
            text.fontStyle=FontStyles.Normal;text.enableAutoSizing=false;
        }
    }
}
