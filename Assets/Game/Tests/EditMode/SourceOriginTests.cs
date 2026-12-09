using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class SourceOriginTests
    {
        [Test]
        public void RawAndExtraOriginsKeepTheirOriginalDirectoryIdentity()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), ".artifacts", "PathReview",
                "Origin" + Guid.NewGuid().ToString("N").Substring(0, 10));
            Directory.CreateDirectory(folder);
            try
            {
                string raw = Call("Resolve", "SevenEpicRaw/img/_grow.png", folder);
                Assert.That(raw, Is.EqualTo(Path.Combine(folder, Uri.UnescapeDataString(
                    "%E5%8E%9F%E5%A7%8B%E8%B5%84%E6%BA%90"), "img", "_grow.png")));
                string online = Call("Resolve", "SevenEpicExtra/Online/Live/title.webp", folder);
                Assert.That(online, Is.EqualTo(Path.Combine(folder, Uri.UnescapeDataString(
                    "%E5%AE%A2%E6%88%B7%E7%AB%AF%E9%99%84%E5%8A%A0%E8%B5%84%E6%BA%90/%E5%9C%A8%E7%BA%BF%E7%B4%A0%E6%9D%90").Replace('/', Path.DirectorySeparatorChar),
                    "Live", "title.webp")));
                Assert.That(Call("Relative", "SevenEpicRaw/effect/soul_01.cfx", "SevenEpicRaw"),
                    Is.EqualTo("effect/soul_01.cfx"));
            }
            finally { Directory.Delete(folder); }
        }

        [TestCase("SevenEpicRaw/../outside.png")]
        [TestCase("SevenEpicRaw/%2E%2E/outside.png")]
        [TestCase("SevenEpicRaw/effect%2Foutside.png")]
        [TestCase("Unknown/img/source.png")]
        [TestCase("SevenEpicRawX/img/source.png")]
        public void SourceIdsCannotEscapeOrAliasAnotherOrigin(string value)
        {
            var error = Assert.Throws<TargetInvocationException>(() => Call("Resolve", value,
                Path.GetDirectoryName(Application.dataPath)));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }

        [Test]
        public void SourceIdentityDoesNotDependOnTheWorkstationDrive()
        {
            Assert.That(Call("Relative", "SevenEpicExtra/Startup/pre/ui/epic7_logo.png", "SevenEpicExtra/Startup"),
                Is.EqualTo("pre/ui/epic7_logo.png"));
            var error = Assert.Throws<TargetInvocationException>(() => Call("Relative", "SevenEpicRaw/img/source.png",
                "SevenEpicExtra/Startup"));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }

        private static string Call(string method, string value, string root)
        {
            var type = typeof(global::AstralOath.Editor.ArenaUiBuilder).Assembly.GetType("AstralOath.Editor.SourceOrigins");
            Assert.That(type, Is.Not.Null, "External source reads require the shared ASCII-origin registry.");
            var entry = type.GetMethod(method, BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(string), typeof(string) }, null);
            Assert.That(entry, Is.Not.Null, "Source-origin readers must share the same validated two-argument contract.");
            return (string)entry.Invoke(null, new object[] { value, root });
        }
    }
}
