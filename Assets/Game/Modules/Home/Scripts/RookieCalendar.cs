using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Home
{
    [Serializable]
    public sealed class RookieReward
    {
        public int day, requiredRank, quantity, rarity, owned;
        public string itemId, name, icon, description, kindLabel;
        public bool claimed;
    }

    [Serializable]
    public sealed class RookieState
    {
        public string serviceDay;
        public int loginDays, claimedDays, consecutiveDays, rank;
        public bool canClaim, completed;
        public RookieReward[] rewards, streakRewards;

        public void Validate()
        {
            if (string.IsNullOrEmpty(serviceDay) || rewards?.Length != 14 || streakRewards?.Length != 2 ||
                rewards.Concat(streakRewards).Any(r => r == null || string.IsNullOrEmpty(r.icon) || r.quantity < 1) ||
                !rewards.Select(r => r.day).OrderBy(d => d).SequenceEqual(Enumerable.Range(1, 14)))
                throw new InvalidDataException("Incomplete new player calendar.");
        }
    }

    public static class RookieCalendarSession
    {
        public static async Task<(RookieState State, int Highlight)> OpenAsync(bool automatic,
            CancellationToken token, Func<Task<RookieState>> read, Func<string, Task<RookieState>> claim,
            Action refreshMail)
        {
            var before = await read();
            token.ThrowIfCancellationRequested();
            if (before.completed || (automatic && !before.canClaim)) return (null, 0);
            before.Validate();
            if (!before.canClaim) return (before, 0);

            RookieState after;
            try { after = await claim(before.serviceDay); }
            catch (IOException error) when (!token.IsCancellationRequested && error.Message != "mailbox_full")
            {
                // Recover the committed result after a lost reply, or advance to the new service day.
                after = await read();
                token.ThrowIfCancellationRequested();
                if (after.canClaim && !after.completed) after = await claim(after.serviceDay);
            }
            token.ThrowIfCancellationRequested();
            after.Validate();
            int highlight = after.rewards.Where(r => r.claimed && !before.rewards.Any(b => b.day == r.day && b.claimed))
                .Select(r => r.day).DefaultIfEmpty(0).Max();
            if (highlight > 0) refreshMail();
            return (after, highlight);
        }
    }

    public sealed class RookieCalendar : UIPanelBase
    {
        public const string Address = "home/rookie-calendar";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        private Vector2 previous;
        private RectTransform heldIcon, card;
        private bool preferLeft;

        internal void AnchorDetail(RectTransform panel, RectTransform icon, bool left)
        {
            card = panel;
            heldIcon = icon;
            preferLeft = left;
            FitDetail();
        }

        private void FitDetail()
        {
            if (!card || !heldIcon || !card.gameObject.activeInHierarchy) return;
            var area = (RectTransform)card.parent;
            var bounds = area.rect;
            const float margin = 18;
            if (bounds.width <= 2 * margin || bounds.height <= 2 * margin) return;
            float scale = Mathf.Min(1, (bounds.width - 2 * margin) / card.rect.width,
                (bounds.height - 2 * margin) / card.rect.height);
            card.localScale = Vector3.one * scale;
            var size = card.rect.size * scale;
            var point = area.InverseTransformPoint(heldIcon.TransformPoint(heldIcon.rect.center));
            // Leave room for the held pointer. The two milestone chests open towards the calendar.
            float gap = 130f * scale;
            float right = point.x + gap + size.x;
            if (preferLeft || right > bounds.xMax - margin) right = point.x - gap;
            card.anchoredPosition = new Vector2(
                Mathf.Clamp(right, bounds.xMin + size.x + margin, bounds.xMax - margin),
                Mathf.Clamp(point.y + .39f * size.y, bounds.yMin + size.y + margin, bounds.yMax - margin));
        }

        public override void Validate()
        {
            Bindings.Require<RectTransform>("board");
            Bindings.Require<GameButton>("confirm");
            Bindings.Require<RectTransform>("rankWarning");
            Bindings.Require<BindingMap>("itemTooltip");
            Bindings.Require<GameObject>("sent");
            Bindings.Require<BindingMap>("penguin");
            Bindings.Require<AudioSource>("audio");
            Bindings.Require<MerurinClaimEffect>("claimEffect");
            for (int i = 1; i <= 14; i++) Bindings.Require<BindingMap>("day" + i);
            for (int i = 1; i <= 2; i++) Bindings.Require<BindingMap>("bonus" + i);
        }

        internal void Fit()
        {
            if (!Root) return;
            var size = ((RectTransform)Root.transform).rect.size;
            if (size.x <= 0 || size.y <= 0 || size == previous) return;
            previous = size;
            Bindings.Require<RectTransform>("board").localScale =
                Vector3.one * Mathf.Min(size.x / 1920, size.y / 1080);
            FitDetail();
        }
    }
}
