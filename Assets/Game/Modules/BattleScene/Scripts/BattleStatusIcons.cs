using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleStatusArt
    {
        [Serializable] private sealed class Manifest { public Mapping[] statuses; }
        [Serializable] private sealed class Mapping { public string kind, group, asset; public bool hideTurns; }

        internal readonly struct Entry
        {
            public readonly Sprite Icon;
            public readonly bool IsBuff;
            public readonly bool HideTurns;

            public Entry(Sprite icon, bool isBuff, bool hideTurns = false)
            { Icon = icon; IsBuff = isBuff; HideTurns = hideTurns; }
        }

        private readonly Dictionary<BattleStatusKind, Entry> entries = new Dictionary<BattleStatusKind, Entry>();
        public TMP_FontAsset Font { get; }
        public Sprite[] LegacyDigits { get; }

        public BattleStatusArt(TextAsset manifest, Sprite[] glyphs, TMP_FontAsset font)
            : this(manifest, glyphs, font, null) { }

        public BattleStatusArt(TextAsset manifest, Sprite[] glyphs, TMP_FontAsset font, Sprite[] legacyDigits)
        {
            Font = font;
            LegacyDigits = legacyDigits ?? Array.Empty<Sprite>();
            if (!manifest) return;
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            foreach (var glyph in glyphs ?? Array.Empty<Sprite>())
                if (glyph) sprites.Add(SourceAssetKey.Of(glyph) + ".png", glyph);
            var mappings = JsonUtility.FromJson<Manifest>(manifest.text)?.statuses;
            if (mappings == null) throw new InvalidOperationException("Missing battle status icon mappings.");
            foreach (var mapping in mappings)
            {
                string source = SourceAssetKey.Resolve(Path.GetFileNameWithoutExtension(mapping.asset)) + Path.GetExtension(mapping.asset);
                if (!Enum.TryParse(mapping.kind, out BattleStatusKind kind) || !sprites.TryGetValue(source, out var icon) ||
                    (mapping.group != "Buff" && mapping.group != "Debuff" && mapping.group != "Unique"))
                    throw new InvalidOperationException("Invalid battle status icon mapping: " + mapping.kind);
                entries.Add(kind, new Entry(icon, mapping.group == "Buff", mapping.hideTurns));
            }
        }

        public bool TryGet(BattleStatusKind kind, out Entry entry) => entries.TryGetValue(kind, out entry);

        // pa_c1082_3 has cs_type=hidden and owns only Luluca's permanent stat increment.
        internal static bool IsDisplayed(BattleStatusKind kind) => kind != BattleStatusKind.AttackGrowth &&
            kind != BattleStatusKind.CriticalCharge && kind != BattleStatusKind.DeathGrowth &&
            kind != BattleStatusKind.DefenseGrowth && kind != BattleStatusKind.GuardHitCount &&
            kind != BattleStatusKind.AttackMomentum && kind != BattleStatusKind.SpeedMomentum &&
            kind != BattleStatusKind.KirisFocus && kind != BattleStatusKind.SkillDamageMomentum;

        public void Validate()
        {
            foreach (BattleStatusKind kind in Enum.GetValues(typeof(BattleStatusKind)))
                if (IsDisplayed(kind) && !entries.ContainsKey(kind))
                    throw new InvalidOperationException("Missing battle status icon: " + kind);
            ValidateDigits();
        }

        internal void ValidateDigits()
        {
            if (Font)
            {
                for (char digit = '0'; digit <= '9'; digit++)
                    if (!Font.HasCharacter(digit)) throw new InvalidOperationException("Missing battle status digit: " + digit);
                return;
            }
            if (LegacyDigits.Length != 10)
                throw new InvalidOperationException("Battle status digits require a font or ten archived sprites.");
            for (int digit = 0; digit < LegacyDigits.Length; digit++)
                if (!LegacyDigits[digit]) throw new InvalidOperationException("Missing archived battle status digit: " + digit);
        }
    }

    internal sealed class BattleStatusIcons : IDisposable
    {
        internal const int MaximumColumns = 3;
        private const float SourceFrameWidth = 86f;
        private const float SourceIconSize = 28f;
        private const float SourceIconScale = .9f;
        private static readonly Color BuffDigit = new Color32(95, 208, 255, 255);
        private static readonly Color OtherDigit = new Color32(255, 133, 113, 255);
        private readonly BattleStatusArt art;
        private readonly int columns;
        private readonly Action<BattleStatusSnapshot, Image> inspect;
        private readonly float glyphScale;
        private readonly RectTransform root;
        private readonly bool ownsRoot;
        private bool disposed;
        private readonly List<(BattleStatusSnapshot Status, BattleStatusArt.Entry Art)> statuses =
            new List<(BattleStatusSnapshot, BattleStatusArt.Entry)>();
        private readonly List<Slot> slots = new List<Slot>();

        public BattleStatusIcons(RectTransform frame, BattleStatusArt art, int columns,
            Action<BattleStatusSnapshot, Image> inspect = null) : this(frame,art,columns,inspect,MaximumColumns) { }

        public BattleStatusIcons(RectTransform frame, BattleStatusArt art, int columns,
            Action<BattleStatusSnapshot, Image> inspect,int maximumColumns)
        {
            this.art = art;
            this.inspect = inspect;
            this.columns = Mathf.Clamp(columns, 1,Mathf.Clamp(maximumColumns,1,12));
            float unit = frame.rect.width / SourceFrameWidth;
            glyphScale = unit * SourceIconScale;
            root = frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Status Icons")) as RectTransform;
            ownsRoot = !root;
            if (ownsRoot)
            {
                root = CreateRect("Status Icons", frame, new Vector2(1f, 15f) * unit, Vector2.zero);
                root.anchorMin = root.anchorMax = Vector2.up * .5f;
            }
        }

        public void Apply(BattleStatusSnapshot status)
        {
            if (disposed || !BattleStatusArt.IsDisplayed(status.Kind) || !art.TryGet(status.Kind, out var entry)) return;
            int current = IndexOf(status.Kind, status.InstanceId);
            var next = (status, entry);
            if (current >= 0) statuses[current] = next;
            else
            {
                int index = entry.IsBuff
                    ? statuses.FindIndex(item => !item.Art.IsBuff || item.Status.RemainingTurns < status.RemainingTurns)
                    : -1;
                if (index < 0) statuses.Add(next);
                else statuses.Insert(index, next);
            }
            Draw();
        }

        public void UpdateDuration(BattleStatusSnapshot status)
        {
            if (disposed) return;
            int index = IndexOf(status.Kind, status.InstanceId);
            if (index < 0) return;
            var current = statuses[index];
            statuses[index] = (status, current.Art);
            Draw();
        }

        public void Remove(BattleStatusKind kind, ulong instanceId = 0)
        {
            if (disposed) return;
            int index = IndexOf(kind, instanceId);
            if (index < 0) return;
            statuses.RemoveAt(index);
            Draw();
        }

        // 无参数，返回 bool。按已展示的状态实例判断挑衅，避免新旧来源交替时提前移除头顶标记。
        internal bool IsProvoked => statuses.Exists(item =>
            item.Status.Kind is BattleStatusKind.Provoke or BattleStatusKind.RedirectedProvoke);

        internal void CopyPresentedTo(List<BattleStatusSnapshot> target)
        {target.Clear();foreach(var item in statuses)target.Add(item.Status);}

        public void Reconcile(IReadOnlyList<BattleStatusSnapshot> snapshot)
        {
            if (disposed) return;
            bool changed = false;
            for (int index = statuses.Count - 1; index >= 0; index--)
            {
                var displayed = statuses[index];
                BattleStatusSnapshot current = null;
                foreach (var candidate in snapshot)
                    if (SameInstance(candidate, displayed.Status)) { current = candidate; break; }
                if (current == null || (current.Kind == BattleStatusKind.Barrier && current.Strength <= 0))
                {
                    statuses.RemoveAt(index);
                    changed = true;
                }
                else if (current.RemainingTurns != displayed.Status.RemainingTurns || current.Strength != displayed.Status.Strength ||
                    current.SourceId != displayed.Status.SourceId)
                {
                    statuses[index] = (current, displayed.Art);
                    changed = true;
                }
            }
            foreach (var current in snapshot)
                if (IndexOf(current.Kind, current.InstanceId) < 0 && (current.Kind != BattleStatusKind.Barrier || current.Strength > 0))
                    Apply(current);
            if (changed) Draw();
        }

        private int IndexOf(BattleStatusKind kind, ulong instanceId) =>
            statuses.FindIndex(item => item.Status.Kind == kind && item.Status.InstanceId == instanceId);
        private static bool SameInstance(BattleStatusSnapshot left, BattleStatusSnapshot right) =>
            left.Kind == right.Kind && left.InstanceId == right.InstanceId;

        private void Draw()
        {
            for (int index = 0; index < statuses.Count; index++)
            {
                if (index == slots.Count)
                {
                    int column = index % columns;
                    int row = index / columns;
                    var slot = new Slot(root, new Vector2(column, row) * (SourceIconSize * glyphScale), glyphScale, art, inspect);
                    // Draw upper rows first so their tiles cannot cover lower-row turn digits.
                    slot.Icon.transform.SetSiblingIndex(column);
                    slots.Add(slot);
                }
                var item = statuses[index];
                slots[index].Show(item.Status, item.Art.Icon, item.Art.IsBuff ? BuffDigit : OtherDigit, item.Art.HideTurns);
            }
            for (int index = statuses.Count; index < slots.Count; index++) slots[index].Icon.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var slot in slots) slot.Dispose();
            slots.Clear();
            statuses.Clear();
            if (ownsRoot && root) RemoveOwnedObject(root.gameObject);
        }

        private static void RemoveOwnedObject(GameObject item)
        {
            if (!item) return;
            item.SetActive(false);
            item.transform.SetParent(null, false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image CreateImage(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var image = CreateRect(name, parent, position, size).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private sealed class Slot
        {
            public readonly Image Icon;
            private readonly GameText turnsLabel;
            private readonly Image firstDigit, secondDigit;
            private readonly Sprite[] legacyDigits;
            private readonly Rect[] positions;
            private readonly Rect tens, ones;
            private readonly GameLongPress hold;
            private BattleStatusSnapshot status;

            public Slot(Transform parent, Vector2 position, float scale, BattleStatusArt art,
                Action<BattleStatusSnapshot, Image> inspect)
            {
                Icon = CreateImage("Status", parent, position, Vector2.one * (SourceIconSize * scale));
                if (inspect != null)
                {
                    Icon.raycastTarget = true;
                    hold = Icon.gameObject.AddComponent<GameLongPress>();
                    hold.Held = () =>
                    {
                        if (status != null) inspect(status, Icon);
                    };
                }
                Vector2 digitSize = new Vector2(12f, 16f) * scale;
                if (!art.Font)
                {
                    legacyDigits = art.LegacyDigits;
                    firstDigit = CreateImage("Remaining Turns", Icon.transform, new Vector2(-4f, 16f) * scale, digitSize);
                    secondDigit = CreateImage("Remaining Turns (ones)", Icon.transform, new Vector2(4f, 16f) * scale, digitSize);
                    return;
                }
                var rect = CreateRect("Remaining Turns", Icon.transform, new Vector2(-4f, 16f) * scale, digitSize);
                turnsLabel = rect.gameObject.AddComponent<GameText>();
                BitmapDigitLayout.Configure(turnsLabel, art.Font);
                tens = new Rect(Vector2.zero, digitSize);
                ones = new Rect(new Vector2(8f * scale, 0f), digitSize);
                positions = new Rect[2];
                positions[1] = ones;
                turnsLabel.OnPreRenderText += text => BitmapDigitLayout.Place(text, positions);
            }

            public void Show(BattleStatusSnapshot status, Sprite icon, Color digitColor, bool hideTurns)
            {
                if (hold && (this.status == null || !SameInstance(this.status, status))) hold.Cancel();
                this.status = status;
                int turns = status.RemainingTurns;
                Icon.sprite = icon;
                Icon.gameObject.SetActive(true);
                if (legacyDigits != null)
                {
                    bool twoDigits = turns >= 10;
                    SetDigit(firstDigit, hideTurns ? -1 : twoDigits ? turns / 10 : turns, digitColor);
                    SetDigit(secondDigit, !hideTurns && twoDigits ? turns % 10 : -1, digitColor);
                    return;
                }
                positions[0] = turns >= 100 ? ones : tens;
                turnsLabel.color = digitColor;
                turnsLabel.enabled = !hideTurns && turns >= 0;
                turnsLabel.text = turnsLabel.enabled ? (turns >= 100 ? turns % 10 : turns).ToString(CultureInfo.InvariantCulture) : "";
            }

            public void Dispose()
            {
                if (hold) { hold.Cancel(); hold.Held = null; }
                status = null;
                if (Icon) RemoveOwnedObject(Icon.gameObject);
            }

            private void SetDigit(Image image, int value, Color color)
            {
                image.sprite = value >= 0 && value < legacyDigits.Length ? legacyDigits[value] : null;
                image.color = color;
                image.enabled = image.sprite;
            }
        }
    }
}
