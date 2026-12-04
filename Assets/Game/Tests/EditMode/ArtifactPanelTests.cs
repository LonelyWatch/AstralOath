#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class ArtifactPanelTests
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "5df659e978850ac4abd5aaa2b21c121a";
        static readonly string[] Ids = { "1605314349010620223", "7742597569692607282", "2624160867538615650", "3097037312945665026", "1537877822140464011", "5684308220254248304", "3467810910903401407", "5466228592040676380", "5307604371928552874", "1949629555419245435", "4760173533892068502", "3007098257031598142", "361220411101042643", "1058949175772902989", "7416447122957245239", "9155961497634971373", "6130218019653552237", "4494493224408104211", "78290318463348159", "4886122813311493331", "1713496049939042786", "2269719292673495647", "3832338760337961272", "7848595534392057361", "3624887391819778529", "4208763729896847260", "6807899606376873030", "8159322117234867994", "5283872000669348002", "4705651221835017532", "5054981983015622269", "1550187540272504930", "4628331825181931083", "4373375420669848516", "4664013046799896645", "3141165579713289388", "6114571077988832590", "4732838295870062957", "7754187189302258166" };
        [Test]
        public void ConnectedHeroPrefabFramesWholeHostAndKeepsItsNestedPage()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);
            var root=(GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                var page=root.GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment");
                var parent=page.transform.parent;var scene=root.scene;bool active=page.gameObject.activeSelf;
                Assert.That(PrefabUtility.GetOutermostPrefabInstanceRoot(page.gameObject),Is.SameAs(root));
                typeof(global::AstralOath.Editor.ArtifactPanelAuthor).GetMethod("ConfigureNew",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{page});
                Assert.That(page.transform.parent,Is.SameAs(parent),"The nested page cannot be reparented out of its connected prefab.");
                Assert.That(root.transform.parent,Is.Null);
                Assert.That(root.scene.handle,Is.EqualTo(scene.handle),"The complete connectedPrefab host must retain its original Scene handle.");
                Assert.That(root.scene,Is.EqualTo(scene));
                Assert.That(page.gameObject.activeSelf,Is.EqualTo(active));
                Assert.That(PrefabUtility.GetOutermostPrefabInstanceRoot(page.gameObject),Is.SameAs(root));
                var roles=page.Require<GameObject>("popup").GetComponentsInChildren<RectTransform>(true).Where(rect=>
                {
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                    return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original?original:rect,out string guid,out long id)&&guid==Guid&&Ids.Contains(id.ToString());
                }).ToArray();
                Assert.That(roles.Length,Is.EqualTo(39));
                foreach(var rect in roles)
                {
                    Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f));
                    Assert.That(rect.sizeDelta.x,Is.GreaterThan(0));Assert.That(rect.sizeDelta.y,Is.GreaterThan(0));
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        [Test]
        public void WornDialogFixedRolesUseCenterPoints()
        {
            var page = AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment");
            var popup = page.Require<GameObject>("popup"); var found = new Dictionary<string,RectTransform>();
            foreach (var rect in popup.GetComponentsInChildren<RectTransform>(true))
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : rect, out string guid, out long id) && guid == Guid && Ids.Contains(id.ToString())) found.Add(id.ToString(),rect);
            }
            Assert.That(found.Keys, Is.EquivalentTo(Ids), "All39 original fixed-dialog identities must remain present.");
            var failures = new List<string>();
            foreach (var pair in found)
                if (pair.Value.anchorMin != Vector2.one * .5f || pair.Value.anchorMax != Vector2.one * .5f) failures.Add(pair.Key + "/" + pair.Value.name);
            Assert.That(failures, Is.Empty, "Measured fixed Worn-dialog roles retain fractional position/size anchors.");
            page.Validate();
        }
    }
}
#endif
