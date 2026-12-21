using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Common
{
    [DisallowMultipleComponent]
    public sealed class BindingMap : MonoBehaviour
    {
        [Serializable]
        private struct Entry
        {
            public string key;
            public Object component;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        // Immutable for the lifetime of a prefab instance. Store indices rather
        // than components so this cache cannot keep a removed target alive.
        private Dictionary<string, int> indices;
        private Entry[] indexedEntries;

#if UNITY_EDITOR
        private void OnValidate() => indexedEntries = null;
#endif

        public T Require<T>(string key) where T : Object
        {
            if (indexedEntries != entries || indices == null) Validate();
            if (key != null && indices.TryGetValue(key, out int index))
            {
                var entry = entries[index];
                CheckTarget(entry);
                if (entry.component is T value) return value;
                throw new InvalidOperationException(
                    $"Binding '{key}' on '{name}' expects {typeof(T).Name} but references {entry.component.GetType().Name}.");
            }
            throw new InvalidOperationException($"Missing binding '{key}' ({typeof(T).Name}) on '{name}'.");
        }

        public void Validate()
        {
            indexedEntries = null;
            indices ??= new Dictionary<string, int>(entries.Length, StringComparer.Ordinal);
            indices.Clear();
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (string.IsNullOrWhiteSpace(entry.key))
                    throw new InvalidOperationException($"Binding at index {i} on '{name}' has an empty key.");
                if (!indices.TryAdd(entry.key, i))
                    throw new InvalidOperationException($"Duplicate binding '{entry.key}' on '{name}'.");
                CheckTarget(entry);
            }
            indexedEntries = entries;
        }

        private void CheckTarget(Entry entry)
        {
            if (!entry.component)
                throw new InvalidOperationException($"Binding '{entry.key}' on '{name}' has a missing reference.");

            Transform target = entry.component switch
            {
                GameObject gameObject => gameObject.transform,
                Component component => component.transform,
                _ => throw new InvalidOperationException($"Binding '{entry.key}' on '{name}' must reference a GameObject or Component.")
            };
            if (!target.IsChildOf(transform))
                throw new InvalidOperationException($"Binding '{entry.key}' on '{name}' references '{target.name}' outside its hierarchy.");
        }
    }
}
