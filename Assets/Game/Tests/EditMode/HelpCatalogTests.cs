using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class HelpCatalogTests
    {
        static Type CatalogType()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly =>
                assembly.GetType("AstralOath.Client.Home.HelpCatalog", false)).FirstOrDefault(value => value != null);
            Assert.That(type, Is.Not.Null, "The help source model must exist; a FeatureNotice is not a catalog.");
            return type;
        }

        static object Catalog(string json = null)
        {
            var type = CatalogType();
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/HelpCatalog.json");
            Assert.That(data, Is.Not.Null);
            return type.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { json ?? data.text });
        }

        static object Call(object catalog, string method, string argument) =>
            catalog.GetType().GetMethod(method).Invoke(catalog, new object[] { argument });
        static object Field(object value, string field) => value.GetType().GetField(field).GetValue(value);
        static object[] Rows(object value) => ((IEnumerable)value).Cast<object>().ToArray();

        [Test]
        public void EveryDecodedSourceRowAndItsOriginalIdentityIsRetained()
        {
            var catalog = Catalog();
            foreach (var item in new[] { ("groups", 42), ("menus", 92), ("categories", 373), ("contents", 562), ("shortcuts", 187) })
                Assert.That(Rows(Field(catalog, item.Item1)).Length, Is.EqualTo(item.Item2), item.Item1);
            Assert.That(Rows(Call(catalog, "VisibleGroups", "all")).Length, Is.EqualTo(18));
            Assert.That(Call(catalog, "Text", "help_0_unit_name"), Is.EqualTo("英雄"));
        }

        [Test]
        public void TheHeroQuestionMarkOpensTheOriginalManageHeroCategory()
        {
            var catalog = Catalog();
            var selection = Call(catalog, "Resolve", "infounit1_2");
            Assert.That(Field(selection, "groupId"), Is.EqualTo("unit"));
            Assert.That(Field(selection, "menuId"), Is.EqualTo("infounit1"));
            Assert.That(Field(selection, "categoryId"), Is.EqualTo("infounit1_2"));
            var page = Rows(Call(catalog, "PagesFor", "infounit1_2")).Single();
            Assert.That(Field(page, "id"), Is.EqualTo("infounit1_2_1"));
            Assert.That(Field(page, "imageAddress"), Is.EqualTo("home/help-image/help_infounit1_2_1_image"));
            Assert.That(Call(catalog, "Text", (string)Field(page, "descriptionKey")), Does.Contain("可在【英雄】菜单里确认持有中的英雄信息或管理英雄"));
        }

        [Test]
        public void SourceMenuOrderingAndMultiPageLimitsAreNotHardcodedToTheVideoExamples()
        {
            var catalog = Catalog();
            Assert.That(Rows(Call(catalog, "MenusFor", "unit")).Select(row => Field(row, "id")),
                Is.EqualTo(new[] { "infounit1", "growth" }));
            var pages = Rows(Call(catalog, "PagesFor", "growth_3"));
            Assert.That(pages.Length, Is.EqualTo(5));
            Assert.That(pages.Select(row => Field(row, "id")),
                Is.EqualTo(Enumerable.Range(1, 5).Select(index => "growth_3_" + index)));
        }

        [Test]
        public void UnknownAndUnparentedShortcutsUseTheOriginalDefaultPage()
        {
            var catalog = Catalog();
            foreach (var key in new[] { "not-a-real-game-page", "infounit2_1", "" })
                Assert.That(Field(Call(catalog, "Resolve", key), "categoryId"), Is.EqualTo("contents_1"));
        }

        [Test]
        public void DuplicateSourceIdsAreRejectedAtTheConfigBoundary()
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/HelpCatalog.json");
            Assert.That(data, Is.Not.Null);
            var bad = data.text.Replace("\"id\": \"unit\"", "\"id\": \"guide\"");
            var error = Assert.Throws<TargetInvocationException>(() => Catalog(bad));
            Assert.That(error.InnerException, Is.TypeOf<FormatException>());
        }
    }
}
