using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string BagSortTriggerPath = Home + "Res/Prefab/BagSortTrigger.prefab";
        private const string HeaderActionFolder = Home + "Res/Prefab/";

        [MenuItem("Tools/UI/复用顶栏头像和排序入口")]
        public static void GenerateSharedUiReuse()
        {
            // Narrow migration of imported prefab contents. Do not rerun a whole-page builder.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var headerPages = new (string Path, int Actions)[]
            {
                (HeaderActionFolder + "AccountHeader.prefab", 3),
                (HeaderActionFolder + "HomeMoreMenu.prefab", 2),
                (HeaderActionFolder + "EquipmentEnhancement.prefab", 3),
                (HeaderActionFolder + "SingleSlotEquipment.prefab", 3),
                (HeaderActionFolder + "HeroInventory.prefab", 6),
                ("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab", 3),
                ("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab", 3),
                ("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab", 3),
            };
            GenerateHeaderActions();
            GenerateBagSortTrigger();
            foreach (var (path, actions) in headerPages)
                UpdateSharedUiPrefab(path, root =>
                {
                    MigrateHeaderActions(root, actions);
                    if (path.EndsWith("/HeroInventory.prefab", StringComparison.Ordinal))
                        MigrateBagSortTriggers(root);
                    if (path.EndsWith("/MailWindow.prefab", StringComparison.Ordinal))
                        MigrateMailFaces(root);
                });
            UpdateSharedUiPrefab(Home + "Res/Prefab/HomeWindow.prefab", root =>
                ForwardAccountActions(root.GetComponent<BindingMap>(), AccountHeaderPage.Home));
            UpdateSharedUiPrefab(Arena + "Res/Prefab/ArenaTower.prefab", root =>
            {
                var formation = root.GetComponentsInChildren<BindingMap>(true).Single(map =>
                    HasBinding(map, "scene") && HasBinding(map, "more") && HasBinding(map, "notifications"));
                ForwardAccountActions(formation, AccountHeaderPage.TowerFormation);
            });
            UpdateSharedUiPrefab("Assets/Game/Modules/ChannelChat/Res/Prefab/ChannelChat.prefab", MigrateChannelFace);
            AssetDatabase.SaveAssets();
        }

        private static void GenerateHeaderActions()
        {
            HeaderSource("HeaderBell", 48, 48, HomeMoreArt("cm_icon_account_alram"), null);
            HeaderSource("HeaderBag", 59, 66, Art("cm_hud_top_btn_bag", Home), HomeMoreArt("cm_hud_top_btn_bag_p"));
            HeaderSource("HeaderMore", 68, 66, Art("cm_hud_top_btn_quick", Home), HomeMoreArt("cm_hud_top_btn_quick_p"));
        }

        private static void HeaderSource(string name, float width, float height, Sprite normal, Sprite pressed)
        {
            // AccountHeader.TryGetPage reserves Header followed by a page name.
            // In particular, HeaderBag denotes a full AccountHeader instance.
            var root = Root("Action" + name.Substring("Header".Length));
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            root.sizeDelta = new Vector2(width, height) * HomeDesignScale;
            var button = Button(root, normal, Color.white);
            if (pressed) PressSprites(button, normal, pressed);
            Bind(root, ("button", button));
            Save(root.gameObject, HeaderActionFolder + name + ".prefab");
        }

        private static GameButton PlaceHeaderAction(RectTransform slot, string name, bool interactive, Color tint)
        {
            string path = HeaderActionFolder + name + ".prefab";
            if (!Load<GameObject>(path)) GenerateHeaderActions();
            var button = NestUi(path, slot).Require<GameButton>("button");
            button.gameObject.name = "Action" + name.Substring("Header".Length);
            button.enabled = interactive;
            button.targetGraphic.color = tint;
            button.targetGraphic.raycastTarget = interactive;
            PrefabUtility.RecordPrefabInstancePropertyModifications(button);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button.targetGraphic);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
            return button;
        }

        private static BindingMap NestBagSort(RectTransform slot)
        {
            if (!Load<GameObject>(BagSortTriggerPath)) GenerateBagSortTrigger();
            return NestUi(BagSortTriggerPath, slot);
        }

        private static BindingMap NestUi(string path, RectTransform slot)
        {
            var source = Load<GameObject>(path);
            if (!source) throw new InvalidDataException("Missing shared UI prefab " + path);
            var nested = (GameObject)PrefabUtility.InstantiatePrefab(source, slot);
            var rect = (RectTransform)nested.transform;
            FillUi(rect, slot.pivot);
            rect.SetAsFirstSibling();
            return nested.GetComponent<BindingMap>();
        }

        private static void FillUi(RectTransform rect, Vector2 pivot)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = pivot;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        private static BindingMap NestFlatAvatar(RectTransform slot, bool plate, bool fixedClip = false)
        {
            var map = NestUi(CommonUiPrefabs.AvatarPath, slot);
            // Chat and Mail supply their original flat face geometry. Their art has its own
            // silhouette and must retain the source draw order, including GM overlays.
            Object.DestroyImmediate(map.GetComponent<PlayerAvatarLayout>());
            Object.DestroyImmediate(map.GetComponent<AuthoredHeightLayout>());
            var avatar = map.Require<Image>("portrait");
            var clip = (RectTransform)avatar.transform.parent;
            var artwork = (RectTransform)clip.parent;
            FillUi(artwork, slot.pivot);
            FillUi(clip, slot.pivot);
            if (fixedClip)
            {
                clip.anchorMin = clip.anchorMax = slot.pivot;
                clip.anchoredPosition = Vector2.zero;
                clip.sizeDelta = slot.sizeDelta;
            }
            var mask = clip.GetComponent<Mask>();
            var clipImage = clip.GetComponent<Image>();
            mask.enabled = false;
            clipImage.enabled = false;
            var background = SharedAvatarPlate(map);
            background.enabled = plate;
            foreach (var item in new Object[] { artwork, clip, mask, clipImage, background })
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            return map;
        }

        private static Image SharedAvatarPlate(BindingMap map) =>
            map.transform.Find("AvatarArtwork/Plate").GetComponent<Image>();

        private static Image PlaceFlatAvatarArt(BindingMap map, string key, Sprite sprite, float x, float y, float w, float h)
        {
            var image = map.Require<Image>(key);
            image.sprite = sprite;
            image.enabled = sprite;
            image.preserveAspect = true;
            Place(image.rectTransform, x, y, w, h);
            RecordFlatAvatarArt(image);
            return image;
        }

        private static void RecordFlatAvatarArt(Image image)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            PrefabUtility.RecordPrefabInstancePropertyModifications(image.rectTransform);
        }

        private static void UpdateSharedUiPrefab(string path, Action<GameObject> update)
        {
            var root = NamePrefabs.LoadPrefabContents(path);
            try
            {
                update(root);
                foreach (var map in root.GetComponentsInChildren<BindingMap>(true)) map.Validate();
                if (!NamePrefabs.SaveAsPrefabAsset(root, path)) throw new IOException("Unable to save " + path);
            }
            finally { NamePrefabs.UnloadPrefabContents(root); }
        }

        private static void MigrateHeaderActions(GameObject page, int expected)
        {
            var controls = new (string Node, string Prefab, Sprite Art)[]
            {
                ("Notifications", "HeaderBell", HomeMoreArt("cm_icon_account_alram")),
                ("Bag", "HeaderBag", Art("cm_hud_top_btn_bag", Home)),
                ("More", "HeaderMore", Art("cm_hud_top_btn_quick", Home)),
            };
            int count = 0;
            foreach (var (node, prefab, sprite) in controls)
            foreach (var previous in page.GetComponentsInChildren<Image>(true)
                .Where(image => image.name == node && image.sprite == sprite &&
                    !PrefabUtility.GetCorrespondingObjectFromSource(image)).ToArray())
            {
                var priorButton = previous.GetComponent<GameButton>();
                var nextButton = PlaceHeaderAction(previous.rectTransform, prefab, priorButton && priorButton.enabled, previous.color);
                CopyUiImage(previous, (Image)nextButton.targetGraphic);
                if (priorButton)
                {
                    var target = nextButton.targetGraphic;
                    EditorUtility.CopySerialized(priorButton, nextButton);
                    nextButton.targetGraphic = target;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(nextButton);
                    RepointUi(page, priorButton, nextButton);
                    Object.DestroyImmediate(priorButton);
                }
                RepointUi(page, previous, nextButton.targetGraphic);
                Object.DestroyImmediate(previous);
                ++count;
            }
            if (count != expected)
                throw new InvalidDataException($"Expected {expected} local header actions on {page.name}, found {count}.");
        }

        private static void ForwardAccountActions(BindingMap consumer, AccountHeaderPage page)
        {
            var header = consumer.GetComponentsInChildren<BindingMap>(true).Single(map =>
                AccountHeader.TryGetPage(map, out var actual) && actual == page);
            foreach (string key in new[] { "more", "bag", "notifications" })
            {
                var button = header.Require<GameButton>(key);
                if (page == AccountHeaderPage.Home && key == "notifications")
                {
                    button.FeedbackSound = GameUiFeedback.Sound.Silent;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(button);
                }
                SetUiBinding(consumer, page == AccountHeaderPage.Home && key == "notifications"
                    ? "feature.notifications" : key, button);
            }
        }

        private static void MigrateBagSortTriggers(GameObject page)
        {
            var map = page.GetComponent<BindingMap>();
            foreach (string key in new[] { "bagSortLabel", "bagEquipmentSortLabel", "bagArtifactSortLabel" })
            {
                var oldLabel = map.Require<GameText>(key);
                var slot = (RectTransform)oldLabel.transform.parent;
                var oldPlate = slot.GetComponent<Image>();
                var oldIcon = slot.Find(NodeLabel.Path("Native filter icon")).GetComponent<Image>();
                var nested = NestBagSort(slot);
                var plate = nested.Require<Image>("plate");
                CopyUiImage(oldPlate, plate);
                if (slot.TryGetComponent<GameButton>(out var action) && action.targetGraphic == oldPlate)
                    action.targetGraphic = plate;
                var icon = nested.Require<Image>("icon");
                CopyUiImage(oldIcon, icon);
                CopyUiRect(oldIcon.rectTransform, icon.rectTransform);
                var label = nested.Require<GameText>("label");
                EditorUtility.CopySerialized(oldLabel, label);
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                CopyUiRect(oldLabel.rectTransform, label.rectTransform);
                RepointUi(page, oldLabel, label);
                Object.DestroyImmediate(oldLabel.gameObject);
                Object.DestroyImmediate(oldIcon.gameObject);
                Object.DestroyImmediate(oldPlate);
            }
        }

        private static void MigrateChannelFace(GameObject page)
        {
            var row = page.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<BindingMap>();
            var slot = (RectTransform)row.Require<GameButton>("avatar").transform;
            var before = row.Require<Image>("face");
            var background = slot.Find(NodeLabel.Path("Portrait background")).GetComponent<Image>();
            var frame = slot.Find(NodeLabel.Path("Portrait source ring")).GetComponent<Image>();
            MigrateFace(page, slot, before, frame, background, fixedClip: true);
        }

        private static void MigrateMailFaces(GameObject page)
        {
            var map = page.GetComponent<BindingMap>();
            var row = map.Require<GameObject>("row").GetComponent<BindingMap>();
            foreach (var (bindings, key) in new[] { (row, "avatar"), (map, "detailAvatar") })
            {
                var before = bindings.Require<Image>(key);
                var slot = (RectTransform)before.transform.parent;
                var frame = slot.Find("Ring").GetComponent<Image>();
                MigrateFace(page, slot, before, frame, null);
            }
        }

        private static void MigrateFace(GameObject page, RectTransform slot, Image before, Image frame,
            Image background, bool fixedClip = false)
        {
            int order = (background ? background : before).transform.GetSiblingIndex();
            var nested = NestFlatAvatar(slot, background, fixedClip);
            nested.transform.SetSiblingIndex(order);
            var portrait = nested.Require<Image>("portrait");
            CopyUiImage(before, portrait);
            CopyUiRect(before.rectTransform, portrait.rectTransform);
            var ring = nested.Require<Image>("frame");
            CopyUiImage(frame, ring);
            ring.sprite = CommonArt("_hero_s_frame_ally");
            PrefabUtility.RecordPrefabInstancePropertyModifications(ring);
            CopyUiRect(frame.rectTransform, ring.rectTransform);
            if (background)
            {
                var plate = SharedAvatarPlate(nested);
                Sprite commonArt = plate.sprite;
                CopyUiImage(background, plate);
                plate.sprite = commonArt;
                PrefabUtility.RecordPrefabInstancePropertyModifications(plate);
                CopyUiRect(background.rectTransform, plate.rectTransform);
                Object.DestroyImmediate(background.gameObject);
            }
            RepointUi(page, before, portrait);
            Object.DestroyImmediate(before.gameObject);
            Object.DestroyImmediate(frame.gameObject);
        }

        private static void CopyUiImage(Image previous, Image next)
        {
            EditorUtility.CopySerialized(previous, next);
            next.canvasRenderer.cullTransparentMesh = previous.canvasRenderer.cullTransparentMesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(next);
            PrefabUtility.RecordPrefabInstancePropertyModifications(next.canvasRenderer);
        }

        private static void CopyUiRect(RectTransform previous, RectTransform next)
        {
            next.anchorMin = previous.anchorMin;
            next.anchorMax = previous.anchorMax;
            next.pivot = previous.pivot;
            next.sizeDelta = previous.sizeDelta;
            next.anchoredPosition3D = previous.anchoredPosition3D;
            next.localScale = previous.localScale;
            next.localRotation = previous.localRotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(next);
        }

        private static void CenterFixedUi(RectTransform rect)
        {
            var parent = (RectTransform)rect.parent;
            Vector2 size = rect.rect.size;
            var position = rect.anchoredPosition + Vector2.Scale(
                rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot) - Vector2.one * .5f,
                parent.rect.size);
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static bool HasBinding(BindingMap map, string key)
        {
            var entries = new SerializedObject(map).FindProperty("entries");
            for (int index = 0; index < entries.arraySize; index++)
                if (entries.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue == key)
                    return true;
            return false;
        }

        private static void SetUiBinding(BindingMap map, string key, Object target)
        {
            var serialized = new SerializedObject(map);
            var entries = serialized.FindProperty("entries");
            for (int index = 0; index < entries.arraySize; index++)
            {
                var entry = entries.GetArrayElementAtIndex(index);
                if (entry.FindPropertyRelative("key").stringValue != key) continue;
                entry.FindPropertyRelative("component").objectReferenceValue = target;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                return;
            }
            throw new InvalidDataException("Missing forwarded binding " + key);
        }

        private static void RepointUi(GameObject page, Object previous, Object next)
        {
            foreach (var map in page.GetComponentsInChildren<BindingMap>(true))
            {
                var serialized = new SerializedObject(map);
                var entries = serialized.FindProperty("entries");
                for (int index = 0; index < entries.arraySize; index++)
                {
                    var target = entries.GetArrayElementAtIndex(index).FindPropertyRelative("component");
                    if (target.objectReferenceValue == previous) target.objectReferenceValue = next;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
