using AstralOath.Client.Common;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class LoadingAssemblyTests
    {
        [Test]
        public void SharedLoadingHintIsAvailableToAotCallers()
        {
            var stable=typeof(GameButton).Assembly;
            Assert.That(stable.GetName().Name,Is.EqualTo("AstralOath.Client.Common"));
            Assert.That(typeof(DelayedLoadingHint).Assembly,Is.SameAs(stable),
                "The shared loading helper must resolve for AOT callers without a hot UI dependency.");
        }
    }
}
