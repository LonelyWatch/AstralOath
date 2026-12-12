using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class ReadyColumnTests
    {
        [Test]
        public void ActualReadyColumnUsesTheOriginalRightParentCoordinates()
        {
            var page = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab");
            Assert.That(page, Is.Not.Null);
            var layout = page.GetComponent<BindingMap>().Require<RectTransform>("layout");
            var column = layout.Find(NodeLabel.Path("StageInfo/ColumnRule"));
            Assert.That(column, Is.Not.Null);
            var point = layout.InverseTransformPoint(column.position);
            // battle_ready_renew.csb base/n_window_ready/RIGHT=(1280,0),
            // RIGHT/bar2=(-374,326). Convert the 1280x720 source to the
            // existing 1920x1080 centred design domain; do not move the whole page.
            Assert.That(point.x, Is.EqualTo((1280f - 374f - 640f) * 1.5f).Within(.01f));
            Assert.That(point.y, Is.EqualTo((326f - 360f) * 1.5f).Within(.01f));
        }
    }
}
