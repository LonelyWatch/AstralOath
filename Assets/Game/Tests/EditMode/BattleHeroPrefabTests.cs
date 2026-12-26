using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using System;
using System.Reflection;
using Object = UnityEngine.Object;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.Tests
{
    public sealed class BattleHeroPrefabTests
    {
        [Test]
        public void OverheadHudHasNoCombatReadinessStrip()
        {
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab");
            Assert.That(hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness")), Is.Not.Null, "Keep the separate turn-order rail.");
            foreach (string side in new[] { "Allies", "Enemies" })
                Assert.That(hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/" + side)).childCount, Is.Zero,
                    "The shared HUD owns attachment points, not eight copied actor markers.");
            var actor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleActor.prefab");
            var owner = actor.GetComponent("BattleActorStatusTemplate");
            Assert.That(owner, Is.Not.Null, "The actor prefab owns its status template and presentation profile.");
            var data = new SerializedObject(owner);
            var marker = data.FindProperty("markerTemplate").objectReferenceValue as RectTransform;
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.IsChildOf(actor.transform), Is.True);
            Assert.That(marker.gameObject.activeSelf, Is.False, "The source template must never render in the world.");
            Assert.That(marker.GetComponentsInChildren<Canvas>(true), Is.Empty);
            Assert.That(marker.GetComponentsInChildren<AstralOath.Client.Common.BindingMap>(true), Is.Empty);
            Assert.That(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness")), Is.Null);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame")).GetComponent<UnityEngine.UI.Image>().sprite),
                Is.EqualTo("game_hud_bar_bg_n"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Shield Fill")).GetComponent<UnityEngine.UI.Image>().sprite),
                Is.EqualTo("game_hud_bar_sh"));
            Assert.That(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Shield Fill")).gameObject.activeSelf, Is.False);
            Assert.That(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame/Status Icons")), Is.Not.Null);
            Assert.That(data.FindProperty("profile").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void CurrentActorNameUsesThePackagedOriginalChineseGlyphs()
        {
            const string path = "Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab";
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var name = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Active Unit/Active Name")).GetComponent<AstralOath.Client.Common.GameText>();
            Assert.That(name.font.faceInfo.familyName, Is.EqualTo("EpicSeven"));
            Assert.That(name.color, Is.EqualTo(Color.white));
            Assert.That(name.fontSize, Is.EqualTo(36f), "The 24-point unit plate maps from 720 to 1080.");
            var nameMaterial = name.fontSharedMaterial;
            Assert.That(nameMaterial.mainTexture, Is.SameAs(name.font.atlasTexture));
            Assert.That(nameMaterial.GetColor(TMPro.ShaderUtilities.ID_OutlineColor), Is.EqualTo(Color.black));
            Assert.That(nameMaterial.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
            var ordinary = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar/Wave")).GetComponent<AstralOath.Client.Common.GameText>();
            // CreateHud explicitly binds the wave counter to the same packaged CJK asset.
            Assert.That(ordinary.font, Is.SameAs(AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/Game/Common/Res/Fonts/EpicSeven.asset")));
            Assert.That(System.Array.ConvertAll(AssetDatabase.GetDependencies(path), global::AstralOath.Editor.AssetNamePaths.Original),
                Does.Contain("Assets/Game/Common/Res/Fonts/EpicSeven.ttf"));
            foreach (char glyph in "尤贝乌斯")
                Assert.That(name.font.HasCharacter(glyph, false, true), Is.True, glyph.ToString());
        }

        [Test]
        public void OlderProfilesUseTheSameEffectWordStrokeAsThePackagedMaterial()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            var material = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Game/Modules/BattleScene/Res/Fonts/BattleEffectWordOutline.mat");
            var marker = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Test status"), typeof(RectTransform));
            try
            {
                var type = Type.GetType("AstralOath.Client.BattleScene.BattleEffectWords, AstralOath.Client.BattleScene", true);
                using var words = (IDisposable)Activator.CreateInstance(type, marker.transform, font, null);
                type.GetMethod("Show").Invoke(words, new object[] { "额外回合", null, false });
                var caption = marker.GetComponentInChildren<AstralOath.Client.Common.GameText>();
                float width = caption.fontSharedMaterial.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth);
                Assert.That(width, Is.InRange(.17f, .22f));
                Assert.That(width, Is.EqualTo(material.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth)).Within(.001f));
                Assert.That(caption.fontSharedMaterial.GetFloat(TMPro.ShaderUtilities.ID_FaceDilate), Is.EqualTo(.29f).Within(.001f));
            }
            finally { Object.DestroyImmediate(marker); }
        }

        [Test]
        // 验证状态词与图标的真实字形及回收，无参数，返回 void，覆盖显隐和不同长度。
        public void ActorEffectWordsKeepSeparateRowsAndFollowTheProjectedStatusMarker()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleActor.prefab");
            var actor = Object.Instantiate(prefab);
            var hud = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("HUD"), typeof(RectTransform), typeof(Canvas));
            IDisposable words = null;
            try
            {
                var owner = actor.GetComponent("BattleActorStatusTemplate");
                var marker = (GameObject)owner.GetType().GetMethod("CreateMarker").Invoke(owner,
                    new object[] { hud.transform, "Unit" });
                var layer = (RectTransform)marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Effect Words"));
                Assert.That(layer, Is.Not.Null, "The effect words must use the actor's projected prefab marker.");
                var profile = owner.GetType().GetProperty("Profile").GetValue(owner);
                var font = (TMPro.TMP_FontAsset)profile.GetType().GetField("EffectWordFont").GetValue(profile);
                Assert.That(font && font.name == "EpicSeven", Is.True, "Use the original UI font.");

                var type = Type.GetType("AstralOath.Client.BattleScene.BattleEffectWords, AstralOath.Client.BattleScene", true);
                var outline = (Material)profile.GetType().GetField("EffectWordOutline").GetValue(profile);
                Assert.That(outline, Is.Not.Null);
                Assert.That(outline.shader.name, Is.EqualTo("TextMeshPro/Distance Field"),
                    "Use the outline rendered by the base SDF pass in both editor and player.");
                Assert.That(outline.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth), Is.InRange(.17f, .22f));
                Assert.That(outline.GetColor(TMPro.ShaderUtilities.ID_OutlineColor), Is.EqualTo(Color.black));
                Assert.That(outline.mainTexture, Is.SameAs(font.atlasTexture));
                words = (IDisposable)Activator.CreateInstance(type, (RectTransform)marker.transform, font, outline);
                object[] popup = { "抵抗", null, false };
                var statusIcon = AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/stic_silence.png");
                Assert.That(statusIcon, Is.Not.Null);
                marker.SetActive(false);
                type.GetMethod("Show").Invoke(words, popup);
                type.GetMethod("Show").Invoke(words, new object[] { "中毒", statusIcon, false });
                marker.SetActive(true);
                type.GetMethod("Tick").Invoke(words, new object[] { .09f });
                Assert.That(layer.childCount, Is.EqualTo(2), "Two nearby status events remain separate lines.");
                var first = (RectTransform)layer.GetChild(0);
                var second = (RectTransform)layer.GetChild(1);
                var caption = first.GetComponentInChildren<AstralOath.Client.Common.GameText>();
                Assert.That(first.anchoredPosition.y - second.anchoredPosition.y,
                    Is.GreaterThan(caption.fontSize), "Adjacent words must clear each other as soon as they become readable.");
                var captionWithIcon = second.GetComponentInChildren<AstralOath.Client.Common.GameText>();
                var icon = second.Find(global::AstralOath.Client.Core.NodeLabel.Path("Icon")).GetComponent<UnityEngine.UI.Image>();
                Assert.That(caption.raycastTarget, Is.False);
                Assert.That(caption.fontSharedMaterial, Is.SameAs(outline));
                Assert.That(((Color32)caption.color).r, Is.GreaterThanOrEqualTo(240));
                Assert.That(((Color32)caption.color).g, Is.GreaterThanOrEqualTo(210));
                Assert.That(caption.fontStyle, Is.EqualTo(TMPro.FontStyles.Normal), "Use the weight from the original font face.");
                Assert.That(captionWithIcon.rectTransform.anchoredPosition.x,
                    Is.EqualTo(caption.rectTransform.anchoredPosition.x).Within(.01f),
                    "An accompanying icon must not shift its caption out of the actor's column.");
                float iconRight = icon.rectTransform.anchoredPosition.x + icon.rectTransform.rect.width / 2;
                float captionLeft = captionWithIcon.rectTransform.anchoredPosition.x - captionWithIcon.rectTransform.rect.width / 2;
                Assert.That(iconRight, Is.LessThan(captionLeft), "Keep a visible gap between the icon and the caption.");
                captionWithIcon.ForceMeshUpdate();
                iconRight = icon.rectTransform.anchoredPosition.x + icon.rectTransform.rect.width / 2;
                Assert.That(captionWithIcon.textInfo.characterInfo[0].bottomLeft.x-iconRight, Is.GreaterThan(1f),
                    "首次在演出隐藏血条时生成的状态词也应给图标预留空间。");
                var prior = second.position;
                marker.transform.localPosition += Vector3.right * 60f;
                marker.transform.localScale *= 1.2f;
                Assert.That(second.position, Is.Not.EqualTo(prior));
                Assert.That(second.lossyScale.x, Is.EqualTo(1.2f).Within(.01f));

                type.GetMethod("Tick").Invoke(words, new object[] { 2f });
                Assert.That(first.gameObject.activeSelf || second.gameObject.activeSelf, Is.False);
                type.GetMethod("Show").Invoke(words, popup);
                Assert.That(layer.childCount, Is.EqualTo(2), "Expired labels are reused.");
                type.GetMethod("Clear").Invoke(words, null);
                Assert.That(first.gameObject.activeSelf || second.gameObject.activeSelf, Is.False);
                foreach(bool visible in new[]{false,true})
                foreach(string value in new[]{"中毒","深渊王冠","速度值提升","中毒"})
                {
                    marker.SetActive(visible);
                    type.GetMethod("Show").Invoke(words, new object[]{value,statusIcon,value=="深渊王冠"});
                    marker.SetActive(true);
                    type.GetMethod("Tick").Invoke(words,new object[]{.09f});
                    Canvas.ForceUpdateCanvases();
                    var actual=layer.GetComponentInChildren<AstralOath.Client.Common.GameText>();
                    actual.ForceMeshUpdate();
                    var badge=actual.transform.parent.GetComponentInChildren<UnityEngine.UI.Image>().rectTransform;
                    float edge=badge.anchoredPosition.x+badge.rect.width/2;
                    Assert.That(actual.textInfo.characterCount,Is.EqualTo(value.Length));
                    float LeftEdge()
                    {
                        var glyph=actual.textInfo.characterInfo[0];
                        Assert.That(glyph.isVisible,Is.True);
                        return actual.rectTransform.anchoredPosition.x+
                            actual.textInfo.meshInfo[glyph.materialReferenceIndex].vertices[glyph.vertexIndex].x;
                    }
                    float left=LeftEdge();
                    Assert.That(left-edge,Is.GreaterThan(1f),value+" 图标被首字覆盖，创建时可见="+visible);
                    // 模拟字形或备用字体晚于首次排版。首次宽度只容纳一个字，重建网格后仍不能压住头一个字。
                    actual.overflowMode=TMPro.TextOverflowModes.Overflow;
                    actual.characterSpacing+=100f;
                    actual.ForceMeshUpdate();
                    left=LeftEdge();
                    edge=badge.anchoredPosition.x+badge.rect.width/2;
                    Assert.That(left-edge,Is.GreaterThan(1f),value+" 按实际字形重新排版后必须给图标留出间距");
                    actual.characterSpacing-=100f;
                    type.GetMethod("Clear").Invoke(words,null);
                }
            }
            finally { words?.Dispose(); Object.DestroyImmediate(hud); Object.DestroyImmediate(actor); }
        }

        [Test]
        public void ActorStatusTemplateCreatesIndependentMarkersUnderTheSharedCanvas()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleActor.prefab");
            var actor = Object.Instantiate(prefab);
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Shared Canvas"), typeof(RectTransform), typeof(Canvas));
            try
            {
                var owner = actor.GetComponent("BattleActorStatusTemplate");
                Assert.That(owner, Is.Not.Null);
                var create = owner.GetType().GetMethod("CreateMarker");
                Assert.That(create, Is.Not.Null);
                var first = (GameObject)create.Invoke(owner, new object[] { canvas.transform, "01 Front" });
                var second = (GameObject)create.Invoke(owner, new object[] { canvas.transform, "02 Lower" });
                Assert.That(first.name, Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("01 Front")));
                Assert.That(first.transform.parent, Is.SameAs(canvas.transform));
                Assert.That(first.activeSelf && second.activeSelf, Is.True);
                Assert.That(first, Is.Not.SameAs(second));
                first.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<UnityEngine.UI.Image>().fillAmount = .25f;
                Assert.That(second.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<UnityEngine.UI.Image>().fillAmount, Is.EqualTo(1f));
                Assert.That(actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("StatusTemplate")).gameObject.activeSelf, Is.False);
                Assert.That(canvas.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1), "Markers reuse the root canvas.");
            }
            finally { Object.DestroyImmediate(canvas); Object.DestroyImmediate(actor); }
        }

        [Test]
        public void AuthoredShieldAndStatusContainerAreReusedAndSurvivePresenterDisposal()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleActor.prefab");
            var actor = Object.Instantiate(prefab);
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Shared Canvas"), typeof(RectTransform), typeof(Canvas));
            var camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Camera"), typeof(Camera)).GetComponent<Camera>();
            IDisposable healthPresenter = null, iconsPresenter = null;
            try
            {
                var owner = actor.GetComponent("BattleActorStatusTemplate");
                Assert.That(owner, Is.Not.Null);
                var marker = (GameObject)owner.GetType().GetMethod("CreateMarker").Invoke(owner,
                    new object[] { canvas.transform, "01 Front" });
                var frame = (RectTransform)marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame"));
                var health = marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<UnityEngine.UI.Image>();
                var shield = health.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shield Fill"));
                var icons = frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Status Icons"));
                var profile = owner.GetType().GetProperty("Profile").GetValue(owner);
                var statusArt = profile.GetType().GetMethod("CreateStatusArt", flags).Invoke(profile, null);
                var statusType = Type.GetType("AstralOath.Client.BattleScene.BattleUnitStatusPresentation, AstralOath.Client.BattleScene", true);
                healthPresenter = (IDisposable)Activator.CreateInstance(statusType, (RectTransform)marker.transform, health,
                    actor.transform, (Func<Vector3>)(() => actor.transform.position + Vector3.up), camera, null, 10);
                var iconsType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusIcons, AstralOath.Client.BattleScene", true);
                iconsPresenter = (IDisposable)Activator.CreateInstance(iconsType, frame, statusArt, 3, null);
                Assert.That(health.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shield Fill")), Is.SameAs(shield));
                Assert.That(health.transform.Cast<Transform>().Count(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("Shield Fill")), Is.EqualTo(1));
                Assert.That(frame.Cast<Transform>().Count(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("Status Icons")), Is.EqualTo(1));
                var effect = Activator.CreateInstance(typeof(BattleStatusSnapshot), flags, null,
                    new object[] { BattleStatusKind.AttackUp, 2, 5000 }, null);
                iconsType.GetMethod("Apply").Invoke(iconsPresenter, new[] { effect });
                Assert.That(icons.childCount, Is.EqualTo(1));
                iconsPresenter.Dispose(); iconsPresenter = null;
                healthPresenter.Dispose(); healthPresenter = null;
                Assert.That(frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Status Icons")), Is.SameAs(icons));
                Assert.That(icons.childCount, Is.Zero, "Release runtime icons without deleting the authored container.");
                Assert.That(health.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shield Fill")), Is.SameAs(shield));
                Assert.That(shield.gameObject.activeSelf, Is.False);
            }
            finally
            {
                iconsPresenter?.Dispose(); healthPresenter?.Dispose();
                Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(canvas); Object.DestroyImmediate(actor);
            }
        }

        [Test]
        public void EightAuthoredSlotsUseOneIdentityNeutralPrefab()
        {
            const string module = "Assets/Game/Modules/BattleScene";
            string prefabPath = module + "/Res/Prefab/BattleActor.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null);
            const string actorType = "BattlePreviewActor";
            var template = new SerializedObject(prefab.GetComponent(actorType));
            Assert.That(template.FindProperty("heroId").stringValue, Is.Empty);
            Assert.That(template.FindProperty("skeleton").objectReferenceValue, Is.Null);

            string scenePath = module + "/Scenes/BattleScene.unity";
            var scene = SceneManager.GetSceneByPath(scenePath);
            bool ownsScene = !scene.IsValid() || !scene.isLoaded;
            if (ownsScene) scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var units = scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                var catalogAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(module + "/Configs/battle-catalog.json");
                Assert.That(catalogAsset, Is.Not.Null);
                var catalog = JsonUtility.FromJson<BattleCatalogData>(catalogAsset.text);
                var knownHeroes = new HashSet<string>(catalog.heroes.Select(hero => hero.id));

                foreach (string side in new[] { "Allies", "Enemies" })
                {
                    var team = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(side));
                    Assert.That(team.childCount, Is.EqualTo(4));
                    foreach (Transform slot in team)
                    {
                        var actor = slot.Cast<Transform>().Select(child => child.GetComponent(actorType)).Single(item => item);
                        Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(actor.gameObject), Is.SameAs(prefab));
                        string hero = new SerializedObject(actor).FindProperty("heroId").stringValue;
                        Assert.That(knownHeroes, Does.Contain(hero), slot.name);
                    }
                }
            }
            finally
            {
                if (ownsScene) EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }
}
