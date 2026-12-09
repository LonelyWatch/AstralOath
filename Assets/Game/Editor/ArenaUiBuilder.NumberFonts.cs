using File = global::AstralOath.Editor.NameFiles;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static byte[] ReadNumberGlyph(string filename) =>
            File.ReadAllBytes(SourceOrigins.Resolve("SevenEpicRaw/img/" + filename));

        public static void GenerateNumberLabels()
        {
            EnhancementBitmapDigits();
            HeroLevelBitmapDigits();
            RetireMaximumImage(Common + "Prefab/HeroRosterCard.prefab", "rosterLevelMax");
            RetireMaximumImage(Home + "Res/Prefab/HeroInventory.prefab", "bagLevelMax");
            AssetDatabase.SaveAssets();
        }

        private static void RetireMaximumImage(string path, string key)
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(path)) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (var map in root.GetComponentsInChildren<BindingMap>(true))
                {
                    var serialized = new SerializedObject(map);
                    var entries = serialized.FindProperty("entries");
                    for (int i = 0; i < entries.arraySize; i++)
                    {
                        var entry = entries.GetArrayElementAtIndex(i);
                        if (entry.FindPropertyRelative("key").stringValue != key) continue;
                        var image = (Image)entry.FindPropertyRelative("component").objectReferenceValue;
                        entries.DeleteArrayElementAtIndex(i);
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        Object.DestroyImmediate(image.gameObject);
                        map.Validate();
                        changed = true;
                        break;
                    }
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void NameNumberAssets(TMP_FontAsset asset, string path)
        {
            string label = Path.GetFileNameWithoutExtension(AssetNamePaths.ResolveAsset(path));
            if (asset.name != label) { asset.name = label; EditorUtility.SetDirty(asset); }
            if (asset.material && asset.material.name != label + "Mat")
            {
                asset.material.name = label + "Mat";
                EditorUtility.SetDirty(asset.material);
            }
            foreach (var atlas in asset.atlasTextures)
                if (atlas && atlas.name != label + "Atlas")
                {
                    atlas.name = label + "Atlas";
                    EditorUtility.SetDirty(atlas);
                }
        }

        public static TMP_FontAsset HeroLevelBitmapDigits() =>
            BuildHeroLevelBitmapDigits(Common + "Fonts/HeroLevelDigits.asset");

        private static TMP_FontAsset BuildHeroLevelBitmapDigits(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing && existing.faceInfo.pointSize == 30 && existing.characterTable.Count >= 12 &&
                existing.material)
            {
                UseSourceNumberShader(existing);
                NameNumberAssets(existing, path);
                AddHeroMaximumGlyph(existing);
                return existing;
            }

            const int width = 21, height = 30, atlasWidth = 512, atlasHeight = 64;
            var atlas = new Texture2D(atlasWidth, atlasHeight, TextureFormat.RGBA32, false)
            {
                name = "HeroLevelDigits Atlas", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            atlas.SetPixels32(new Color32[atlasWidth * atlasHeight]);
            var glyphs = new List<Glyph>();
            var characters = new List<TMP_Character>();
            const string tokens = "0123456789/";
            for (int index = 0; index < tokens.Length; index++)
            {
                char token = tokens[index];
                string source = "hero_lv_" + (token == '/' ? "s" : token.ToString()) + ".png";
                var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!image.LoadImage(ReadNumberGlyph(source)) || image.width != width || image.height != height)
                        throw new InvalidDataException("Unexpected original hero numeral dimensions: " + source);
                    int x = 2 + index * (width + 2);
                    // Keep the complete source quad: its dark outline and
                    // asymmetrical transparent edges are part of the design.
                    atlas.SetPixels(x, 2, width, height, image.GetPixels());
                    var glyph = new Glyph(token, new GlyphMetrics(width, height, 0, height, 16),
                        new GlyphRect(x, 2, width, height), 1, 0);
                    glyphs.Add(glyph);
                    characters.Add(new TMP_Character(token, glyph));
                    if (index != 0) continue;
                    // TMP requires U+005F in the primary font. Reuse an actual
                    // horizontal source stroke rather than an empty placeholder.
                    int fullestRow = 0, fullestCount = -1;
                    for (int y = 0; y < height; y++)
                    {
                        int count = 0;
                        for (int xx = 0; xx < width; xx++) if (image.GetPixel(xx, y).a > .5f) count++;
                        if (count > fullestCount) { fullestCount = count; fullestRow = y; }
                    }
                    var stroke = image.GetPixels(0, fullestRow, width, 1);
                    atlas.SetPixels(280, 2, width, 1, stroke);
                    atlas.SetPixels(280, 3, width, 1, stroke);
                    var underline = new Glyph('_', new GlyphMetrics(width, 2, 0, -2, width),
                        new GlyphRect(280, 2, width, 2), 1, 0);
                    glyphs.Add(underline);
                    characters.Add(new TMP_Character('_', underline));
                }
                finally { Object.DestroyImmediate(image); }
            }
            atlas.Apply(false, false);
            var fontAsset = existing ? existing : ScriptableObject.CreateInstance<TMP_FontAsset>();
            var shader = SourceNumberShader();
            var material = new Material(shader) { name = "HeroLevelDigits Material", mainTexture = atlas };
            // SerializedObject.ApplyModifiedProperties invokes TMP OnValidate.
            // A cold-created font must already own its bitmap material there.
            fontAsset.material = material;
            if (existing)
                foreach (var subasset in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (subasset is Texture2D || subasset is Material) Object.DestroyImmediate(subasset, true);
            fontAsset.name = "HeroLevelDigits";
            fontAsset.faceInfo = new FaceInfo
            {
                familyName = "Epic Seven hero level bitmap", styleName = "Original", pointSize = height, scale = 1,
                lineHeight = height, ascentLine = height, capLine = 28, meanLine = 22, baseline = 0, descentLine = 0,
                underlineOffset = -2, underlineThickness = 2
            };
            fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;
            fontAsset.atlasTextures = new[] { atlas };
            fontAsset.glyphTable.Clear();
            fontAsset.characterTable.Clear();
            fontAsset.glyphTable.AddRange(glyphs);
            fontAsset.characterTable.AddRange(characters);
            var serialized = new SerializedObject(fontAsset);
            serialized.FindProperty("m_Version").stringValue = "1.1.0";
            serialized.FindProperty("m_AtlasWidth").intValue = atlasWidth;
            serialized.FindProperty("m_AtlasHeight").intValue = atlasHeight;
            serialized.FindProperty("m_AtlasRenderMode").intValue = (int)UnityEngine.TextCore.LowLevel.GlyphRenderMode.RASTER;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            fontAsset.ReadFontAssetDefinition();
            if (!existing) AssetDatabase.CreateAsset(fontAsset, path);
            AssetDatabase.AddObjectToAsset(atlas, fontAsset);
            AssetDatabase.AddObjectToAsset(material, fontAsset);
            NameNumberAssets(fontAsset, path);
            AddHeroMaximumGlyph(fontAsset);
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssetIfDirty(fontAsset);
            return fontAsset;
        }

        private static void AddHeroMaximumGlyph(TMP_FontAsset font)
        {
            if (font.characterLookupTable.ContainsKey('M')) return;
            const int x = 320, y = 2, width = 61, height = 30;
            var atlas = font.atlasTextures[0];
            foreach (var glyph in font.glyphTable)
            {
                var rect = glyph.glyphRect;
                if (rect.x < x + width && x < rect.x + rect.width && rect.y < y + height && y < rect.y + rect.height)
                    throw new InvalidDataException("The reserved MAX glyph region is occupied.");
            }
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!source.LoadImage(ReadNumberGlyph("hero_lv_max.png")) || source.width != width || source.height != height)
                    throw new InvalidDataException("Unexpected MAX glyph dimensions: hero_lv_max.png");
                atlas.SetPixels(x, y, width, height, source.GetPixels());
                atlas.Apply(false, false);
            }
            finally { Object.DestroyImmediate(source); }

            var maximum = new Glyph('M', new GlyphMetrics(width, height, 0, height, width),
                new GlyphRect(x, y, width, height), 1, 0);
            font.glyphTable.Add(maximum);
            font.characterTable.Add(new TMP_Character('M', maximum));
            font.ReadFontAssetDefinition();
            EditorUtility.SetDirty(atlas);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
        }

        private static Shader SourceNumberShader()
        {
            // The original Image uses UI/Default. TMP's bitmap shader snaps
            // vertices and squares alpha in a transparent RT; the strict GPU
            // comparison preserves coverage only with the original UI path.
            var shader = Shader.Find("AstralOath/UI/SourceBitmapNumber");
            if (!shader) throw new InvalidDataException("The original UI number shader is unavailable.");
            return shader;
        }

        private static void UseSourceNumberShader(TMP_FontAsset fontAsset)
        {
            var shader = SourceNumberShader();
            if (fontAsset.material.shader == shader && fontAsset.material.GetFloat("_Padding") == -1 &&
                fontAsset.material.GetFloat("_CullMode") == 0) return;
            // Keep the font, atlas and material subasset identities intact.
            fontAsset.material.shader = shader;
            fontAsset.material.SetColor("_Color", Color.white);
            // Old TMP material properties survive a shader switch. Reset them
            // explicitly instead of relying on the new shader's defaults.
            fontAsset.material.SetFloat("_Padding", -1);
            fontAsset.material.SetFloat("_CullMode", 0);
            EditorUtility.SetDirty(fontAsset.material);
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssetIfDirty(fontAsset);
        }
    }
}
