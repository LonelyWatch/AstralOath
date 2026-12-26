using File = global::AstralOath.Editor.NameFiles;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string ReforgePrefab = Home + "Res/Prefab/Reforge.prefab";
        private const string ReforgeHall = Home + "Res/Textures/ReforgeHall.png";
        private const string ReforgeMetal = Home + "Res/Materials/ReforgeMetal.mat";

        /// <summary>单独生成重铸页面。已装配时保留背包原实例与引用。无参数，无返回值。</summary>
        [MenuItem("Tools/游戏主页/更新装备重铸")]
        public static void GenerateReforge()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(x => x.key, x => x.text);
            BuildReforge();
            var host = PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var root = (RectTransform)host.transform;
                var serialized = new SerializedObject(host.GetComponent<BindingMap>());
                var entries = serialized.FindProperty("entries");
                for (int i = 0; i < entries.arraySize; i++)
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == "reforge")
                    {
                        UIViewRegistry.ValidatePrefab<Reforge>(host.GetComponent<BindingMap>().Require<BindingMap>("reforge").gameObject);
                        return;
                    }
                var instance = EmbedReforge(root);
                entries.arraySize++;
                var row = entries.GetArrayElementAtIndex(entries.arraySize - 1);
                row.FindPropertyRelative("key").stringValue = "reforge";
                row.FindPropertyRelative("component").objectReferenceValue = instance;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!PrefabUtility.SaveAsPrefabAsset(host,HeroInventoryPrefabPath))
                    throw new InvalidOperationException("背包重铸入口保存失败。");
            }
            finally { PrefabUtility.UnloadPrefabContents(host); }
            UIViewRegistry.ValidatePrefab<HeroInventory>(Load<GameObject>(HeroInventoryPrefabPath));
        }

        /// <summary>root 是背包预制根。返回默认收起的独立重铸页绑定表。</summary>
        private static BindingMap EmbedReforge(RectTransform root)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(ReforgePrefab),root);
            Place((RectTransform)instance.transform,0,0,1,1);
            instance.SetActive(false);
            RecordInventoryButton(instance);
            return instance.GetComponent<BindingMap>();
        }

        /// <summary>设置工坊背景和独立光效材质，返回可复用的材质资产。无参数。</summary>
        private static Material ReforgeArt()
        {
            var texture = (TextureImporter)AssetImporter.GetAtPath(ReforgeHall);
            if (texture.textureType != TextureImporterType.Sprite || texture.mipmapEnabled ||
                texture.npotScale != TextureImporterNPOTScale.None || texture.maxTextureSize != 2048)
            {
                texture.textureType = TextureImporterType.Sprite;
                texture.spriteImportMode = SpriteImportMode.Single;
                texture.npotScale = TextureImporterNPOTScale.None;
                texture.mipmapEnabled = false;
                texture.maxTextureSize = 2048;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.SaveAndReimport();
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ReforgeMetal);
            if (!mat)
            {
                mat = new Material(Load<Shader>(Home + "Res/Materials/ReforgeMetal.shader"));
                AssetDatabase.CreateAsset(mat,ReforgeMetal);
            }
            return mat;
        }

        /// <summary>按 2464×1200 安全区的比例布置工坊、重铸报价和结果。无参数，无返回值。</summary>
        private static void BuildReforge()
        {
            var light = ReforgeArt();
            var root = Root("Reforge");
            var keys = new List<(string Key, Object Target)>();
            var gold = new Color32(255,213,94,255);
            var amber = new Color32(255,135,26,255);
            var mercury = new Color32(206,214,228,255);
            var rule = new Color32(169,155,136,150);
            var fontStyle = Load<Material>(Home + "Res/Materials/EquipmentDetailText.mat");
            var crystal = Load<Sprite>(Common + "Textures/ItemIcon/ReforgeCrystal.png");
            void Link(string key, Object value) => keys.Add((key,value));
            GameText Label(RectTransform p,string key,float x,float y,float w,float h,float size,Color color,
                TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,bool wrap=false)
            {
                var text = Text(p,key,null,size,x,y,w,h,color,align,wrap);
                text.fontSharedMaterial = fontStyle;
                text.fontSizeMax = size;
                text.fontSizeMin = Mathf.Min(size,18);
                text.enableAutoSizing = true;
                Link(key,text);
                return text;
            }
            void ActionButton(RectTransform p,string key,float x,float y,float w,float h,string kind)
            {
                var button = InventoryAction(p,key,null,31,x,y,w,h,out var label,kind);
                label.fontSharedMaterial = fontStyle;
                label.fontStyle = FontStyles.Bold;
                Link(key,button);
                Link(key+"Label",label);
                if (kind == "GreenCost") Link(key+"Cost",button.GetComponent<BindingMap>().Require<GameText>("cost"));
                RecordInventoryButton(button.gameObject);
            }
            void Rule(RectTransform p,float x,float y,float w,float h=.011f) =>
                Paint(Area(p,"Rule",x,y,w,h),BagArt("_bar_2"),rule,false,true);
            void Arrow(RectTransform p,float x,float y,float w,float h)
            {
                var image = Picture(p,"Change",GrowthArt("_cm_arrow_big"),x,y,w,h,true);
                image.color = new Color32(255,180,98,255);
            }
            void Light(RectTransform p,string key,Color color,float x,float y,float w,float h)
            {
                var fixedBox = Area(p,key,x,y,w,h);
                var plane = Area(fixedBox,"Effect",0,0,1,1);
                var aspect = plane.gameObject.AddComponent<AspectRatioFitter>();
                aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                aspect.aspectRatio = 1;
                var image = Paint(plane,null,color);
                image.material = light;
                Link(key,image);
            }
            Paint(root,null,new Color32(6,12,24,255),true);
            Cover(root,"Workshop",Load<Sprite>(ReforgeHall));
            Paint(Area(root,"Shade",0,0,1,1),null,new Color32(4,9,20,218));
            var header = Area(root,"Top",0,0,1,.094f);
            Paint(header,null,Black(.46f));
            Link("back",SharedHeaderBack(header));
            Label(header,"title",.047f,.03f,.19f,.94f,36,Color.white).fontStyle = FontStyles.Bold;
            var help = Button(Area(header,"Help",.157f,.19f,.037f,.62f),Art("cm_hud_top_btn_help"),Color.white);
            help.GetComponent<Image>().preserveAspect = true;
            Link("help",help);
            Picture(header,"Balance crystal",crystal,.649f,.125f,.038f,.75f,true);
            Label(header,"stock",.688f,.04f,.113f,.91f,30,Color.white);
            Picture(header,"Balance gold",InventoryButtonArt("token_gold"),.803f,.135f,.038f,.73f,true);
            Label(header,"balance",.843f,.04f,.147f,.91f,30,Color.white);
            Rule(root,0,.089f,1,.008f);

            var work = Area(root,"Workbench",.067f,.096f,.626f,.875f);
            Light(work,"dial",Color.black,.192f,.025f,.616f,.612f);
            var preview = Area(work,"Quotation",0,0,1,1);
            Link("preview",preview.gameObject);
            Link("selected",SingleSlotThumbnail(preview,.417f,.251f,.166f,.172f));
            Link("clear",Button(Area(preview,"Remove",.417f,.251f,.166f,.172f),null,Color.clear));
            var empty = Area(work,"Empty",.16f,.20f,.68f,.48f);
            Link("empty",empty.gameObject);
            Picture(empty,"Ore",crystal,.423f,.134f,.154f,.315f,true);
            Label(empty,"select",0,.53f,1,.21f,34,Color.white,TextAlignmentOptions.Center);
            Label(empty,"eligible",0,.745f,1,.23f,26,mercury,TextAlignmentOptions.Center,true);
            var rows = Area(preview,"Attributes",.173f,.551f,.654f,.43f);
            Paint(rows,null,Black(.31f));
            void Row(string key,float y,float height,float size,Color shade)
            {
                float left = key=="Main"?.153f:.092f;
                Label(rows,"label"+key,left,y,.50f,height,size,shade);
                Label(rows,"current"+key,.594f,y,.131f,height,size,shade,TextAlignmentOptions.MidlineRight);
                Label(rows,"next"+key,.783f,y,.139f,height,size,key=="Score"?gold:amber,TextAlignmentOptions.MidlineRight);
            }
            Rule(rows,.016f,-.008f,.968f,.033f);
            Row("Level",.018f,.155f,32,Color.white);
            Arrow(rows,.707f,-.015f,.122f,.22f);
            Rule(rows,.016f,.189f,.968f,.026f);
            Link("mainIcon",Picture(rows,"Primary stat",null,.085f,.25f,.058f,.091f,true));
            Row("Main",.215f,.153f,35,Color.white);
            for (int i=0; i<4; i++) Row(i.ToString(),.381f+.093f*i,.094f,28,mercury);
            Arrow(rows,.707f,.365f,.122f,.23f);
            Rule(rows,.016f,.782f,.968f,.026f);
            Row("Score",.813f,.143f,30,gold);
            Arrow(rows,.707f,.77f,.122f,.23f);

            var side = Area(root,"Eligible equipment",.748f,.095f,.252f,.905f);
            Paint(side,null,new Color32(7,15,27,233),true);
            Label(side,"sideTitle",.04f,.02f,.52f,.08f,31,Color.white).fontStyle = FontStyles.Bold;
            ActionButton(side,"sort",.57f,.025f,.40f,.065f,"Black");
            string[] slots = { "weapon", "helm", "armor", "neck", "ring", "boots" };
            for (int i=0;i<slots.Length;i++)
            {
                var tab = Area(side,"Tab"+i,.026f+.158f*i,.108f,.158f,.067f);
                Link("slot"+i,Button(tab,null,Color.clear));
                Link("glow"+i,Picture(tab,"Lit",BagArt("_tap_select_blue2"),0,0,1,1));
                Link("type"+i,Picture(tab,"Part",RosterArt("cm_icon_par"+slots[i]),.2f,.142f,.6f,.716f,true));
            }
            Rule(side,.018f,.17f,.964f);
            var scroll = Scroll(side,"Inventory",.016f,.182f,.968f,.41f);
            Object.DestroyImmediate(scroll.content.GetComponent<VerticalLayoutGroup>());
            var grid = scroll.content.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(7,7,8,12);
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.spacing = new Vector2(10,14);
            grid.cellSize = new Vector2(132,168);
            Link("scroll",scroll);
            Link("cards",scroll.content);
            Rule(side,.018f,.588f,.964f);
            Label(side,"required",.05f,.601f,.90f,.053f,25,mercury);
            Rule(side,.018f,.654f,.964f);
            var mineral = Area(side,"Resource",.345f,.678f,.31f,.148f);
            Picture(mineral,"Frame",InventoryFrame(5),0,0,1,1,true);
            Link("crystal",Picture(mineral,"Crystal",crystal,.09f,.06f,.82f,.82f,true));
            Label(side,"count",.09f,.805f,.82f,.067f,30,Color.white,TextAlignmentOptions.Center);
            Link("materialInfo",Button(Area(side,"Source",.29f,.683f,.42f,.186f),null,Color.clear));
            ActionButton(side,"review",.073f,.88f,.854f,.084f,"GreenCost");
            var library = Area(root,"Sources",0,0,0,0);
            var template = InstantiateEquipmentItemCard(library,"Card");
            Link("template",template);
            Link("check",Picture(library,"Tick",Load<Sprite>(Common+"Textures/Buttons/CmCheckicon2.png"),0,0,1,1,true));
            Link("protection",Picture(library,"Lock",Art("cm_icon_etclock"),0,0,1,1,true));
            library.gameObject.SetActive(false);

            // 两次对比使用同一套装备卡、名称与属性行，结果页同时展示套装说明。
            void Details(RectTransform p,string key,bool result,bool gain)
            {
                var face = Paint(p,null,result ? Color.white : Color.clear);
                if (result) { face.type = Image.Type.Sliced; Link(key+"Plate",face); }
                var area = Area(p,key+"Info",.04f,.035f,.92f,result?.92f:.955f);
                Link(key+"Card",SingleSlotThumbnail(area,0,.002f,.335f,result?.216f:.295f));
                Label(area,key+"Grade",.366f,.024f,.628f,.084f,26,amber);
                Label(area,key+"Name",.366f,.109f,.628f,.109f,29,Color.white);
                var props = Area(area,"Values",.012f,result?.275f:.326f,.976f,result?.497f:.668f);
                Rule(props,.01f,0,.98f,.03f);
                Link(key+"Icon",Picture(props,"Primary",null,.014f,.075f,.079f,.093f,true));
                Label(props,key+"Label",.104f,.045f,.62f,.145f,30,Color.white);
                Label(props,key+"Main",.665f,.04f,.323f,.151f,35,gain?amber:Color.white,TextAlignmentOptions.MidlineRight);
                for (int i=0; i<4; i++)
                {
                    float y = .238f+i*.112f;
                    Label(props,key+"Name"+i,.019f,y,.709f,.11f,27,mercury);
                    Label(props,key+i,.711f,y,.275f,.11f,28,gain?amber:Color.white,TextAlignmentOptions.MidlineRight);
                }
                Rule(props,.01f,.742f,.98f,.028f);
                Label(props,key+"Points",.019f,.806f,.68f,.132f,26,gold);
                Label(props,key+"Score",.69f,.801f,.294f,.144f,30,gold,TextAlignmentOptions.MidlineRight);
                if (!result) return;
                Rule(area,.01f,.777f,.98f,.014f);
                Link(key+"Set",Picture(area,"Set",null,.005f,.797f,.116f,.074f,true));
                Label(area,key+"SetName",.13f,.798f,.852f,.07f,25,Color.white);
                Label(area,key+"Effect",.016f,.868f,.97f,.112f,23,mercury,TextAlignmentOptions.TopLeft,true);
            }
            var confirmation = Area(root,"Confirmation",0,0,1,1);
            Link("confirmation",confirmation.gameObject);
            Link("outside",Button(confirmation,null,Black(.971f)));
            var dialog = Area(confirmation,"Sheet",0,.057f,1,.886f);
            PaintSourceMessageBox(dialog,true);
            Label(dialog,"question",.24f,.028f,.52f,.083f,43,Color.white,TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            Rule(dialog,.277f,.128f,.446f,.021f);
            Label(dialog,"ask",.194f,.166f,.612f,.112f,29,mercury,TextAlignmentOptions.Center,true);
            Details(Area(dialog,"Original",.265f,.299f,.205f,.525f),"left",false,false);
            Details(Area(dialog,"Preview",.530f,.299f,.205f,.525f),"right",false,true);
            Arrow(dialog,.461f,.554f,.078f,.126f);
            ActionButton(dialog,"cancel",.287f,.866f,.139f,.099f,"Gold");
            ActionButton(dialog,"confirm",.437f,.866f,.276f,.099f,"GreenCost");
            confirmation.gameObject.SetActive(false);
            var strike = Area(root,"Forge",0,0,1,1);
            Paint(strike,null,Black(.922f),true);
            Link("strike",strike.gameObject);
            Light(strike,"hammer",Color.blue,.16f,.02f,.68f,.96f);
            strike.gameObject.SetActive(false);
            var resultPanel = Area(root,"Receipt",0,0,1,1);
            Link("outcome",resultPanel.gameObject);
            Link("dismiss",Button(resultPanel,null,Black(.91f)));
            Rule(resultPanel,.31f,.039f,.38f,.013f);
            Label(resultPanel,"complete",.259f,.048f,.482f,.095f,44,Color.white,TextAlignmentOptions.Center).fontStyle=FontStyles.Bold;
            Rule(resultPanel,.31f,.14f,.38f,.016f);
            Light(resultPanel,"rays",Color.green,.302f,.048f,.665f,.952f);
            var old = Area(resultPanel,"Before",.26f,.237f,.214f,.66f);
            Details(old,"before",true,false);
            Paint(Area(old,"Dim",.01f,.01f,.98f,.98f),null,Black(.51f));
            Details(Area(resultPanel,"After",.526f,.237f,.214f,.66f),"after",true,false);
            Arrow(resultPanel,.454f,.467f,.092f,.17f);
            resultPanel.gameObject.SetActive(false);
            var toast = CreateDirectoryToast(root);
            if (toast.TryGetComponent<Canvas>(out var canvas))
            {
                canvas.overrideSorting = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(canvas);
            }
            toast.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(toast);
            Link("toast",toast);
            var audio = root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0;
            Link("audio",audio);
            foreach (var pair in new[] { ("pick","SlotIn"), ("clearSound","SlotOut"), ("clank","Start"), ("shine","Finish") })
            {
                var sample = Area(library,pair.Item1,0,0,0,0).gameObject.AddComponent<AudioSource>();
                sample.clip = Load<AudioClip>(Home+"Res/Sounds/EquipmentEnhancement/"+pair.Item2+".wav");
                sample.playOnAwake = false;
                Link(pair.Item1,sample);
            }
            var metal = Area(library,"Metal",0,0,0,0).gameObject.AddComponent<AudioSource>();
            metal.playOnAwake = false;
            metal.clip = Load<AudioClip>(Common+"Sounds/UiEquipWeapon.wav");
            Link("metal",metal);
            Bind(root,keys.ToArray());
            Save(root.gameObject,ReforgePrefab);
            UIViewRegistry.ValidatePrefab<Reforge>(Load<GameObject>(ReforgePrefab));
        }
    }
}
