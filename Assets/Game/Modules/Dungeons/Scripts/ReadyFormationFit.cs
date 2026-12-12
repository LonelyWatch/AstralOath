using System;
using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    // A page-owned profile over the common formation. It owns the static parent
    // rectangles only; TeamFormationBinder retains every animated seat offset.
    internal static class ReadyFormationFit
    {
        internal static void Bind(BindingMap formation, DungeonUiArt art, BindingScope scope)
        {
            scope.Token.ThrowIfCancellationRequested();
            // Artwork-free UI fixtures keep the common layout. Actual dungeon
            // composition supplies the required original-art asset explicitly.
            if (!art) return;
            if (!formation) throw new ArgumentNullException(nameof(formation));
            bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
            bool Point(Vector2 value) => Finite(value.x) && Finite(value.y);
            if (art.readyFloorCenters == null || art.readyFloorCenters.Length != 4 ||
                !Point(art.readyFloorSize) || art.readyFloorSize.x <= 0 || art.readyFloorSize.y <= 0 ||
                !Finite(art.readyFloorYOffset) || !Finite(art.readySquadTop) || !Finite(art.readySquadWidth) ||
                art.readySquadTop < 0 || art.readySquadWidth <= 0)
                throw new InvalidDataException("Dungeon art requires its original Ready floor profile and explicit rail calibration.");
            var centers = new Vector2[4]; var pads = new RectTransform[4]; var commands = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                if (!Point(art.readyFloorCenters[i])) throw new InvalidDataException("A Ready floor centre must be finite.");
                centers[i] = art.readyFloorCenters[i] + Vector2.up * art.readyFloorYOffset;
                pads[i] = (RectTransform)formation.Require<GameButton>("position" + i).transform.parent;
                commands[i] = (RectTransform)formation.Require<GameObject>("commands" + i).transform;
            }
            var root = (RectTransform)formation.transform;
            var scroll = (RectTransform)formation.Require<ScrollRect>("squads").transform;
            var navigation = (RectTransform)scroll.parent;
            var sort = (RectTransform)formation.Require<GameButton>("sort").transform;
            var search = (RectTransform)formation.Require<GameButton>("search").transform;
            var roster = (RectTransform)formation.Require<ScrollRect>("list").transform;
            Vector2 floorSize = art.readyFloorSize;
            float top = art.readySquadTop, width = art.readySquadWidth;
            void Set(RectTransform rect, Vector2 min, Vector2 max, Vector2 size, Vector2 position)
            {
                if (rect.anchorMin != min) rect.anchorMin = min;
                if (rect.anchorMax != max) rect.anchorMax = max;
                if (rect.sizeDelta != size) rect.sizeDelta = size;
                if (rect.anchoredPosition != position) rect.anchoredPosition = position;
            }
            bool painting = false;
            void Paint()
            {
                if (painting || scope.Token.IsCancellationRequested || !root || !root.gameObject.activeInHierarchy || root.rect.height <= top) return;
                painting = true;
                try
                {
                    // The dungeon's 1920 x 1080 design surface scales as one unit.
                    // Reserve the first column for the roster toggle, outside both hit areas.
                    Set(sort, Vector2.up, Vector2.up, new Vector2(220, 60), new Vector2(237, -42));
                    Set(search, Vector2.one, Vector2.one, new Vector2(184, 60), new Vector2(-108, -42));
                    const float header = 82, footer = 160;
                    Set(roster, Vector2.zero, Vector2.one, new Vector2(0, -header - footer),
                        new Vector2(0, footer - (header + footer) * roster.pivot.y));
                    for (int i = 0; i < 4; i++)
                    {
                        Set(pads[i], Vector2.one * .5f, Vector2.one * .5f, floorSize, centers[i]);
                        // Command roots follow their matching pad. Their authored size,
                        // seat children, model surfaces and hit controls stay untouched.
                        Set(commands[i], Vector2.one * .5f, Vector2.one * .5f, commands[i].sizeDelta, centers[i]);
                    }
                    Set(navigation, Vector2.zero, Vector2.up, new Vector2(width, -top),
                        new Vector2(width * navigation.pivot.x, -top * (1 - navigation.pivot.y)));
                    float height = navigation.rect.height * .827f;
                    Set(scroll, Vector2.up, Vector2.one, new Vector2(0, height),
                        new Vector2(0, -height * (1 - scroll.pivot.y)));
                }
                finally { painting = false; }
            }
            // Establish the source positions before the common binder captures
            // its origins/registers AnimateSeats. Later relayout only repairs
            // changed static parent rectangles; unchanged values incur no writes.
            formation.GetComponent<FormationLayout>()?.ConfigurePve();
            Paint();
            Canvas.willRenderCanvases += Paint;
            scope.Add(() => Canvas.willRenderCanvases -= Paint);
        }
    }
}
