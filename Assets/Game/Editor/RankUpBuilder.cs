using AstralOath.Client.Common;
using AstralOath.Client.FoundationDemo;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;
using PrefabUtility = AstralOath.Editor.NamePrefabs;

namespace AstralOath.Editor
{
    public static class RankUpBuilder
    {
        public const string Path = "Assets/Game/Modules/FoundationDemo/Res/Prefab/RankUp.prefab";
        private const string Source = "Assets/Game/Modules/FoundationDemo/Res/RankUp/";
        public const string ArtPath = Source + "RankUpArt.asset";
        private const string Arrow = "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/Management/CmIconEtcarrow.png";

        [MenuItem("Tools/UI/生成 Rank 升级界面")]
        public static void Generate()
        {
            var art = BuildArt();
            var root = new GameObject("RankUp", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                var rect = (RectTransform)root.transform;
                Stretch(rect);
                var surface = QuantityUiBuilder.Box(rect, "Background", Vector2.zero, Vector2.zero);
                Stretch(surface);
                var background = surface.gameObject.AddComponent<RawImage>();
                background.texture = art.backdrop;
                background.raycastTarget = false;
                var inputRect = QuantityUiBuilder.Box(rect, "Continue", Vector2.zero, Vector2.zero);
                Stretch(inputRect);
                var input = inputRect.gameObject.AddComponent<Image>();
                input.color = Color.clear;
                var button = input.gameObject.AddComponent<GameButton>();
                button.targetGraphic = input;
                button.transition = Selectable.Transition.None;
                var audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;

                var font = QuantityUiBuilder.Load<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                var energy = BottomLabel("Energy", 159, 35);
                var continueLabel = BottomLabel("ContinueLabel", 121, 35);
                var arrow = QuantityUiBuilder.Box(rect, "Arrow", new Vector2(-4.5f, 45), new Vector2(33.75f, 22.5f))
                    .gameObject.AddComponent<Image>();
                arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = new Vector2(.5f, 0);
                arrow.rectTransform.anchoredPosition = new Vector2(-4.5f, 45);
                arrow.sprite = QuantityUiBuilder.Load<Sprite>(Arrow);
                arrow.color = new Color32(255, 255, 255, 165);
                arrow.raycastTarget = false;

                QuantityUiBuilder.Bind(root, ("background", background), ("arrow", arrow), ("audio", audio),
                    ("energy", energy), ("continue", button), ("continueLabel", continueLabel));
                PrefabUtility.SaveAsPrefabAsset(root, Path);
                UIViewRegistry.ValidatePrefab<RankUp>(QuantityUiBuilder.Load<GameObject>(Path));
                AssetDatabase.SaveAssets();

                GameText BottomLabel(string name, float y, float size)
                {
                    var text = QuantityUiBuilder.Text(rect, name, font, Vector2.zero, new Vector2(1110, 40), size);
                    text.color = new Color32(185, 195, 204, 255);
                    text.richText = false;
                    var label = text.rectTransform;
                    label.anchorMin = label.anchorMax = new Vector2(.5f, 0);
                    label.anchoredPosition = new Vector2(0, y);
                    return text;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static RankUpArt BuildArt()
        {
            var art = AssetDatabase.LoadAssetAtPath<RankUpArt>(ArtPath);
            if (!art)
            {
                art = ScriptableObject.CreateInstance<RankUpArt>();
                AssetDatabase.CreateAsset(art, ArtPath);
            }
            art.backdrop = QuantityUiBuilder.Load<Texture2D>(Source + "Backdrop.png");
            art.shade = QuantityUiBuilder.Load<Texture2D>("Assets/Game/Common/Res/Textures/Hud/Grow.png");
            art.emblemRig = QuantityUiBuilder.Load<TextAsset>(Source + "EmblemRig.json");
            art.emblemAtlas = QuantityUiBuilder.Load<TextAsset>(Source + "EmblemAtlas.txt");
            art.emblemPage = QuantityUiBuilder.Load<Texture2D>(Source + "EmblemPage.png");
            art.digitRig = QuantityUiBuilder.Load<TextAsset>(Source + "DigitRig.json");
            art.digitAtlas = QuantityUiBuilder.Load<TextAsset>(Source + "DigitAtlas.txt");
            art.digitPage = QuantityUiBuilder.Load<Texture2D>(Source + "DigitPage.png");
            art.particles = QuantityUiBuilder.Load<TextAsset>(Source + "Particles.json");
            art.particlePage = QuantityUiBuilder.Load<Texture2D>(Source + "ParticlePage.png");
            art.backdropShader = QuantityUiBuilder.Load<Shader>(Source + "BackdropComposite.shader");
            art.cue = QuantityUiBuilder.Load<AudioClip>(Source + "RankCue.wav");
            EditorUtility.SetDirty(art);
            return art;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
