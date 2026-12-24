using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static void RefreshTowerRanks()
        {
            var root = PrefabUtility.LoadPrefabContents(ArenaTowerPath);
            try
            {
                var map = root.GetComponent<BindingMap>();
                font = map.Require<GameText>("rank").font;
                var formation = map.Require<GameObject>("overlay").GetComponent<BindingMap>();
                var streak = formation.Require<GameText>("streak");
                ConfigureTowerStreak(streak,(RectTransform)streak.transform.parent.Find("WinStreakPlus"),
                    formation.Require<GameText>("reward"));
                ConfigureTowerRanks(map);
                map.Validate();
                if (!PrefabUtility.SaveAsPrefabAsset(root, ArenaTowerPath))
                    throw new System.IO.InvalidDataException("Failed to author tower ranks.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void ConfigureDivisionArt(RectTransform surface, Transform group, RectTransform row)
        {
            SourceOverlay.ApplyPanel(surface.Find("Frame").GetComponent<Image>());
            var shade = surface.Find("ListShade").GetComponent<Image>();
            shade.rectTransform.anchoredPosition = new Vector2(-286,-21);
            shade.rectTransform.sizeDelta = new Vector2(1528,550);
            shade.fillAmount = .5f;
            shade.color = new Color32(0,0,0,72);
            var header = group.Find("Header").GetComponent<Image>();
            header.color = new Color32(139,189,255,59);
            SourceOverlay.ApplyPanel(header);

            var entry = row.GetComponent<BindingMap>();
            var button = entry.Require<GameButton>("claim");
            var stone = MaterialFrame(ItemFrames.Grade("skystones"));
            button.image.sprite = stone;
            row.Find("Skystones").GetComponent<Image>().sprite = stone;
            row.Find("Medals").GetComponent<Image>().sprite = MaterialFrame(ItemFrames.Grade("mysticMedals"));
            var parent = (RectTransform)button.transform;
            var box = (RectTransform)parent.Find("Halo") ?? Area(parent,"Halo",0,0,1,1);
            var halo = box.GetComponent<ClaimHalo>() ?? box.gameObject.AddComponent<ClaimHalo>();
            halo.sprite = Load<Sprite>(Common+"Textures/Feedback/UiTouchSpark.png");
            halo.raycastTarget = false;
            box.SetSiblingIndex(1);
            box.gameObject.SetActive(false);

            Bind(row,("name",entry.Require<GameText>("name")),("threshold",entry.Require<GameText>("threshold")),
                ("claim",button),("crystal",entry.Require<Image>("crystal")),("value",entry.Require<GameText>("value")),
                ("tick",entry.Require<Image>("tick")),("halo",halo),
                ("weeklySkystones",entry.Require<GameText>("weeklySkystones")),
                ("weeklyMedals",entry.Require<GameText>("weeklyMedals")));
            var legacy = row.Find("ConfirmButton");
            if (legacy) Object.DestroyImmediate(legacy.gameObject);
        }

        // 单独刷新竞技场积分条，保留现有段位弹窗和编队绑定。无参数。返回 void，保存失败时抛出异常。
        public static void RefreshRankMeter()
        {
            var root = PrefabUtility.LoadPrefabContents(ArenaTowerPath);
            try
            {
                var page = root.GetComponent<BindingMap>();
                ConfigureRankMeter(page);
                page.Validate();
                if (!PrefabUtility.SaveAsPrefabAsset(root, ArenaTowerPath))
                    throw new System.IO.InvalidDataException(ArenaTowerPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // 复用方形细槽并将积分文字置于填充之上。参数 page（BindingMap）为竞技场主页绑定。返回 void，原位更新预制。
        private static void ConfigureRankMeter(BindingMap page)
        {
            var rank = page.Require<GameText>("rank");
            var progress = page.Require<GameText>("progress");
            rank.color = progress.color = Color.white;
            rank.fontSize = 31;
            rank.fontStyle = FontStyles.Bold;
            progress.fontSize = 23;
            rank.fontSharedMaterial = progress.fontSharedMaterial = Load<Material>(Common + "Materials/Resources/PlayerNameShadow.mat");

            // 旧槽挂在数字下方，会压暗文字。改挂在前一个兄弟节点下，保留引用和点击区域。
            var rail = (RectTransform)(rank.transform.Find("Rail") ?? progress.transform.Find("Rail"))
                ?? Area(rank.rectTransform, "Rail", 0, 0, 1, 1);
            rail.SetParent(rank.rectTransform, false);
            rail.anchorMin = new Vector2(0, .5f);
            rail.anchorMax = new Vector2(1, .5f);
            rail.sizeDelta = new Vector2(-9, 18);
            rail.anchoredPosition = new Vector2(0, -50);
            var track = rail.GetComponent<Image>() ?? Paint(rail, null, Color.white);
            track.sprite = Load<Sprite>(Common + "Textures/Quantity/SliderTrack.png");
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 2f / 3f;
            track.color = Color.white;
            track.material = Load<Material>(SourceOverlay.MaterialPath);
            var child = rail.Find("Progress");
            var fill = child ? child.GetComponent<Image>() : Paint(Area(rail, "Progress", 0, 0, 1, 1), null, Color.white);
            fill.sprite = Load<Sprite>(Common + "Textures/Quantity/SliderProgress.png");
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.color = Color.white;
            fill.material = track.material;
            fill.fillAmount = 0;
            AddRoomBinding(page, "rankProgress", fill);
        }

        // 按录屏 03:04 至 03:12 布置段位面板。参数 page（BindingMap）为竞技场主页绑定。返回 void，更新面板与积分条。
        private static void ConfigureTowerRanks(BindingMap page)
        {
            ConfigureRankMeter(page);
            if (page.transform.Find("RankPanel"))
            {
                var existing = page.Require<BindingMap>("rankPanel");
                var surfaceRoot = (RectTransform)existing.transform.Find("Fit/Surface");
                ConfigureDivisionArt(surfaceRoot, existing.Require<GameObject>("group").transform,
                    (RectTransform)existing.Require<GameObject>("row").transform);
                return;
            }
            var ink = Load<Material>(SourceOverlay.MaterialPath);
            var pale = new Color32(175, 208, 212, 255);
            var muted = new Color32(182, 183, 186, 255);
            var emblem = page.Require<Image>("rankIcon").rectTransform;
            page.Require<GameText>("stageReward").lineSpacing = 12;
            var open = Button(Area(emblem,"RankOpen",0,0,1,1),null,Color.clear);
            AddRoomBinding(page,"rankOpen",open);
            var zoom = BoxAt(emblem,"RankInspect",0,-54,61,61);
            zoom.anchorMin = zoom.anchorMax = new Vector2(1,.5f);
            var inspect = Button(zoom,Art("_box_r_op80"),Color.white);
            Picture(zoom,"Search",Art("cm_icon_etczoomer"),0,0,1,1,true).rectTransform.sizeDelta = new Vector2(-24,-24);
            AddRoomBinding(page,"rankInspect",inspect);
            var dot = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common+"Prefab/NotificationBadge.prefab"),zoom);
            var bounds = (RectTransform)dot.transform;
            bounds.anchorMin = bounds.anchorMax = Vector2.one;
            bounds.pivot = Vector2.one*.5f;
            bounds.sizeDelta = new Vector2(48,48);
            bounds.anchoredPosition = new Vector2(-13,-4);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bounds);
            AddRoomBinding(page,"rankDot",dot.GetComponent<BindingMap>());

            var layer = Area((RectTransform)page.transform,"RankPanel",0,0,1,1);
            var close = Button(Area(layer,"Dismiss",0,0,1,1),null,new Color32(0,0,0,220));
            close.image.material = ink;
            close.transition = Selectable.Transition.None;
            var fit = Area(layer,"Fit",0,0,1,1);
            var aspect = fit.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = 1020f / 720f;
            var surface = BoxAt(fit,"Surface",0,0,1020,720);
            var scaler = new SerializedObject(fit.gameObject.AddComponent<AuthoredHeightLayout>());
            scaler.FindProperty("content").objectReferenceValue = surface;
            scaler.FindProperty("authoredHeight").floatValue = 720;
            scaler.ApplyModifiedPropertiesWithoutUndo();
            Paint(BoxAt(surface,"Frame",0,10,996,632),
                Load<Sprite>(ShopModule+"Res/Textures/Standalone/Commerce/CashFrame.png"),Color.white,true,true);
            var title = LabelAt(surface,"Title",-307,282,288,43,26,Color.white);
            title.fontStyle = FontStyles.Bold;
            var tab = Paint(BoxAt(surface,"Tab",191,284,168,56),Load<Sprite>(ShopModule+"Res/Textures/Commerce/TabSelected.png"),Color.white);
            tab.material = ink;
            var heading = LabelAt(surface,"Heading",191,281,165,37,19,Color.white,TextAlignmentOptions.Center);
            var score = LabelAt(surface,"Score",353,281,170,36,19,pale,TextAlignmentOptions.Center);
            var rule = Paint(BoxAt(surface,"Rule",0,256,930,11),Load<Sprite>(Common+"Textures/Popup/Rule.png"),
                new Color32(255,255,255,130),sliced:true);
            rule.material = ink;
            var dismissText = LabelAt(surface,"Close",0,-333,300,40,17,muted,TextAlignmentOptions.Center);
            // The original list darkens from the emblem boundary, fading towards the right rim.
            // Draw the right half of the catalogue gradient.
            var shade = Paint(BoxAt(surface,"ListShade",0,0,0,0),ManagementArt("_gradient_side"),Color.black);
            shade.type = Image.Type.Filled;
            shade.fillMethod = Image.FillMethod.Horizontal;
            shade.fillOrigin = (int)Image.OriginHorizontal.Right;
            shade.material = ink;
            var viewport = BoxAt(surface,"Viewport",-7,-21,962,550);
            Paint(viewport,null,Color.clear,true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.scrollSensitivity = 55;
            scroll.content = TopBox(viewport,"Rows",0);
            var bar = BoxAt(viewport,"Track",474,0,10,536).gameObject.AddComponent<Scrollbar>();
            var thumb = Paint(Area((RectTransform)bar.transform,"Handle",0,0,1,1),
                Load<Sprite>(Home+"Res/Help/UI/HelpScrollThumb.png"),new Color32(85,103,128,86),sliced:true);
            thumb.material = ink;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = thumb.rectTransform;
            bar.transition = Selectable.Transition.None;
            bar.targetGraphic = thumb;
            bar.interactable = false;
            scroll.verticalScrollbar = bar;

            var group = TopBox(surface,"DivisionGroup",400);
            var badge = Paint(BoxAt(group,"Emblem",-383,116,150,150),null,Color.white);
            badge.preserveAspect = true;
            var caption = LabelAt(group,"League",-383,10,187,34,21,Color.white,TextAlignmentOptions.Center);
            caption.fontStyle = FontStyles.Bold;
            var band = LabelAt(group,"Band",-383,-34,190,56,19,pale,TextAlignmentOptions.Top);
            Paint(BoxAt(group,"Header",100,175,718,49),
                Load<Sprite>(Common+"Textures/Formation/Controls/BoxRW2.png"),Color.white,sliced:true);
            var division = LabelAt(group,"Division",-164,175,155,37,18,muted);
            var rewards = LabelAt(group,"Rewards",130,175,168,40,18,muted,TextAlignmentOptions.Center);
            var weekly = LabelAt(group,"Weekly",302,175,181,50,17,muted,TextAlignmentOptions.Center);
            Bind(group,("emblem",badge),("name",caption),("band",band),("division",division),("rewards",rewards),("weekly",weekly));
            group.gameObject.SetActive(false);

            var row = TopBox(surface,"DivisionRow",60);
            var name = LabelAt(row,"Name",-181,0,124,40,19,Color.white);
            var threshold = LabelAt(row,"Threshold",-62,0,106,40,19,pale);
            var button = Button(BoxAt(row,"Claim",130,0,56,56),null,Color.white);
            var crystal = Picture((RectTransform)button.transform,"Crystal",Load<Sprite>(Common+"Textures/ItemIcon/Skystones.png"),0,0,1,1,true);
            var value = LabelAt((RectTransform)button.transform,"Amount",0,-21,79,24,16,Color.white,TextAlignmentOptions.Center);
            value.fontSharedMaterial = Load<Material>(Common+"Materials/RewardCount.mat");
            var tick = Paint(BoxAt((RectTransform)button.transform,"Claimed",0,0,38,34),
                Load<Sprite>(Common+"Textures/Buttons/CmCheckicon2.png"),Color.white);
            var stones = Weekly("Skystones",274,"Skystones");
            var medals = Weekly("Medals",330,"TokenTicketSpecial");
            Bind(row,("name",name),("threshold",threshold),("claim",button),("crystal",crystal),
                ("value",value),("tick",tick),("weeklySkystones",stones),("weeklyMedals",medals));
            ConfigureDivisionArt(surface,group,row);
            row.gameObject.SetActive(false);
            Bind(layer,("dismiss",close),("title",title),("heading",heading),("score",score),("close",dismissText),
                ("scroll",scroll),("row",row.gameObject),("group",group.gameObject));
            layer.gameObject.SetActive(false);
            AddRoomBinding(page,"rankPanel",layer.GetComponent<BindingMap>());

            GameText Weekly(string key,int x,string art)
            {
                var holder = Paint(BoxAt(row,key,x,0,56,56),null,Color.white);
                Picture(holder.rectTransform,"Icon",Load<Sprite>(Common+"Textures/ItemIcon/"+art+".png"),0,0,1,1,true);
                var number = LabelAt(holder.rectTransform,"Amount",0,-21,72,24,16,Color.white,TextAlignmentOptions.Center);
                number.fontSharedMaterial = value.fontSharedMaterial;
                return number;
            }

            RectTransform BoxAt(RectTransform parent,string name,float x,float y,float w,float h)
            {
                var rect = Area(parent,name,0,0,0,0);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one*.5f;
                rect.anchoredPosition = new Vector2(x,y);
                rect.sizeDelta = new Vector2(w,h);
                return rect;
            }
            RectTransform TopBox(RectTransform parent,string name,float h)
            {
                var rect = Area(parent,name,0,0,1,0);
                rect.pivot = new Vector2(.5f,1);
                rect.sizeDelta = new Vector2(0,h);
                rect.anchoredPosition = Vector2.zero;
                return rect;
            }
            GameText LabelAt(RectTransform parent,string name,float x,float y,float w,float h,float size,Color color,
                TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft) =>
                Text(BoxAt(parent,name+"Box",x,y,w,h),"Label",null,size,0,0,1,1,color,align);
        }
    }
}
