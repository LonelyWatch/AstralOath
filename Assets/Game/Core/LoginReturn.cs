using System.Threading.Tasks;

namespace AstralOath.Client.Core
{
    // 单次登录的返回信号。只由启动层等待，业务层完成确认后通知，旧页面无法切换下一次登录。
    public sealed class LoginReturn
    {
        private readonly TaskCompletionSource<bool> confirmed =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Requested => confirmed.Task;
        public void Confirm() => confirmed.TrySetResult(true);
        public void Cancel() => confirmed.TrySetCanceled();
    }
}
