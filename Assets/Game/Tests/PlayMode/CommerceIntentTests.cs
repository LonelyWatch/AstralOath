#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceIntentTests
    {
        [Test]
        public void UncertainPurchaseKeepsOriginalQuantityAndQuoteAcrossPopupReopens()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("AstralOath.Client.Shop.ShopIntents"))
                .FirstOrDefault(value => value != null);
            Assert.That(type, Is.Not.Null, "A quantity-aware immutable purchase intent owner is required.");
            var owner = Activator.CreateInstance(type);
            object Begin(string offer, int quantity, string revision) => type.GetMethod("Begin")
                .Invoke(owner, new object[] { offer, quantity, revision });
            object Pending(string offer) => type.GetMethod("Pending").Invoke(owner, new object[] { offer });
            object Field(object value, string name) => value.GetType().GetField(name).GetValue(value);
            var first = Begin("energy.leaf", 3, "quoteA");
            string id = (string)Field(first, "requestId");
            Assert.That(Guid.TryParseExact(id, "N", out _), Is.True);
            var retry = Begin("energy.leaf", 1, "quoteB");
            Assert.That(Field(retry, "requestId"), Is.EqualTo(id));
            Assert.That(Field(retry, "quantity"), Is.EqualTo(3));
            Assert.That(Field(retry, "revision"), Is.EqualTo("quoteA"));
            retry.GetType().GetField("quantity").SetValue(retry, 88);
            Assert.That(Field(Pending("energy.leaf"), "quantity"), Is.EqualTo(3), "Consumers cannot mutate the frozen command.");
            var other = Begin("flags.skystones", 1, "quoteA");
            Assert.That(Field(other, "requestId"), Is.Not.EqualTo(id));
            type.GetMethod("Resolve").Invoke(owner, new object[] { "unrelated" });
            Assert.That(Pending("energy.leaf"), Is.Not.Null);
            type.GetMethod("Resolve").Invoke(owner, new object[] { id });
            Assert.That(Pending("energy.leaf"), Is.Null);
            Assert.That(Pending("flags.skystones"), Is.Not.Null);
            Assert.That(Field(Begin("energy.leaf", 1, "quoteB"), "requestId"), Is.Not.EqualTo(id));
        }
    }
}
#endif
