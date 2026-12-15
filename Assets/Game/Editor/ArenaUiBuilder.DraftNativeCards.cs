using System.Collections.Generic;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        // pvplive_ready.csb slot owners use one native edge as their local origin.
        private static readonly int[] NativeSlotWidths = { 291, 226, 196, 196, 226 };
        private static readonly int[] NativeSlotGlowHeights = { 131, 132, 131, 131, 130 };
        private const float NativeSlotGlowExtraWidth = 44f;
        private static readonly int[] NativeRoleXs = { 240, 186, 156, 147, 169 };
        private static readonly int[] NativeBlueLevelXs = { 200, 154, 128, 128, 154 };
        private static readonly int[] NativeRedLevelXs = { -249, -203, -180, -179, -204 };
        private static readonly int[] NativeBlueStarXs = { 140, 102, 78, 90, 90 };
        private static readonly int[] NativeRedStarXs = { -237, -200, -177, -187, -218 };
        private static readonly int[] NativeBlueBanXs = { 210, 169, 150, 150, 172 };
        private static readonly int[] NativeRedBanXs = { -204, -161, -144, -144, -169 };
        private const float NativeSlotHeight = 85f;

        private static BindingMap NativeTeamCard(RectTransform root, int index, bool enemy, bool history = false)
        {
            float width = NativeSlotWidths[index];
            float trayEdge = enemy ? width : 0;
            float direction = enemy ? -1 : 1;
            string slot = "pvplive_slot" + (index + 1);
            Sprite empty = DraftSprite(slot);
            Sprite occupied = DraftSprite(slot + (enemy ? "_red" : "_blue"));
            var button = Button(root, null, Color.clear);
            button.BlockedFeedback = true;
            var visual = TeamCardPicture(root, "Native empty slot", empty, width, new Vector2(width * .5f, 42.5f),
                new Vector2(width, 85), new Vector2(.5f, .5f));
            var filled = TeamCardPicture(root, "Native occupied sprite", occupied, width, new Vector2(width * .5f, 42.5f),
                new Vector2(width, 84), new Vector2(.5f, .5f));
            if (!enemy)
            {
                var mirror = new Vector3(-1, 1, 1);
                visual.rectTransform.localScale = mirror;
                filled.rectTransform.localScale = mirror;
            }
            filled.enabled = false;
            button.targetGraphic = visual;
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;

            var clip = TeamCardPicture(root, "Native card silhouette", occupied, width, new Vector2(width * .5f, 42.5f),
                new Vector2(width, 84), new Vector2(.5f, .5f));
            if (!enemy) clip.rectTransform.localScale = new Vector3(-1, 1, 1);
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;

            // The allies mirror the silhouette and face together. A right-edge pivot in mask
            // space becomes the native left-edge pivot on screen after that mirror.
            var portrait = TeamCardPicture(clip.rectTransform, "Native hero face", null, width,
                new Vector2(width + 1, 42.5f), new Vector2(222 * .95f, 89 * .95f),
                new Vector2(1, .5f), true);
            portrait.enabled = false;

            float roleX = trayEdge + direction * NativeRoleXs[index];
            var role = TeamCardPicture(root, "Native class", null, width, new Vector2(roleX, 42.5f + 23),
                new Vector2(46 * .65f, 46 * .65f), new Vector2(enemy ? 1 : 0, .5f), true);
            var element = TeamCardPicture(root, "Native element", null, width,
                new Vector2(roleX - direction * 30, 42.5f + 38), new Vector2(34 * .88f, 34 * .88f),
                new Vector2(enemy ? 1 : 0, 1), true);

            float levelX = trayEdge + (enemy ? NativeRedLevelXs[index] : NativeBlueLevelXs[index]);
            var level = Area(root, "Level", 0, 0, 1, 1);
            level.gameObject.AddComponent<CanvasGroup>();
            TeamCardPicture(level, "Level plate", DraftSprite("TeamBadges/hero_lv"), width,
                new Vector2(levelX, 30.5f), new Vector2(43 * .65f, 30 * .65f), Vector2.zero);
            var levelValue=BitmapNumeralLabel(Text(level,"Level value",null,30f*.65f,
                (levelX+43f*.65f)/width,1-(30.5f+30f*.65f)/NativeSlotHeight,
                38f*.65f/width,30f*.65f/NativeSlotHeight,Color.white),HeroLevelBitmapDigits(),10f/3f);
            levelValue.text="60";
            level.gameObject.SetActive(false);

            var starRoot = Area(root, "Native stars", 0, 0, 1, 1);
            starRoot.gameObject.AddComponent<CanvasGroup>();
            float starX = trayEdge + (enemy ? NativeRedStarXs[index] : NativeBlueStarXs[index]);
            var starImages = new Image[6];
            for (int star = 0; star < starImages.Length; star++)
            {
                // Current playable catalog is fully awakened; do not copy the CSB placeholder grade.
                string face = "cm_icon_star_j";
                starImages[star] = TeamCardPicture(starRoot, "Star " + (star + 1), DraftSprite("TeamBadges/" + face),
                    width, new Vector2(starX + (3 + star * 19) * .77f, 42.5f - 40 + 4 * .77f),
                    new Vector2(30 * .77f, 29 * .77f), Vector2.zero);
            }
            starRoot.gameObject.SetActive(false);

            var dim = TeamCardPicture(root, "Banned shade", empty, width, new Vector2(width / 2, 42.5f),
                new Vector2(width, 85), new Vector2(.5f, .5f));
            if (!enemy) dim.rectTransform.localScale = new Vector3(-1, 1, 1);
            dim.gameObject.SetActive(false);

            // The cropped glow retains the transparent padding of Spine's slot_line attachment.
            // Use the authored attachment bounds so the bright ridge follows the plate silhouette.
            Sprite glow = DraftSprite(slot + (enemy ? "_glow_red" : "_glow_blue"));
            var pending = TeamCardPicture(root, "Breathing pick outline", glow, width,
                new Vector2(width / 2, NativeSlotHeight / 2),
                new Vector2(width + NativeSlotGlowExtraWidth, NativeSlotGlowHeights[index]), new Vector2(.5f, .5f));
            // The red sprite is already mirrored and its baked glow is gold before tinting.
            pending.color = enemy ? new Color(1f, .30f, .46f) : new Color(.67f, .80f, 1f);
            pending.enabled = false;
            var selection = TeamCardPicture(root, "Final ban target", DraftSprite("preban_banned_icon"), width,
                new Vector2(trayEdge + direction * 70, 42.5f),
                new Vector2(75, 84), new Vector2(.5f, .5f), true);
            var guard = TeamCardPicture(root, "Native safeguard", DraftSprite("_cm_safeguard"), width,
                new Vector2(width / 2, 53.5f), new Vector2(62 * .96f, 66 * .96f), new Vector2(.5f, .5f));
            var mark = TeamCardPicture(root, "Native banned stamp", DraftSprite("_cm_banned_res"), width,
                new Vector2(trayEdge + (enemy ? NativeRedBanXs[index] : NativeBlueBanXs[index]), 39.5f),
                new Vector2(341 * .45f * .78f, 284 * .45f * .78f), new Vector2(.5f, .5f));
            selection.enabled = guard.enabled = mark.enabled = false;
            if (history)
            {
                // The static record uses the draft silhouettes and crop, without any live draft input or effects.
                button.enabled = false;
                foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                var entries = new List<(string, Object)> {
                    ("plate", visual), ("portrait", portrait), ("filled", filled), ("role", role), ("element", element),
                    ("levelRoot", level.gameObject), ("levelValue", levelValue), ("starRoot", starRoot.gameObject),
                    ("dim", dim), ("mark", mark)
                };
                for (int i = 0; i < starImages.Length; i++) entries.Add(("star" + i, starImages[i]));
                Bind(root, entries.ToArray());
                return root.GetComponent<BindingMap>();
            }
            // The set rig uses the same center as the slot glow with additional room for sparks.
            var confirm = Raw(root, "Confirmed pick effect", -104f / width, -104f / NativeSlotHeight,
                (width + 208f) / width, (NativeSlotHeight + 208f) / NativeSlotHeight);
            Image guardPlate = null;
            Image filledGuard = null;
            GameText guardCaption = null;
            if (index == 2)
            {
                // The two CSB anchors both sit 31 px in from the outside edge of slot three.
                filledGuard = TeamCardPicture(root, "Native active safeguard", DraftSprite("_cm_safeguard_glow"),
                    width, new Vector2(trayEdge + direction * 31, 54.5f), new Vector2(54, 57), new Vector2(.5f, .5f));
                filledGuard.enabled = false;
                guardPlate = TeamCardPicture(root, "Native safeguard plate", DraftSprite("pvplive_slot3_safeguard"),
                    width, new Vector2(width / 2 + (enemy ? .5f : -.5f), 42.5f), new Vector2(197, 85), new Vector2(.5f, .5f));
                if (enemy) guardPlate.rectTransform.localScale = new Vector3(-1, 1, 1);
                guardPlate.transform.SetSiblingIndex(clip.transform.GetSiblingIndex());
                guardPlate.enabled = false;
                guardCaption = Text(root, "Ban protection caption", "arena.draft.safeguard", 26 * .66f * 1.5f,
                    (98f - 57.5f) / width, (70.5f - 13f) / NativeSlotHeight,
                    115f / width, 26f / NativeSlotHeight, new Color32(145, 145, 145, 255), TMPro.TextAlignmentOptions.Center);
                guardCaption.enableWordWrapping = false;
                guardCaption.enabled = false;
            }

            var name = Text(root, "Legacy name", null, 1, 0, 0, 0, 0, Color.clear);
            var stars = Text(root, "Legacy stars", null, 1, 0, 0, 0, 0, Color.clear);
            var state = Text(root, "Slot status", null, 23, .14f, .32f, .72f, .33f, alignment: TMPro.TextAlignmentOptions.Center);
            var keys = new List<(string, Object)>
            {
                ("button", button), ("filled", filled), ("pending", pending), ("selection", selection), ("portrait", portrait),
                ("guard", guard), ("mark", mark), ("element", element), ("role", role), ("name", name),
                ("stars", stars), ("state", state), ("dim", dim), ("levelRoot", level.gameObject),
                ("levelValue", levelValue), ("starRoot", starRoot.gameObject)
            };
            if (guardPlate)
            {
                keys.Add(("guardPlate", guardPlate));
                keys.Add(("guardCaption", guardCaption));
                keys.Add(("filledGuard", filledGuard));
            }
            confirm.transform.SetAsLastSibling();
            keys.Add(("confirm", confirm));
            for (int star = 0; star < starImages.Length; star++)
                keys.Add(("star" + star, starImages[star]));
            Bind(root, keys.ToArray());
            return root.GetComponent<BindingMap>();
        }

        // Normalize authored bottom-left coordinates so a 291×85 or other native tray size
        // keeps the exact CSB placement when the enclosing stage is fitted to the design canvas.
        private static Image TeamCardPicture(RectTransform parent, string name, Sprite sprite, float nativeWidth,
            Vector2 position, Vector2 size, Vector2 pivot, bool preserveAspect = false)
        {
            float left = position.x - size.x * pivot.x;
            float bottom = position.y - size.y * pivot.y;
            var result = Picture(parent, name, sprite, left / nativeWidth,
                1 - (bottom + size.y) / NativeSlotHeight, size.x / nativeWidth, size.y / NativeSlotHeight,
                preserveAspect);
            result.rectTransform.pivot = pivot;
            return result;
        }
    }
}
