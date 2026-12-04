#if UNITY_EDITOR
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorBadgeTests
    {
        const string Path="Assets/Game/Common/Res/Prefab/NotificationBadge.prefab";

        [Test]
        public void EnhancementTextUsesTheFixedAuthoredGroupAndKeepsItsBitmapIdentity()
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("fc3dae0edbad437d8f6855644e86ec78"));
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var group=map.Require<RectTransform>("sourceGroup");var label=map.Require<GameText>("label");
            Assert.That(group.sizeDelta,Is.EqualTo(new Vector2(66,45)));
            Assert.That(group.anchorMin,Is.EqualTo(new Vector2(1,.5f)));Assert.That(group.anchorMax,Is.EqualTo(group.anchorMin));
            Assert.That(label.rectTransform.parent,Is.SameAs(group));
            var settings=new SerializedObject(map.Require<AuthoredHeightLayout>("scaleLayout"));
            Assert.That(settings.FindProperty("content").objectReferenceValue,Is.SameAs(group));
            Assert.That(settings.FindProperty("authoredHeight").floatValue,Is.EqualTo(45));
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(label.font,out string fontGuid,out long _),Is.True);
            Assert.That(fontGuid,Is.EqualTo("0651fa256f580e9459deea743c0cadc0"));
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(label.fontSharedMaterial,out string materialGuid,out long materialId),Is.True);
            Assert.That(materialGuid,Is.EqualTo(fontGuid));Assert.That(materialId,Is.EqualTo(-5472464950738906744L));
            Assert.That(label.fontSize,Is.EqualTo(29.07f).Within(.001f));Assert.That(label.fontStyle,Is.EqualTo(FontStyles.Normal));
            Assert.That(label.characterSpacing,Is.Zero);Assert.That(label.enableAutoSizing,Is.False);
            Assert.That(label.alignment,Is.EqualTo(TextAlignmentOptions.CenterGeoAligned));
            Assert.That(label.geometrySortingOrder,Is.EqualTo(VertexSortingOrder.Reverse));
            Center(label.rectTransform,new Vector2(60.06f,40.5f),Vector2.zero);
        }

        [Test]
        public void UnreadVariantKeepsItsOwnFullGroupRectangleWhenTheBaseTextIsFixed()
        {
            var entry=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab").GetComponent<BindingMap>();
            var unread=entry.Require<BindingMap>("unreadBadge");
            var label=unread.Require<GameText>("label");var group=unread.Require<RectTransform>("sourceGroup");
            Assert.That(group.sizeDelta,Is.EqualTo(new Vector2(66,45)));
            Assert.That(label.fontSize,Is.EqualTo(25.83f).Within(.001f));
            Assert.That(label.characterSpacing,Is.Zero);Assert.That(label.alignment,Is.EqualTo(TextAlignmentOptions.Center));
            Assert.That(label.enableAutoSizing,Is.False);
            var rect=label.rectTransform;
            Assert.That(rect.rect.width,Is.EqualTo(66).Within(.001f));Assert.That(rect.rect.height,Is.EqualTo(45).Within(.001f));
            Assert.That(rect.anchoredPosition,Is.EqualTo(new Vector2(-1.5f,3.75f)));
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.zero));Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one));
            Assert.That(rect.sizeDelta,Is.EqualTo(Vector2.zero),"An explicit zero override must prevent inheriting the base text's new fixed size into this legitimate full-group fill.");
        }

        [Test]
        public void NarrowBadgeGeneratorKeepsTheEquipmentSlotAndItsMetaUntouched()
        {
            var method=typeof(AstralOath.Editor.ArenaUiBuilder).GetMethod("GenerateNotificationBadge",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static);
            Assert.That(method,Is.Not.Null,"Provide the narrow shared-badge entry instead of regenerating equipment slots or pages.");
            string slot=System.IO.Path.Combine(Application.dataPath,"Game/Common/Res/Prefab/EquipmentSlot.prefab");
            var bytes=System.IO.File.ReadAllBytes(slot);var meta=System.IO.File.ReadAllBytes(slot+".meta");
            method.Invoke(null,null);method.Invoke(null,null);
            CollectionAssert.AreEqual(bytes,System.IO.File.ReadAllBytes(slot));CollectionAssert.AreEqual(meta,System.IO.File.ReadAllBytes(slot+".meta"));
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("fc3dae0edbad437d8f6855644e86ec78"));
        }

        static void Center(RectTransform rect,Vector2 size,Vector2 position)
        {
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f),"The bitmap text belongs to a concrete authored group, not an anchor span.");
            Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f));Assert.That(rect.pivot,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.sizeDelta.x,Is.EqualTo(size.x).Within(.001f));Assert.That(rect.sizeDelta.y,Is.EqualTo(size.y).Within(.001f));
            Assert.That(rect.anchoredPosition,Is.EqualTo(position));
        }
    }
}
#endif
