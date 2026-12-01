using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceRefTests
    {
        private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
        private readonly List<Object> owned = new List<Object>();
        private Type sourceKeys;
        private FieldInfo cache;
        private object previous;

        [SetUp]
        public void InstallIsolatedNameFixture()
        {
            sourceKeys = RequiredType("AstralOath.Client.Common.SourceAssetKey, AstralOath.Client.Common");
            cache = sourceKeys.GetField("names", PrivateStatic);
            Assert.That(cache, Is.Not.Null, "The source-name cache is private and restored after every test.");
            previous = cache.GetValue(null);
            var fixture = Call(sourceKeys, "Parse", null,
                "{\"Entries\":[{\"Name\":\"DeathPage\",\"Source\":\"death_page_01\"}," +
                "{\"Name\":\"AttackIcon\",\"Source\":\"stic_att_up\"}," +
                "{\"Name\":\"UiConfirm\",\"Source\":\"ui_confirm\"}," +
                "{\"Name\":\"WhiteDigits\",\"Source\":\"EquipmentEnhancementDigits\"}]}");
            cache.SetValue(null, fixture);
        }

        [TearDown]
        public void RestoreSourceCacheAndReleaseObjects()
        {
            if (cache != null) cache.SetValue(null, previous);
            for (int index = owned.Count - 1; index >= 0; index--)
                if (owned[index]) Object.DestroyImmediate(owned[index]);
            owned.Clear();
            cache = null;
            previous = null;
        }

        [TestCase("Texture")]
        [TestCase("Sprite")]
        [TestCase("TextAsset")]
        [TestCase("AudioClip")]
        public void RealUnityObjectsKeepTheOriginalSourceIdentityAfterCanonicalRename(string kind)
        {
            var original = Make(kind, "death_page_01");
            var renamed = Make(kind, "DeathPage");
            Assert.That(Call(sourceKeys, "Of", null, original), Is.EqualTo("death_page_01"));
            Assert.That(Call(sourceKeys, "Of", null, renamed), Is.EqualTo("death_page_01"));
            Assert.That(renamed.name, Is.EqualTo("DeathPage"), "Resolving identity must not mutate the Unity asset.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeathPresentationTextureDictionaryUsesOriginalSourceKeys(bool canonical)
        {
            var type = RequiredType("AstralOath.Client.BattleScene.BattleUnitPresentationProfile, AstralOath.Client.BattleScene");
            var profile = Keep(ScriptableObject.CreateInstance(type));
            var texture = (Texture2D)Make("Texture", canonical ? "DeathPage" : "death_page_01");
            type.GetField("DeathTextures").SetValue(profile, new[] { texture });
            var textures = (IDictionary)Call(type, "CreateDeathTextures", profile);
            Assert.That(textures.Contains("death_page_01"), Is.True);
            Assert.That(textures["death_page_01"], Is.SameAs(texture));
            Assert.That(textures.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StatusManifestResolvesTheSameSpriteBeforeAndAfterCanonicalRename(bool canonical)
        {
            var type = RequiredType("AstralOath.Client.BattleScene.BattleUnitPresentationProfile, AstralOath.Client.BattleScene");
            var profile = Keep(ScriptableObject.CreateInstance(type));
            var kindType = RequiredType("AstralOath.Shared.Battle.BattleStatusKind, AstralOath.Battle");
            object kind = Enum.GetValues(kindType).GetValue(0);
            var manifest = Keep(new TextAsset("{\"statuses\":[{\"kind\":\"" + kind +
                "\",\"group\":\"Buff\",\"asset\":\"stic_att_up.png\"}]}"));
            var sprite = (Sprite)Make("Sprite", canonical ? "AttackIcon" : "stic_att_up");
            type.GetField("StatusManifest").SetValue(profile, manifest);
            type.GetField("StatusGlyphs").SetValue(profile, new[] { sprite });
            var art = Call(type, "CreateStatusArt", profile);
            object[] args = { kind, null };
            Assert.That(Call(art.GetType(), "TryGet", art, args), Is.True);
            Assert.That(args[1].GetType().GetField("Icon").GetValue(args[1]), Is.SameAs(sprite));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AudioLeaseAddressKeepsItsOriginalStableKey(bool canonical)
        {
            var clip = (AudioClip)Make("AudioClip", canonical ? "UiConfirm" : "ui_confirm");
            Assert.That(UiAudioPlayback.ClipAddress(clip.name), Is.EqualTo("ui/audio/ui_confirm"));
            Assert.That(clip.name, Is.EqualTo(canonical ? "UiConfirm" : "ui_confirm"));
        }

        [TestCase("Valid")]
        [TestCase("DuplicateText")]
        [TestCase("WrongShader")]
        public void EquipmentPlayerVerificationChecksTheLiveSingleSourceFont(string mutation)
        {
            var canvas = Keep(new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("SourceBadgeCanvas"), typeof(RectTransform), typeof(Canvas)));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/NotificationBadge.prefab");
            Assert.That(prefab, Is.Not.Null);
            var instance = Keep(Object.Instantiate(prefab, canvas.transform, false));
            var badge = instance.GetComponent<BindingMap>();
            new NotificationBadgeBinder(badge).Set(false, 15);
            var label = badge.Require<GameText>("label");
            if (mutation == "DuplicateText")
            {
                var extra = Keep(new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("DuplicateDigits"), typeof(RectTransform)));
                extra.transform.SetParent(instance.transform, false);
                var duplicate = extra.AddComponent<GameText>();
                duplicate.font = label.font;
                duplicate.fontSharedMaterial = label.fontSharedMaterial;
                duplicate.text = "1";
            }
            else if (mutation == "WrongShader")
            {
                var material = Keep(new Material(label.fontSharedMaterial));
                material.shader = Shader.Find("UI/Default");
                label.fontSharedMaterial = material;
            }
            var type = RequiredType("AstralOath.Client.FoundationDemo.StartupNavigation, AstralOath.Client.FoundationDemo");
            if (mutation == "Valid") Assert.DoesNotThrow(() => Call(type, "VerifyDigitText", null, badge));
            else Assert.Throws<InvalidDataException>(() => Call(type, "VerifyDigitText", null, badge));
        }

        [TestCase("ui_confirm", "UiConfirm")]
        [TestCase("UiConfirm", "UiConfirm")]
        [TestCase("death_page_01", "DeathPage")]
        [TestCase("unchanged", "unchanged")]
        [TestCase("", "")]
        [TestCase(null, null)]
        public void RuntimeResourceLoadsResolveThePhysicalLabelWithoutChangingTheStableSourceKey(string source, string physical)
        {
            Assert.That(Call(sourceKeys, "LabelFor", null, source), Is.EqualTo(physical));
        }

        private Object Make(string kind, string name)
        {
            Object item;
            switch (kind)
            {
                case "Texture": item = Keep(new Texture2D(2, 2)); break;
                case "Sprite":
                    var texture = Keep(new Texture2D(2, 2));
                    item = Keep(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
                    break;
                case "TextAsset": item = Keep(new TextAsset("source fixture")); break;
                case "AudioClip": item = Keep(AudioClip.Create(name, 32, 1, 8000, false)); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            item.name = name;
            return item;
        }

        private T Keep<T>(T item) where T : Object { owned.Add(item); return item; }

        private static Type RequiredType(string name)
        {
            var type = Type.GetType(name);
            Assert.That(type, Is.Not.Null, name);
            return type;
        }

        private static object Call(Type type, string name, object instance, params object[] args)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic |
                (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            var method = type.GetMethod(name, flags);
            Assert.That(method, Is.Not.Null, type.FullName + "." + name);
            try { return method.Invoke(instance, args); }
            catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
        }
    }
}
