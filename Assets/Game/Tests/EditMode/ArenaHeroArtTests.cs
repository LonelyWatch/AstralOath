using System.Linq;
using System.Reflection;
using AstralOath.Client.Arena;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaHeroArtTests
    {
        [Test]
        public void CatalogueOnlyOwnsSharedRoleAndElementIcons()
        {
            var fields = typeof(ArenaDraftArt.Hero).GetFields()
                .Where(field => typeof(Object).IsAssignableFrom(field.FieldType))
                .Select(field => field.Name);
            Assert.That(fields, Is.EquivalentTo(new[] { "ClassIcon", "ElementIcon" }));
        }

        [TestCase(0f, 30f, true)]
        [TestCase(119f, 139f, true)]
        [TestCase(121f, 141f, false)]
        [TestCase(-41f, -21f, false)]
        [TestCase(-39f, -19f, true)]
        public void RosterKeepsOnlyViewportAndOneRow(float bottom, float top, bool expected)
        {
            var method = typeof(ArenaDraftBinder).GetMethod("InsideViewport", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            Assert.That(method.Invoke(null, new object[] { bottom, top, 0f, 100f, 20f }), Is.EqualTo(expected));
        }
    }
}
