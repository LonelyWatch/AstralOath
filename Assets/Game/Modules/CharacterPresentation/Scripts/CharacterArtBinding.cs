using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;

namespace AstralOath.Client.CharacterPresentation
{
    // One main-thread rendering slot. The child scope, rather than a hero ID,
    // identifies the request, including A -> B -> A races.
    public sealed class CharacterArtBinding<T> : IDisposable where T : class
    {
        readonly Action<T> apply;
        readonly Action<Exception> onError;
        readonly BindingScope owner;
        readonly Action detach;
        readonly CancellationTokenRegistration cancelled;
        BindingScope current;
        string key;
        Task pending;
        bool disposed;

        public CharacterArtBinding(BindingScope owner, Action<T> apply, Action<Exception> onError = null)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.apply = apply ?? throw new ArgumentNullException(nameof(apply));
            this.onError = onError;
            owner.Token.ThrowIfCancellationRequested();
            detach = owner.Add(Dispose);
            var ui = SynchronizationContext.Current;
            cancelled = owner.Token.Register(() =>
            {
                if (ui != null && SynchronizationContext.Current != ui) ui.Post(_ => Dispose(),null);
                else Dispose();
            });
        }

        public Task BindAsync(string key, Func<BindingScope,Task<T>> acquire)
        {
            if (disposed) throw new ObjectDisposedException(nameof(CharacterArtBinding<T>));
            owner.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Empty binding key.",nameof(key));
            if (acquire == null) throw new ArgumentNullException(nameof(acquire));
            if (current != null && this.key == key) return pending;
            bool wasEmpty = current == null;
            Clear();
            if (wasEmpty) apply(null);
            this.key = key;
            var scope = current = new BindingScope(CancellationToken.None);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = completion.Task;
            _ = Load(scope,acquire,completion);
            return completion.Task;
        }

        async Task Load(BindingScope scope, Func<BindingScope,Task<T>> acquire, TaskCompletionSource<bool> completion)
        {
            try
            {
                var value = await acquire(scope);
                if (scope == current && !owner.Token.IsCancellationRequested) apply(value);
                completion.TrySetResult(true);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested || owner.Token.IsCancellationRequested)
            {
                completion.TrySetResult(false);
            }
            catch (Exception error)
            {
                try
                {
                    if (scope != current || owner.Token.IsCancellationRequested)
                    {
                        completion.TrySetResult(false);
                        return;
                    }
                    Clear();
                    if (onError == null) completion.TrySetException(error);
                    else { onError(error); completion.TrySetResult(false); }
                }
                catch (Exception reportingError) { completion.TrySetException(new AggregateException(error, reportingError)); }
            }
        }

        public bool IsCurrent(BindingScope request) => request != null && current == request;

        public void Clear()
        {
            var old = current;
            current = null;
            key = null;
            pending = null;
            if (old == null) return;
            try { apply(null); }
            finally { old.Dispose(); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            cancelled.Dispose();
            detach?.Invoke();
            Clear();
        }
    }
}
