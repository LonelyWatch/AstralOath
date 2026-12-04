#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class EnhanceMatTests
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        static readonly string[] Ids = {
            "6085128032194323285", "3515217125478448669", "6010401297472720482", "11535727101677872", "322108078846775107", "3998081787753481440", "1902325890310366015", "7997478789518908546", "1064823705991285497", "4027993608999787289", "2915101170662933005", "5233779096877229183", "2816634124138772654", "4990124275664958237", "6335271532131392665", "4651409136434007471", "1074268927325094241", "8064249365949252539", "1668147050488426631", "8440034482473419326", "5348310489913144742", "4824631665802673063", "6852877870778714485", "66073834239137630", "3428099821358497355", "8319012653458046882", "2179902136728010684", "171283478042558381", "7947539102134602", "948747917930503054", "27759555639137376", "2841975131737314761", "5038150753714482037", "1252871896835216889", "6332217232066440304", "3090819683434389493", "5822605238484322100", "5524184898269388802", "3857567804986743778", "9204444638428069798", "4139125975573405127", "6790538822931501859", "994307098430036403", "5387711773704709958", "4426641353285859059", "7266515067775207762", "2771503560579029271", "4006272561198717409"
        };
        static readonly string[] Rows = {
            "2841975131737314761", "994307098430036403", "7266515067775207762", "2771503560579029271"
        };
        [Test]
        public void SemanticRowsAndSlotsOwnCanonicalRects()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Page); Assert.That(root, Is.Not.Null);
            Assert.That(Ids.Distinct().Count(), Is.EqualTo(48));
            var rects = new Dictionary<string, RectTransform>();
            foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect, out string guid, out long id) && guid == Guid && Ids.Contains(id.ToString())) rects.Add(id.ToString(), rect);
            Assert.That(rects.Keys, Is.EquivalentTo(Ids));
            var errors = new List<string>();
            var layouts = root.GetComponents<LayoutGroup>().Where(layout => layout.GetType().FullName == "AstralOath.Client.Common.EnhanceMatLayout").ToArray();
            if (layouts.Length != 1) errors.Add("The original root must own exactly one semantic material LayoutGroup.");
            foreach (var rect in rects)
            {
                var anchor = new Vector2(Rows.Contains(rect.Key) ? 1 : .5f, .5f);
                if (!rect.Value.anchorMin.Equals(anchor) || !rect.Value.anchorMax.Equals(anchor)) errors.Add(rect.Key + "/" + rect.Value.name + " expected " + anchor + " actual " + rect.Value.anchorMin + ".." + rect.Value.anchorMax);
            }
            Assert.That(errors, Is.Empty);
            layouts[0].CalculateLayoutInputHorizontal(); layouts[0].CalculateLayoutInputVertical();
            Assert.That(new[] { layouts[0].minWidth, layouts[0].preferredWidth, layouts[0].flexibleWidth, layouts[0].minHeight, layouts[0].preferredHeight, layouts[0].flexibleHeight }, Is.All.EqualTo(0), "The owner never requests extra parent space.");
        }
        [TestCase(false)]
        [TestCase(true)]
        public void AuthoredFrameRetainsPrefabSceneAndCallbackFailure(bool fail)
        {
            var root = PrefabUtility.LoadPrefabContents(Page); var scene = root.scene; int sceneRootCount = scene.GetRootGameObjects().Length;
            var rect = (RectTransform)root.transform;
            var min = rect.anchorMin; var max = rect.anchorMax; var delta = rect.sizeDelta; var position = rect.anchoredPosition3D;
            var type = Type.GetType("AstralOath.Editor.EnhanceLayoutAuthor, AstralOath.Client.Editor", true);
            var method = type.GetMethod("WithFrame", BindingFlags.Static | BindingFlags.NonPublic);
            var sentinel = new InvalidOperationException("FrameCallbackSentinel");
            try
            {
                Action action = () =>
                {
                    Assert.That(root.scene, Is.EqualTo(scene), "Temporary authoring parents must stay inside the loaded prefab scene.");
                    if (fail) throw sentinel;
                };
                if (fail)
                {
                    var error = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, new object[] { rect, action }));
                    Assert.That(error.InnerException, Is.SameAs(sentinel), "Cleanup must retain the original callback exception.");
                }
                else method.Invoke(null, new object[] { rect, action });
                Assert.That(root.scene, Is.EqualTo(scene)); Assert.That(root.transform.parent, Is.Null);
                Assert.That(scene.GetRootGameObjects().Length, Is.EqualTo(sceneRootCount), "Temporary frame must be removed.");
                Assert.That(rect.anchorMin, Is.EqualTo(min)); Assert.That(rect.anchorMax, Is.EqualTo(max));
                Assert.That(rect.sizeDelta, Is.EqualTo(delta)); Assert.That(rect.anchoredPosition3D, Is.EqualTo(position));
            }
            finally
            {
                // Keep a failed fixture unloadable too; no prefab is saved in this test.
                if (root && root.scene != scene) { root.transform.SetParent(null, false); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene); }
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
