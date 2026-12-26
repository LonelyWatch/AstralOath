using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;

namespace AstralOath.Client.Bootstrap
{
    // 回放只借用当前已验签的 Foundation。关闭借用不会卸载启动层持有的资源。
    public sealed class ReplayArchives : IReplayArchives, IDisposable
    {
        private readonly YooAssetService current;
        private readonly string id;
        private readonly object gate = new object();
        private Lease active;
        private bool disposed;

        // current 为 YooAssetService 当前包服务，presentation 为 CurrentPresentation 当前战斗表现身份。构造函数无返回值。
        public ReplayArchives(YooAssetService current, CurrentPresentation presentation)
        {
            this.current = current ?? throw new ArgumentNullException(nameof(current));
            id = (presentation ?? throw new ArgumentNullException(nameof(presentation))).ArchiveId;
        }

        // archiveId 为 string 战报表现编号。返回 bool，仅允许与当前有效编号一致的战报。
        public bool CanOpen(string archiveId)
        {
            lock (gate) return !disposed && !string.IsNullOrEmpty(id) && archiveId == id;
        }

        // archiveId 为 string 战报表现编号，token 为 CancellationToken。返回 Task<IReplayArchiveLease>，
        // 成功时仅借用当前资源，不访问磁盘历史目录和远端归档。
        public Task<IReplayArchiveLease> OpenAsync(string archiveId, CancellationToken token)
        {
            lock (gate)
            {
                if (token.IsCancellationRequested) return Task.FromCanceled<IReplayArchiveLease>(token);
                if (disposed) return Task.FromException<IReplayArchiveLease>(new ObjectDisposedException(nameof(ReplayArchives)));
                if (string.IsNullOrEmpty(id) || archiveId != id)
                    return Task.FromException<IReplayArchiveLease>(new InvalidDataException("record.replay.archiveMismatch"));
                if (active != null)
                    return Task.FromException<IReplayArchiveLease>(new InvalidOperationException("Another replay is already active."));
                active = new Lease(this);
                return Task.FromResult<IReplayArchiveLease>(active);
            }
        }

        public Task Cleanup => Task.CompletedTask;

        // 无参数，返回 void。只撤销借用权限，主包由启动层释放。
        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                active = null;
            }
        }

        private sealed class Lease : IReplayArchiveLease
        {
            private readonly ReplayArchives owner;
            public string ArchiveId => owner.id;
            public IAssetService Assets => owner.current;
            public ISceneAssetService Scenes => owner.current;

            // owner 为 ReplayArchives 资源所有者。构造函数无返回值。
            internal Lease(ReplayArchives owner) => this.owner = owner;

            // 无参数。返回 Task，完成时已归还本次借用；重复关闭不影响下一场。
            public Task CloseAsync()
            {
                lock (owner.gate)
                    if (owner.active == this) owner.active = null;
                return Task.CompletedTask;
            }
        }
    }
}
