using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class ReadyTaskTests
    {
        const float SourceToDesign = 1.5f;

        [Test]
        public void ReadyMissionInfoKeepsOriginalEffectiveIconSize()
        {
            var rect = TaskNode("MissionInfo");
            // battle_ready{_renew}.csb: 27x27 sprite with a .9 scale.
            float size = 27f * .9f * SourceToDesign;
            Assert.That(rect.sizeDelta.x, Is.EqualTo(size).Within(.001f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(size).Within(.001f));
        }

        [Test]
        public void ReadyMissionTextKeepsOriginalEffectiveFontSize()
        {
            var text = TaskNode("Mission").GetComponent<GameText>();
            Assert.That(text, Is.Not.Null);
            // The source TextOptions use fontSize=24 and node scale=.7.
            // The explicit localized newline is retained; this is not a wrapping test.
            Assert.That(text.fontSize, Is.EqualTo(24f * .7f * SourceToDesign).Within(.001f));
        }

        [Test]
        public void ReadyMissionRuleKeepsOriginalLocalDesignSize()
        {
            var rect = TaskNode("MissionRule");
            // mission/bar1 is a 344x10 ImageView, independent of runtime parent translation.
            Assert.That(rect.sizeDelta.x, Is.EqualTo(344f * SourceToDesign).Within(.001f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(10f * SourceToDesign).Within(.001f));
        }

        static RectTransform TaskNode(string name)
        {
            var page = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab");
            Assert.That(page, Is.Not.Null);
            var layout = page.GetComponent<BindingMap>().Require<RectTransform>("layout");
            var node = layout.Find(NodeLabel.Path("StageInfo/" + name)) as RectTransform;
            Assert.That(node, Is.Not.Null, "The actual Ready prefab must retain its task-region node.");
            return node;
        }
    }
}
