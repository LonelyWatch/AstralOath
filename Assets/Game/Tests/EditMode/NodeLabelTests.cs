using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class NodeLabelTests
    {
        private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
        private static Type LabelType
        {
            get
            {
                var type = Type.GetType("AstralOath.Client.Core.NodeLabel, AstralOath.Client.Core");
                Assert.That(type, Is.Not.Null, "Node labels need one shared boundary independent of BindingMap keys.");
                return type;
            }
        }

        private static object Invoke(string method, params object[] args)
        {
            var member = LabelType.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(member, Is.Not.Null, "NodeLabel." + method + " is missing");
            try { return member.Invoke(null, args); }
            catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
        }

        private static void Inject(string json)
        {
            var field = LabelType.GetField("labels", PrivateStatic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(null, Invoke("Parse", json));
        }

        [TearDown]
        public void ClearTestCache()
        {
            Type.GetType("AstralOath.Client.Core.NodeLabel, AstralOath.Client.Core")?.GetMethod("Reset", PrivateStatic)?.Invoke(null, null);
        }

        [TestCase("HeroIcon", "HeroIcon")]
        [TestCase("hero_icon 02", "HeroIcon02")]
        [TestCase("HeroEquipmentInformationBackground", "HeroEquipInfoBg39D2")]
        [TestCase("Hero2Equipment14InformationBackground", "Hero2Equip14InfB24A0")]
        [TestCase("123", "Node123A665A459")]
        [TestCase("123456789012345678901234567890", "Node12345678F54E5C8F")]
        [TestCase("3fa85f64-5717-4562-b3fc-2c963f66afa6", "Node3fa85f64C7AA09CD")]
        [TestCase("角色 c1001", "C1001")]
        [TestCase("角色", "NodeC47B54E8")]
        [TestCase("", "NodeE3B0C442")]
        [TestCase("foo(Clone)\n", "FooClone")]
        public void UnknownLabelsMatchTheSharedJavaScriptPolicy(string raw, string expected)
        {
            Inject("{\"Entries\":[]}");
            Assert.That(Invoke("Format", raw), Is.EqualTo(expected));
            Assert.That(expected.Length, Is.LessThanOrEqualTo(20));
        }

        [Test]
        public void ExplicitMappingWinsAndOriginalOnlyUsesTheStaticTable()
        {
            Inject("{\"Entries\":[{\"Name\":\"HeroIconX\",\"Source\":\"hero icon\"},{\"Name\":\"HeroRole\",\"Source\":\"角色\"}]}");
            Assert.That(Invoke("Format", "hero icon"), Is.EqualTo("HeroIconX"));
            Assert.That(Invoke("Format", "角色"), Is.EqualTo("HeroRole"));
            Assert.That(Invoke("Format", "HeroIconX"), Is.EqualTo("HeroIconX"));
            Assert.That(Invoke("Original", "HeroIconX"), Is.EqualTo("hero icon"));
            Assert.That(Invoke("Original", "UnknownNode"), Is.EqualTo("UnknownNode"));
            Assert.That(Invoke("Original", "NodeC47B54E8"), Is.EqualTo("NodeC47B54E8"));
        }

        [Test]
        public void EngineSuffixesArePreservedAfterFormattingOrReverseLookup()
        {
            Inject("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"hero icon\"}]}");
            Assert.That(Invoke("Format", "hero icon(Clone)"), Is.EqualTo("HeroIcon(Clone)"));
            Assert.That(Invoke("Format", "hero icon (Instance)"), Is.EqualTo("HeroIcon (Instance)"));
            Assert.That(Invoke("Original", "HeroIcon(Clone)"), Is.EqualTo("hero icon(Clone)"));
            Assert.That(Invoke("Original", "HeroIcon (Instance)"), Is.EqualTo("hero icon (Instance)"));
        }

        [Test]
        public void PathMapsEachSegmentWithoutDroppingLeadingTrailingOrEmptySegments()
        {
            Inject("{\"Entries\":[{\"Name\":\"HeroArea\",\"Source\":\"hero area\"},{\"Name\":\"HeroIconX\",\"Source\":\"hero icon\"}]}");
            Assert.That(Invoke("Path", "/hero area//hero icon/"), Is.EqualTo("/HeroArea//HeroIconX/"));
            Assert.That(Invoke("Path", ""), Is.EqualTo(""));
            Assert.That(Invoke("Path", new object[] { null }), Is.Null);
            Assert.That(Invoke("Path", "/"), Is.EqualTo("/"));
        }

        [Test]
        public void OnlyExplicitlyPreservedViewRootNamesCanExceedTwenty()
        {
            const string view = "ThisViewClassNameIsOverTwenty";
            Inject("{\"Entries\":[],\"Preserved\":[\"" + view + "\"]}");
            Assert.That(Invoke("Format", view), Is.EqualTo(view));
            Assert.That(Invoke("Format", view + "(Clone)"), Is.EqualTo(view + "(Clone)"));
            Assert.That(Invoke("Format", view + "Other").ToString().Length, Is.LessThanOrEqualTo(20));
        }

        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"a\"},{\"Name\":\"HeroIcon\",\"Source\":\"b\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"UIIcon\",\"Source\":\"a\"},{\"Name\":\"UiIcon\",\"Source\":\"b\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"same\"},{\"Name\":\"OtherIcon\",\"Source\":\"same\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"hero icon\",\"Source\":\"a\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroNameLongerThanTwenty\",\"Source\":\"a\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"a\"}],\"Preserved\":[\"HeroIcon\"]}")]
        [TestCase("{\"Entries\":[],\"Preserved\":[\"\"]}")]
        [TestCase("{}")]
        public void InvalidOrAmbiguousTablesAreRejected(string json)
        {
            Assert.Throws<FormatException>(() => Invoke("Parse", json));
        }

        [Test]
        public void DynamicLabelsDoNotCreateAnUnboundedReverseCache()
        {
            Inject("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"hero icon\"}]}");
            var map = LabelType.GetField("labels", PrivateStatic).GetValue(null);
            var forward = (IDictionary)map.GetType().GetField("forward", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(map);
            var reverse = (IDictionary)map.GetType().GetField("reverse", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(map);
            for (int i = 0; i < 100; i++) Invoke("Format", "Hero " + Guid.NewGuid().ToString("N"));
            Assert.That(forward.Count, Is.EqualTo(1));
            Assert.That(reverse.Count, Is.EqualTo(1));
        }

        [Test]
        public void MissingOptionalTableAndSubsystemResetAreSupported()
        {
            LabelType.GetField("labels", PrivateStatic).SetValue(null, Invoke("Parse", new object[] { null }));
            Assert.That(Invoke("Format", "hero icon"), Is.EqualTo("HeroIcon"));
            var reset = LabelType.GetMethod("Reset", PrivateStatic);
            Assert.That(reset.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>().loadType, Is.EqualTo(RuntimeInitializeLoadType.SubsystemRegistration));
            reset.Invoke(null, null);
            Assert.That(LabelType.GetField("labels", PrivateStatic).GetValue(null), Is.Null);
            Assert.That(LabelType.GetProperties(BindingFlags.Public | BindingFlags.Static), Is.Empty);
        }
    }
}
