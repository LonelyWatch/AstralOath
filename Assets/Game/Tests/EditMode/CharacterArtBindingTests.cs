using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class CharacterArtBindingTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ReusedSlotClearsBeforeReleaseAndIgnoresLateCompletion()
        {
            var task=CheckAsync();
            while(!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        async Task CheckAsync()
        {
            using var owner = new BindingScope(CancellationToken.None);
            var type = typeof(CharacterUiArt).Assembly.GetType("AstralOath.Client.CharacterPresentation.CharacterArtBinding`1");
            Assert.That(type, Is.Not.Null, "A visible slot needs an owned character-art binding.");
            type = type.MakeGenericType(typeof(string));
            string displayed = null;
            var events = new List<string>();
            Action<string> paint = value => { displayed = value; events.Add("paint:" + value); };
            using var binding = (IDisposable)Activator.CreateInstance(type, owner, paint, null);
            Task Bind(string id, Func<BindingScope,Task<string>> request) =>
                (Task)type.GetMethod("BindAsync").Invoke(binding,new object[]{id,request});
            var late = new TaskCompletionSource<string>();
            var a = Bind("A", scope => { scope.Add(() => events.Add("released:A:" + displayed)); return late.Task; });
            var b = Bind("B", scope => { scope.Add(() => events.Add("released:B:" + displayed)); return Task.FromResult("B"); });
            await b;
            Assert.That(Bind("B", unused => throw new Exception("duplicate request")),Is.SameAs(b));
            late.SetResult("A");
            await a;
            Assert.That(displayed, Is.EqualTo("B"));
            owner.Dispose();
            Assert.That(displayed, Is.Null);
            Assert.That(events, Does.Contain("released:A:"));
            Assert.That(events, Does.Contain("released:B:"));
        }

        [Test]
        public void FailedRequestCanRetryAndCloseRejectsLatePaint()
        {
            using var owner = new BindingScope(CancellationToken.None);
            var errors = new List<Exception>();
            string displayed = null;
            using var slot = new CharacterArtBinding<string>(owner,value=>displayed=value,errors.Add);
            var failure = new InvalidOperationException("missing asset");
            slot.BindAsync("A",scope=>Task.FromException<string>(failure)).GetAwaiter().GetResult();
            Assert.That(errors,Is.EqualTo(new[]{ failure }));
            var late = new TaskCompletionSource<string>();
            var first = slot.BindAsync("A",scope=>late.Task);
            Assert.That(slot.BindAsync("A",scope=>throw new Exception("duplicate")),Is.SameAs(first));
            owner.Dispose();
            late.SetResult("old");
            first.GetAwaiter().GetResult();
            Assert.That(displayed,Is.Null);
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator LateFailureCannotReportAgainstReplacement()
        {
            using var owner = new BindingScope(CancellationToken.None);
            var reports = new List<Exception>();
            string displayed = null;
            using var binding = new CharacterArtBinding<string>(owner, value => displayed = value, reports.Add);
            var late = new TaskCompletionSource<string>();
            var first = binding.BindAsync("A", scope => late.Task);
            var second = binding.BindAsync("B", scope => Task.FromResult("B"));
            while (!second.IsCompleted) yield return null;
            second.GetAwaiter().GetResult();
            Assert.That(displayed, Is.EqualTo("B"));
            late.SetException(new InvalidOperationException("A failed after replacement"));
            while (!first.IsCompleted) yield return null;
            first.GetAwaiter().GetResult();
            Assert.That(reports, Is.Empty, "The visible B slot must receive only errors from its own request.");
            Assert.That(displayed, Is.EqualTo("B"));
        }
    }
}
