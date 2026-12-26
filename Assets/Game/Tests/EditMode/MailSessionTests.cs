using System;
using System.Collections;
using UnityEngine.TestTools;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Mail;
using NUnit.Framework;
namespace AstralOath.Client.Tests
{
    public sealed class MailSessionTests
    {
        [Test]
        public void DailyBoostUsesServerExpiryAndSurvivesWalletOnlyUpdates()
        {
            using var session = new MailSession(new Replies());
            const string end = "2026-12-21T13:00:00Z";
            session.ApplySummary(Newtonsoft.Json.JsonConvert.DeserializeObject<MailSummary>(
                "{\"version\":4,\"serverUtc\":\"2026-12-21T12:00:00Z\",\"dailyGoldBoostUntil\":\"" + end + "\"}"));
            Assert.That(session.Summary.dailyGoldBoostUntil, Is.EqualTo(end));
            session.ApplySummary(new MailSummary { version = 3, balances = new MailBalances { revision = 7 } });
            Assert.That(session.Summary.dailyGoldBoostUntil, Is.EqualTo(end));
            session.ApplySummary(new MailSummary { version = 4, serverUtc = end });
            Assert.That(session.Summary.dailyGoldBoostUntil, Is.Null);
        }

        [Test]
        public void FlagRegenerationRefreshesAtSameWalletRevisionAndIgnoresLateSnapshots()
        {
            using var session=new MailSession(new Replies());
            MailSummary At(int minute,int flags,int version) => new MailSummary
            {
                version=version, serverUtc=$"2026-11-29T12:{minute:D2}:00Z",
                balances=new MailBalances{ revision=6, flags=flags, flagCap=5, gold=140 }
            };
            session.ApplySummary(At(0,3,4));
            session.ApplySummary(At(30,4,4));
            session.ApplySummary(At(10,3,5));
            session.ApplySummary(At(20,3,5));
            Assert.That(session.Summary.balances.flags,Is.EqualTo(4));
            Assert.That(session.Summary.balances.flagCap,Is.EqualTo(5));
            Assert.That(session.Summary.version,Is.EqualTo(5));
        }
        [Test]
        public void RecoveryUsesServerTimeAndRejectsDelayedResourceReads()
        {
            double elapsed = 5;
            using var session = new MailSession(new Replies(), () => elapsed);
            var origin = new DateTimeOffset(2026, 12, 24, 23, 58, 0, TimeSpan.Zero);
            MailSummary At(int second, int version, long energy) => new MailSummary
            {
                version = version, serverUtc = origin.AddSeconds(second).ToString("O"),
                energy = new MailEnergy { revision = 6, naturalCap = 360, balance = energy,
                    recoverySeconds = 240, nextRecoveryUtc = origin.AddSeconds(90).ToString("O") },
                balances = new MailBalances { revision = 6, flags = 2, flagCap = 5,
                    flagRecoverySeconds = 3600, nextFlagUtc = origin.AddSeconds(2400).ToString("O") }
            };
            session.ApplySummary(At(0, 1, 67));
            Assert.That(session.Recovery("energy").Progress, Is.EqualTo(.625f).Within(.001f));
            Assert.That(session.Recovery("flags").Progress, Is.EqualTo(1f / 3).Within(.001f));
            elapsed += 29.75;
            Assert.That(session.Recovery("energy").Seconds, Is.EqualTo(61));
            session.ApplySummary(At(30, 1, 68));
            session.ApplySummary(At(1, 2, 67));
            Assert.That(session.Summary.energy.balance, Is.EqualTo(68));
            Assert.That(session.Recovery("energy").Seconds, Is.EqualTo(60));
            elapsed += 60;
            Assert.That(session.Recovery("energy").Seconds, Is.Zero);
            Assert.That(session.Summary.energy.balance, Is.EqualTo(68), "只能等待服务端发放");
            session.ApplySummary(At(92, 3, 361));
            Assert.That(session.Recovery("energy").Active, Is.False);
            Assert.That(session.Recovery("energy").Seconds, Is.EqualTo(240));
            Assert.That(session.Recovery("gold").Seconds, Is.Zero);
            Assert.That(session.Recovery("flags").Seconds, Is.EqualTo(2308));
        }

        [UnityTest]
        public IEnumerator DueRecoveryIsCoalescedAcrossOverlappingHeadersAndStopsAtCap()
        {
            double elapsed = 0;
            var api = new Replies { summaryGate = new TaskCompletionSource<MailSummary>() };
            using var session = new MailSession(api, () => elapsed);
            session.ApplySummary(new MailSummary { serverUtc = "2026-12-26T00:00:00Z",
                balances = new MailBalances { flags = 4, flagCap = 5, flagRecoverySeconds = 3600,
                    nextFlagUtc = "2026-12-26T00:00:01Z" } });
            yield return Complete(session.RefreshDueAsync());
            Assert.That(api.reads, Is.Zero);
            elapsed++;
            var both = Task.WhenAll(session.RefreshDueAsync(), session.RefreshDueAsync());
            yield return null;
            api.summaryGate.SetResult(new MailSummary { serverUtc = "2026-12-26T00:00:01Z",
                balances = new MailBalances { flags = 5, flagCap = 5, flagRecoverySeconds = 3600 } });
            yield return Complete(both);
            elapsed += 4000;
            yield return Complete(session.RefreshDueAsync());
            Assert.That(api.reads, Is.EqualTo(1));
            Assert.That(session.Summary.balances.flags, Is.EqualTo(5));
            Assert.That(session.Recovery("flags").Active, Is.False);
        }
        private static IEnumerator Complete(Task task) { while(!task.IsCompleted) yield return null; task.GetAwaiter().GetResult(); }
        private sealed class Replies : IMailApi
        {
            public long eventVersion;public string firstRequest,retryRequest;public int calls;public bool fail;
            public TaskCompletionSource<MailClaimReceipt> gate;
            public Task<MailClaimReceipt> ClaimAsync(MailClaimRequest r,CancellationToken token)
            {calls++;if(firstRequest==null)firstRequest=r.requestId;else retryRequest=r.requestId;if(fail){fail=false;return Task.FromException<MailClaimReceipt>(new IOException());}return gate?.Task??Task.FromResult(new MailClaimReceipt{requestId=r.requestId,summary=new MailSummary{version=5,effectiveCount=1}});}
            public int reads;
            public TaskCompletionSource<MailSummary> summaryGate;
            public Task<MailSummary> SummaryAsync(CancellationToken token)
            {
                ++reads;
                return summaryGate?.Task ?? Task.FromResult(new MailSummary());
            }
            public Task<MailPage> ListAsync(bool h,string c,CancellationToken token)=>Task.FromResult(new MailPage());
            public Task<MailLetter> ReadAsync(string id,CancellationToken token)=>Task.FromResult(new MailLetter());
            public Task<MailClaimReceipt> ClaimAllAsync(MailClaimAllRequest r,CancellationToken token)=>throw new NotImplementedException();
            public Task WatchAsync(Action<long> version,CancellationToken token){version(eventVersion);return Task.Delay(Timeout.Infinite,token);}
            public void Dispose(){}
        }
        [Test] public void ResourceRevisionUpdatesSameMailboxVersionAndRejectsStaleEnergy()
        {using var s=new MailSession(new Replies());s.ApplySummary(new MailSummary{version=3,effectiveCount=2,energy=new MailEnergy{revision=10,balance=100}});s.ApplySummary(new MailSummary{version=3,effectiveCount=2,energy=new MailEnergy{revision=11,balance=200}});Assert.That(s.Summary.energy.balance,Is.EqualTo(200));s.ApplySummary(new MailSummary{version=4,effectiveCount=1,energy=new MailEnergy{revision=10,balance=100}});Assert.That(s.Summary.effectiveCount,Is.EqualTo(1));Assert.That(s.Summary.energy.balance,Is.EqualTo(200));}
        [Test] public void BalancesRevisionUpdatesWithoutMailboxVersionChange()
        {using var s=new MailSession(new Replies());s.ApplySummary(new MailSummary{version=3,balances=new MailBalances{revision=10,gold=100}});s.ApplySummary(new MailSummary{version=3,balances=new MailBalances{revision=11,gold=200}});Assert.That(s.Summary.balances.gold,Is.EqualTo(200));s.ApplySummary(new MailSummary{version=4,balances=new MailBalances{revision=10,gold=100}});Assert.That(s.Summary.balances.gold,Is.EqualTo(200));}
        [UnityTest] public IEnumerator InitialStaleSummaryCannotDereferenceMissingResourceSnapshot()=>Complete(InitialStaleAsync());
        private async Task InitialStaleAsync()
        {using var session=new MailSession(new Replies{eventVersion=2});using var life=new CancellationTokenSource();var watching=session.ObserveAsync(life.Token);Assert.That(session.ApplySummary(new MailSummary{version=1,energy=new MailEnergy{revision=10,balance=100}}),Is.False);Assert.That(session.Summary,Is.Null);life.Cancel();try{await watching;}catch(OperationCanceledException){}}
        [Test] public void StaleGetDoesNotReplaceClaimedVersion()
        {using var s=new MailSession(new Replies());s.ApplySummary(new MailSummary{version=4,effectiveCount=5});s.ApplySummary(new MailSummary{version=5,effectiveCount=2});s.ApplySummary(new MailSummary{version=4,effectiveCount=5});Assert.That(s.Summary.effectiveCount,Is.EqualTo(2));}
        [UnityTest] public IEnumerator TimeoutRetryUsesTheOriginalRequestId() => Complete(TimeoutRetryUsesTheOriginalRequestIdAsync());
        private async Task TimeoutRetryUsesTheOriginalRequestIdAsync()
        {var a=new Replies{fail=true};using var s=new MailSession(a);try{await s.ClaimAsync("a",default);}catch(IOException){}await s.ClaimAsync("a",default);Assert.That(a.calls,Is.EqualTo(2));Assert.That(a.retryRequest,Is.EqualTo(a.firstRequest));}
        [UnityTest] public IEnumerator ReceiptNotifiesLoginAfterPageClosedExactlyOnce() => Complete(ReceiptNotifiesLoginAfterPageClosedExactlyOnceAsync());
        private async Task ReceiptNotifiesLoginAfterPageClosedExactlyOnceAsync()
        {var a=new Replies{gate=new TaskCompletionSource<MailClaimReceipt>()};using var s=new MailSession(a);int received=0;string kind=null;s.Claimed+=r=>{received++;kind=r.affectedKinds[0];};using var page=new CancellationTokenSource();var task=s.ClaimAsync("a",page.Token);page.Cancel();try{await task;}catch(OperationCanceledException){}a.gate.SetResult(new MailClaimReceipt{affectedKinds=new[]{"energy"},summary=new MailSummary{version=7,effectiveCount=0}});await Task.Yield();Assert.That(received,Is.EqualTo(1));Assert.That(kind,Is.EqualTo("energy"));Assert.That(a.calls,Is.EqualTo(1));}
        [UnityTest] public IEnumerator ClosingPageDoesNotDiscardTheAuthorityReceipt() => Complete(ClosingPageDoesNotDiscardTheAuthorityReceiptAsync());
        private async Task ClosingPageDoesNotDiscardTheAuthorityReceiptAsync()
        {var a=new Replies{gate=new TaskCompletionSource<MailClaimReceipt>()};using var s=new MailSession(a);using var page=new CancellationTokenSource();var task=s.ClaimAsync("a",page.Token);page.Cancel();try{await task;Assert.Fail("Page should cancel its waiter");}catch(OperationCanceledException){}a.gate.SetResult(new MailClaimReceipt{summary=new MailSummary{version=7,effectiveCount=0}});await Task.Yield();Assert.That(s.Summary.effectiveCount,Is.Zero);}
    }
}
