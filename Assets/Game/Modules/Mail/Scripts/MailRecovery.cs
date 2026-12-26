using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Mail
{
    // 未满时给出剩余秒数和本周期进度。已满时保留周期供长按查看，旧服没有周期时整行隐藏。
    public readonly struct RecoveryTime
    {
        public readonly int Seconds;
        public readonly float Progress;
        public readonly bool Active;

        // interval 为补充周期秒数，remaining 为单调时钟算出的剩余秒数，null 表示当前无需恢复。
        internal RecoveryTime(int interval, double? remaining)
        {
            Active = remaining.HasValue;
            double seconds = Math.Max(0, Math.Min(interval, remaining ?? interval));
            Seconds = (int)Math.Ceiling(seconds);
            Progress = Active ? (float)(1 - seconds / interval) : 0;
        }
    }

    public sealed partial class MailSession
    {
        private readonly Func<double> monotonic;
        private DateTimeOffset clockUtc;
        private double clockAt;
        private double? energyDue, flagDue;
        private double nextAttempt;
        private Task recoveryRead;

        // api 为本次登录的钱包接口，seconds 返回不受系统日期和游戏倍速影响的秒数。
        public MailSession(IMailApi api, Func<double> seconds)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            monotonic = seconds ?? throw new ArgumentNullException(nameof(seconds));
        }

        // timestamp 是服务端 UTC 字段。兼容未带 Z 的数据库 UTC 值，禁止采用设备本地时区。
        private static bool ParseUtc(string timestamp, out DateTimeOffset utc) =>
            DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);

        // snapshot 为合并修订号后的权威快照。旧回执不能重置计时基准。
        private void SetRecoveryClock(MailSummary snapshot)
        {
            if (ParseUtc(snapshot.serverUtc, out var utc) && utc > clockUtc)
            {
                clockAt = monotonic();
                clockUtc = utc;
            }
            double? Due(string value) => clockUtc != default && ParseUtc(value, out var due)
                ? clockAt + (due - clockUtc).TotalSeconds : (double?)null;
            energyDue = Due(snapshot.energy?.nextRecoveryUtc);
            flagDue = Due(snapshot.balances?.nextFlagUtc);
        }

        // item 为顶栏物品 ID。返回当前补充状态，未接入计时或缺失时间戳时不预估余额。
        public RecoveryTime Recovery(string item)
        {
            var energy = Summary?.energy;
            var wallet = Summary?.balances;
            if (item == "energy" && energy != null && energy.recoverySeconds > 0)
            {
                if (energy.balance >= energy.naturalCap) return new RecoveryTime(energy.recoverySeconds, null);
                if (energyDue.HasValue) return new RecoveryTime(energy.recoverySeconds, energyDue - monotonic());
            }
            if (item == "flags" && wallet != null && wallet.flagRecoverySeconds > 0)
            {
                if (wallet.flags >= wallet.flagCap) return new RecoveryTime(wallet.flagRecoverySeconds, null);
                if (flagDue.HasValue) return new RecoveryTime(wallet.flagRecoverySeconds, flagDue - monotonic());
            }
            return default;
        }

        // 无参数。可见顶栏共用本次登录的一次到期刷新；失败后静默退避，不在客户端发放物品。
        public Task RefreshDueAsync()
        {
            if (disposed) return Task.CompletedTask;
            if (recoveryRead != null && !recoveryRead.IsCompleted) return recoveryRead;
            if (monotonic() < nextAttempt || !RecoveryDue())
                return Task.CompletedTask;
            return recoveryRead = ReadRecoveryAsync();
        }

        // 无参数。只有仍需恢复且倒数已结束的资源才触发服务器校准。
        private bool RecoveryDue()
        {
            bool Due(RecoveryTime time) => time.Active && time.Seconds == 0;
            return Due(Recovery("energy")) || Due(Recovery("flags"));
        }

        // 无参数。等本帧的画布刷新完成再取钱包，不能在布局回调中直接改层级。
        private async Task ReadRecoveryAsync()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                await Task.Yield();
                timeout.Token.ThrowIfCancellationRequested();
                await RefreshAsync(timeout.Token);
                // 同一快照可能因邮箱版本落后而被丢弃，不反复拉取仍未到期的旧修订。
                nextAttempt = RecoveryDue() ? monotonic() + 5 : 0;
            }
            catch (Exception error) when (error is OperationCanceledException || error is System.IO.IOException ||
                error is System.Net.Http.HttpRequestException)
            {
                nextAttempt = monotonic() + 10;
            }
        }
    }
}
