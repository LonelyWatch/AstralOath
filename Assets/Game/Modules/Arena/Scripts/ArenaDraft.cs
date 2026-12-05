using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed class ArenaDraft : UIBaseView
    {
        public const string Address = "arena/draft";
        public override string PrefabPath => Address;

        internal GameText Label(string key) => Bindings.Require<GameText>(key);
        internal GameButton Button(string key) => Bindings.Require<GameButton>(key);
        internal GameObject Node(string key) => Bindings.Require<GameObject>(key);
        internal Image Picture(string key) => Bindings.Require<Image>(key);
        internal RawImage Surface(string key) => Bindings.Require<RawImage>(key);
        internal ScrollRect Scroll(string key) => Bindings.Require<ScrollRect>(key);
        internal TMP_InputField Search(string key) => Bindings.Require<TMP_InputField>(key);
        internal BindingMap Card(string side, int index) => Bindings.Require<BindingMap>(side + index);
        internal BindingMap Avatar(string side) => Bindings.Require<BindingMap>(side + "Avatar");
        internal RectTransform Layout { get; private set; }
        private WatchProfile watchProfile;

        internal void FitLayout()
        {
            if (watchProfile != null) { watchProfile.Apply(); return; }
            var layout = Layout;
            var parent = (RectTransform)layout.parent;
            float scale = Mathf.Min(parent.rect.width / 1920f, parent.rect.height / 1080f);
            layout.localScale = Vector3.one * Mathf.Max(.01f, scale);
        }

        internal IDisposable UseWatchLayout()
        {
            if (watchProfile != null) throw new InvalidOperationException("Draft already has a watch profile.");
            return watchProfile = new WatchProfile(this);
        }

        // A mode of this same authored tree. No second stage, cards or layout
        // components are created. The participant's fixed design is restored on exit.
        private sealed class WatchProfile : IDisposable
        {
            readonly ArenaDraft view;
            readonly RectTransform stage;
            readonly List<(RectTransform rect, Vector2 min, Vector2 max, Vector2 pivot, Vector2 size, Vector2 point, Vector3 scale)> rects =
                new List<(RectTransform, Vector2, Vector2, Vector2, Vector2, Vector2, Vector3)>();
            readonly List<(GameObject node, bool active)> visibility = new List<(GameObject, bool)>();
            readonly List<(GameText text, Color color)> seatColors = new List<(GameText, Color)>();
            readonly GameText title, hint;
            readonly Color titleColor, hintColor;
            readonly float hintSize;
            readonly FontStyles hintStyle;
            readonly TextAlignmentOptions hintAlignment;
            bool disposed;
            internal WatchProfile(ArenaDraft view)
            {
                this.view = view;
                stage = (RectTransform)view.Card("blue", 0).transform.parent;
                if (Vector2.Distance(stage.rect.size, new Vector2(1497, 1080)) > .003f || stage.parent != view.Layout)
                    throw new InvalidOperationException("Watch profile requires the original positive 998x720 draft stage.");
                foreach (var node in view.Root.GetComponentsInChildren<Transform>(true)) visibility.Add((node.gameObject, node.gameObject.activeSelf));
                Save(view.Layout); Save(stage);
                // watching.csb LEFT=(18,-69.001), RIGHT=(width-998-13,-69.001).
                // Rebase the original direct seat roles onto their actual edges.
                foreach (bool right in new[] { false, true })
                {
                    string side = right ? "red" : "blue";
                    for (int index = 0; index < 5; index++) Edge((RectTransform)view.Card(side, index).transform, right, true);
                    Edge(view.Picture(side).rectTransform, right, true);
                    var unlit = stage.Find(NodeLabel.Path(right ? "Red active arc unlit rail" : "Blue active arc unlit rail")) as RectTransform;
                    if (!unlit) throw new InvalidOperationException("Original draft unlit arc is missing.");
                    Edge(unlit, right, true);
                    Edge(view.Surface(side + "Guide").rectTransform, right, true);
                    var rail = stage.Find(NodeLabel.Path(right ? "Native right rail" : "Native left rail")) as RectTransform;
                    if (!rail) throw new InvalidOperationException("Original draft rail is missing.");
                    Edge(rail, right, true);
                    var line = stage.Find(NodeLabel.Path(right ? "Red header" : "Blue header")) as RectTransform;
                    if (!line) throw new InvalidOperationException("Original draft header rule is missing.");
                    Edge(line, right, false);
                    string seat = right ? "guest" : "host";
                    var seatName = view.Label(seat);
                    seatColors.Add((seatName, seatName.color));
                    // watching.csb uses the match side's ink; participant style is restored on exit.
                    seatName.color = right ? new Color32(254, 30, 30, 255) : new Color32(68, 148, 255, 255);
                    var name = seatName.rectTransform; Save(name);
                    Place(name, new Vector2(right ? 1 : 0, .5f), new Vector2(right ? -346.5f : 343.5f, 252), name.rect.size / 1.5f);
                    var avatar = (RectTransform)view.Avatar(seat).transform; Save(avatar);
                    Place(avatar, new Vector2(right ? 1 : 0, .5f), new Vector2(right ? -148 : 148, 225), Vector2.one * (126 * .7f * .9f));
                }
                title = view.Label("title"); titleColor = title.color; Save(title.rectTransform);
                // pvplive_ready_draft_watching.csb /Layer/CENTER/n_top/t_step:
                // Widget width799 at scale.47. Watching alone adopts that width;
                // keep the participant title height, font and overflow policy.
                var titleSize = title.rectTransform.rect.size / 1.5f;
                titleSize.x = 799f * .47f;
                Place(title.rectTransform, Vector2.one * .5f, new Vector2(0, 256), titleSize);
                var clock = (RectTransform)view.Label("timer").transform.parent; Save(clock);
                // Reuse the authored countdown, including its original digit rectangles.
                // Its vertical placement is fitted to Ref130, not a CSB intrinsic digit size.
                Place(clock, Vector2.one * .5f, new Vector2(0, 194), clock.rect.size / 1.5f);
                hint = view.Label("hint"); Save(hint.rectTransform);
                hintSize = hint.fontSize; hintStyle = hint.fontStyle; hintAlignment = hint.alignment; hintColor = hint.color;
                Place(hint.rectTransform, Vector2.one * .5f, new Vector2(0, -204), new Vector2(660, 44));
                hint.fontSize = 50 * .52f * 1.5f; hint.fontStyle = FontStyles.Normal; hint.alignment = TextAlignmentOptions.Center;
                stage.anchorMin = Vector2.zero; stage.anchorMax = Vector2.one;
                stage.pivot = Vector2.one * .5f; stage.sizeDelta = stage.anchoredPosition = Vector2.zero;
                Apply();
            }
            void Save(RectTransform rect)
            {
                if (rects.Exists(entry => entry.rect == rect)) throw new InvalidOperationException("Duplicate watch layout role.");
                rects.Add((rect, rect.anchorMin, rect.anchorMax, rect.pivot, rect.sizeDelta, rect.anchoredPosition, rect.localScale));
            }
            void Edge(RectTransform rect, bool right, bool lower)
            {
                if (rect.parent != stage) throw new InvalidOperationException("Watch seat role left its original stage.");
                Save(rect); Vector2 size = rect.rect.size;
                var anchor = new Vector2(right ? 1 : 0, .5f);
                var prior = rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot);
                var point = rect.anchoredPosition + Vector2.Scale(prior - anchor, stage.rect.size);
                rect.anchorMin = rect.anchorMax = anchor; rect.sizeDelta = size;
                rect.anchoredPosition = point + new Vector2(right ? -13 : 18, lower ? -69.001f : 0) * 1.5f;
            }
            static void Place(RectTransform rect, Vector2 anchor, Vector2 sourcePoint, Vector2 sourceSize)
            {
                rect.anchorMin = rect.anchorMax = anchor; rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = sourceSize * 1.5f; rect.anchoredPosition = sourcePoint * 1.5f;
            }
            internal void Apply()
            {
                if (disposed || !view.Root) return;
                var parent = (RectTransform)view.Layout.parent; var frame = parent.rect.size;
                if (frame.x <= 0 || frame.y <= 0) return;
                float scale = Mathf.Max(.01f, Mathf.Min(frame.x / 1920, frame.y / 1080));
                view.Layout.localScale = Vector3.one * scale;
                view.Layout.sizeDelta = new Vector2(frame.x / scale, 1080);
            }
            public void Dispose()
            {
                if (disposed) return; disposed = true;
                for (int i = rects.Count - 1; i >= 0; i--)
                {
                    var saved = rects[i]; if (!saved.rect) continue;
                    saved.rect.anchorMin = saved.min; saved.rect.anchorMax = saved.max; saved.rect.pivot = saved.pivot;
                    saved.rect.sizeDelta = saved.size; saved.rect.anchoredPosition = saved.point; saved.rect.localScale = saved.scale;
                }
                if (title) title.color = titleColor;
                if (hint) { hint.fontSize = hintSize; hint.fontStyle = hintStyle; hint.alignment = hintAlignment; hint.color = hintColor; }
                foreach (var saved in seatColors) if (saved.text) saved.text.color = saved.color;
                foreach (var saved in visibility) if (saved.node) saved.node.SetActive(saved.active);
                view.watchProfile = null;
            }
        }

        public override void Validate()
        {
            foreach (string key in new[] { "title", "timer", "preTimer", "host", "guest", "hint", "preCount", "actionLabel", "preActionLabel", "status", "rosterFilterLabel" })
                _ = Label(key);
            foreach (string key in new[] { "action", "preAction", "openRosterFilters", "preSort" }) _ = Button(key);
            _ = Label("preSortLabel");
            foreach (string key in new[] { "preban", "formation", "preSelected", "revealedOwn", "revealedEnemy", "rosterEmpty", "rosterFilters", "row", "gridCell", "chip", "recent", "preHeader", "reveal", "revealHeroes" })
                _ = Node(key);
            foreach (string key in new[] { "roster", "grid" }) _ = Scroll(key);
            foreach (string key in new[] { "search", "preSearch" }) _ = Search(key);
            foreach (string key in new[] { "blue", "red", "featuredFallback", "banMark" }) _ = Picture(key);
            foreach (string clock in new[] { "timer", "preTimer" })
                foreach (string digit in new[] { "Tens", "Units", "Single" })
                    _ = Picture(clock + digit);
            _ = Surface("featured");
            _ = Surface("banFeedback");
            _ = Surface("blueGuide");
            _ = Surface("redGuide");
            _ = Picture("actionArrow");
            Layout = Bindings.Require<RectTransform>("layout");
            _ = Picture("banGlow");
            _ = Node("hostPing");
            _ = Bindings.Require<BindingMap>("hostAvatar"); _ = Bindings.Require<BindingMap>("guestAvatar");
            for (int index = 0; index < 5; index++)
            {
                ValidateCard(Card("blue", index));
                ValidateCard(Card("red", index));
                _ = Card("blue", index).Require<RawImage>("confirm");
                _ = Card("red", index).Require<RawImage>("confirm");
            }
            for (int index = 0; index < 4; index++)
            {
                ValidateCard(Card("formation", index));
                _ = Card("formation", index).Require<RawImage>("model");
            }
            foreach (string key in new[] { "row", "gridCell", "chip" })
                ValidateCard(Node(key).GetComponent<BindingMap>());
            _ = Node("gridCell").GetComponent<BindingMap>().Require<RawImage>("prebanEffect");
        }

        private static void ValidateCard(BindingMap card)
        {
            _ = card.Require<GameButton>("button");
            _ = card.Require<Image>("portrait");
            _ = card.Require<Image>("selection");
            _ = card.Require<GameText>("name");
        }
    }
}
