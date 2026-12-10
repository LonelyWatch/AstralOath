using System;
using System.Threading;
using AstralOath.Client.Core;

namespace AstralOath.Client.CharacterPresentation
{
    // Bind, inspect and dispose on the UI thread, just like BindingScope.
    public sealed class CharacterArtLease<T> : IDisposable where T : class
    {
        readonly CancellationTokenSource parents;
        readonly CancellationTokenRegistration cancellation;
        Action detachOwner, detachLifetime;
        bool disposed;
        internal BindingScope Scope { get; }
        public T Value { get; internal set; }

        internal CharacterArtLease(BindingScope owner, BindingScope lifetime)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            lifetime.Token.ThrowIfCancellationRequested();
            owner.Token.ThrowIfCancellationRequested();
            parents = CancellationTokenSource.CreateLinkedTokenSource(owner.Token, lifetime.Token);
            Scope = new BindingScope(parents.Token);
            detachOwner = owner.Add(Dispose);
            if (owner != lifetime) detachLifetime = lifetime.Add(Dispose);
            // Scope.Dispose executes UI unbind actions in reverse order. Posting lets those
            // cleanups run first and also handles parent-token cancellation without Dispose.
            var ui = SynchronizationContext.Current;
            cancellation = parents.Token.Register(() =>
            {
                if (ui != null) ui.Post(_ => Dispose(), null);
                else Dispose();
            });
        }

        // Install after acquisition so the display unbinds before the asset handle in this LIFO scope.
        public void BeforeRelease(Action unbind) => Scope.Add(unbind);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Value = null;
            detachOwner?.Invoke();
            detachLifetime?.Invoke();
            detachOwner = detachLifetime = null;
            cancellation.Dispose();
            try { Scope.Dispose(); }
            finally { parents.Dispose(); }
        }
    }
}
