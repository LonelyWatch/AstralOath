using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    // Read actual authored prefabs. Source values are from the frozen CSB font audit;
    // no implementation helper is referenced, so the first run measures the existing product.
    public sealed class SourceOutlineTests
    {
        [Test] public void DungeonGeneralTabRetainsItsOriginalDarkOnePixelOutline()
        {
            var text=Map("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab").Require<GameText>("generalTab");
            Check(text,24,.82f,1,new Color32(26,26,26,255),29.52f);
        }
        [Test] public void SharedStatisticsTitleRetainsItsOriginalWhiteOnePixelOutline()
        {
            var text=Map("Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab").Require<GameText>("title");
            Check(text,50,.53f,1,Color.white,39.75f);
        }
        [Test] public void RewardMvpNameUsesItsActualSourceRegularFaceAndSharedWhiteOutline()
        {
            var text=Map("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab").Require<GameText>("mvpName");
            Check(text,50,1.04f,1,Color.white,78);
            var title=Map("Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab").Require<GameText>("title");
            Assert.That(text.fontSharedMaterial,Is.SameAs(title.fontSharedMaterial),"Same source50/white1 profile must reuse the existing common material rather than add another.");
        }
        static BindingMap Map(string path)
        {var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);Assert.That(prefab,Is.Not.Null,"Actual generated production prefab required: "+path);return prefab.GetComponent<BindingMap>();}
        static void Check(GameText text,float sourceSize,float scale,float outlinePixels,Color outline,float designSize)
        {
            var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Assert.That(text.font,Is.SameAs(font));var material=text.fontSharedMaterial;
            Assert.That(material,Is.Not.Null);
            float expected=font.faceInfo.pointSize*outlinePixels/(2*sourceSize*material.GetFloat("_GradientScale")*material.GetFloat("_ScaleRatioA"));
            Assert.That(material.GetFloat("_OutlineWidth"),Is.EqualTo(expected).Within(.0001f),"A source one-pixel outline must be converted through this font's SDF gradient, not omitted or copied as width1.");
            Assert.That(material.GetFloat("_FaceDilate"),Is.EqualTo(expected).Within(.0001f),"The original outside stroke preserves its white face instead of shrinking it inward.");
            Assert.That(material.IsKeywordEnabled("OUTLINE_ON"),Is.True);
            Assert.That(material.GetColor("_OutlineColor"),Is.EqualTo(QualitySettings.activeColorSpace==ColorSpace.Linear?outline.linear:outline),"Raw sRGB source26 is converted at the material boundary, matching the project's TMP shader contract.");
            Assert.That(text.fontSize,Is.EqualTo(designSize).Within(.001f));Assert.That(text.fontSize,Is.EqualTo(sourceSize*scale*1.5f).Within(.001f));
            Assert.That(text.fontStyle,Is.EqualTo(FontStyles.Normal),"The source Regular face and actual outline provide weight, without a substitute Bold face.");
            Assert.That(material,Is.Not.SameAs(font.material),"Per-use outline must not mutate the held shared font material.");
            Assert.That(AssetDatabase.GetAssetPath(material),Does.StartWith("Assets/Game/Common/Res/Fonts/"),"The generated original-text profile must be persistent and reusable.");
        }
    }
}
