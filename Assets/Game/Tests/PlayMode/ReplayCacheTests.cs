using System;
using System.IO;
using System.Threading;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayCacheTests
    {
        // 无参数，返回 void。验证非当前 ID 被拒绝，当前 ID 借用主资源，关闭后可重复打开。
        [Test]
        public void OnlyCurrentPresentationCanBorrowFoundation()
        {
            string current = new string('a', 32), old = new string('b', 32);
            using var assets = new YooAssetService();
            using var archives = new ReplayArchives(assets, new CurrentPresentation(current));
            Assert.That(archives.CanOpen(old), Is.False);
            Assert.That(archives.CanOpen(""), Is.False);
            Assert.Throws<InvalidDataException>(() => archives.OpenAsync(old, default).GetAwaiter().GetResult());
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.Catch<OperationCanceledException>(() => archives.OpenAsync(current, cancelled.Token).GetAwaiter().GetResult());
            var first = archives.OpenAsync(current, default).GetAwaiter().GetResult();
            Assert.That(first.Assets, Is.SameAs(assets));
            Assert.That(first.Scenes, Is.SameAs(assets));
            Assert.Throws<InvalidOperationException>(() => archives.OpenAsync(current, default).GetAwaiter().GetResult());
            first.CloseAsync().GetAwaiter().GetResult();
            var second = archives.OpenAsync(current, default).GetAwaiter().GetResult();
            first.CloseAsync().GetAwaiter().GetResult();
            Assert.Throws<InvalidOperationException>(() => archives.OpenAsync(current, default).GetAwaiter().GetResult());
            second.CloseAsync().GetAwaiter().GetResult();
            archives.Dispose();
            Assert.That(archives.CanOpen(current), Is.False);
            Assert.Throws<ObjectDisposedException>(() => archives.OpenAsync(current, default).GetAwaiter().GetResult());
        }
    }
}
