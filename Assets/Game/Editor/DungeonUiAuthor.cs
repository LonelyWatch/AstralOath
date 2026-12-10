using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Dungeons;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class DungeonUiAuthor
    {
        public const string Root = "Assets/Game/Modules/Dungeons/";
        public const string Prefabs = Root + "Res/Prefab/";
        public const string ArtPath = Root + "Res/DungeonArt.asset";
        const string Common = "Assets/Game/Common/Res/";
        const string Cards = Root + "Res/Textures/Cards/";
        const string HomeArt = "Assets/Game/Modules/Home/Res/Textures/Inventory/";
        static TMP_FontAsset Font => Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
        static readonly Color Gold = new Color32(239, 216, 161, 255);
        [Serializable] sealed class SourceList { public int version; public string sourceDirectory, targetDirectory; public SourceImage[] images; public MaterialIcon[] materialIcons; }
        [Serializable] sealed class SourceImage { public string name, file, sha256; }
        [Serializable] sealed class MaterialIcon { public string id, guid; public int grade; }

        [MenuItem("Tools/副本/生成副本界面")]
        public static void Generate()
        {
            ImportSources();
            Directory.CreateDirectory(Prefabs);
            var art = BuildArt();
            Save(BuildMenu(art), "DungeonMenu");
            Save(BuildReady(art), "DungeonReady");
            Save(BuildReward(art), "DungeonReward");
            Directory.CreateDirectory(Root + "Res/Atlas");
            Atlas(Root + "Res/Atlas/DungeonCards.spriteatlasv2");
            AssetDatabase.SaveAssets();
            UIViewRegistry.ValidatePrefab<DungeonMenu>(Load<GameObject>(Prefabs + "DungeonMenu.prefab"));
            UIViewRegistry.ValidatePrefab<DungeonReady>(Load<GameObject>(Prefabs + "DungeonReady.prefab"));
            UIViewRegistry.ValidatePrefab<DungeonReward>(Load<GameObject>(Prefabs + "DungeonReward.prefab"));
        }

        static void Atlas(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            var definition = existing ? SpriteAtlasAsset.Load(path) : new SpriteAtlasAsset();
            try
            {
                var prior = existing ? existing.GetPackables() : Array.Empty<Object>();
                if (prior.Length > 0) definition.Remove(prior);
                definition.Add(new Object[] { Load<DefaultAsset>(Cards.TrimEnd('/')) });
                SpriteAtlasAsset.Save(definition, path);
            }
            finally { Object.DestroyImmediate(definition); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
            var packing = importer.packingSettings; packing.enableRotation = packing.enableTightPacking = false;
            importer.packingSettings = packing; importer.includeInBuild = true; importer.SaveAndReimport();
        }

        static void ImportSources()
        {
            var manifest = JsonUtility.FromJson<SourceList>(File.ReadAllText(Root + "SourceManifest.json"));
            if (manifest.version != 1 || manifest.targetDirectory != "Res/Textures/Cards") throw new InvalidDataException("Unsupported dungeon source manifest.");
            Directory.CreateDirectory(Cards);
            foreach (var row in manifest.images)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(row.name, "^[A-Z][A-Za-z0-9]{0,19}$") ||
                    row.file != Path.GetFileName(row.file) || row.file.Any(c => c > 127)) throw new InvalidDataException("Invalid dungeon image identity.");
                string source = SourceOrigins.Resolve(manifest.sourceDirectory + "/" + row.file);
                byte[] bytes = File.ReadAllBytes(source);
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (hash != row.sha256) throw new InvalidDataException("Dungeon source image changed: " + row.name);
                string destination = Cards + row.name + ".png";
                if (!File.Exists(destination) || !File.ReadAllBytes(destination).SequenceEqual(bytes)) File.WriteAllBytes(destination, bytes);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(destination);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false; importer.alphaIsTransparency = true; importer.isReadable = false;
                importer.spritePixelsPerUnit = 100; importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.spriteBorder = row.name.StartsWith("Stage", StringComparison.Ordinal) ? new Vector4(15, 35, 15, 35) : Vector4.zero;
                importer.SaveAndReimport();
            }
        }

        static DungeonUiArt BuildArt()
        {
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>(ArtPath);
            if (!art) { art = ScriptableObject.CreateInstance<DungeonUiArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.background = Load<Sprite>(HomeArt + "Standalone/Roster/BaseUnitBlue.png");
            var source = JsonUtility.FromJson<SourceList>(File.ReadAllText(Root + "SourceManifest.json"));
            if (source.materialIcons == null || source.materialIcons.Select(row => row.id).Distinct().Count() != source.materialIcons.Length)
                throw new InvalidDataException("Dungeon material identities must be explicit and unique.");
            art.materialIcons = source.materialIcons.Select(row =>
            {
                if (row.grade < 0 || row.grade > 5 || row.id != "gold" && row.grade == 0)
                    throw new InvalidDataException("Unsupported dungeon material grade: " + row.id);
                return new DungeonUiArt.Entry { id = row.id, grade = row.grade, image = Load<Sprite>(AssetDatabase.GUIDToAssetPath(row.guid)) };
            }).ToArray();
            art.frames = Enumerable.Range(1, 5).Select(i => Entry("quality" + i, HomeArt + "EquipmentEnhancement/ItembgStuff" + i + ".png")).ToArray();
            art.monsterFaces = new[] { ("Fire", "1"), ("Ice", "2"), ("Wind", "3"), ("Dark", "5") }.Select(pair =>
                Entry(pair.Item1, "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness/M000" + pair.Item2 + "S.png")).ToArray();
            art.levelFrame = Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/BattlePvpHudBarBg.png");
            art.levelElements = new[] { "Fire", "Ice", "Wind", "Light", "Dark" }.Select(id =>
                Entry(id, "Assets/Game/Modules/Arena/Res/Textures/Tower/GameHudBar" + id + ".png")).ToArray();
            string[] names = { "Armory", "Stone", "Gold", "Penguin", "Flower" };
            string[] icons = { "gold", "ma_est6e", "gold", "ma_m8011", "ma_elemental_1" };
            art.categories = DungeonSelection.Categories.Select((id, i) => new DungeonUiArt.Entry
            { id = id, image = Load<Sprite>(Cards + names[i] + "Card.png"), icon = art.Material(icons[i]) }).ToArray();
            art.categories[0].icon = Load<Sprite>(HomeArt + "Equipment/IconEqWeaponArena026.png");
            EditorUtility.SetDirty(art); return art;
        }
        static DungeonUiArt.Entry Entry(string id, string path) => new DungeonUiArt.Entry { id = id, image = Load<Sprite>(path) };

        static GameObject Page(string name, DungeonUiArt art, bool header, out RectTransform design, List<(string, Object)> keys)
        {
            var root = new GameObject(name, typeof(RectTransform)); Fill((RectTransform)root.transform);
            var bg = Picture((RectTransform)root.transform, "Starfield", art.background, Vector2.zero, Vector2.zero);
            Fill(bg.rectTransform); bg.preserveAspect = false;
            var ratio = bg.gameObject.AddComponent<AspectRatioFitter>();
            // In the Editor, assigning ratio while mode=None reads the detached0x0 rect back as NaN.
            ratio.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            ratio.aspectRatio = art.background.rect.width / art.background.rect.height;
            var shade = Picture((RectTransform)root.transform, "Shade", null, Vector2.zero, Vector2.zero);
            Fill(shade.rectTransform); shade.color = new Color(0, .015f, .04f, .3f);
            design = Box((RectTransform)root.transform, "Layout", Vector2.zero, new Vector2(1920, 1080)); keys.Add(("layout", design));
            keys.Add(("status", Text(design, "Status", new Vector2(0, -470), new Vector2(1250, 54), 25)));
            if (header)
            {
                var h = Nest((RectTransform)root.transform, "Assets/Game/Modules/Home/Res/Prefab/AccountHeader.prefab", "HeaderHero", Vector2.zero, Vector2.zero);
                Fill((RectTransform)h.transform); keys.Add(("header", h));
                var b = Nest((RectTransform)root.transform, Common + "Prefab/HeaderBackButton.prefab", "Back", Vector2.zero, new Vector2(375, 99));
                var r = (RectTransform)b.transform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.anchoredPosition = new Vector2(187.5f, -49.5f);
                keys.Add(("back", b.Require<GameButton>("button")));
            }
            return root;
        }

        static GameObject BuildMenu(DungeonUiArt art)
        {
            var keys = new List<(string, Object)>(); var root = Page("DungeonMenu", art, true, out var body, keys);
            keys.Add(("title", Text(body, "Title", new Vector2(-560, 385), new Vector2(580, 60), 42, TextAlignmentOptions.MidlineLeft)));
            var categories = Box(body, "Categories", new Vector2(0, -30), new Vector2(1700, 760)); keys.Add(("categoryPanel", categories.gameObject));
            var scroll = Scroll(categories, "CategoryScroll", Vector2.zero, new Vector2(1680, 710), true, out var content);
            keys.Add(("categoryScroll", scroll));
            var layout = content.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 24; layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false; layout.padding = new RectOffset(5, 5, 48, 10);
            content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var card = Box(content, "CategoryTemplate", Vector2.zero, new Vector2(312, 616));
            var image = Picture(card, "Artwork", null, new Vector2(0, 25), new Vector2(310, 558)); image.preserveAspect = true;
            var hit = card.gameObject.AddComponent<GameButton>(); hit.targetGraphic = image;
            image.raycastTarget = true;
            var icon = Picture(card, "CategoryIcon", null, new Vector2(0, -130), new Vector2(84, 84)); icon.preserveAspect = true;
            var titleShade = Picture(card, "TitleShade", null, new Vector2(0, -235), new Vector2(310, 62));
            titleShade.color = new Color(0, 0, 0, .64f);
            var label = Text(card, "Title", new Vector2(0, -235), new Vector2(300, 58), 35);
            label.color = Color.white;
            var selected = Picture(card, "Selection", null, Vector2.zero, new Vector2(312, 616)); selected.color = new Color(1, .85f, .45f, .15f); selected.gameObject.SetActive(false);
            Bind(card.gameObject, ("button", hit), ("art", image), ("icon", icon), ("title", label), ("selected", selected.gameObject));
            keys.Add(("categoryTemplate", card.GetComponent<BindingMap>())); card.gameObject.SetActive(false);
            var stages = Box(body, "Stages", new Vector2(0, -35), new Vector2(1680, 790)); keys.Add(("stagePanel", stages.gameObject));
            var illustration = Picture(stages, "CategoryArtwork", art.Category("spirit_flower"), new Vector2(-510, -15), new Vector2(358, 645));
            illustration.preserveAspect = true; keys.Add(("categoryArt", illustration));
            var stageScroll = Scroll(stages, "StageScroll", new Vector2(220, -10), new Vector2(1030, 690), false, out var list); Vertical(list, 10);
            keys.Add(("stageScroll", stageScroll));
            var stage = Box(list, "StageTemplate", Vector2.zero, new Vector2(980, 90));
            var plate = Picture(stage, "Plate", Load<Sprite>(Cards + "StageNormal.png"), Vector2.zero, new Vector2(980, 90)); plate.type = Image.Type.Sliced;
            var button = stage.gameObject.AddComponent<GameButton>(); button.targetGraphic = plate; button.transition = Selectable.Transition.SpriteSwap;
            plate.raycastTarget = true;
            button.spriteState = new SpriteState { pressedSprite = Load<Sprite>(Cards + "StagePressed.png") };
            var title = Text(stage, "Title", new Vector2(-200, 7), new Vector2(490, 45), 31, TextAlignmentOptions.MidlineLeft);
            var cost = Text(stage, "Cost", new Vector2(340, 3), new Vector2(250, 40), 24);
            var gate = Text(stage, "Gate", new Vector2(-80, -25), new Vector2(680, 24), 18);
            var locked = Picture(stage, "Locked", null, Vector2.zero, new Vector2(980, 90)); locked.color = new Color(0, 0, 0, .45f);
            var choice = Picture(stage, "Selected", null, Vector2.zero, new Vector2(980, 90)); choice.color = new Color(1, .85f, .45f, .15f); choice.gameObject.SetActive(false);
            Bind(stage.gameObject, ("button", button), ("title", title), ("cost", cost), ("gate", gate), ("locked", locked.gameObject), ("selected", choice.gameObject));
            locked.transform.SetAsFirstSibling(); plate.transform.SetAsFirstSibling();
            keys.Add(("stageTemplate", stage.GetComponent<BindingMap>())); stage.gameObject.SetActive(false);
            for (int i = 0; i < 2; i++)
            {
                var sub = Button(body, "Subtype" + i, "Black", new Vector2(170 + i * 310, 358), new Vector2(280, 56));
                keys.Add(("subtype" + i, sub.Require<GameButton>("button"))); keys.Add(("subtypeLabel" + i, sub.Require<GameText>("label")));
                sub.gameObject.SetActive(false);
            }
            Bind(root, keys.ToArray()); stages.gameObject.SetActive(false); return root;
        }

        static GameObject BuildReady(DungeonUiArt art)
        {
            var keys = new List<(string, Object)>(); var root = Page("DungeonReady", art, true, out var body, keys);
            keys.Add(("title", Text(body, "Title", new Vector2(-400, 385), new Vector2(850, 60), 39, TextAlignmentOptions.MidlineLeft)));
            keys.Add(("squadTitle", Text(body, "SquadsTitle", new Vector2(-780, 280), new Vector2(260, 55), 29)));
            ((GameText)keys.Last().Item2).gameObject.SetActive(false);
            var squads = Scroll(body, "Squads", new Vector2(-800, -15), new Vector2(225, 660), false, out var teams); Vertical(teams, 8); keys.Add(("squads", squads));
            var wrapper = Box(teams, "SquadRow", Vector2.zero, new Vector2(220, 78));
            var squad = Button(wrapper, "SquadTemplate", "Black", Vector2.zero, new Vector2(220, 78));
            ((Image)squad.Require<GameButton>("button").targetGraphic).color = new Color(1, 1, 1, .25f);
            var mark = Picture(wrapper, "Selection", Load<Sprite>(HomeArt + "General/TapSelectBlue.png"), Vector2.zero, new Vector2(220, 78));
            mark.transform.SetAsFirstSibling(); mark.gameObject.SetActive(false);
            var squadName = squad.Require<GameText>("label"); squadName.fontSize = 25; squadName.fontStyle = FontStyles.Normal; squadName.color = new Color32(220, 223, 229, 255);
            Bind(wrapper.gameObject, ("button", squad.Require<GameButton>("button")), ("name", squad.Require<GameText>("label")), ("selected", mark.gameObject));
            keys.Add(("squadTemplate", wrapper.GetComponent<BindingMap>())); wrapper.gameObject.SetActive(false);
            var formation = Box(body, "Formation", new Vector2(-175, -30), new Vector2(1020, 735));
            // Front, left, back, right: the positions retain their existing slot keys and server order.
            var positions = new[] { new Vector2(0, -190), new Vector2(-220, -45), new Vector2(0, 125), new Vector2(220, -35) };
            var seats = new List<RectTransform>();
            for (int i = 0; i < 4; i++)
            {
                var seat = Box(formation, "Seat" + i, positions[i], new Vector2(260, 300));
                seats.Add(seat);
                var fill = Picture(seat, "Focus", Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/UiHeroPositionFill.png"), new Vector2(0, -65), new Vector2(210, 110));
                fill.color = new Color(.25f, .55f, .9f, .26f); fill.enabled = i == 0;
                var ground = Picture(seat, "Ground", Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/UiHeroPositionRing.png"), new Vector2(0, -65), new Vector2(210, 110));
                ground.color = new Color(.38f, .68f, 1f, .8f);
                var hit = seat.gameObject.AddComponent<GameButton>(); hit.targetGraphic = ground;
                ground.raycastTarget = true;
                var avatar = Nest(seat, Common + "Prefab/HeroAvatar.prefab", "Avatar", new Vector2(0, 35), new Vector2(126, 126));
                avatar.Require<Image>("face").raycastTarget = true;
                var model = Box(seat, "Model", new Vector2(0, 67), new Vector2(245, 290)).gameObject.AddComponent<RawImage>(); model.raycastTarget = true;
                var name = Text(seat, "Name", new Vector2(0, -80), new Vector2(270, 38), 25);
                name.color = new Color32(214, 218, 225, 255);
                var level = Text(seat, "Level", new Vector2(0, -112), new Vector2(190, 30), 22);
                level.gameObject.SetActive(false);
                var head = Box(seat, "Head", new Vector2(-35, 218), new Vector2(140, 46));
                var role = Picture(head, "Role", null, new Vector2(-50, 0), new Vector2(42, 42)); role.preserveAspect = true;
                var badge = Nest(head, Common + "Prefab/HeroLevelBadge.prefab", "LevelBadge", new Vector2(3, 0), new Vector2(49, 44));
                badge.Require<Image>("frame").sprite = art.levelFrame; badge.Require<Image>("frame").enabled = true;
                Bind(head.gameObject, ("role", role), ("badge", badge));
                var remove = Button(seat, "Remove", "Black", new Vector2(112, -110), new Vector2(48, 48)); remove.Require<GameText>("label").text = "×";
                Bind(seat.gameObject, ("button", hit), ("focus", fill), ("model", model), ("avatar", avatar), ("head", head.GetComponent<BindingMap>()), ("name", name), ("level", level), ("remove", remove.Require<GameButton>("button")));
                keys.Add(("seat" + i, seat.GetComponent<BindingMap>()));
            }
            foreach (int i in new[] { 2, 1, 3, 0 }) seats[i].SetAsLastSibling();
            var powerLabel = Text(body, "PowerLabel", new Vector2(-400, -365), new Vector2(550, 36), 26, TextAlignmentOptions.MidlineLeft);
            powerLabel.color = new Color32(51, 152, 238, 255); keys.Add(("powerLabel", powerLabel));
            var power = Text(body, "Power", new Vector2(-400, -423), new Vector2(550, 75), 64, TextAlignmentOptions.MidlineLeft);
            power.font = Load<TMP_FontAsset>(Common + "Fonts/DinmedNumbers.asset"); power.color = Color.white;
            power.fontSharedMaterial = PowerInk(power.font); power.fontStyle = FontStyles.Bold; power.overflowMode = TextOverflowModes.Overflow;
            keys.Add(("power", power));
            var info = Box(body, "StageInfo", new Vector2(680, -10), new Vector2(450, 720)); keys.Add(("infoPanel", info.gameObject));
            keys.Add(("enemyTitle", Text(info, "EnemyTitle", new Vector2(0, 310), new Vector2(410, 44), 30)));
            var enemies = Box(info, "Enemies", new Vector2(0, 160), new Vector2(410, 240)); Vertical(enemies, 4);
            var enemy = Box(enemies, "EnemyTemplate", Vector2.zero, new Vector2(410, 78));
            var face = Picture(enemy, "Face", null, new Vector2(-155, 0), new Vector2(70, 70)); face.preserveAspect = true;
            var enemyBadge = Nest(enemy, Common + "Prefab/HeroLevelBadge.prefab", "LevelBadge", new Vector2(-112, 19), new Vector2(40, 36));
            var enemyName = Text(enemy, "Name", new Vector2(25, 0), new Vector2(260, 34), 24); enemyName.color = new Color32(214, 218, 225, 255);
            var enemyLevel = Text(enemy, "Level", new Vector2(25, -16), new Vector2(260, 27), 21); enemyLevel.gameObject.SetActive(false);
            Bind(enemy.gameObject, ("face", face), ("badge", enemyBadge), ("name", enemyName), ("level", enemyLevel));
            keys.Add(("enemyTemplate", enemy.GetComponent<BindingMap>())); enemy.gameObject.SetActive(false);
            keys.Add(("rewardTitle", Text(info, "RewardsTitle", new Vector2(0, -40), new Vector2(410, 44), 30)));
            var rewards = Box(info, "Rewards", new Vector2(0, -180), new Vector2(420, 210));
            var grid = rewards.gameObject.AddComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(100, 129); grid.spacing = new Vector2(5, 4); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 4;
            keys.Add(("rewardTemplate", Item(rewards)));
            var roster = Box(body, "Roster", new Vector2(680, -10), new Vector2(450, 720)); keys.Add(("rosterPanel", roster.gameObject));
            var tools = Box(roster, "RosterTools", new Vector2(0, 300), new Vector2(430, 92)); keys.Add(("rosterTools", tools));
            var search = Button(tools, "Search", "Black", new Vector2(-108, 0), new Vector2(200, 59));
            var filter = Button(tools, "Filter", "Black", new Vector2(108, 0), new Vector2(200, 59));
            Bind(tools.gameObject, ("search", search.Require<GameButton>("button")), ("searchLabel", search.Require<GameText>("label")),
                ("filter", filter.Require<GameButton>("button")), ("filterLabel", filter.Require<GameText>("label")));
            var rosterScroll = Scroll(roster, "RosterScroll", new Vector2(0, -35), new Vector2(430, 560), false, out var rosterContent); keys.Add(("rosterScroll", rosterScroll));
            var row = Nest(rosterContent, Common + "Prefab/HeroRosterCard.prefab", "RosterTemplate", Vector2.zero, new Vector2(361, 112)); row.gameObject.SetActive(false); keys.Add(("rosterTemplate", row));
            var toggle = Button(body, "RosterToggle", "Black", new Vector2(680, 385), new Vector2(340, 59));
            keys.Add(("rosterToggle", toggle.Require<GameButton>("button"))); keys.Add(("toggleLabel", toggle.Require<GameText>("label")));
            var start = Button(body, "Start", "GreenCost", new Vector2(680, -420), new Vector2(350, 76));
            start.Require<Image>("costIcon").sprite = Load<Sprite>(Common + "Textures/ItemIcon/Energy.png");
            start.Require<GameText>("cost").text = "";
            keys.Add(("start", start.Require<GameButton>("button"))); keys.Add(("startLabel", start.Require<GameText>("label")));
            keys.Add(("startCost", start.Require<GameText>("cost")));
            Bind(root, keys.ToArray());
            foreach (string key in new[] { "title", "squadTitle", "enemyTitle", "rewardTitle" }) root.GetComponent<BindingMap>().Require<GameText>(key).color = new Color32(222, 225, 232, 255);
            roster.gameObject.SetActive(false); return root;
        }
        static Material PowerInk(TMP_FontAsset font)
        {
            const string path = Root + "Res/PowerInk.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(font.material); AssetDatabase.CreateAsset(material, path); }
            material.CopyPropertiesFromMaterial(font.material);
            material.SetFloat("_OutlineWidth", .15f); material.SetColor("_OutlineColor", new Color(0, 0, 0, .9f));
            material.EnableKeyword("OUTLINE_ON"); EditorUtility.SetDirty(material); return material;
        }

        static GameObject BuildReward(DungeonUiArt art)
        {
            var keys = new List<(string, Object)>(); var root = Page("DungeonReward", art, false, out var body, keys);
            var title = Text(body, "Title", new Vector2(0, 470), new Vector2(520, 44), 26); title.color = Color.white; keys.Add(("title", title));
            var mvp = Box(body, "MvpImage", new Vector2(-230, -10), new Vector2(1150, 1100)).gameObject.AddComponent<RawImage>(); mvp.raycastTarget = false; keys.Add(("mvpImage", mvp));
            var footer = Picture(body, "FooterShade", null, Vector2.zero, Vector2.zero);
            footer.color = new Color(0, 0, 0, .52f);
            footer.rectTransform.anchorMin = Vector2.zero; footer.rectTransform.anchorMax = Vector2.right;
            footer.rectTransform.pivot = new Vector2(.5f, 0); footer.rectTransform.anchoredPosition = Vector2.zero;
            footer.rectTransform.sizeDelta = new Vector2(0, 260);
            var mvpPlate = Picture(body, "MvpBadge", null, new Vector2(-760, 315), new Vector2(130, 58)); mvpPlate.color = Gold;
            var mvpLabel = Text(mvpPlate.rectTransform, "Label", Vector2.zero, new Vector2(124, 54), 37); mvpLabel.color = Color.black;
            keys.Add(("mvpLabel", mvpLabel));
            var mvpName = Text(body, "MvpName", new Vector2(-490, 230), new Vector2(720, 80), 49, TextAlignmentOptions.MidlineLeft); mvpName.color = Color.white; keys.Add(("mvpName", mvpName));
            var rank = Text(body, "Rank", new Vector2(-765, 470), new Vector2(340, 42), 24, TextAlignmentOptions.MidlineLeft); rank.color = Color.white; keys.Add(("rank", rank));
            var accountExp = Text(body, "AccountExp", new Vector2(-765, 430), new Vector2(340, 40), 23, TextAlignmentOptions.MidlineLeft); accountExp.color = new Color32(222, 225, 232, 255); keys.Add(("accountExp", accountExp));
            for (int i = 0; i < 4; i++)
            {
                var hero = Box(body, "Hero" + i, new Vector2(-780 + i * 210, -350), new Vector2(195, 238));
                var avatar = Nest(hero, Common + "Prefab/HeroAvatar.prefab", "Avatar", new Vector2(0, 35), new Vector2(126, 126));
                var name = Text(hero, "Name", new Vector2(0, -52), new Vector2(166, 32), 23); name.color = Color.white;
                var experience = Text(hero, "Experience", new Vector2(0, -87), new Vector2(166, 30), 20); experience.color = new Color32(222, 225, 232, 255);
                Bind(hero.gameObject, ("avatar", avatar), ("name", name), ("experience", experience));
                keys.Add(("hero" + i, hero.GetComponent<BindingMap>()));
            }
            keys.Add(("rewardTitle", Text(body, "RewardsTitle", new Vector2(650, 390), new Vector2(520, 52), 31)));
            var rewards = Scroll(body, "Rewards", new Vector2(650, 180), new Vector2(540, 300), true, out var list);
            var group = list.gameObject.AddComponent<HorizontalLayoutGroup>(); group.spacing = 12; group.childControlWidth = group.childControlHeight = false; group.childForceExpandWidth = group.childForceExpandHeight = false;
            list.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            keys.Add(("rewardScroll", rewards)); keys.Add(("rewardTemplate", Item(list)));
            var details = Button(body, "Details", "Gold", new Vector2(455, -420), new Vector2(230, 80));
            keys.Add(("details", details.Require<GameButton>("button"))); keys.Add(("detailsLabel", details.Require<GameText>("label")));
            var confirm = Button(body, "Confirm", "Green", new Vector2(750, -420), new Vector2(290, 80));
            keys.Add(("confirm", confirm.Require<GameButton>("button"))); keys.Add(("confirmLabel", confirm.Require<GameText>("label")));
            var terminal = Box((RectTransform)root.transform, "Terminal", Vector2.zero, new Vector2(1920, 1080));
            Fill(terminal);
            var terminalKeys = new List<(string, Object)>();
            var leave = Button(terminal, "Leave", "Gold", new Vector2(-710, -420), new Vector2(290, 76));
            var leaveRect = (RectTransform)leave.transform; leaveRect.anchorMin = leaveRect.anchorMax = Vector2.zero;
            leaveRect.anchoredPosition = new Vector2(220, 120);
            terminalKeys.Add(("leave", leave.Require<GameButton>("button"))); terminalKeys.Add(("leaveLabel", leave.Require<GameText>("label")));
            foreach (var choice in new[] { ("repeat", "Repeat", 670f, -325f), ("next", "Next", 670f, -420f) })
            {
                var action = Button(terminal, choice.Item2, "GreenCost", new Vector2(choice.Item3, choice.Item4), new Vector2(350, 76));
                var actionRect = (RectTransform)action.transform; actionRect.anchorMin = actionRect.anchorMax = Vector2.right;
                actionRect.anchoredPosition = new Vector2(-240, choice.Item1 == "repeat" ? 215 : 120);
                action.Require<Image>("costIcon").sprite = Load<Sprite>(Common + "Textures/ItemIcon/Energy.png");
                terminalKeys.Add((choice.Item1, action.Require<GameButton>("button")));
                terminalKeys.Add((choice.Item1 + "Label", action.Require<GameText>("label")));
                terminalKeys.Add((choice.Item1 + "Cost", action.Require<GameText>("cost")));
            }
            Bind(terminal.gameObject, terminalKeys.ToArray()); terminal.gameObject.SetActive(false); keys.Add(("terminal", terminal.GetComponent<BindingMap>()));
            Bind(root, keys.ToArray()); return root;
        }

        static BindingMap Item(RectTransform parent)
        {
            var wrapper = Box(parent, "RewardTemplate", Vector2.zero, new Vector2(100, 129));
            var item = Nest(wrapper, Common + "Prefab/EquipmentItemCard.prefab", "Item", Vector2.zero, new Vector2(100, 129));
            item.GetComponent<EquipmentCardLayout>().SetItemProfile(true);
            foreach (string key in new[] { "setIcon", "wearerIcon", "statIcon", "level", "enhancement", "selectedPlate", "highlight" })
                item.Require<Component>(key).gameObject.SetActive(false);
            item.Require<BindingMap>("wearer").gameObject.SetActive(false); item.Require<BindingMap>("badge").gameObject.SetActive(false);
            item.Require<Image>("gradeFrame").sprite = Load<Sprite>(Common + "Textures/ItemCard/ItembgStuff1.png");
            var quantity = item.Require<GameText>("stat"); quantity.text = ""; quantity.fontSize = 25;
            quantity.enableWordWrapping = false; quantity.enableAutoSizing = true; quantity.fontSizeMin = 12; quantity.fontSizeMax = 24;
            Place(quantity.rectTransform, Vector2.zero, new Vector2(96, 32));
            Bind(wrapper.gameObject, ("icon", item.Require<Image>("icon")), ("frame", item.Require<Image>("gradeFrame")),
                ("quantity", quantity), ("button", item.Require<GameButton>("select")),
                ("level", item.Require<GameText>("level")), ("setIcon", item.Require<Image>("setIcon")));
            wrapper.gameObject.SetActive(false); return wrapper.GetComponent<BindingMap>();
        }

        static BindingMap Button(RectTransform parent, string name, string style, Vector2 position, Vector2 size)
        {
            string suffix = style == "Gold" ? "CancelButton" : "ConfirmButton";
            var map = Nest(parent, Common + "Prefab/Styles/" + style + "/" + suffix + ".prefab", name, position, size);
            var label = map.Require<GameText>("label"); label.text = "";
            if (style == "GreenCost")
            {
                label.enableWordWrapping = false; label.enableAutoSizing = true;
                label.fontSizeMin = 18; label.fontSizeMax = 25; label.fontSize = 25;
            }
            return map;
        }
        static BindingMap Nest(RectTransform parent, string path, string name, Vector2 position, Vector2 size)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(path), parent); go.name = name;
            Place((RectTransform)go.transform, position, size); return go.GetComponent<BindingMap>();
        }
        static ScrollRect Scroll(RectTransform parent, string name, Vector2 position, Vector2 size, bool horizontal, out RectTransform content)
        {
            var root = Box(parent, name, position, size); var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var viewport = Box(root, "Viewport", Vector2.zero, Vector2.zero); Fill(viewport); viewport.gameObject.AddComponent<RectMask2D>();
            content = Box(viewport, "Content", Vector2.zero, horizontal ? new Vector2(0, size.y) : new Vector2(size.x, 0));
            content.anchorMin = content.anchorMax = new Vector2(0, 1); content.pivot = new Vector2(0, 1); content.anchoredPosition = Vector2.zero;
            var scroll = root.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = content;
            scroll.horizontal = horizontal; scroll.vertical = !horizontal; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 60;
            return scroll;
        }
        static void Vertical(RectTransform parent, int gap)
        {
            var group = parent.gameObject.AddComponent<VerticalLayoutGroup>(); group.spacing = gap;
            group.childControlWidth = group.childControlHeight = false; group.childForceExpandWidth = group.childForceExpandHeight = false;
            parent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }
        static RectTransform Box(RectTransform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false); Place(rect, position, size); return rect;
        }
        static void Place(RectTransform rect, Vector2 position, Vector2 size)
        { rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f; rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one; }
        static void Fill(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = Vector2.one * .5f; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        static Image Picture(RectTransform parent, string name, Sprite sprite, Vector2 position, Vector2 size)
        { var image = Box(parent, name, position, size).gameObject.AddComponent<Image>(); image.sprite = sprite; image.raycastTarget = false; return image; }
        static GameText Text(RectTransform parent, string name, Vector2 position, Vector2 size, int fontSize, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var text = Box(parent, name, position, size).gameObject.AddComponent<GameText>(); text.font = Font; text.fontSize = fontSize;
            text.color = Gold; text.alignment = alignment; text.richText = false; text.raycastTarget = false; text.enableWordWrapping = false; return text;
        }
        static void Bind(GameObject root, params (string Key, Object Value)[] keys)
        {
            var map = root.AddComponent<BindingMap>(); var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries"); entries.arraySize = keys.Length;
            for (int i = 0; i < keys.Length; i++)
            { var row = entries.GetArrayElementAtIndex(i); row.FindPropertyRelative("key").stringValue = keys[i].Key; row.FindPropertyRelative("component").objectReferenceValue = keys[i].Value; }
            serialized.ApplyModifiedPropertiesWithoutUndo(); map.Validate();
        }
        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset ? asset : throw new FileNotFoundException("Required dungeon UI dependency is missing: " + path);
        }
        static void Save(GameObject root, string name)
        {
            try
            {
                root.SetActive(false);
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component && PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                if (!PrefabUtility.SaveAsPrefabAsset(root, Prefabs + name + ".prefab")) throw new IOException("Could not save dungeon page: " + name);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
