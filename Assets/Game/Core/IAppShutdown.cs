using System.Threading.Tasks;

namespace AstralOath.Client.Core
{
    // The application owner awaits business teardown before disposing its content.
    // In-flight and successful requests share their task. A failed request can
    // be retried by a subsequent explicit close while its owner is retained.
    public interface IAppShutdown
    {
        Task ShutdownAsync();
    }
}
