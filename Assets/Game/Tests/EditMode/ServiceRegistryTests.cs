using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class ServiceRegistryTests
    {
        private sealed class BorrowedResource : System.IDisposable
        {
            public int Releases;
            public void Dispose()=>Releases++;
        }

        [Test]
        public void BorrowedInterfacesDoNotDisposeTheirExplicitContentOwner()
        {
            var method=typeof(ServiceRegistry).GetMethod("AddBorrowed");
            Assert.That(method,Is.Not.Null,"Current content alone owns YooAsset; registering borrowed media interfaces must not destroy it early.");
            var media=new BorrowedResource();
            using(var registry=new ServiceRegistry(default))
            {
                method.MakeGenericMethod(typeof(BorrowedResource)).Invoke(registry,new object[]{media});
                Assert.That(registry.Get<BorrowedResource>(),Is.SameAs(media));
            }
            Assert.That(media.Releases,Is.Zero);
            media.Dispose();Assert.That(media.Releases,Is.EqualTo(1));
        }

        [Test]
        public void BorrowedRegistrationKeepsValidationAndLeavesOwnedDisposalIntact()
        {
            var owned=new BorrowedResource();var borrowed=new BorrowedResource();
            var registry=new ServiceRegistry(default);
            registry.Add<IDisposable>(owned);registry.AddBorrowed(borrowed);
            Assert.Throws<ArgumentException>(()=>registry.AddBorrowed(new BorrowedResource()));
            registry.Dispose();registry.Dispose();
            Assert.That(owned.Releases,Is.EqualTo(1));Assert.That(borrowed.Releases,Is.Zero);
            Assert.Throws<ObjectDisposedException>(()=>registry.AddBorrowed(borrowed));
        }
        private sealed class Owned : IDisposable
        {
            private readonly Action release;
            public Owned(Action release) => this.release = release;
            public void Dispose() => release();
        }

        [Test]
        public void RegistryIsScopedAndDisposesInReverseOrder()
        {
            var calls = new List<int>();
            var first = new Owned(() => calls.Add(1));
            var registry = new ServiceRegistry(default);
            registry.Add<Owned>(first);
            registry.Add<IDisposable>(new Owned(() => calls.Add(2)));
            Assert.That(registry.Get<Owned>(), Is.SameAs(first));
            registry.Dispose();
            registry.Dispose();
            Assert.That(calls, Is.EqualTo(new[] { 2, 1 }));
            Assert.Throws<ObjectDisposedException>(() => registry.Get<Owned>());
        }
    }
}
