#if UNITY_EDITOR
using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class CardFontCompare
    {
        [Test]
        public void ParsedFractionalFontSizeKeepsItsOriginalSinglePrecision()
        {
            var current = Frame(29.07f);
            var before = JObject.Parse(current.ToString());
            Assert.That(JToken.DeepEquals(current["owners"][0]["texts"]["enhancement"]["fontSize"],
                before["owners"][0]["texts"]["enhancement"]["fontSize"]), Is.False,
                "The legacy failure compares live Single with its JSON-parsed Double.");
            Assert.DoesNotThrow(() => Compare(before,current));
        }

        [Test]
        public void AnAdjacentSinglePrecisionFontSizeStillFailsExactly()
        {
            const float value = 29.07f;
            float adjacent = BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToInt32(BitConverter.GetBytes(value),0)+1),0);
            var failure = Assert.Throws<TargetInvocationException>(() => Compare(JObject.Parse(Frame(value).ToString()),Frame(adjacent)));
            Assert.That(failure.InnerException, Is.TypeOf<AssertionException>());
            Assert.That(failure.InnerException.Message, Does.Contain("enhancement/fontSize"));
        }

        static void Compare(JObject before,JObject after) => typeof(CardAnchorProbe).GetMethod("Compare",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[] { before,after });
        static JObject Frame(float fontSize)
        {
            var corners = new JArray();
            for (int i = 0; i < 4; i++) corners.Add(new JObject { ["x"] = 0,["y"] = 0 });
            return new JObject { ["complete"] = true,["owners"] = new JArray(new JObject {
                ["key"] = "FontFixture",["width"] = 1,["height"] = 1,
                ["root"] = new JObject { ["corners"] = corners.DeepClone() },["parent"] = new JObject { ["corners"] = corners.DeepClone() },
                ["rects"] = new JObject(),["texts"] = new JObject { ["enhancement"] = new JObject {
                    ["text"] = "+15",["font"] = "ExistingFont",["material"] = "ExistingMaterial",["fontSize"] = fontSize,
                    ["fontStyle"] = "Normal",["color"] = "White",["glyphs"] = new JArray() } } }) };
        }
    }
}
#endif
