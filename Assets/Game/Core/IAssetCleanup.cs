using System.Threading.Tasks;

namespace AstralOath.Client.Core
{
    // Optional owner capability. Release the scene and all of its scopes first.
    // Once accepted, cleanup belongs to the service; callers await it without
    // cancelling an in-flight native operation or admitting a new scene early.
    public interface IAssetCleanup
    {
        Task CleanupAsync();
    }
}
