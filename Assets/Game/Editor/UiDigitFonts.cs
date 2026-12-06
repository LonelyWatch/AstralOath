using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class UiDigitFonts
    {
        private const string Battle = "Assets/Game/Modules/BattleScene/";
        private const string Draft = "Assets/Game/Modules/Arena/";
        private const string ScoreSource = Draft + "Res/Textures/Draft/";
        private const string ScoreOutput = "Assets/Game/Common/Res/Fonts/ScoreClockDigits.asset";
        private const string StatusOutput = Battle + "Res/Fonts/BattleStatusDigits.asset";
        private const string ComboOutput = Battle + "Res/Fonts/BattleComboDigits.asset";

        public static void Generate()
        {
            GenerateScore();
            GenerateBattle();
        }

        public static void GenerateBattle()
        {
            var unit = RequiredAsset(Battle + "Res/Configs/UnitPresentation.asset");
            BindBattleDigits(unit.targetObject);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(unit.targetObject);

            var roster = RequiredAsset(Battle + "Res/Roster/Shared.asset");
            RemoveSprites(roster.FindProperty("sprites"), @"^(?:itxt_num[1-4]_b|game_eff_dmg_p[0-9])$");
            Save(roster);
            RetireActorPreviewDigit();
        }

        public static void BindBattleDigits(Object profile)
        {
            var status = Status();
            var combo = Combo();
            var unit = new SerializedObject(profile);
            unit.FindProperty("StatusFont").objectReferenceValue = status;
            unit.FindProperty("ComboFont").objectReferenceValue = combo;
            unit.FindProperty("StatusDigits").ClearArray();
            unit.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void RetireActorPreviewDigit()
        {
            const string path = Battle + "Res/Prefab/BattleActor.prefab";
            var actor = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var preview = actor.transform.Find(AstralOath.Client.Core.NodeLabel.Path("StatusTemplate/Level"))
                    .GetComponent<UnityEngine.UI.Image>();
                if (!preview.sprite && !preview.enabled) return;
                preview.sprite = null;
                preview.enabled = false;
                PrefabUtility.SaveAsPrefabAsset(actor, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(actor); }
        }

        public static void GenerateScore()
        {
            var score = Score();
            var draft = RequiredAsset(Draft + "Configs/ArenaDraftArt.asset").targetObject;
            BindDraftScore(draft, score);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(draft);
            var online = RequiredAsset(Battle + "Configs/AstralOathOnlineTransition.asset");
            online.FindProperty("hudScoreFont").objectReferenceValue = score;
            RemoveSprites(online.FindProperty("hudSprites"), @"^score_[0-9]$");
            Save(online);
        }

        private static void RemoveSprites(SerializedProperty sprites, string pattern)
        {
            var artwork = Enumerable.Range(0, sprites.arraySize)
                .Select(index => sprites.GetArrayElementAtIndex(index).objectReferenceValue)
                .Where(sprite => !Regex.IsMatch(SourceAssetKey.Of(sprite), pattern, RegexOptions.CultureInvariant)).ToArray();
            sprites.arraySize = artwork.Length;
            for (int index = 0; index < artwork.Length; index++)
                sprites.GetArrayElementAtIndex(index).objectReferenceValue = artwork[index];
        }

        public static void BindDraftScore(Object asset, TMP_FontAsset font)
        {
            var data = new SerializedObject(asset);
            data.FindProperty("scoreFont").objectReferenceValue = font;
            data.FindProperty("ScoreDigits").ClearArray();
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        public static TMP_FontAsset Score()
        {
            const int pageHeight = 256;
            var existing = NameAssetDb.LoadAssetAtPath<TMP_FontAsset>(ScoreOutput);
            if (existing && existing.atlasTexture && existing.atlasTexture.format == TextureFormat.RGBA32 &&
                existing.atlasTexture.height == pageHeight) return existing;

            var source = ReadImage(ScoreSource + "score_atlas.png");
            Texture2D page = null;
            try
            {
                if (source.height < pageHeight) throw new InvalidDataException("Invalid original score atlas height.");
                page = new Texture2D(source.width, pageHeight, TextureFormat.RGBA32, false);
                var pixels = new Color32[page.width * page.height];
                Array.Copy(source.GetPixels32(), (source.height - page.height) * source.width, pixels, 0, pixels.Length);
                page.SetPixels32(pixels);
                page.Apply(false, false);

                const int digitHeight = 100;
                var glyphs = new List<Glyph>();
                foreach (string line in NameFiles.ReadAllText(ScoreSource + "score.fnt.txt").Split('\n'))
                {
                    if (!line.StartsWith("char ", StringComparison.Ordinal)) continue;
                    int unicode = Metric(line, "id");
                    if (unicode is (< '0' or > '9') and not '-') continue;
                    int width = Metric(line, "width"), height = Metric(line, "height");
                    int x = Metric(line, "x"), y = page.height - Metric(line, "y") - height;
                    if (x < 0 || y < 0 || x + width > page.width || y + height > page.height)
                        throw new InvalidDataException("A score glyph exceeds the retained source atlas area.");
                    if (unicode == '-') unicode = '_';
                    glyphs.Add(new Glyph((uint)unicode,
                        new GlyphMetrics(width, height, Metric(line, "xoffset"), digitHeight - Metric(line, "yoffset"), Metric(line, "xadvance")),
                        new GlyphRect(x, y, width, height), 1f, 0));
                }
                return Save(ScoreOutput, page, glyphs, digitHeight, existing);
            }
            finally
            {
                Object.DestroyImmediate(source);
                if (page && !EditorUtility.IsPersistent(page)) Object.DestroyImmediate(page);
            }
        }

        public static TMP_FontAsset Status() => Assemble(StatusOutput, "itxt_num");
        public static TMP_FontAsset Combo() => Assemble(ComboOutput, "game_eff_dmg_p");

        private static TMP_FontAsset Assemble(string output, string input)
        {
            var existing = NameAssetDb.LoadAssetAtPath<TMP_FontAsset>(output);
            if (existing) return existing;
            var images = new Texture2D[10];
            Texture2D page = null;
            try
            {
                for (int i = 0; i < images.Length; i++)
                {
                    string name = input + i.ToString(CultureInfo.InvariantCulture) + ".png";
                    images[i] = DecodeImage(ArenaUiBuilder.ReadNumberGlyph(name), name);
                }
                int glyphHeight = images.Max(image => image.height);
                int cellWidth = images.Max(image => image.width) + 4;
                int cellHeight = glyphHeight + 4;
                int atlasWidth = Mathf.NextPowerOfTwo(cellWidth * 5), atlasHeight = Mathf.NextPowerOfTwo(cellHeight * 2);
                page = new Texture2D(atlasWidth, atlasHeight, TextureFormat.RGBA32, false);
                page.SetPixels32(new Color32[atlasWidth * atlasHeight]);
                var glyphs = new List<Glyph>();
                for (int i = 0; i < images.Length; i++)
                {
                    var image = images[i];
                    int x = 2 + i % 5 * cellWidth, y = 2 + i / 5 * cellHeight;
                    page.SetPixels32(x, y, image.width, image.height, image.GetPixels32());
                    glyphs.Add(new Glyph((uint)('0' + i), new GlyphMetrics(image.width, image.height, 0, image.height, image.width),
                        new GlyphRect(x, y, image.width, image.height), 1f, 0));
                }

                // TMP requests an underline even for plain text. Use a real row from the zero.
                var stroke = images[0];
                var row = Enumerable.Range(0, stroke.height)
                    .OrderByDescending(y => stroke.GetPixels(0, y, stroke.width, 1).Count(pixel => pixel.a > .5f)).First();
                glyphs.Add(new Glyph('_', new GlyphMetrics(stroke.width, 1, 0, -2, stroke.width),
                    new GlyphRect(2, 2 + row, stroke.width, 1), 1f, 0));
                page.Apply(false, false);
                return Save(output, page, glyphs, glyphHeight);
            }
            finally
            {
                foreach (var image in images) if (image) Object.DestroyImmediate(image);
                if (page && !EditorUtility.IsPersistent(page)) Object.DestroyImmediate(page);
            }
        }

        private static TMP_FontAsset Save(string output, Texture2D page, List<Glyph> glyphs, int height, TMP_FontAsset existing = null)
        {
            if (glyphs.Count != 11 || glyphs.Select(glyph => glyph.index).Distinct().Count() != glyphs.Count)
                throw new InvalidDataException("Expected ten decimal glyphs and an underline in " + output);
            string name = Path.GetFileNameWithoutExtension(output);
            var shader = Shader.Find("AstralOath/UI/SourceBitmapNumber");
            if (!shader) throw new InvalidDataException("Missing SourceBitmapNumber shader.");
            if (existing && existing.atlasTexture)
            {
                var persisted = existing.atlasTexture;
                if (!persisted.Reinitialize(page.width, page.height, page.format, false))
                    throw new InvalidDataException("Could not update the saved numeric font atlas " + output);
                persisted.SetPixels32(page.GetPixels32());
                persisted.Apply(false, false);
                page = persisted;
            }
            page.name = name + "Atlas";
            page.filterMode = FilterMode.Bilinear;
            page.wrapMode = TextureWrapMode.Clamp;
            var material = existing && existing.material ? existing.material : new Material(shader);
            material.name = name + "Mat";
            material.mainTexture = page;
            var font = existing ? existing : ScriptableObject.CreateInstance<TMP_FontAsset>();
            font.name = name;
            font.material = material;
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.atlasTextures = new[] { page };
            font.faceInfo = new FaceInfo
            {
                familyName = name, styleName = "Bitmap", pointSize = height, lineHeight = height,
                ascentLine = height, capLine = height, scale = 1, underlineOffset = -2, underlineThickness = 1
            };
            font.glyphTable.Clear();
            font.characterTable.Clear();
            font.glyphTable.AddRange(glyphs);
            font.characterTable.AddRange(glyphs.Select(glyph => new TMP_Character(glyph.index, font, glyph)));
            var serialized = new SerializedObject(font);
            serialized.FindProperty("m_Version").stringValue = "1.1.0";
            serialized.FindProperty("m_AtlasWidth").intValue = page.width;
            serialized.FindProperty("m_AtlasHeight").intValue = page.height;
            serialized.FindProperty("m_AtlasRenderMode").intValue = (int)UnityEngine.TextCore.LowLevel.GlyphRenderMode.RASTER;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            font.ReadFontAssetDefinition();
            if (!existing) NameAssetDb.CreateAsset(font, output);
            if (!EditorUtility.IsPersistent(page)) NameAssetDb.AddObjectToAsset(page, font);
            if (!EditorUtility.IsPersistent(material)) NameAssetDb.AddObjectToAsset(material, font);
            EditorUtility.SetDirty(page);
            EditorUtility.SetDirty(material);
            EditorUtility.SetDirty(font);
            NameAssetDb.SaveAssets();
            return font;
        }

        private static Texture2D ReadImage(string path) => DecodeImage(NameFiles.ReadAllBytes(path), path);

        private static Texture2D DecodeImage(byte[] png, string path)
        {
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (image.LoadImage(png)) return image;
            Object.DestroyImmediate(image);
            throw new InvalidDataException("Could not decode numeral source " + path);
        }

        private static int Metric(string line, string key) =>
            int.Parse(Regex.Match(line, $@"\b{key}=(-?\d+)").Groups[1].Value, CultureInfo.InvariantCulture);

        private static SerializedObject RequiredAsset(string path)
        {
            var asset = NameAssetDb.LoadAssetAtPath<ScriptableObject>(path);
            return new SerializedObject(asset ? asset : throw new InvalidDataException("Missing numeric backing asset " + path));
        }

        private static void Save(SerializedObject config)
        {
            config.ApplyModifiedPropertiesWithoutUndo();
            if (EditorUtility.IsPersistent(config.targetObject))
                UnityEditor.AssetDatabase.SaveAssetIfDirty(config.targetObject);
        }
    }
}
