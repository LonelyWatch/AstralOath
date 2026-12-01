using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GameUiPointerTests
    {
        [Test]
        public void SameEventSystemRebuildsThePointerLostDuringDomainReload()
        {
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            var previous = EventSystem.current;
            var events = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PointerEvents"), typeof(EventSystem));
            var host = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PointerCanvas"), typeof(Canvas), typeof(GameUiFeedback));
            var system = events.GetComponent<EventSystem>();
            bool registeredHere = false;
            try
            {
                // EditMode does not dispatch this non-ExecuteAlways component's lifecycle.
                // The current setter only reorders systems already registered by OnEnable.
                typeof(EventSystem).GetMethod("OnEnable", Private).Invoke(system, null);
                registeredHere = true;
                EventSystem.current = system;
                Assert.That(EventSystem.current, Is.SameAs(system), "The domain-reload fixture requires a live, registered EventSystem.");
                var feedback = host.GetComponent<GameUiFeedback>();
                var type = typeof(GameUiFeedback);
                type.GetField("canvas", Private).SetValue(feedback, host.GetComponent<Canvas>());
                type.GetField("eventSystem", Private).SetValue(feedback, system);
                type.GetField("pointer", Private).SetValue(feedback, null);
                var position = new Vector2(17, 23);
                Assert.DoesNotThrow(() => type.GetMethod("FindPlainControl", Private)
                    .Invoke(feedback, new object[] { position }));
                var pointer = type.GetField("pointer", Private).GetValue(feedback) as PointerEventData;
                Assert.That(pointer, Is.Not.Null, "Domain reload can preserve the EventSystem while losing its pointer cache.");
                Assert.That(pointer.position, Is.EqualTo(position));
                Assert.That(type.GetField("eventSystem", Private).GetValue(feedback), Is.SameAs(system));
            }
            finally
            {
                if (registeredHere) typeof(EventSystem).GetMethod("OnDisable", Private).Invoke(system, null);
                if (previous) EventSystem.current = previous;
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(events);
            }
        }
    }
}
