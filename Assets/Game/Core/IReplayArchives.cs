using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Core
{
    public interface IReplayArchives
    {
        bool CanOpen(string archiveId);
        Task<IReplayArchiveLease> OpenAsync(string archiveId,CancellationToken token);
    }

    public interface IReplayArchiveLease
    {
        string ArchiveId { get; }
        IAssetService Assets { get; }
        ISceneAssetService Scenes { get; }
        // Close only after its replay scene has been unloaded and bindings released.
        Task CloseAsync();
    }
}
