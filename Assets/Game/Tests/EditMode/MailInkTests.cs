using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class MailInkTests
    {
        private const string Mail = "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab";
        private const string Pop = "Assets/Game/Common/Res/Prefab/RewardNotice.prefab";

        [TestCase(Mail, "rewardQuantity0", 255)]
        [TestCase(Mail, "rewardCloseLabel", 102)]
        [TestCase(Pop, "quantity", 255)]
        [TestCase(Pop, "closeLabel", 102)]
        public void SourceOutsideOutlineKeepsTheWhiteGlyphFace(string path, string key, int opacity)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            var text = prefab.GetComponent<BindingMap>().Require<GameText>(key);
            Check(text, opacity);
            if (path == Mail && key == "rewardQuantity0")
                for (int index = 1; index < 20; index++)
                    Check(prefab.GetComponent<BindingMap>().Require<GameText>("rewardQuantity" + index), 255);
            if (path == Pop && key == "quantity")
                Check(prefab.GetComponent<BindingMap>().Require<BindingMap>("itemTemplate").Require<GameText>("quantity"), 255);
        }

        private static void Check(GameText text, int opacity)
        {
            // msgbox_rewards.csb uses regular daum.ttf with an external RGB26 1px
            // outline. TMP's centered outline increases the face threshold by
            // OutlineWidth; equal FaceDilate cancels that erosion of the glyph.
            Assert.That(text.fontStyle, Is.EqualTo(FontStyles.Normal));
            Assert.That((Color32)text.color, Is.EqualTo(new Color32(255, 255, 255, (byte)opacity)));
            var ink = text.fontSharedMaterial;
            Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(ink.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
            float faceThresholdShift = ink.GetFloat(ShaderUtilities.ID_OutlineWidth)
                - ink.GetFloat(ShaderUtilities.ID_FaceDilate);
            if(ink.name=="RewardCount")
                Assert.That(faceThresholdShift,Is.InRange(-.08f,-.02f),"数量字面应稍微加粗，保留原有外描边。");
            else Assert.That(faceThresholdShift, Is.EqualTo(0).Within(.0001f));
            var face = ink.GetColor(ShaderUtilities.ID_FaceColor);
            Assert.That(face, Is.EqualTo(Color.white));
            var outline = ink.GetColor(ShaderUtilities.ID_OutlineColor);
            var expected = ((Color)new Color32(26, 26, 26, 255)).linear;
            Assert.That(outline.r, Is.EqualTo(expected.r).Within(.0001f));
            Assert.That(outline.g, Is.EqualTo(expected.g).Within(.0001f));
            Assert.That(outline.b, Is.EqualTo(expected.b).Within(.0001f));
        }
    }
}
