using System;
using System.Reflection;
using System.IO;
using AstralOath.Client.CharacterPresentation;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class CharacterArtIndexTests
    {
        internal const string GuidA = "11111111111111111111111111111111";
        internal static string Row(string id) =>
            "{\"id\":\"" + id + "\",\"thumbnailGroupAddress\":\"character/ui/thumbs/g0031\"," +
            "\"detailAddress\":\"character/ui/sprite/" + GuidA + "\",\"wideAddress\":\"character/ui/sprite/" + GuidA +
            "\",\"cardAddress\":\"character/ui/sprite/" + GuidA + "\",\"portraitAddress\":\"character/ui/skeleton/" + id +
            "/portrait\",\"modelAddress\":\"character/ui/skeleton/" + id + "/model\",\"skills\":[]}";
        internal static string Index(params string[] rows) => "{\"schema\":1,\"heroes\":[" + string.Join(",", rows) + "]}";

        internal static Type RequiredType(string name)
        {
            Type type = typeof(PresentationClock).Assembly.GetType("AstralOath.Client.CharacterPresentation." + name);
            Assert.That(type, Is.Not.Null, name + " is required by character art consumers");
            return type;
        }

        [Test]
        public void ParseResolvesOnlyDeclaredHero()
        {
            Type type = RequiredType("CharacterArtIndex");
            object index = type.GetMethod("Parse").Invoke(null, new object[] { Index(Row("c1001")) });
            Assert.That(type.GetMethod("Get").Invoke(index, new object[] { "c1001" }), Is.Not.Null);
            Assert.Throws<TargetInvocationException>(() => type.GetMethod("Get").Invoke(index, new object[] { "c9999" }));
        }

        [TestCase("wrong group")]
        [TestCase("other hero model")]
        [TestCase("duplicate skill variant")]
        [TestCase("unknown variant")]
        public void MisassignedPurposeIsRejected(string kind)
        {
            string row = Row("c1001");
            string skill = "{\"id\":\"c1001.s1\",\"variant\":\"normal\",\"address\":\"character/ui/sprite/" + GuidA + "\"}";
            switch (kind)
            {
                case "wrong group": row = row.Replace("g0031", "g0000"); break;
                case "other hero model": row = row.Replace("c1001/model", "c1002/model"); break;
                case "duplicate skill variant": row = row.Replace("[]", "[" + skill + "," + skill + "]"); break;
                case "unknown variant": row = row.Replace("[]", "[" + skill.Replace("normal", "Normal") + "]"); break;
            }
            Assert.Throws<InvalidDataException>(() => CharacterArtIndex.Parse(Index(row)));
        }
        [TestCase("duplicate")]
        [TestCase("escaped address")]
        [TestCase("unknown schema")]
        public void MalformedIndexIsRejected(string kind)
        {
            string row = Row("c1001");
            string json = kind == "duplicate" ? Index(row, row) : kind == "escaped address"
                ? Index(row.Replace("character/ui/sprite/", "../outside/")) : Index(row).Replace("\"schema\":1", "\"schema\":2");
            var parse = RequiredType("CharacterArtIndex").GetMethod("Parse");
            Assert.Throws<TargetInvocationException>(() => parse.Invoke(null, new object[] { json }));
        }
    }
}
