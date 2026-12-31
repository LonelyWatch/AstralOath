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
    public static partial class DungeonUiAuthor
    {
        public const string Root = "Assets/Game/Modules/Dungeons/";
        public const string Prefabs = Root + "Res/Prefab/";
        public const string ArtPath = Root + "Res/DungeonArt.asset";
        const string Common = "Assets/Game/Common/Res/";
        const string Cards = Root + "Res/Textures/Cards/";
        const string Backdrops = Root + "Res/Textures/Backdrop/";
        const string FormationArt = Common + "Textures/Formation/";
        const string HomeArt = "Assets/Game/Modules/Home/Res/Textures/Inventory/";
        static TMP_FontAsset Font => Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
        static readonly Color Gold = new Color32(239, 216, 161, 255);
        [Serializable] sealed class SourceList { public int version; public string sourceDirectory, targetDirectory; public SourceImage[] images, sharedImages, controlImages, backgroundImages; public MaterialIcon[] materialIcons; }
        [Serializable] sealed class SourceImage { public string name, file, sha256; }
        [Serializable] sealed class MaterialIcon { public string id, guid; public int grade; }

        [MenuItem("Tools/副本/生成副本界面")]
        public static void Generate()
        {
            ImportSources();
            Directory.CreateDirectory(Prefabs);
            var art = BuildArt();
            MonsterUiAuthor.Synchronize();
            DungeonBgAuthor.SynchronizeUi();
            Save(BuildMenu(art), "DungeonMenu");
            Save(BuildReady(art), "DungeonReady");
            Save(BuildReward(art), "DungeonReward");
            Directory.CreateDirectory(Common + "Atlas");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CommonAtlases.SetFolders(Common + "Atlas/FormationCtrl.spriteatlasv2", new[] { FormationArt + "Controls" });
            Directory.CreateDirectory(Root + "Res/Atlas");
            Atlas(Root + "Res/Atlas/DungeonCards.spriteatlasv2");
            AssetDatabase.SaveAssets();
            DungeonCollect.Synchronize();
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

        static void ImportSources(string only = null)
        {
            var manifest = JsonUtility.FromJson<SourceList>(File.ReadAllText(Root + "SourceManifest.json"));
            if (manifest.version != 1 || manifest.targetDirectory != "Res/Textures/Cards") throw new InvalidDataException("Unsupported dungeon source manifest.");
            Directory.CreateDirectory(Cards);
            var images = manifest.images.Select(row => (Image: row, Folder: Cards))
                .Concat((manifest.sharedImages ?? Array.Empty<SourceImage>()).Select(row => (Image: row, Folder: FormationArt)))
                .Concat((manifest.controlImages ?? Array.Empty<SourceImage>()).Select(row => (Image: row, Folder: FormationArt + "Controls/")))
                .Concat((manifest.backgroundImages ?? Array.Empty<SourceImage>()).Select(row => (Image: row, Folder: Backdrops)));
            foreach (var entry in images)
            {
                var row = entry.Image;
                if (only != null && row.name != only) continue;
                if (!System.Text.RegularExpressions.Regex.IsMatch(row.name, "^[A-Z][A-Za-z0-9]{0,19}$") ||
                    row.file != Path.GetFileName(row.file) || row.file.Any(c => c > 127)) throw new InvalidDataException("Invalid dungeon image identity.");
                string source = SourceOrigins.Resolve(manifest.sourceDirectory + "/" + row.file);
                byte[] bytes = File.ReadAllBytes(source);
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (hash != row.sha256) throw new InvalidDataException("Dungeon source image changed: " + row.name);
                Directory.CreateDirectory(entry.Folder);
                string destination = entry.Folder + row.name + ".png";
                if (!File.Exists(destination) || !File.ReadAllBytes(destination).SequenceEqual(bytes)) File.WriteAllBytes(destination, bytes);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(destination);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false; importer.alphaIsTransparency = true; importer.isReadable = false;
                importer.spritePixelsPerUnit = 100; importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.spriteBorder = row.name=="WeeklySelect" ? new Vector4(27,25,29,33) :
                    row.name.StartsWith("Stage", StringComparison.Ordinal) ? new Vector4(15, 35, 15, 35) : Vector4.zero;
                if(row.name.StartsWith("Weekly",StringComparison.Ordinal)||row.name=="DungeonVignette")
                {
                    importer.userData="AstralOath.ImportOverride";
                    foreach(string platform in new[]{"Standalone","Android"})
                    {
                        var settings=importer.GetPlatformTextureSettings(platform);settings.overridden=true;
                        settings.maxTextureSize=2048;settings.format=TextureImporterFormat.RGBA32;
                        settings.textureCompression=TextureImporterCompression.Uncompressed;importer.SetPlatformTextureSettings(settings);
                    }
                }
                importer.SaveAndReimport();
            }
        }

        // 无参数，返回 void。仅更新副本类型卡和掉落物引用，不重新导入素材、场景或预制。
        public static void SynchronizeRewardsAndTypes()
        {
            var art = Load<DungeonUiArt>(ArtPath);
            ConfigureRewardsAndTypes(art);
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssetIfDirty(art);
        }

        // art 为 DungeonUiArt 副本界面资源。返回 void，完整生成与增量同步共用相同的素材引用。
        static void ConfigureRewardsAndTypes(DungeonUiArt art)
        {
            var source = JsonUtility.FromJson<SourceList>(File.ReadAllText(Root + "SourceManifest.json"));
            if (source.materialIcons == null || source.materialIcons.Select(row => row.id).Distinct().Count() != source.materialIcons.Length)
                throw new InvalidDataException("Dungeon material identities must be explicit and unique.");
            art.materialIcons = source.materialIcons.Select(row =>
            {
                if (row.grade < 0 || row.grade > 5 || row.id != "gold" && row.grade == 0)
                    throw new InvalidDataException("Unsupported dungeon material grade: " + row.id);
                return new DungeonUiArt.Entry { id = row.id, grade = row.grade, image = Load<Sprite>(AssetDatabase.GUIDToAssetPath(row.guid)) };
            }).ToArray();
            art.typeCards = new[] { ("equipment","Fire"), ("accessory","Ice"), ("equipment_stone","Dark"), ("accessory_stone","Ice"),
                ("artifact_stone","Light"), ("gold","Wind"), ("penguin","Dark"), ("spirit_flower","Wind") }.Select(pair=>Entry(pair.Item1,Cards+"Weekly"+pair.Item2+".png")).ToArray();
        }

        // 无参数，返回 DungeonUiArt，完整构建副本界面资源。
        static DungeonUiArt BuildArt()
        {
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>(ArtPath);
            if (!art) { art = ScriptableObject.CreateInstance<DungeonUiArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.background = Load<Sprite>(FormationArt + "BaseReady.png");
            art.menuBackground = Load<Sprite>(Backdrops + "BaseDungeon.png");
            art.rewardBackground = Load<Sprite>(Backdrops + "BaseResult.png");
            // Source formation.csb: position(91.77,-62.41), scales .9*.98;
            // keep the observed insertion/rail calibration separate from it.
            var floorBases = new[] { new Vector2(545,389), new Vector2(401,294), new Vector2(376,473), new Vector2(232,376) };
            art.readyFloorCenters = floorBases.Select(point => (new Vector2(91.77f,-62.41f) + point * (.9f*.98f) - new Vector2(640,360)) * 1.5f).ToArray();
            art.readyFloorSize = new Vector2(258,122) * (.9f*.98f*1.5f);
            art.readyFloorYOffset = -3.75f; art.readySquadTop = 108f; art.readySquadWidth = 225f;
            ConfigureRewardsAndTypes(art);
            art.frames = Enumerable.Range(1, 5).Select(i => Entry("quality" + i, ArenaUiBuilder.InventoryFramePath(i))).ToArray();
            art.monsterFaces = new[] { ("Fire", "1"), ("Ice", "2"), ("Wind", "3"), ("Dark", "5") }.Select(pair =>
                Entry(pair.Item1, "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness/M000" + pair.Item2 + "S.png")).ToArray();
            art.levelFrame = Load<Sprite>(Common + "Textures/Formation/Controls/BattlePvpHudBarBg.png");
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
            var backdrop = name == "DungeonMenu" ? art.menuBackground : name == "DungeonReward" ? art.rewardBackground : art.background;
            var bg = Picture((RectTransform)root.transform, "Backdrop", backdrop, Vector2.zero, Vector2.zero);
            Fill(bg.rectTransform); bg.preserveAspect = false;
            var ratio = bg.gameObject.AddComponent<AspectRatioFitter>();
            // In the Editor, assigning ratio while mode=None reads the detached0x0 rect back as NaN.
            ratio.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            ratio.aspectRatio = backdrop.rect.width / backdrop.rect.height;
            var shade = Picture((RectTransform)root.transform, "Shade", null, Vector2.zero, Vector2.zero);
            Fill(shade.rectTransform); shade.color = Color.clear;
            design = Box((RectTransform)root.transform, "Layout", Vector2.zero, new Vector2(1920, 1080)); keys.Add(("layout", design));
            keys.Add(("status", Text(design, "Status", new Vector2(0, -470), new Vector2(1250, 54), 25)));
            if (header)
            {
                var h = Nest((RectTransform)root.transform, "Assets/Game/Modules/Home/Res/Prefab/AccountHeader.prefab", "HeaderHero", Vector2.zero, Vector2.zero);
                Fill((RectTransform)h.transform); keys.Add(("header", h));
                var help=(RectTransform)h.Require<GameButton>("help").transform;
                help.anchoredPosition=new Vector2(name=="DungeonReady"?378f:296f,help.anchoredPosition.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(help);
                var b = Nest((RectTransform)root.transform, Common + "Prefab/HeaderBackButton.prefab", "Back", Vector2.zero, new Vector2(99, 99));
                var r = (RectTransform)b.transform; r.anchorMin = r.anchorMax = r.pivot = Vector2.up; r.anchoredPosition = Vector2.zero;
                keys.Add(("back", b.Require<GameButton>("button")));
            }
            return root;
        }

        // Patch just the difficulty row without rebuilding other pages or importing their art.
        public static void GenerateStageCompletion()
        {
            const string path = Prefabs + "DungeonMenu.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var row = root.GetComponent<BindingMap>().Require<BindingMap>("stageTemplate");
                var check = StageCompletion((RectTransform)row.transform);
                MergeReadyBindings(row, new List<(string, Object)> { ("completed", check) });
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException("Could not update " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Image StageCompletion(RectTransform stage)
        {
            // Keep the same geometry in the incremental update and full authoring paths.
            stage.sizeDelta=new Vector2(338,144);
            ((RectTransform)stage.Find("Selected")).sizeDelta=stage.sizeDelta;
            var plate=stage.Find("Plate").GetComponent<Image>();
            plate.rectTransform.sizeDelta=stage.sizeDelta;
            plate.color=new Color32(52,137,90,178);
            var ink=Load<Material>(Common+"Materials/RewardCount.mat");
            var title=stage.Find("Title").GetComponent<GameText>();
            title.fontSharedMaterial=ink;
            title.rectTransform.anchoredPosition=new Vector2(3,20);
            var gate=stage.Find("Gate").GetComponent<GameText>();
            gate.fontSharedMaterial=ink;
            gate.fontSize=25;
            gate.rectTransform.anchoredPosition=new Vector2(2,-19.5f);
            ((RectTransform)stage.Find("Locked")).anchoredPosition=new Vector2(-128,-19.5f);
            stage.Find("Cost").GetComponent<GameText>().fontSharedMaterial=ink;
            // dungeon_stage_item / n_completed uses 30 x 22 at 90% in source coordinates.
            var current = stage.Find("Completed");
            var check = current ? current.GetComponent<Image>() : Box(stage, "Completed", Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            Place(check.rectTransform, new Vector2(-126.5f, -19.5f), new Vector2(40.5f, 29.7f));
            check.sprite = Load<Sprite>(Common + "Textures/HeroRoster/CmIconCheckB.png");
            check.color = new Color32(104, 187, 25, 255);
            check.raycastTarget = false;
            check.gameObject.SetActive(false);
            return check;
        }

        static GameObject BuildMenu(DungeonUiArt art)
        {
            var keys = new List<(string, Object)>(); var root = Page("DungeonMenu", art, true, out var body, keys);
            var heading=Text((RectTransform)root.transform, "Title", new Vector2(313,-49.5f), new Vector2(420,60),38,TextAlignmentOptions.MidlineLeft);
            heading.rectTransform.anchorMin=heading.rectTransform.anchorMax=Vector2.up;heading.color=Color.white;heading.fontStyle=FontStyles.Bold;keys.Add(("title",heading));
            var categories = Box(body, "Categories", new Vector2(0, -25), new Vector2(1920, 910)); keys.Add(("categoryPanel", categories.gameObject));
            // dungeon_home.csb: three186x54 tabs at(29/215/401,576), converted1.5x.
            var tabs = Box(categories, "Tabs", new Vector2(0,25), new Vector2(1920,1080));
            Picture(tabs, "GeneralSelected", Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/General/TapSelectBlue2.png"), new Vector2(-777,364.5f), new Vector2(279,81));
            var general = Text(tabs, "General", new Vector2(-777,361.5f), new Vector2(240,60),28);general.color=Color.white;
            var season = Text(tabs, "Season", new Vector2(-498,361.5f), new Vector2(240,60),28);season.color=new Color32(113,118,123,255);
            var events = Text(tabs, "Events", new Vector2(-219,361.5f), new Vector2(240,60),28);events.color=season.color;
            foreach(var tab in new[]{general,season,events})SourceTextAuthor.Apply(tab,24,.82f,1,new Color32(26,26,26,255),"DungeonTabOutline");
            foreach(var x in new[]{-442.5f,-163.5f})
            {
                var lockedTab=Picture(tabs,x< -300?"SeasonLock":"EventLock",Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyIcons/CmIconEtclock.png"),new Vector2(x,361.5f),new Vector2(27.945f,31.59f));lockedTab.preserveAspect=true;
            }
            var tabRule=Picture(tabs,"TabRule",Load<Sprite>(Common+"Textures/Popup/Bar2.png"),new Vector2(-498,324),new Vector2(864,15));tabRule.color=new Color(1,1,1,.4f);tabRule.type=Image.Type.Sliced;
            keys.Add(("generalTab", general)); keys.Add(("seasonTab", season)); keys.Add(("eventTab", events));
            var scroll = Scroll(categories, "CategoryScroll", new Vector2(0, -79), new Vector2(1920, 770), true, out var content);
            keys.Add(("categoryScroll", scroll));
            var layout = content.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 40; layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false; layout.padding = new RectOffset(40, 40, 5, 5);
            content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var card = Box(content, "CategoryTemplate", Vector2.zero, new Vector2(420, 756));
            var artClip=Box(card,"Clip",Vector2.zero,new Vector2(420,756));artClip.gameObject.AddComponent<RectMask2D>();
            var image = Picture(artClip, "Artwork", null, Vector2.zero, new Vector2(420, 756)); image.preserveAspect = true;
            // Original dim_t/dim_b use the same radial source at3.5x2.39, clipped to the card.
            foreach(var y in new[]{441.72f,-385.24f})
            {
                var glow=Picture(artClip,y>0?"TopShade":"BottomShade",Load<Sprite>("Assets/Game/Modules/Summon/Res/Textures/Panels/GrowWhite.png"),new Vector2(-8.69f,y),new Vector2(831.31f,578.05f));glow.color=new Color(0,0,0,.8f);
            }
            var hit = card.gameObject.AddComponent<GameButton>(); hit.targetGraphic = image;
            image.raycastTarget = true;
            var icon = Picture(card, "CategoryIcon", null, new Vector2(-159, 340), new Vector2(44, 44)); icon.preserveAspect = true;
            icon.transform.SetAsLastSibling();
            var label = Text(card, "Title", new Vector2(32, 340), new Vector2(310, 60), 32, TextAlignmentOptions.MidlineLeft);
            label.color = Color.white;
            var selected = Picture(card, "Selection", null, Vector2.zero, new Vector2(420, 756)); selected.color = new Color(1, .85f, .45f, .15f); selected.gameObject.SetActive(false);
            Bind(card.gameObject, ("button", hit), ("art", image), ("icon", icon), ("title", label), ("selected", selected.gameObject));
            keys.Add(("categoryTemplate", card.GetComponent<BindingMap>())); card.gameObject.SetActive(false);
            var stages=Box((RectTransform)root.transform,"Stages",Vector2.zero,Vector2.zero);Fill(stages);
            stages.offsetMax=new Vector2(0,-99);stages.SetSiblingIndex(body.GetSiblingIndex()+1);keys.Add(("stagePanel",stages.gameObject));
            // Each resource dungeon has a configured full landscape. Its viewport
            // covers without stretching a vertical category card or the source art.
            var illustration=Picture((RectTransform)root.transform,"StageBackdrop",null,Vector2.zero,Vector2.zero);
            Fill(illustration.rectTransform);
            illustration.transform.SetSiblingIndex(1);
            illustration.preserveAspect=true;
            var cover=illustration.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio=illustration.sprite?illustration.sprite.rect.width/illustration.sprite.rect.height:16f/9f;
            keys.Add(("categoryArt",illustration));
            var topShade=Picture((RectTransform)root.transform,"StageTopShade",Load<Sprite>(HomeArt+"Standalone/Growth/GrowSWhite.png"),Vector2.zero,new Vector2(0,169.5f));
            topShade.rectTransform.anchorMin=new Vector2(0,1);topShade.rectTransform.anchorMax=Vector2.one;topShade.rectTransform.pivot=new Vector2(.5f,1);
            topShade.transform.SetSiblingIndex(2);topShade.color=Color.black;SourceOverlay.Apply(topShade);topShade.enabled=false;keys.Add(("stageTopShade",topShade));
            var vignette=Picture(stages,"SideVignette",Load<Sprite>(FormationArt+"Controls/DungeonVignette.png"),new Vector2(-237,49.5f),new Vector2(600,1080));
            vignette.rectTransform.anchorMin=new Vector2(1,0);vignette.rectTransform.anchorMax=Vector2.one;
            vignette.rectTransform.sizeDelta=new Vector2(600,99);SourceOverlay.Apply(vignette);
            var left=Box(stages,"Overview",new Vector2(568,0),new Vector2(1136,0));
            left.anchorMin=Vector2.zero;left.anchorMax=Vector2.up;
            // dungeon.csb LEFT/n_title/grow: original local feather, opacity178.
            var leftShade=Picture(left,"TextShade",Load<Sprite>(Common+"Textures/Hud/Grow.png"),new Vector2(-335.5f,264),new Vector2(765.06f,648.795f));
            leftShade.color=new Color32(255,255,255,178);SourceOverlay.Apply(leftShade);
            var summary=Text(left,"CategoryName",new Vector2(-338,323),new Vector2(430,80),48,TextAlignmentOptions.MidlineLeft);summary.color=Color.white;keys.Add(("categoryName",summary));
            var description=Text(left,"Description",new Vector2(-338,227),new Vector2(430,130),27,TextAlignmentOptions.TopLeft);description.color=new Color32(191,148,77,255);description.enableWordWrapping=true;keys.Add(("categoryDescription",description));
            var gradient=Load<Sprite>(AssetDatabase.GUIDToAssetPath("8157825235d34ee5a7bef1dfddc2a06d"));
            var edge=Load<Sprite>(AssetDatabase.GUIDToAssetPath("21a449d4a909487197795e5e8808e833"));
            var middle=Box(stages,"Difficulties",new Vector2(-597.75f,0),new Vector2(367.5f,0));
            middle.anchorMin=new Vector2(1,0);middle.anchorMax=Vector2.one;
            var midShade=Picture(middle,"Backdrop",gradient,Vector2.zero,Vector2.zero);Fill(midShade.rectTransform);midShade.color=Color.black;SourceOverlay.Apply(midShade);
            var green=Picture(middle,"GreenGradient",gradient,Vector2.zero,Vector2.zero);Fill(green.rectTransform);green.color=new Color32(3,63,6,204);SourceOverlay.Apply(green);
            var leftRule=Picture(middle,"LeftRule",edge,new Vector2(-183.7545f,0),new Vector2(6,0));
            leftRule.rectTransform.anchorMin=new Vector2(.5f,0);leftRule.rectTransform.anchorMax=new Vector2(.5f,1);SourceOverlay.Apply(leftRule);
            var stageScroll=Scroll(middle,"StageScroll",new Vector2(0,-10),new Vector2(350,760),false,out var list);Vertical(list,18);keys.Add(("stageScroll",stageScroll));
            var stage=Box(list,"StageTemplate",Vector2.zero,new Vector2(338,140));
            var plate=Picture(stage,"Plate",Load<Sprite>(Cards+"StageNormal.png"),Vector2.zero,new Vector2(338,140));plate.type=Image.Type.Sliced;
            plate.color=new Color32(255,255,255,178);SourceOverlay.Apply(plate);
            var button=stage.gameObject.AddComponent<GameButton>();button.targetGraphic=plate;button.transition=Selectable.Transition.SpriteSwap;plate.raycastTarget=true;
            button.spriteState=new SpriteState{pressedSprite=Load<Sprite>(Cards+"StagePressed.png")};
            var title=Text(stage,"Title",new Vector2(0,26),new Vector2(294,50),28,TextAlignmentOptions.MidlineLeft);title.color=Color.white;
            var gate=Text(stage,"Gate",new Vector2(0,-21),new Vector2(294,40),24,TextAlignmentOptions.MidlineLeft);gate.color=new Color32(179,154,109,255);
            var cost=Text(stage,"Cost",new Vector2(0,-51),new Vector2(294,30),18,TextAlignmentOptions.MidlineRight);cost.color=new Color32(173,182,178,255);
            var locked=Picture(stage,"Locked",Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyIcons/CmIconEtclock.png"),new Vector2(-130,-21),new Vector2(28,32));locked.preserveAspect=true;
            var choice=Picture(stage,"Selected",Load<Sprite>(Common+"Textures/Popup/Select.png"),Vector2.zero,new Vector2(338,140));choice.type=Image.Type.Sliced;choice.gameObject.SetActive(false);
            Bind(stage.gameObject,("button",button),("title",title),("cost",cost),("gate",gate),("locked",locked.gameObject),("selected",choice.gameObject),("completed",StageCompletion(stage)));
            keys.Add(("stageTemplate",stage.GetComponent<BindingMap>()));stage.gameObject.SetActive(false);
            var selector=Box(stages,"Types",new Vector2(-206.25f,0),new Vector2(412.5f,0));
            selector.anchorMin=new Vector2(1,0);selector.anchorMax=Vector2.one;
            var rightShade=Picture(selector,"Backdrop",gradient,Vector2.zero,Vector2.zero);Fill(rightShade.rectTransform);rightShade.color=Color.black;SourceOverlay.Apply(rightShade);
            var rightTone=Picture(selector,"DarkGradient",gradient,Vector2.zero,Vector2.zero);Fill(rightTone.rectTransform);rightTone.color=new Color32(0,0,0,204);SourceOverlay.Apply(rightTone);
            var joint=Picture(selector,"JointRule",edge,new Vector2(-206.2455f,0),new Vector2(6,0));
            joint.rectTransform.anchorMin=new Vector2(.5f,0);joint.rectTransform.anchorMax=new Vector2(.5f,1);SourceOverlay.Apply(joint);
            var typesTitle=Text(selector,"Heading",new Vector2(-.75f,-71.5f),new Vector2(340,60),28);typesTitle.rectTransform.anchorMin=typesTitle.rectTransform.anchorMax=new Vector2(.5f,1);typesTitle.color=Color.white;keys.Add(("typeTitle",typesTitle));
            foreach(bool mirrored in new[]{false,true})
            {
                var rule=Picture(selector,mirrored?"HeadingRuleRight":"HeadingRuleLeft",Load<Sprite>(Common+"Textures/Popup/Bar1.png"),mirrored?new Vector2(-2.25f,-97.5f):new Vector2(-.75f,-99),new Vector2(174,21));
                rule.rectTransform.anchorMin=rule.rectTransform.anchorMax=new Vector2(.5f,1);rule.rectTransform.pivot=new Vector2(1,.5f);
                rule.color=new Color32(146,109,62,178);if(mirrored)rule.rectTransform.localRotation=Quaternion.Euler(0,0,180);SourceOverlay.Apply(rule);
            }
            var typeScroll=Scroll(selector,"TypeScroll",new Vector2(-6.75f,-50.25f),new Vector2(360,-100.5f),false,out var typeList);
            var typeRect=(RectTransform)typeScroll.transform;typeRect.anchorMin=new Vector2(.5f,0);typeRect.anchorMax=new Vector2(.5f,1);
            Vertical(typeList,0);
            // The original picture extends10.5 design pixels below its row.
            // Preserve that source geometry while allowing the last picture to scroll fully into view.
            typeList.GetComponent<VerticalLayoutGroup>().padding.bottom=11;
            keys.Add(("typeScroll",typeScroll));
            var typeCard=Box(typeList,"TypeTemplate",Vector2.zero,new Vector2(360,306));
            var typeArt=Picture(typeCard,"Art",null,new Vector2(2.25f,-13.5f),new Vector2(349.5f,300));typeArt.preserveAspect=true;
            var typeLabel=Text(typeCard,"Label",new Vector2(0,-124.5f),new Vector2(307.5f,54),34,TextAlignmentOptions.MidlineLeft);typeLabel.color=Color.white;
            SourceTextAuthor.Apply(typeLabel,24,.94f,1,new Color32(26,26,26,255),"DungeonTabOutline");
            var selectedType=Picture(typeCard,"Selection",Load<Sprite>(Cards+"WeeklySelect.png"),new Vector2(.75f,-10.5f),new Vector2(349.5f,297));selectedType.type=Image.Type.Sliced;
            var typeButton=typeCard.gameObject.AddComponent<GameButton>();typeButton.targetGraphic=typeArt;typeArt.raycastTarget=true;
            Bind(typeCard.gameObject,("button",typeButton),("art",typeArt),("title",typeLabel),("selected",selectedType.gameObject));keys.Add(("typeTemplate",typeCard.GetComponent<BindingMap>()));typeCard.gameObject.SetActive(false);
            Bind(root, keys.ToArray()); stages.gameObject.SetActive(false); return root;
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
