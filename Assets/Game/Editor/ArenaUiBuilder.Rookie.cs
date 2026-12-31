using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Db = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string RookiePath = Home + "Res/Prefab/RookieCalendar.prefab";
        private const string RookieArtPath = Home + "Res/Attendance/RookieRewardArt.asset";
        private const string RookieFolder = Home + "Res/Textures/Rookie/";
        private const string RookieIcons = RookieFolder + "Icons/";
        private const float RookieScale = 1.5f;

        public static void InstallRookiePresentation()
        {
            PrepareRookieLabels();
            Save(RookieBoard().gameObject, RookiePath);
            Db.SaveAssets();
        }

        private static void PrepareRookieLabels()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(NameFiles.ReadAllText(Assets[4].Path)).rows.ToDictionary(r => r.key, r => r.text);
        }

        public static void UpdateShopRewards()
        {
            var art=Load<RookieRewardArt>(RookieArtPath);
            AddShopRewards(art);
            EditorUtility.SetDirty(art);
            Db.SaveAssets();
        }

        public static void UpdateDailyMailRewards()
        {
            var art = Load<RookieRewardArt>(RookieArtPath);
            AddDailyMailRewards(art);
            EditorUtility.SetDirty(art);
            Db.SaveAssetIfDirty(art);
        }

        static void AddDailyMailRewards(RookieRewardArt art)
        {
            const string item = Common + "Textures/ItemIcon/";
            var icons = new Dictionary<string, string>
            {
                ["token_friendpoint"] = item + "Friendship",
                ["token_hero1"] = Home + "Res/Textures/Inventory/Growth/TokenHero1",
                ["token_clan"] = item + "TokenClan",
                ["sp_daily_achieve_1"] = "Assets/Game/Modules/Mail/Res/Textures/Rewards/SpBfGoldB"
            };
            art.items = art.items.Where(entry => !icons.ContainsKey(entry.key)).Concat(icons.Select(pair =>
                new RookieRewardArt.Entry { key = pair.Key, icon = Load<Sprite>(pair.Value + ".png") })).ToArray();
        }

        // 将邮件和背包共用的道具图标写入 art（RookieRewardArt 资源）。返回 void，按图标键覆盖，重复刷新不添加重复条目。
        static void AddShopRewards(RookieRewardArt art)
        {
            const string gear=Home+"Res/Textures/Inventory/EquipmentEnhancement/";
            const string item=Common+"Textures/ItemIcon/";
            const string mail="Assets/Game/Modules/Mail/Res/Textures/Rewards/";
            var icons=new Dictionary<string,string>
            {
                ["voucher"]=item+"Voucher",["ma_coupon_name"]=item+"NameTicket",["ma_devotion1"]=item+"Potential",
                ["token_stigma"]=item+"Stigma",["sp_herobox_3"]=item+"SpHerobox3",["sp_herobox_5"]=item+"SpHerobox3",
                ["sp_heromselect_3"]=item+"SpHeromselect3",
                ["sp_artibox_5"]=item+"SpArtibox3",["icon_eq_stone_acce_2"]=gear+"IconEqStoneAcce2",
                ["icon_eq_stone_acce_1"]=gear+"IconEqStoneAcce1",["bottle"]=KnowledgeBottleArt.Path,["gm_gift"]=mail+"GmGift",
                ["ma_elemental_1"]=Home+"Res/Textures/Inventory/Growth/MaElemental1",["ma_elemental_2"]=item+"MaElemental2",
                ["to_epic"]=item+"ToEpic",["to_mystic"]=item+"ToMystic",["to_galaxy"]=item+"ToGalaxy",
                ["to_covenant"]=item+"ToCovenant",["to_crystal"]=item+"ToCrystal",["to_stamina"]=item+"ToStamina",
                ["token_pvpkey"]=item+"TokenPvpkey",["charm_artifact_1"]=mail+"CharmArtifact1",
                ["charm_artifact_2"]=mail+"CharmArtifact2",["charm_artifact_3"]=mail+"CharmArtifact3",
                ["powder"]=mail+"Powder",["reforge_crystal"]=item+"ReforgeCrystal",
                // 背包、邮件、刻印页共用同一组图标。石板取自玩家提供的刻印录屏。
                ["imprintSlate"]=Home+"Res/Textures/Inventory/Growth/ImprintSlate",
                ["imprintIlyos"]=Home+"Res/Textures/Inventory/Growth/HeroJodiacStoneRed",
                ["imprintWorld"]=Home+"Res/Textures/Inventory/Growth/HeroJodiacStoneSkill"
            };
            art.items=art.items.Where(x=>!icons.ContainsKey(x.key)).Concat(icons.Select(row=>
                new RookieRewardArt.Entry{key=row.Key,icon=row.Key=="bottle" ? KnowledgeBottleArt.Item : Load<Sprite>(row.Value+".png")})).ToArray();
        }

        [MenuItem("Tools/游戏主页/生成萌新签到")]
        public static void GenerateRookie()
        {
            PrepareRookieLabels();
            ConfigureRookieArt();
            var art = Db.LoadAssetAtPath<RookieRewardArt>(RookieArtPath);
            if (!art)
            {
                art = ScriptableObject.CreateInstance<RookieRewardArt>();
                Db.CreateAsset(art, RookieArtPath);
            }
            const string growth = Home + "Res/Textures/Inventory/Growth/";
            const string gear = Home + "Res/Textures/Inventory/EquipmentEnhancement/";
            const string item = Common + "Textures/ItemIcon/";
            RookieRewardArt.Entry Icon(string key, string path) =>
                new RookieRewardArt.Entry { key = key, icon = Load<Sprite>(path + ".png") };
            art.items = new[]
            {
                Icon("icon_ma_m8021", growth + "IconMaM8021"),
                Icon("icon_ma_m8031", growth + "IconMaM8031"),
                Icon("token_ticket_rare", item + "TokenTicketRare"),
                Icon("ma_moragora1", item + "MaMoragora1"),
                Icon("icon_eq_stone_equip_2", gear + "IconEqStoneEquip2"),
                Icon("token_gold", item + "TokenGold"),
                Icon("icon_ma_gradejump_1", growth + "IconMaGradejump1"),
                Icon("sp_promotion_5starbox", RookieIcons + "StarBox"),
                Icon("token_crystal", item + "TokenCrystal"),
                Icon("icon_ma_awakenjump_1", growth + "IconMaAwakenjump1"),
                Icon("token_light", item + "TokenLight"),
                Icon("token_ticket_rare_2", RookieIcons + "TicketRare2")
            };
            AddShopRewards(art);
            AddDailyMailRewards(art);
            art.quality = Enumerable.Range(1,5).Select(InventoryFrame).ToArray();
            art.cues = Load<MerurinAttendanceArt>(AttendanceArtPath).claimCues;
            EditorUtility.SetDirty(art);
            Save(RookieBoard().gameObject, RookiePath);
            Db.SaveAssets();
            // Register this page without regenerating unrelated package groups.
            var settings = YooAsset.Editor.AssetBundleCollectorSettingData.Setting;
            var group = settings.Packages.Single(p => p.PackageName == "Foundation").Groups.Single(g => g.GroupName == "HomeArena");
            foreach (var path in new[] { RookiePath, RookieArtPath })
            {
                if (group.Collectors.Any(c => c.CollectPath == path)) continue;
                YooAsset.Editor.AssetBundleCollectorSettingData.CreateCollector(group, new YooAsset.Editor.AssetBundleCollector
                {
                    CollectPath = path, CollectorGUID = Db.AssetPathToGUID(path),
                    AddressRuleName = nameof(HomeArenaAddressRule), PackRuleName = nameof(YooAsset.Editor.PackDirectory)
                });
            }
            EditorUtility.SetDirty(settings);
            Db.SaveAssets();
        }

        private static void ConfigureRookieArt()
        {
            foreach (var path in System.IO.Directory.EnumerateFiles(RookieFolder, "*.png", System.IO.SearchOption.AllDirectories)
                         .Select(p => p.Replace('\\', '/')))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var border = System.IO.Path.GetFileNameWithoutExtension(path) switch
                {
                    "BoxBigGold" => Vector4.one * 54,
                    "BoxRW" => new Vector4(22, 0, 22, 0),
                    "Bar12" => new Vector4(25, 0, 25, 0),
                    "Bar14" => new Vector4(32, 4, 32, 4),
                    "Bar15" => new Vector4(0, 156, 0, 156),
                    _ => Vector4.zero
                };
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spriteBorder = border;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            CommonAtlases.SetFolders(Home + "Res/Atlas/Rookie.spriteatlasv2", new[] { RookieIcons.TrimEnd('/') });
        }

        // The authored calendar uses 1280 x 720 coordinates, centered within the safe area.
        private static RectTransform RookiePlace(RectTransform rect, float x, float y, float w, float h)
        {
            rect.pivot = rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(w, h) * RookieScale;
            rect.anchoredPosition = new Vector2(x, -y) * RookieScale;
            return rect;
        }

        private static RectTransform RookieNode(RectTransform parent, string name, float x, float y, float w, float h) =>
            RookiePlace(Area(parent, name, 0, 0, 1, 1), x, y, w, h);

        private static Image RookieImage(RectTransform parent, string name, string path, float x, float y, float w, float h)
        {
            var image = Paint(RookieNode(parent, name, x, y, w, h), Load<Sprite>(path + ".png"), Color.white, sliced: true);
            image.pixelsPerUnitMultiplier = 1 / RookieScale;
            return image;
        }

        private static GameText RookieText(RectTransform parent, string name, string key, float size, float x, float y,
            float w, float h, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var label = Text(parent, name, key, size * RookieScale, 0, 0, 1, 1, color, align);
            RookiePlace(label.rectTransform, x, y, w, h);
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        private static RectTransform RookieBoard()
        {
            var root = Root("RookieCalendar");
            var audio = root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            Paint(Area(root, "Shade", 0, 0, 1, 1), null, Black(1 - Mathf.GammaToLinearSpace(.30f)), true);
            Paint(Area(root, "Dim", 0, 0, 1, 1), Load<Sprite>(Home + "Res/Help/UI/HelpDim.png"), Color.white);
            var board = RookieNode(root, "Board", 0, 0, 1280, 720);
            var links = new List<(string Key, Object Target)> { ("board", board), ("audio", audio) };
            var grey = new Color32(140, 140, 140, 255);
            RookieImage(board, "Frame", RookieIcons + "BoxBigGold", .5f, 0, 1193, 736);
            RookieImage(board, "Banner", RookieFolder + "RookieBackground", -144, -21, 827, 476);
            RookieImage(board, "Lettering", RookieFolder + "RookieTitle", -144, -175, 827, 169.1f);
            var line = new Color32(143, 110, 65, 178);
            RookieImage(board, "RuleLeft", Common + "Textures/Formation/Controls/Bar4", -271, -260, 544, 17).color = line;
            var right = RookieImage(board, "RuleRight", RookieIcons + "Bar14", 272, -260, 544, 17);
            right.color = line;
            right.rectTransform.localScale = new Vector3(-1, 1, 1);
            RookieImage(board, "RuleLower", Common + "Textures/Formation/Controls/Bar2", 0, 217, 1084, 10).color = line;
            RookieImage(board, "Trim", RookieIcons + "Bar15", 271, -21, 4, 476);
            for (int i = 0; i < 4; i++)
            {
                var corner = RookieImage(board, "Corner" + i, RookieIcons + "FrameDeco",
                    i % 2 == 0 ? 302 : 530, i < 2 ? -191 : 147, 63.9f, 145.8f);
                corner.rectTransform.localScale = new Vector3(i % 2 == 0 ? 1 : -1, i < 2 ? 1 : -1, 1);
            }
            var brass = new Color32(128, 100, 73, 175);
            RookieImage(board, "LineLeft", RookieIcons + "Bar12", 350.5f, -158, 133, 13).color = brass;
            var ornament = RookieImage(board, "LineRight", RookieIcons + "Bar12", 482.5f, -158, 133, 13);
            ornament.color = brass;
            ornament.rectTransform.localScale = new Vector3(-1, 1, 1);
            RookieImage(board, "StreakFrame", RookieIcons + "ItemBg", 414, 42, 266, 170);
            RookieText(board, "Title", "rookie.title", 31.5f, -279, -297, 500, 49, Color.white, TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            RookieText(board, "Rules", "rookie.rules", 16.5f, 224, -297, 620, 58, grey, TextAlignmentOptions.Right);
            RookieText(board, "Mail", "rookie.mail", 16.5f, -165, 274, 738, 62, grey, TextAlignmentOptions.Left);
            RookieText(board, "Streak", "rookie.streak", 24.5f, 414, -210, 269, 44, Color.white).fontStyle = FontStyles.Bold;
            RookieText(board, "Bonus", "rookie.bonus", 16.5f, 415, -99, 254, 53, grey);
            RookieText(board, "Login", "rookie.login", 16.5f, 415, 159, 260, 28, new Color32(97, 141, 36, 255)).richText = true;
            RookieText(board, "Hint", "rookie.hint", 16.5f, 415, 178, 260, 28, new Color32(143, 118, 87, 255));

            for (int i = 0; i < 14; i++)
                links.Add(("day" + (i + 1), RookieSlot(board, "Day" + (i + 1),
                    i % 7 == 6 ? 154 : -481 + i % 7 * 99, i < 7 ? -9 : 129, true)));
            links.Add(("bonus1", RookieSlot(board, "BonusOne", 359, 45, false)));
            links.Add(("bonus2", RookieSlot(board, "BonusTwo", 468, 45, false)));
            var warning = RookieNode(board, "RankWarning", 0, 0, 100, 43);
            Paint(warning, SummonArt("cm_ballonsm"), Color.white, sliced: true).pixelsPerUnitMultiplier = 1 / RookieScale;
            Paint(RookieNode(warning, "Pointer", 0, 19, 24, 14), SummonArt("cm_ballonsm_arrow"), Color.white);
            RookieText(warning, "Reason", "rookie.rankWarning", 16.8f, 0, -1, 87, 28,
                new Color32(142, 23, 15, 255)).fontStyle = FontStyles.Bold;
            warning.gameObject.SetActive(false);
            links.Add(("rankWarning", warning));
            var confirm = CommonButton(board, "Styles/Blue/ConfirmButton", "arena.confirm", 0, 0, 1, 1);
            RookiePlace((RectTransform)confirm.transform, 412.5f, 275.5f, 263, 71);
            var caption = confirm.GetComponent<BindingMap>().Require<GameText>("label");
            caption.fontSize = 32;
            caption.rectTransform.anchoredPosition += new Vector2(0, 19);
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption.rectTransform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption);
            PrefabUtility.RecordPrefabInstancePropertyModifications(confirm.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(confirm);
            links.Add(("confirm", confirm));

            var flash = Area(board, "ClaimLight", 0, 0, 1, 1).gameObject.AddComponent<MerurinClaimEffect>();
            flash.Configure(Load<Texture2D>(AttendanceFolder + "ui_calendar_eff.png"), Load<TextAsset>(AttendanceFolder + "ui_calendar_eff.bytes"));
            flash.material = Load<Material>(AttendanceFolder + "MerurinClaimLight.mat");
            flash.color = new Color(1f, 1f, 1f, .64f);
            flash.enabled = false;
            links.Add(("claimEffect", flash));
            var avatar = Prefab(root, "PlayerAvatar", 0, 0, 1, 1).GetComponent<BindingMap>();
            var layout = avatar.GetComponent<PlayerAvatarLayout>();
            layout.SetPortraitInset(.048f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
            avatar.gameObject.SetActive(false);
            links.Add(("penguin", avatar));

            var notice = CreateDirectoryToast(board);
            var overlay = notice.GetComponent<Canvas>();
            overlay.overrideSorting = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(overlay);
            var sound = notice.GetComponent<BindingMap>().Require<AudioSource>("sound");
            sound.clip = null; // The calendar uses its own cue, without the blocked-action sound.
            PrefabUtility.RecordPrefabInstancePropertyModifications(sound);
            notice.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(notice);
            links.Add(("sent", notice));

            var tip = NestItemTooltip(root);
            var card = tip.Require<RectTransform>("tooltipPanel");
            var frame = card.GetComponentInChildren<Image>(true);
            var shade = Object.Instantiate(frame, card, false);
            shade.name = "Occlusion";
            shade.transform.SetAsFirstSibling();
            shade.color = new Color32(16, 24, 33, 220);
            shade.raycastTarget = false;
            var guard = tip.gameObject.AddComponent<CanvasGroup>();
            guard.blocksRaycasts = guard.interactable = false;
            tip.gameObject.SetActive(false);
            links.Add(("itemTooltip", tip));
            Bind(root, links.ToArray());
            return root;
        }

        private static BindingMap RookieSlot(RectTransform board, string name, float x, float y, bool daily)
        {
            float size = daily ? 77 : 96;
            var root = RookieNode(board, name, x, y, size, size);
            var inspect = Button(root, null, Color.clear);
            inspect.DimOnPress = false;
            inspect.FeedbackSound = GameUiFeedback.Sound.Silent;
            var content = Area(root, "Content", 0, 0, 1, 1);
            var group = content.gameObject.AddComponent<CanvasGroup>();
            var artSize = daily ? 85 : 107;
            var background = Paint(RookieNode(content, "Background", 0, 0, artSize, artSize), null, Color.white);
            var icon = Paint(RookieNode(content, "Icon", 0, 0, artSize, artSize), null, Color.white);
            var quantity = RookieText(content, "Quantity", null, daily ? 20 : 24, 0, size * (daily ? .44f : .46f), size + 15, 31, Color.white);
            quantity.fontSharedMaterial = Load<Material>(AttendanceFolder + "MerurinQuantity.mat");
            quantity.fontStyle = FontStyles.Bold;
            quantity.enableAutoSizing = true;
            quantity.fontSizeMax = quantity.fontSize;
            quantity.fontSizeMin = 18;
            var links = new List<(string Key, Object Target)>
            {
                ("content", group), ("inspect", inspect), ("background", background), ("icon", icon), ("quantity", quantity)
            };
            if (daily)
            {
                var pill = RookieImage(content, "Pill", RookieIcons + "BoxRW", 0, -36, 76.7f, 23.5f);
                pill.color = new Color32(27, 30, 35, 255);
                pill.pixelsPerUnitMultiplier = 1 / (.56f * RookieScale);
                var day = RookieText(root, "Day", null, 16, 0, -39, 73, 26, Color.white);
                day.fontSharedMaterial = quantity.fontSharedMaterial;
                day.fontStyle = FontStyles.Bold;
                var check = RookieImage(root, "Claimed", Common + "Textures/HeroRoster/CmIconCheckB", 0, 0, 32, 24);
                check.color = new Color32(107, 193, 27, 255);
                RookieImage(root, "RankLabel", Home + "Res/Textures/Header/HeroRank", -11, 61, 51.24f, 18.3f);
                var rank = RookieText(root, "Rank", null, 18.3f, 22, 61, 23, 22, Color.white, TextAlignmentOptions.Right);
                BitmapNumeralLabel(rank, Load<TMP_FontAsset>(Common + "Fonts/HeroLevelDigits.asset"));
                links.Add(("rank", rank));
                links.Add(("day", day));
                links.Add(("stamp", check.gameObject));
            }
            Bind(root, links.ToArray());
            return root.GetComponent<BindingMap>();
        }
    }
}
