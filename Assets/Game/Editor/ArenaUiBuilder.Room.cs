using File = global::AstralOath.Editor.NameFiles;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.IO;
using System.Linq;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static GameObject BuildCreate()
        {
            var root = Root("ArenaCreateRoom");
            Paint(Area(root, "Modal dim base", 0, 0, 1, 1), null, Black(63f / 255f));
            var dismiss = Button(Area(root, "Backdrop", 0, 0, 1, 1), Art("_dim"), Color.white);
            dismiss.transition = Selectable.Transition.None;
            dismiss.FeedbackSound = GameUiFeedback.Sound.Normal;
            var frame = Area(Area(root, "Create dialog bounds", .03f, .040f, .94f, .944f),
                "Create dialog frame", 0, 0, 1, 1);
            var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            const float cardHeight = .942f;
            fit.aspectRatio = 764f / 645f * cardHeight;
            var card = Area(frame, "Create dialog", 0, 0, 1, cardHeight);
            Paint(card, Art("arena_create_dialog_bg"), Color.white, true, true);
            Text(card, "Create title", "arena.create", 39, .057f, .022f, .88f, .07f).fontStyle = FontStyles.Bold;
            NativeRule(card, "Header divider", .046f, .096f, .908f, .023f, new Color32(170, 184, 187, 225));
            Text(card, "Name label", "arena.room_name", 30, .05f, .143f, .19f, .079f, Mist);
            var name = Input(card, "Room name", "arena.enter_text", 28, .262f, .132f, .685f, .084f);
            Text(card, "Room name hint", "arena.room_name_hint", 24, .262f, .221f, .68f, .054f, new Color32(149, 158, 167, 255));

            Text(card, "Public label", "arena.privacy", 30, .05f, .298f, .19f, .079f, Mist);
            var toggleArea = Area(card, "Set password toggle", .260f, .301f, .246f, .072f);
            var toggle = toggleArea.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = Paint(toggleArea, null, Color.clear, true);
            toggle.targetGraphic.canvasRenderer.cullTransparentMesh = false;
            Picture(toggleArea, "Box", CommonArt("cm_checkbg"), .008f, .16f, .174f, .68f, true);
            var box = Picture(toggleArea, "Check", CommonArt("cm_checkicon2"), .008f, .16f, .174f, .68f, true);
            toggle.graphic = box;
            toggle.isOn = false;
            Text(toggleArea, "Set password", "arena.set_password", 28, .216f, .01f, .78f, .98f);
            var passwordOptions = Area(card, "Password options", .517f, .287f, .43f, .101f);
            var passwordState = passwordOptions.gameObject.AddComponent<CanvasGroup>();
            passwordState.alpha = .30f;
            passwordState.interactable = false;
            passwordState.blocksRaycasts = false;
            VerticalRule(passwordOptions, "Privacy separator", 0, .020f, .042f, .980f, Mist * .7f);
            Text(passwordOptions, "Password hint", "arena.password_hint", 23, .077f, 0, .395f, .861f, Mist, wrap: true);
            var password = Input(passwordOptions, "Password", "arena.enter_text", 4, .507f, .040f, .493f, .772f, true);
            var passwordColors = password.colors;
            passwordColors.disabledColor = passwordColors.normalColor;
            password.colors = passwordColors;
            password.interactable = false;
            foreach (var field in new[] { name, password })
                ((Image)field.targetGraphic).sprite = Art("_box_w4");

            Text(card, "Chat permission", "arena.chat_setting", 28, .05f, .410f, .19f, .095f, Mist, wrap: true);
            var allow = ChatChoice(card, "Allow", "arena.allow", .261f, new Color32(61, 119, 8, 255),
                out var allowCaption, out var allowSelection);
            var deny = ChatChoice(card, "Deny", "arena.deny", .418f, new Color32(162, 27, 27, 255),
                out var denyCaption, out var denySelection);
            denySelection.enabled = false;
            Text(card, "Rules label", "arena.rules", 30, .05f, .638f, .19f, .070f, Mist);
            var rules = Scroll(card, "Rules", .256f, .510f, .719f, .345f, horizontal: true);
            var keys = new System.Collections.Generic.List<(string, Object)>
            {
                ("name", name), ("password", password), ("passwordState", passwordState), ("locked", toggle),
                ("allow", allow), ("deny", deny), ("allowCaption", allowCaption), ("denyCaption", denyCaption),
                ("allowSelection", allowSelection), ("denySelection", denySelection), ("rules", rules)
            };
            foreach (var (id, index) in new[] { ("wild",5), ("draft",4), ("round",3), ("no_duplicate_class",2), ("basic",1) })
            {
                var option = Area(rules.content, id, 0, 0, 0, 1);
                var size = option.gameObject.AddComponent<LayoutElement>();
                size.preferredWidth = 278;
                var tile = Area(option, "Square card", 0, 0, 1, 1);
                var tileAspect = tile.gameObject.AddComponent<AspectRatioFitter>();
                tileAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                tileAspect.aspectRatio = 1;
                var button = Button(tile, Art("pvplive_mod_" + index.ToString("00")), Color.white);
                var selected = Picture(tile, "Selection", Art("_select"), -.018f, -.018f, 1.036f, 1.036f);
                if (selected.sprite && selected.sprite.border != Vector4.zero) selected.type = Image.Type.Sliced;
                if (!selected.sprite)
                {
                    selected.enabled = true;
                    selected.color = new Color(1f, .86f, .34f, .12f);
                    var edge = selected.gameObject.AddComponent<Outline>();
                    edge.effectColor = new Color(1f, .9f, .48f, .9f);
                    edge.effectDistance = new Vector2(4, 4);
                }
                var caption = Text(tile, "Rule label", "arena.rule." + id, 31, .073f, .053f, .81f, .28f,
                    alignment: TextAlignmentOptions.TopLeft, wrap: true);
                caption.fontStyle = FontStyles.Bold;
                keys.Add(("rule_" + id, button));
                keys.Add(("selection_" + id, selected));
            }
            Paint(Area(card, "Footer separator", .020f, .859f, .960f, .00125f), null, new Color32(81, 117, 145, 180));
            var status = Text(card, "Create status", null, 22, .031f, .956f, .938f, .035f,
                new Color32(255, 191, 158, 255), TextAlignmentOptions.Center);
            var cancel = CommonButton(card, "CancelButton", "arena.cancel", .246f, .871f, .242f, .098f);
            var confirm = CommonButton(card, "ConfirmButton", "arena.confirm", .502f, .871f, .242f, .098f);
            var dismissHint = Area(frame, "Dismiss hint", .432f, .950f, .136f, .048f);
            Picture(dismissHint, "Dismiss icon", Art("cm_icon_etcclose"), 0, .27f, .17f, .49f, true).color
                = new Color32(135, 135, 135, 255);
            Text(dismissHint, "Dismiss caption", "arena.touch_close", 21, .225f, 0, .775f, 1,
                new Color32(176, 176, 176, 255));
            keys.Add(("dismiss", dismiss)); keys.Add(("status", status)); keys.Add(("cancel", cancel)); keys.Add(("confirm", confirm));
            Bind(root, keys.ToArray());
            ArenaDialogAuthor.ConfigureCreate(root.GetComponent<BindingMap>());
            CoreButtonAuthor.ConfigureCreate(root.GetComponent<BindingMap>());
            BindRoomTitle(root.GetComponent<BindingMap>());
            return root.gameObject;
        }

        private static GameButton ChatChoice(RectTransform card, string name, string key, float x, Color selected,
            out GameText caption, out Image selection)
        {
            var button = Action(card, name, key, 26, x, .418f, .147f, .069f, out caption,
                CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(button);
            selection = Paint(Area((RectTransform)button.transform, "Selected", 0, 0, 1, 1),
                Art("_btn_small_white"), selected, sliced: true);
            selection.rectTransform.SetAsFirstSibling();
            PressDecorations(button, (selection, CommonArt("_btn_small_black_p")));
            return button;
        }

        public static void GenerateRoom()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row => row.key, row => row.text);
            Save(BuildRoom(), Assets[3].Path);
            UIViewRegistry.ValidatePrefab<ArenaRoom>(Load<GameObject>(Assets[3].Path));
        }

        // Preserve existing nested-prefab ids, layout overrides and authoring corrections.
        public static void GenerateRoomAndDirectory()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row => row.key, row => row.text);
            Edit(1, map => ConfigureRoomList(map.Require<ScrollRect>("list")));
            Edit(2, BindRoomTitle);
            Edit(3, BindRoomActions);
            UIViewRegistry.ValidatePrefab<ArenaDirectory>(Load<GameObject>(Assets[1].Path));
            UIViewRegistry.ValidatePrefab<ArenaCreateRoom>(Load<GameObject>(Assets[2].Path));
            UIViewRegistry.ValidatePrefab<ArenaRoom>(Load<GameObject>(Assets[3].Path));

            void Edit(int index, System.Action<BindingMap> configure)
            {
                string path = Assets[index].Path;
                var instance = NamePrefabs.LoadPrefabContents(path);
                try
                {
                    configure(instance.GetComponent<BindingMap>());
                    if (!NamePrefabs.SaveAsPrefabAsset(instance, path)) throw new IOException(path);
                }
                finally { NamePrefabs.UnloadPrefabContents(instance); }
            }
        }

        private static void ConfigureRoomList(ScrollRect list)
        {
            list.movementType = ScrollRect.MovementType.Elastic;
            list.elasticity = .1f;
            list.scrollSensitivity = 48;
            var hint = list.verticalScrollbar ? list.verticalScrollbar.GetComponent<CanvasGroup>() : HelpScrollHint(list);
            var track = (RectTransform)hint.transform;
            track.anchoredPosition = new Vector2(-3, 0);
            track.sizeDelta = new Vector2(8, -36);
            list.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            hint.alpha = 0;
        }

        private static void AddRoomBinding(BindingMap map, string key, Object value)
        {
            var serialized = new SerializedObject(map);
            var entries = serialized.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; ++i)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key) return;
            entries.arraySize++;
            var entry = entries.GetArrayElementAtIndex(entries.arraySize - 1);
            entry.FindPropertyRelative("key").stringValue = key;
            entry.FindPropertyRelative("component").objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindRoomTitle(BindingMap map) =>
            AddRoomBinding(map, "title", map.GetComponentsInChildren<GameText>(true).Single(t => t.name == "CreateTitle"));

        private static void BindRoomActions(BindingMap map)
        {
            var controls = (RectTransform)map.Require<GameObject>("draftSettings").transform;
            var board = (RectTransform)controls.parent;
            if (board.Find("RoomTools")) return;
            var template = map.Require<GameObject>("memberRow").GetComponent<BindingMap>();
            var select = Button((RectTransform)template.transform, null, Color.clear);
            select.transition = Selectable.Transition.None;
            var add = Paint(Box((RectTransform)template.transform, "Add", -46, 0, 82, 82, 1),
                FormationIcon("HeroConfigBtnAdd"), Color.white);
            AddRoomBinding(template, "select", select);
            AddRoomBinding(template, "add", add.gameObject);
            add.gameObject.SetActive(false);

            var left = map.Require<GameText>("hostName").rectTransform;
            var right = map.Require<GameText>("guestName").rectTransform;
            var vacant = map.Require<Image>("vacant");
            vacant.sprite = FormationIcon("HeroConfigBg");
            vacant.color = new Color32(203, 8, 18, 255);
            var leftVacant = Paint(Box(left, "LeftVacant", 0, -34, 266, 139), vacant.sprite, new Color32(52, 133, 220, 255));
            var empty = Object.Instantiate(map.Require<GameObject>("emptyInfo"), left, false);
            empty.name = "LeftInfo";
            PlaceBox((RectTransform)empty.transform, 0, 168, 360, 124);
            var ready = Object.Instantiate(map.Require<GameText>("guestReady"), left, false);
            ready.name = "LeftReady";
            PlaceBox(ready.rectTransform, 0, -112, 180, 45);
            AddRoomBinding(map, "leftVacant", leftVacant);
            AddRoomBinding(map, "leftInfo", empty);
            AddRoomBinding(map, "leftReady", ready);
            Seat(left, "left");
            Seat(right, "right");
            var dismiss = Button(Area(board, "SeatDismiss", 0, 0, 1, 1), null, Color.clear);
            dismiss.transition = Selectable.Transition.None;
            dismiss.transform.SetAsFirstSibling();
            dismiss.gameObject.SetActive(false);
            AddRoomBinding(map, "seatDismiss", dismiss);

            // Controls share one design scale. Their outer bounds are set from the two
            // neighbouring RoomLayout buttons when the safe area changes.
            var tools = Box(board, "RoomTools", 0, 0, 256, 68, 1);
            var row = tools.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            row.spacing = 5;
            AddRoomBinding(map, "tools", tools);
            Tool(tools, "music", "LobbyIcons/IconMenuBgmusic");
            Tool(tools, "invite", "LobbyIcons/IconMenuInvite");
            Tool(tools, "settings", "LobbyControls/IconQuickSetting");
            Tool(board, "roomInfo", null);
            var opening = Tool(controls, "openingRule", "LobbyControls/IconRtaOpeningrule");
            var icon = opening.GetComponentsInChildren<Image>(true).Last();
            PlaceBox(icon.rectTransform, -30, 0, 54, 54);
            var off = Text((RectTransform)opening.transform, "OpeningState", "arena.draft.room_off", 23, 0, 0, 1, 1,
                Color.white, TextAlignmentOptions.Center);
            PlaceBox(off.rectTransform, 30, 0, 64, 50);

            GameButton Tool(RectTransform parent, string key, string path)
            {
                var rect = Box(parent, key, 0, 0, 80, 68);
                var button = Button(rect, CommonArt("_btn_small_black"), Color.white);
                PressSmallBlack(button);
                var sprite = path == null ? Load<Sprite>(Common + "Textures/Formation/Controls/CmIconEtcinfor.png")
                    : Load<Sprite>(Arena + "Res/Textures/" + path + ".png");
                var picture = Picture(rect, "Symbol", sprite, 0, 0, 1, 1, true);
                picture.rectTransform.sizeDelta = new Vector2(-16, -12);
                picture.color = new Color32(255, 255, 255, 149);
                AddRoomBinding(map, key, button);
                return button;
            }

            void Seat(RectTransform parent, string side)
            {
                var rect = Box(parent, side + "Seat", 0, 96, 266, 232);
                var button = Button(rect, null, Color.clear);
                button.transition = Selectable.Transition.None;
                AddRoomBinding(map, side + "Seat", button);
                foreach (string action in new[] { "Remove", "Swap", "Add" })
                {
                    var sprite = FormationIcon("HeroConfigBtn" + (action == "Swap" ? "Change" : action));
                    var symbol = Paint(Box(rect, action, 0, -92, 110, 110), sprite, Color.white, true);
                    AddRoomBinding(map, side + action, symbol.gameObject);
                    symbol.gameObject.SetActive(false);
                }
            }

            Sprite FormationIcon(string name) => Load<Sprite>(Common + "Textures/Formation/Controls/" + name + ".png");
            RectTransform Box(RectTransform parent, string name, float x, float y, float w, float h, float anchorX = .5f)
            {
                var r = Area(parent, name, 0, 0, 1, 1);
                PlaceBox(r, x, y, w, h, anchorX);
                return r;
            }
            void PlaceBox(RectTransform r, float x, float y, float w, float h, float anchorX = .5f)
            {
                r.anchorMin = r.anchorMax = new Vector2(anchorX, .5f);
                r.anchoredPosition = new Vector2(x, y);
                r.sizeDelta = new Vector2(w, h);
            }
        }

        private static GameObject BuildRoom()
        {
            var root = Root("ArenaRoom");
            Paint(Area(root, "Backdrop", 0, 0, 1, 1), null, Deep);
            Cover(root, "Courtyard", Art("room_courtyard"), referenceBackdrop: true);
            Paint(Area(root, "Scene tint", 0, 0, 1, 1), null, Black(.48f));
            Picture(root, "Native room vignette", Art("vignetting4"), 0, 0, 1, 1);
            var left = Area(root, "Room contents", 0, 0, .604f, 1);
            Picture(left, "Room header shading", Art("_grow_s"), 0, -.020f, 1, .266f);
            var leave = Button(Area(left, "Leave room", .024f, .012f, .077f, .065f), Art("_box_r_op80"), new Color32(184, 184, 184, 255));
            leave.FeedbackSound = GameUiFeedback.Sound.Back;
            PressSmallBlack(leave);
            Picture((RectTransform)leave.transform, "Leave icon", Load<Sprite>(Common + "Textures/Hud/CmHudTopBtnEsc.png"), 0, -.17f, 1, 1.34f, true);
            var roomHeading = Area(left, "Room heading", .12f, .007f, .80f, .074f);
            InlineHeading(roomHeading, 7f);
            var name = Text(roomHeading, "Room title", null, 40, 0, 0, 1, 1);
            name.gameObject.AddComponent<LayoutElement>().minWidth = 0;
            name.fontStyle = FontStyles.Bold;
            var roomLock = Picture(roomHeading, "Room lock", Art("cm_icon_etclock"), 0, 0, 1, 1, true);
            var lockSize = roomLock.gameObject.AddComponent<LayoutElement>();
            lockSize.minWidth = lockSize.preferredWidth = 40;
            lockSize.preferredHeight = 47;
            roomLock.gameObject.SetActive(false);
            NativeRule(left, "Top rule", .024f, .079f, .954f, .023f, Gold, "_bar_2");
            Picture(left, "Rule board", Load<Sprite>(Common + "Textures/Hud/Grow.png"), .330f, .128f, .35f, .190f).color
                = new Color32(255, 255, 255, 107);
            Picture(left, "Battle rule icon", Art("icon_menu_battle"), .446f, .184f, .034f, .035f, true).color = Gold;
            Text(left, "Battle rule caption", "arena.rules", 27, .481f, .183f, .21f, .043f, Gold);
            NativeRule(left, "Rule accent", .39f, .221f, .22f, .021f, Gold, "_bar_2");
            var rule = Text(left, "Battle rule", null, 30, .37f, .236f, .27f, .045f, Color.white, TextAlignmentOptions.Center);
            var host = ArenaAvatar(left, "Host avatar", .148f, .251f, .155f, .197f);
            var guest = ArenaAvatar(left, "Guest avatar", .651f, .251f, .155f, .197f);
            Picture(host.transform as RectTransform, "Host rank", Art("icon_pvp_sa_league_place"), .943f, .326f, .52f, .49f, true);
            Picture(guest.transform as RectTransform, "Guest rank", Art("icon_pvp_sa_league_place"), .943f, .326f, .52f, .49f, true);
            var vacant = Picture(left, "Vacant guest slot", Load<Sprite>(Common + "Textures/Hud/GameHudTargetC2.png"), .621f, .431f, .242f, .136f);
            var emptyInfo = Area(left, "Vacant details", .552f, .254f, .38f, .115f);
            Picture(emptyInfo, "Info", Art("cm_icon_etcinfor"), .42f, .02f, .16f, .37f, true).color = Mist * .68f;
            Text(emptyInfo, "Empty label", "arena.no_player", 28, 0, .42f, 1, .47f, Mist, TextAlignmentOptions.Center);
            var hostName = Text(left, "Host name", null, 35, .076f, .443f, .37f, .048f, Green, TextAlignmentOptions.Center);
            var guestName = Text(left, "Guest name", null, 35, .548f, .443f, .38f, .048f, Color.white, TextAlignmentOptions.Center);
            Picture(left, "Versus", Art("_battle_pvp_icon_vs"), .424f, .311f, .17f, .192f, true);
            var start = CommonButton(left, "ConfirmButton", "arena.start", .405f, .518f, .19f, .078f);
            start.FeedbackSound = GameUiFeedback.Sound.Silent;
            start.gameObject.AddComponent<CanvasGroup>().alpha = .55f;
            var startLabel = start.GetComponent<BindingMap>().Require<GameText>("label");
            var guestReady = Text(left, "Guest ready", "arena.draft.room_ready_status", 22, .651f, .55f, .155f, .042f,
                Green, TextAlignmentOptions.Center);
            guestReady.gameObject.SetActive(false);
            Picture(left, "Member list shade", Load<Sprite>(Common + "Textures/Hud/Grow.png"), -.246f, .523f, 1.481f, .612f).color
                = new Color32(255, 255, 255, 232);
            NativeRule(left, "Members divider", .024f, .628f, .954f, .026f, Gold);
            var members = Scroll(left, "Member list", .024f, .655f, .946f, .310f, horizontal: true);
            var layout = members.content.GetComponent<HorizontalLayoutGroup>();
            Object.DestroyImmediate(layout);
            var memberGrid = members.content.gameObject.AddComponent<GridLayoutGroup>();
            memberGrid.cellSize = new Vector2(420, 100);
            memberGrid.spacing = new Vector2(10, 8);
            memberGrid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            memberGrid.startAxis = GridLayoutGroup.Axis.Vertical;
            memberGrid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
            memberGrid.constraintCount = 3;
            var memberRow = Area(left, "Member template", 0, 0, 1, 0);
            var memberAvatar = ArenaAvatar(memberRow, "Member avatar", .002f, .024f, .245f, .95f);
            Picture((RectTransform)memberAvatar.transform, "Member rank", Art("icon_pvp_sa_league_place"), .67f, .58f, .36f, .40f, true);
            var memberName = Text(memberRow, "Member name", null, 27, .263f, .12f, .727f, .72f, Color.white);
            Bind(memberRow, ("avatar", memberAvatar), ("name", memberName));
            memberRow.gameObject.SetActive(false);

            var chat = Area(root, "Arena chat", .605f, 0, .395f, 1);
            Paint(chat, null, new Color32(19, 19, 20, 237));
            Paint(Area(chat, "Chat heading board", 0, 0, 1, .147f), null, new Color32(13, 14, 17, 111));
            Paint(Area(chat, "Participant board", .021f, .149f, .958f, .079f), null, new Color32(34, 33, 35, 93));
            Paint(Area(root, "Chat separator", .602f, 0, .0022f, 1), null, Gold * .8f);
            Text(chat, "Chat title", "arena.title", 40, .044f, .008f, .91f, .066f).fontStyle = FontStyles.Bold;
            var channel = Area(chat, "Arena channel", .586f, .079f, .272f, .069f);
            var arenaTab = Button(channel, null, Color.clear);
            var arenaSelected = Paint(Area(channel, "Arena selected", 0, 0, 1, 1), Art("_tap_select_p"), Color.white, sliced: true);
            Picture(channel, "Arena symbol", Art("icon_menu_arena"), .12f, .18f, .19f, .64f, true);
            Text(channel, "Channel name", "arena.channel", 30, .29f, 0, .62f, 1, Color.white, TextAlignmentOptions.Center);
            var publicTabArea = Area(chat, "Public channel", .312f, .079f, .272f, .069f);
            var publicTab = Button(publicTabArea, null, Color.clear);
            var publicSelected = Paint(Area(publicTabArea, "Public selected", 0, 0, 1, 1), Art("_tap_select_p"), Color.white, sliced: true);
            publicSelected.enabled = false;
            Picture(publicTabArea, "Channel symbol", ChatArt("Talk"), .12f, .18f, .19f, .64f, true);
            Text(publicTabArea, "Channel label", null, 30, .29f, 0, .62f, 1, Color.white, TextAlignmentOptions.Center).text = AstralOath.Client.ChannelChat.ChannelChatLabels.Text("public");
            var publicBadge = BuildChatUnreadBadge(publicTabArea, new Vector2(14, 3));
            NativeRule(chat, "Channel separator", .03f, .136f, .94f, .022f, Gold, "_bar_2");
            Picture(chat, "Participants icon", Art("icon_menu_member"), .05f, .162f, .061f, .059f, true);
            Text(chat, "Member count caption", "arena.participants", 25, .119f, .157f, .31f, .037f, Gold);
            var count = Text(chat, "Member count", null, 34, .119f, .187f, .55f, .041f);
            NativeRule(chat, "Participant separator", .03f, .220f, .94f, .022f, Gold * .60f, "_bar_2");
            var history = Scroll(chat, "Message history", .035f, .245f, .93f, .613f);
            history.content.anchorMin = Vector2.zero;
            history.content.anchorMax = Vector2.right;
            history.content.pivot = new Vector2(.5f, 0);
            history.content.anchoredPosition = Vector2.zero;
            history.content.GetComponent<VerticalLayoutGroup>().spacing = 8;
            var chatRow = Area(chat, "Chat message template", 0, 0, 1, 0);
            var messageLayout = chatRow.gameObject.AddComponent<LayoutElement>();
            messageLayout.minHeight = 107;
            messageLayout.preferredHeight = 107;
            var senderAvatar = ArenaAvatar(chatRow, "Sender avatar", 0, 0, .132f, 0);
            ((RectTransform)senderAvatar.transform).offsetMin = new Vector2(0, -100);
            var heading = Area(chatRow, "Chat heading", .146f, 0, .825f, 0);
            heading.offsetMin = new Vector2(0, -46);
            heading.offsetMax = new Vector2(0, -4);
            InlineHeading(heading, 8f);
            var sender = Text(heading, "Sender", null, 26, 0, 0, 1, 1, Green);
            sender.gameObject.AddComponent<LayoutElement>().minWidth = 0;
            var age = Text(heading, "Age", null, 23, 0, 0, 1, 1, new Color32(148, 122, 89, 255));
            age.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0;
            var body = Text(chatRow, "Content", null, 27, .146f, 0, .832f, 1,
                new Color32(204, 202, 205, 255), TextAlignmentOptions.TopLeft, wrap: true);
            body.rectTransform.offsetMin = new Vector2(0, 6);
            body.rectTransform.offsetMax = new Vector2(0, -51);
            body.overflowMode = TextOverflowModes.Overflow;
            var sticker = Picture(chatRow, "Sticker", null, .146f, 0, 0, 0, true);
            sticker.rectTransform.pivot = new Vector2(0, 1);
            sticker.rectTransform.anchoredPosition = new Vector2(0, -48);
            sticker.rectTransform.sizeDelta = new Vector2(142, 114);
            Bind(chatRow, ("avatar", senderAvatar), ("sender", sender), ("age", age), ("body", body), ("sticker", sticker));
            chatRow.gameObject.SetActive(false);
            var systemRow = Area(chat, "System message template", 0, 0, 1, 0);
            systemRow.gameObject.AddComponent<LayoutElement>().minHeight = 42f;
            Paint(systemRow, Art("_btn_small_white"), new Color32(105, 78, 48, 151), sliced: true);
            var systemBody = Text(systemRow, "System notice", null, 22, .03f, 0, .94f, 1,
                new Color32(186, 150, 110, 255), TextAlignmentOptions.Center, wrap: true);
            Bind(systemRow, ("body", systemBody));
            systemRow.gameObject.SetActive(false);
            var composer = Area(chat, "Composer", 0, .853f, 1, .147f);
            Paint(Area(composer, "Composer shade", .016f, .19f, .968f, .79f), null, new Color32(35, 35, 35, 91));
            var notice = Area(composer, "Chat status board", .035f, -.144f, .93f, .264f);
            Paint(notice, Art("_btn_small_white"), new Color32(105, 78, 48, 151), sliced: true);
            var status = Text(notice, "Chat status", null, 22, .03f, 0, .94f, 1,
                new Color32(186, 150, 110, 255), TextAlignmentOptions.Center);
            notice.gameObject.SetActive(false);
            NativeRule(composer, "Message divider", .03f, .134f, .94f, .143f, Gold, "_bar_2");
            var emojiArea = Area(composer, "Emoji", .032f, .325f, .089f, .538f);
            var emoji = Button(emojiArea, Art("_box_r_op80"), Color.white);
            PressSmallBlack(emoji);
            Picture(emojiArea, "Emoji icon", Art("icon_menu_emoji"), .16f, .16f, .68f, .68f, true);
            var message = Input(composer, "Message", "arena.message", 200, .132f, .325f, .558f, .538f);
            var send = CommonButton(composer, "ConfirmButton", "arena.send", .707f, .325f, .26f, .538f);
            FollowKeyboard(composer, message);
            var roomChatContents = Area(chat, "Arena room chat contents", 0, 0, 1, 1);
            foreach (string childName in new[] { "Participant board", "Participants icon", "Member count caption", "Member count", "Participant separator", "Message history", "Composer" })
                chat.Find(global::AstralOath.Client.Core.NodeLabel.Path(childName)).SetParent(roomChatContents, false);
            var publicHost = Area(chat, "Public channel contents", 0, .147f, 1, .853f);
            publicHost.gameObject.SetActive(false);
            var draftSettings = Area(left, "Basic room draft settings", 0, 0, 1, 1);
            var protection = RoomDraftButton(draftSettings, true, out var protectionLabel);
            var prebans = RoomDraftButton(draftSettings, false, out var prebanLabel);
            var firstPick = RoomFirstPick(draftSettings, "Host first pick", .190f, out var firstPickCheck, out var firstPickLabel);
            var guestFirstPick = RoomFirstPick(draftSettings, "Guest first pick", .681f, out var guestFirstPickCheck, out var guestFirstPickLabel);
            guestFirstPick.interactable = false;
            guestFirstPick.gameObject.SetActive(false);
            var prebanPicker = BuildRoomDraftPicker(root, true);
            var protectionPicker = BuildRoomDraftPicker(root, false);
            var emojiPicker = BuildEmojiPicker(root);
            var toast = CreateDirectoryToast(root);
            Bind(root, ("leave", leave), ("send", send), ("emoji", emoji), ("emojiPicker", emojiPicker), ("name", name), ("rule", rule), ("count", count),
                ("channelTab", publicTab), ("arenaTab", arenaTab), ("channelSelected", publicSelected), ("arenaSelected", arenaSelected),
                ("channelUnreadBadge", publicBadge), ("publicChannelHost", publicHost), ("roomChatContents", roomChatContents.gameObject),
                ("hostName", hostName), ("guestName", guestName), ("status", status), ("statusBoard", notice.gameObject), ("message", message),
                ("roomLock", roomLock), ("start", start), ("toast", toast),
                ("host", host), ("guest", guest), ("vacant", vacant), ("emptyInfo", emptyInfo.gameObject), ("members", members), ("memberRow", memberRow.gameObject),
                ("messages", history), ("chatRow", chatRow.gameObject), ("systemRow", systemRow.gameObject),
                ("startLabel", startLabel), ("guestReady", guestReady),
                ("draftSettings", draftSettings.gameObject), ("prebanCount", prebans), ("prebanLabel", prebanLabel),
                ("banProtection", protection), ("protectionLabel", protectionLabel), ("firstPick", firstPick),
                ("firstPickCheck", firstPickCheck), ("firstPickLabel", firstPickLabel),
                ("guestFirstPick", guestFirstPick), ("guestFirstPickCheck", guestFirstPickCheck),
                ("guestFirstPickLabel", guestFirstPickLabel), ("prebanPicker", prebanPicker), ("protectionPicker", protectionPicker));
            RoomTailAuthor.Configure(root.GetComponent<BindingMap>());
            RoomChatAuthor.Configure(root.GetComponent<BindingMap>());
            BindRoomActions(root.GetComponent<BindingMap>());
            return root.gameObject;
        }

        private static GameButton RoomDraftButton(RectTransform parent, bool protection, out GameText label)
        {
            // pvplive_lounge: use the authored 100x51 / 64x51 sliced controls and their 101px offset.
            const float roomWidth = 1280f * .604f;
            const float height = 51f;
            float width = protection ? 100f : 64f;
            float x = .537f + (protection ? 0 : 101f / roomWidth);
            var rect = Area(parent, protection ? "Ban protection" : "Preban count",
                x, (720f - 594f - height) / 720f, width / roomWidth, height / 720f);
            var button = Button(rect, CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(button);
            float iconSize = protection ? 48f : 43f;
            float iconX = protection ? 28f : 28.8f;
            float iconY = protection ? 27f : 28f;
            var icon = Picture(rect, "Icon", Art(protection ? "icon_menu_safeguard" : "icon_menu_banned"),
                (iconX - iconSize / 2) / width, (height - iconY - iconSize / 2) / height,
                iconSize / width, iconSize / height, true);
            icon.color = new Color32(255, 255, 255, 127);
            float valueWidth = protection ? 46f : 21f;
            float valueX = protection ? 68f : 48f;
            label = Text(rect, "Value", null, protection ? 23 : 25, (valueX - valueWidth / 2) / width,
                0, valueWidth / width, 1, Color.white, TextAlignmentOptions.Center);
            return button;
        }

        private static GameButton RoomFirstPick(RectTransform parent, string name, float x,
            out Image check, out GameText label)
        {
            var rect = Area(parent, name, x, .489f, .190f, .054f);
            var button = Button(rect, null, Color.clear);
            button.transition = Selectable.Transition.None;
            Picture(rect, "Check box", CommonArt("cm_checkbg"), .02f, .07f, .22f, .86f, true);
            check = Picture(rect, "Check", CommonArt("cm_checkicon2"), .02f, .07f, .22f, .86f, true);
            check.enabled = false;
            label = Text(rect, "First pick", "arena.draft.room_first_pick", 24, .258f, 0, .74f, 1, Mist);
            return button;
        }

        private static GameObject BuildRoomDraftPicker(RectTransform root, bool preban)
        {
            var picker = Area(root, preban ? "Preban picker" : "Protection picker", 0, 0, 1, 1);
            var dismiss = Button(Area(picker, "Dismiss", 0, 0, 1, 1), null, Color.clear);
            // The CSB main node scales both popup frames before drawing them in the room.
            var panel = Area(picker, "Panel", preban ? .357f : .179f, preban ? .187f : .175f,
                .228f, preban ? .328f : .295f);
            Paint(panel, Art(preban ? "emoji_picker_frame" : "room_protection_frame"), Color.white, true, true);
            string key = preban ? "arena.draft.room_preban_" : "arena.draft.room_protection_";
            Text(panel, "Title", key + "title", 29, .04f, .057f, .92f, .125f, Color.white, TextAlignmentOptions.Center);
            if (preban) NativeRule(panel, "Divider", .063f, .218f, .874f, .044f, Gold, "_bar_2");
            else Picture(panel, "Divider", Load<Sprite>(Common + "Textures/Popup/ZTileBar.png"), .055f, .253f, .89f, .015f).color =
                new Color32(255, 255, 255, 178);
            Text(panel, "Description", key + "hint", 25, .055f, .311f, .89f, .205f,
                preban ? Gold : new Color32(190, 190, 190, 255), TextAlignmentOptions.Center, wrap: true);

            var bindings = new System.Collections.Generic.List<(string, Object)> { ("dismiss", dismiss) };
            int count = preban ? 4 : 2;
            for (int index = 0; index < count; index++)
            {
                int column = preban ? index : 1 - index;
                var rect = Area(panel, "Choice " + index, preban ? .063f + .231f * column : .073f + .439f * column,
                    preban ? .642f : .713f, preban ? .191f : .399f, preban ? .241f : .187f);
                var button = Button(rect, CommonArt("_btn_small_black"), Color.white);
                PressSmallBlack(button);
                var selected = Paint(Area(rect, "Selected", 0, 0, 1, 1), CommonArt("_btn_small_white"), Color.white, sliced: true);
                PressDecorations(button, (selected, Art("_btn_small_white_p")));
                selected.enabled = false;
                string option = preban ? null : index == 0 ? "arena.draft.room_off" : "arena.draft.room_on";
                var label = Text(rect, "Choice value", option, preban ? 34 : 30, 0, 0, 1, 1,
                    Color.white, TextAlignmentOptions.Center);
                if (preban) label.text = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                bindings.Add(("choice" + index, button));
                bindings.Add(("selected" + index, selected));
                bindings.Add(("choiceLabel" + index, label));
            }
            Bind(picker, bindings.ToArray());
            picker.gameObject.SetActive(false);
            return picker.gameObject;
        }

        private static void InlineHeading(RectTransform area, float spacing)
        {
            var layout = area.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
        }
        [System.Serializable] private sealed class StickerRow { public string id; }
        [System.Serializable] private sealed class StickerCatalog { public StickerRow[] stickers; }

        private static GameObject BuildEmojiPicker(RectTransform root)
        {
            var picker = Area(root, "Emoji picker", 0, 0, 1, 1);
            var dismiss = Button(Area(picker, "Dismiss", 0, 0, 1, 1), null, Color.clear);
            dismiss.FeedbackSound = GameUiFeedback.Sound.Confirm;
            var panel = Area(picker, "Panel", .338f, .469f, .258f, .513f);
            Paint(panel, Art("emoji_picker_frame"), Color.white, true, true);
            var choices = Scroll(panel, "Emojis", .025f, .037f, .919f, .951f);
            var track = Paint(Area(panel, "Scrollbar", .936f, .035f, .012f, .914f), null, Color.clear, true);
            track.canvasRenderer.cullTransparentMesh = false;
            var trackInner = Area(track.rectTransform, "Sliding area", 0, .015f, 1, .97f);
            var thumb = Paint(Area(trackInner, "Thumb", .12f, 0, .76f, 1), null, new Color32(77, 76, 72, 135));
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.targetGraphic = thumb;
            scrollbar.handleRect = thumb.rectTransform;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            choices.verticalScrollbar = scrollbar;
            choices.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            choices.content.gameObject.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(4, 4, 0, 0);
            choices.content.gameObject.GetComponent<VerticalLayoutGroup>().spacing = 4;
            const string assets = Arena + "Res/Textures/ChatStickers/";
            var catalogue = JsonUtility.FromJson<StickerCatalog>(Load<TextAsset>(assets + "source-manifest.json").text);
            RectTransform row = null;
            for (int index = 0; index < catalogue.stickers.Length; index++)
            {
                int column = index % 3;
                if (column == 0)
                {
                    row = Area(choices.content, "Emoji row", 0, 0, 1, 0);
                    row.gameObject.AddComponent<LayoutElement>().preferredHeight = 146;
                }
                string id = catalogue.stickers[index].id;
                var tile = Area(row, id, column / 3f, 0, 1f / 3f, 1);
                Button(tile, null, Color.clear);
                var art = Picture(tile, "Emoji", Load<Sprite>(assets + id + ".png"), .060f, .030f, .88f, .93f, true);
                Bind(tile, ("art", art));
            }
            Bind(picker, ("dismiss", dismiss), ("choices", choices));
            picker.gameObject.SetActive(false);
            EmojiAnchorAuthor.Configure(picker.GetComponent<BindingMap>());
            return picker.gameObject;
        }

        private static BindingMap ArenaAvatar(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var avatar = Avatar(parent, name, x, y, w, h);
            avatar.Require<Image>("frame").sprite = Art("arena_avatar_frame");
            avatar.Require<Image>("portrait").sprite = Art("c1001_avatar_room");
            return avatar;
        }

        private static Sprite CommonArt(string name) =>
            AssetDatabase.LoadAssetAtPath<Sprite>(Common + "Textures/" + name + ".png");
    }
}
