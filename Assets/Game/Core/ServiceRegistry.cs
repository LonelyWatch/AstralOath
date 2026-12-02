using System;
using System.Collections.Generic;
using System.Threading;

namespace AstralOath.Client.Core
{
    public sealed class ServiceRegistry : IDisposable
    {
        private readonly Dictionary<Type, object> services = new Dictionary<Type, object>();
        private readonly BindingScope lifetime;
        private bool disposed;

        public ServiceRegistry(CancellationToken parent)
        {
            lifetime = new BindingScope(parent);
        }

        public void Add<T>(T service) where T : class
        {
            AddBorrowed(service);
            if (service is IDisposable resource)
                lifetime.Add(resource.Dispose);
        }

        // An explicit owner (e.g. StartupContent) disposes this shared instance
        // after its asynchronous business teardown. Interface aliases borrow it.
        public void AddBorrowed<T>(T service) where T : class
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(ServiceRegistry));
            services.Add(typeof(T), service ?? throw new ArgumentNullException(nameof(service)));
        }

        public T Get<T>() where T : class
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(ServiceRegistry));
            return (T)services[typeof(T)];
        }

        public bool TryGet<T>(out T service) where T : class
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(ServiceRegistry));
            if (services.TryGetValue(typeof(T), out var registered))
            {
                service = (T)registered;
                return true;
            }
            service = null;
            return false;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            services.Clear();
            lifetime.Dispose();
        }
    }
}
